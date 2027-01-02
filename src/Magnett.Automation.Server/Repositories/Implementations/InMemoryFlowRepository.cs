using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;

namespace Magnett.Automation.Server.Repositories.Implementations;

/// <summary>
/// Keeps flow instance records in memory. Meant for tests and development: nothing survives
/// the process. One lock guards every operation, so each write is atomic.
/// </summary>
public class InMemoryFlowRepository : IFlowInstanceRepository
{
    private const int CursorKeySize = 32;
    private const string HistoryCursorTag = "h";

    private readonly object _sync = new();
    // Signs the cursors this repository issues, so a cursor from elsewhere is rejected.
    private readonly byte[] _cursorKey = RandomNumberGenerator.GetBytes(CursorKeySize);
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
    public Task<Result<FlowInstanceTransitionPage>> GetTransitionsAsync(
        Guid id,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        lock (_sync)
        {
            if (!_transitions.TryGetValue(id, out var transitions))
            {
                return Task.FromResult(NotFound<FlowInstanceTransitionPage>(id));
            }

            long lastRevision = 0;
            if (request.Cursor is not null && !TryReadHistoryCursor(request.Cursor, id, out lastRevision))
            {
                var exception = new ArgumentException("The cursor was not produced by this repository.", nameof(request));
                return Task.FromResult(Result<FlowInstanceTransitionPage>.Failure(exception.Message, exception));
            }

            var start = FirstIndexAfter(transitions, lastRevision);
            var window = transitions.GetRange(start, Math.Min(request.PageSize + 1, transitions.Count - start));
            var entries = window.Count > request.PageSize ? window.GetRange(0, request.PageSize) : window;
            var nextCursor = window.Count > request.PageSize ? WriteHistoryCursor(id, entries[^1].Revision) : null;

            return Task.FromResult(Result<FlowInstanceTransitionPage>.Success(
                new FlowInstanceTransitionPage(entries, nextCursor)));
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

    // Transitions are appended under the lock with strictly increasing revisions, so the list is sorted.
    private static int FirstIndexAfter(List<FlowInstanceTransition> transitions, long revision)
    {
        var low = 0;
        var high = transitions.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (transitions[middle].Revision > revision)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    private static FlowInstanceRecord Copy(FlowInstanceRecord record)
    {
        return record with
        {
            Payload = (byte[]?)record.Payload?.Clone(),
            OutputPayload = (byte[]?)record.OutputPayload?.Clone(),
        };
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

    private string WriteCursor(FlowInstanceRecord last)
    {
        var position = $"{last.CreatedAt.Ticks}|{last.InstanceId:N}";
        var signature = Convert.ToHexString(SignCursor(position));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{position}|{signature}"));
    }

    private bool TryReadCursor(string cursor, out (DateTime CreatedAt, Guid Id) position)
    {
        position = default;

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
            if (parts.Length != 3 || !HasValidSignature($"{parts[0]}|{parts[1]}", parts[2]))
            {
                return false;
            }

            if (!long.TryParse(parts[0], out var ticks)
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

    private string WriteHistoryCursor(Guid id, long lastRevision)
    {
        var position = $"{HistoryCursorTag}|{id:N}|{lastRevision}";
        var signature = Convert.ToHexString(SignCursor(position));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{position}|{signature}"));
    }

    private bool TryReadHistoryCursor(string cursor, Guid id, out long lastRevision)
    {
        lastRevision = 0;

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
            return parts.Length == 4
                   && parts[0] == HistoryCursorTag
                   && HasValidSignature($"{parts[0]}|{parts[1]}|{parts[2]}", parts[3])
                   && Guid.TryParseExact(parts[1], "N", out var cursorId)
                   && cursorId == id
                   && long.TryParse(parts[2], out lastRevision)
                   && lastRevision >= 1;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private byte[] SignCursor(string position)
    {
        return HMACSHA256.HashData(_cursorKey, Encoding.UTF8.GetBytes(position));
    }

    private bool HasValidSignature(string position, string signatureHex)
    {
        var signature = Convert.FromHexString(signatureHex);
        return CryptographicOperations.FixedTimeEquals(signature, SignCursor(position));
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
