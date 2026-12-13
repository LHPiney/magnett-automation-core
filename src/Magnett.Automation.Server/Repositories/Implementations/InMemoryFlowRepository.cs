using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;

namespace Magnett.Automation.Server.Repositories.Implementations;

/// <summary>
/// Keeps flow instance records in memory. Meant for tests and development: nothing survives
/// the process. One lock guards every operation, so each write is atomic.
/// </summary>
public class InMemoryFlowRepository : IFlowInstanceRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, FlowInstanceRecord> _records = new();
    private readonly Dictionary<Guid, List<FlowInstanceTransition>> _transitions = new();

    /// <inheritdoc />
    public Task<Result> AddAsync(FlowInstanceRecord record, FlowInstanceTransition transition, CancellationToken ct)
    {
        ValidateRecord(record);
        ArgumentNullException.ThrowIfNull(transition);
        ValidateTransition(record, transition, 1);

        lock (_sync)
        {
            if (_records.ContainsKey(record.InstanceId))
            {
                return Task.FromResult(Conflict(record.InstanceId, $"The flow instance '{record.InstanceId}' is already stored."));
            }

            _records[record.InstanceId] = Copy(record) with { Revision = 1 };
            _transitions[record.InstanceId] = new List<FlowInstanceTransition> { transition };
        }

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<Result<FlowInstanceRecord>> GetAsync(Guid id, CancellationToken ct)
    {
        lock (_sync)
        {
            if (!_records.TryGetValue(id, out var stored))
            {
                return Task.FromResult(NotFound<FlowInstanceRecord>(id));
            }

            return Task.FromResult(Result<FlowInstanceRecord>.Success(Copy(stored)));
        }
    }

    /// <inheritdoc />
    public Task<Result> UpdateAsync(
        FlowInstanceRecord record,
        long expectedRevision,
        FlowInstanceTransition? transition,
        CancellationToken ct)
    {
        ValidateRecord(record);
        if (transition is not null)
        {
            ValidateTransition(record, transition, expectedRevision + 1);
        }

        lock (_sync)
        {
            if (!TryGetWritable(record.InstanceId, expectedRevision, out var stored, out var refusal))
            {
                return Task.FromResult(refusal);
            }

            _records[record.InstanceId] = Copy(record) with
            {
                Revision = expectedRevision + 1,
                DefinitionKey = stored.DefinitionKey,
                DefinitionVersion = stored.DefinitionVersion,
                CreatedAt = stored.CreatedAt,
            };

            if (transition is not null)
            {
                _transitions[record.InstanceId].Add(transition);
            }
        }

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> PurgeAsync(Guid id, long expectedRevision, DateTime purgedAt, CancellationToken ct)
    {
        lock (_sync)
        {
            if (!TryGetWritable(id, expectedRevision, out var stored, out var refusal))
            {
                return Task.FromResult(refusal);
            }

            _records[id] = stored with
            {
                Revision = expectedRevision + 1,
                UpdatedAt = purgedAt,
                PurgedAt = purgedAt,
                Payload = null,
            };
        }

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<Result<FlowInstancePage>> ListByStateAsync(
        FlowState state,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(request);

        (DateTime CreatedAt, Guid Id)? after = null;
        if (request.Cursor is not null)
        {
            if (!TryReadCursor(request.Cursor, out var position))
            {
                var exception = new ArgumentException("The cursor was not produced by this repository.", nameof(request));
                return Task.FromResult(Result<FlowInstancePage>.Failure(exception.Message, exception));
            }

            after = position;
        }

        List<FlowInstanceRecord> window;
        lock (_sync)
        {
            window = _records.Values
                .Where(record => record.State == state)
                .OrderBy(record => record.CreatedAt)
                .ThenBy(record => record.InstanceId)
                .Where(record => after is null || IsAfter(record, after.Value))
                .Take(request.PageSize + 1)
                .ToList();
        }

        var page = window.Take(request.PageSize).ToList();
        var nextCursor = window.Count > request.PageSize ? WriteCursor(page[^1]) : null;
        var summaries = page.Select(ToSummary).ToList();

        return Task.FromResult(Result<FlowInstancePage>.Success(new FlowInstancePage(summaries, nextCursor)));
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<FlowInstanceTransition>>> GetTransitionsAsync(Guid id, CancellationToken ct)
    {
        lock (_sync)
        {
            if (!_transitions.TryGetValue(id, out var transitions))
            {
                return Task.FromResult(NotFound<IReadOnlyList<FlowInstanceTransition>>(id));
            }

            return Task.FromResult(Result<IReadOnlyList<FlowInstanceTransition>>.Success(transitions.ToList()));
        }
    }

    /// <summary>
    /// Creates an empty repository.
    /// </summary>
    /// <returns>A new in-memory repository.</returns>
    public static InMemoryFlowRepository Create()
    {
        return new InMemoryFlowRepository();
    }

    /// <summary>
    /// Finds the stored record and checks that it is not purged and is at the expected revision.
    /// Call it under the lock.
    /// </summary>
    private bool TryGetWritable(
        Guid id,
        long expectedRevision,
        [NotNullWhen(true)] out FlowInstanceRecord? stored,
        [NotNullWhen(false)] out Result? refusal)
    {
        refusal = null;

        if (!_records.TryGetValue(id, out stored))
        {
            var exception = new FlowInstanceNotFoundException(id);
            refusal = Result.Failure(exception.Message, exception);
            return false;
        }

        if (stored.PurgedAt is not null)
        {
            refusal = Conflict(id, $"The flow instance '{id}' is purged.");
            return false;
        }

        if (stored.Revision != expectedRevision)
        {
            refusal = Conflict(
                id,
                $"The flow instance '{id}' is at revision {stored.Revision}, not {expectedRevision}.");
            return false;
        }

        return true;
    }

    private static void ValidateRecord(FlowInstanceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.PurgedAt is not null)
        {
            throw new ArgumentException("A purged record cannot be written.", nameof(record));
        }

        if (record.Payload is null)
        {
            throw new ArgumentException("A record needs a payload.", nameof(record));
        }
    }

    private static void ValidateTransition(FlowInstanceRecord record, FlowInstanceTransition transition, long revision)
    {
        if (transition.InstanceId != record.InstanceId)
        {
            throw new ArgumentException("The transition belongs to another instance.", nameof(transition));
        }

        if (transition.Revision != revision)
        {
            throw new ArgumentException($"The transition must carry revision {revision}.", nameof(transition));
        }
    }

    private static FlowInstanceRecord Copy(FlowInstanceRecord record)
    {
        return record with { Payload = (byte[]?)record.Payload?.Clone() };
    }

    private static FlowInstanceSummary ToSummary(FlowInstanceRecord record)
    {
        return new FlowInstanceSummary(
            record.InstanceId,
            record.State,
            record.DefinitionKey,
            record.DefinitionVersion,
            record.Revision,
            record.CreatedAt,
            record.UpdatedAt,
            record.PurgedAt);
    }

    private static bool IsAfter(FlowInstanceRecord record, (DateTime CreatedAt, Guid Id) position)
    {
        return record.CreatedAt > position.CreatedAt
               || (record.CreatedAt == position.CreatedAt && record.InstanceId.CompareTo(position.Id) > 0);
    }

    private static string WriteCursor(FlowInstanceRecord last)
    {
        var text = $"{last.CreatedAt.Ticks}|{last.InstanceId:N}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    private static bool TryReadCursor(string cursor, out (DateTime CreatedAt, Guid Id) position)
    {
        position = default;

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
            if (parts.Length != 2
                || !long.TryParse(parts[0], out var ticks)
                || ticks < 0
                || ticks > DateTime.MaxValue.Ticks
                || !Guid.TryParseExact(parts[1], "N", out var id))
            {
                return false;
            }

            position = (new DateTime(ticks, DateTimeKind.Utc), id);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static Result Conflict(Guid id, string message)
    {
        return Result.Failure(message, new FlowInstanceConflictException(id, message));
    }

    private static Result<T> NotFound<T>(Guid id)
    {
        var exception = new FlowInstanceNotFoundException(id);
        return Result<T>.Failure(exception.Message, exception);
    }
}
