using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// A second repository for the contract suite. Like a database, it keeps every record and transition
/// as a JSON string, so nothing is shared with the caller, and it has its own id order (the
/// "N" text of the id, ordinal), its own cursor format, and it accepts only the cursors it issued.
/// </summary>
public sealed class SerializingFlowInstanceRepository : IFlowInstanceRepository
{
    private const string CursorPrefix = "ser:";
    private const string HistoryCursorTag = "ser:h:";

    // Makes history cursors unique per repository, so one repository never accepts the cursor of another.
    private readonly string _historyCursorPrefix = $"{HistoryCursorTag}{Guid.NewGuid():N}:";
    private readonly object _sync = new();
    private readonly Dictionary<string, string> _records = new();
    private readonly Dictionary<string, List<string>> _transitions = new();
    // Like a database that stores its paging tokens: only cursors issued here are accepted.
    private readonly HashSet<string> _issuedCursors = new(StringComparer.Ordinal);

    private sealed record RecordRow(
        string Id, string State, string DefinitionKey, int DefinitionVersion, long Revision,
        long CreatedTicks, long UpdatedTicks, long? PurgedTicks, string KeyId, string? PayloadBase64,
        string? OutputBase64);

    private sealed record TransitionRow(string Id, string? PreviousState, string NewState, long Revision, long ChangedTicks);

    public Task<Result> AddAsync(FlowInstanceRecord record, FlowInstanceTransition transition, CancellationToken ct)
    {
        Validate(record);
        ArgumentNullException.ThrowIfNull(transition);
        ValidateTransition(record, transition, 1);

        lock (_sync)
        {
            var key = KeyOf(record.InstanceId);
            if (_records.ContainsKey(key))
            {
                return Task.FromResult(Conflict(record.InstanceId, "already stored"));
            }

            _records[key] = ToJson(record with { Revision = 1 });
            _transitions[key] = new List<string> { ToJson(transition) };
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result<FlowInstanceRecord>> GetAsync(Guid id, CancellationToken ct)
    {
        lock (_sync)
        {
            return Task.FromResult(_records.TryGetValue(KeyOf(id), out var json)
                ? Result<FlowInstanceRecord>.Success(RecordFrom(json))
                : NotFound<FlowInstanceRecord>(id));
        }
    }

    public Task<Result> UpdateAsync(
        FlowInstanceRecord record, long expectedRevision, FlowInstanceTransition? transition, CancellationToken ct)
    {
        Validate(record);
        if (transition is not null)
        {
            ValidateTransition(record, transition, expectedRevision + 1);
        }

        lock (_sync)
        {
            var key = KeyOf(record.InstanceId);
            if (!TryGetWritable(record.InstanceId, key, expectedRevision, out var stored, out var refusal))
            {
                return Task.FromResult(refusal);
            }

            _records[key] = ToJson(record with
            {
                Revision = expectedRevision + 1,
                DefinitionKey = stored.DefinitionKey,
                DefinitionVersion = stored.DefinitionVersion,
                CreatedAt = stored.CreatedAt,
            });
            if (transition is not null)
            {
                _transitions[key].Add(ToJson(transition));
            }
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result> PurgeAsync(Guid id, long expectedRevision, DateTime purgedAt, CancellationToken ct)
    {
        lock (_sync)
        {
            var key = KeyOf(id);
            if (!TryGetWritable(id, key, expectedRevision, out var stored, out var refusal))
            {
                return Task.FromResult(refusal);
            }

            _records[key] = ToJson(stored with
            {
                Revision = expectedRevision + 1,
                UpdatedAt = purgedAt,
                PurgedAt = purgedAt,
                Payload = null,
            });
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result<FlowInstancePage>> ListByStateAsync(FlowState state, FlowInstancePageRequest request, CancellationToken ct)
    {
        (long Ticks, string Key)? after = null;
        if (request.Cursor is not null)
        {
            if (!WasIssued(request.Cursor) || !TryParseCursor(request.Cursor, out var position))
            {
                var exception = new ArgumentException("Unknown cursor.");
                return Task.FromResult(Result<FlowInstancePage>.Failure(exception.Message, exception));
            }

            after = position;
        }

        List<FlowInstanceRecord> window;
        lock (_sync)
        {
            window = _records.Values
                .Select(RecordFrom)
                .Where(record => record.State == state)
                .OrderBy(record => record.CreatedAt.Ticks)
                .ThenBy(record => KeyOf(record.InstanceId), StringComparer.Ordinal)
                .Where(record => after is null || IsAfter(record, after.Value))
                .Take(request.PageSize + 1)
                .ToList();
        }

        var page = window.Take(request.PageSize).ToList();
        var next = window.Count > request.PageSize
            ? $"{CursorPrefix}{page[^1].CreatedAt.Ticks.ToString(CultureInfo.InvariantCulture)}/{KeyOf(page[^1].InstanceId)}"
            : null;
        if (next is not null)
        {
            lock (_sync)
            {
                _issuedCursors.Add(next);
            }
        }

        var summaries = page.Select(record => new FlowInstanceSummary(
            record.InstanceId, record.State, record.DefinitionKey, record.DefinitionVersion,
            record.Revision, record.CreatedAt, record.UpdatedAt, record.PurgedAt)).ToList();

        return Task.FromResult(Result<FlowInstancePage>.Success(new FlowInstancePage(summaries, next)));
    }

    public Task<Result<FlowInstanceTransitionPage>> GetTransitionsAsync(
        Guid id,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        lock (_sync)
        {
            if (!_transitions.TryGetValue(KeyOf(id), out var rows))
            {
                return Task.FromResult(NotFound<FlowInstanceTransitionPage>(id));
            }

            long lastRevision = 0;
            if (request.Cursor is not null && !TryParseHistoryCursor(request.Cursor, id, out lastRevision))
            {
                var exception = new ArgumentException("Unknown cursor.");
                return Task.FromResult(Result<FlowInstanceTransitionPage>.Failure(exception.Message, exception));
            }

            var window = rows
                .Select(TransitionFrom)
                .Where(transition => transition.Revision > lastRevision)
                .OrderBy(transition => transition.Revision)
                .Take(request.PageSize + 1)
                .ToList();
            var entries = window.Take(request.PageSize).ToList();
            string? next = null;
            if (window.Count > request.PageSize)
            {
                next = $"{_historyCursorPrefix}{KeyOf(id)}/{entries[^1].Revision.ToString(CultureInfo.InvariantCulture)}";
                _issuedCursors.Add(next);
            }

            return Task.FromResult(Result<FlowInstanceTransitionPage>.Success(new FlowInstanceTransitionPage(entries, next)));
        }
    }

    private bool TryParseHistoryCursor(string cursor, Guid id, out long lastRevision)
    {
        lastRevision = 0;
        if (!_issuedCursors.Contains(cursor) || !cursor.StartsWith(_historyCursorPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = cursor[_historyCursorPrefix.Length..].Split('/');
        return parts.Length == 2
               && parts[0] == KeyOf(id)
               && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out lastRevision);
    }

    private bool TryGetWritable(
        Guid id,
        string key,
        long expectedRevision,
        [NotNullWhen(true)] out FlowInstanceRecord? stored,
        [NotNullWhen(false)] out Result? refusal)
    {
        refusal = null;
        stored = null;
        if (!_records.TryGetValue(key, out var json))
        {
            var exception = new FlowInstanceNotFoundException(id);
            refusal = Result.Failure(exception.Message, exception);
            return false;
        }

        var row = RecordFrom(json);
        if (row.PurgedAt is not null)
        {
            refusal = Conflict(id, "purged");
            return false;
        }

        if (row.Revision != expectedRevision)
        {
            refusal = Conflict(id, "stale revision");
            return false;
        }

        stored = row;
        return true;
    }

    private static bool IsAfter(FlowInstanceRecord record, (long Ticks, string Key) position)
    {
        var ticks = record.CreatedAt.Ticks;
        return ticks > position.Ticks
               || (ticks == position.Ticks && string.CompareOrdinal(KeyOf(record.InstanceId), position.Key) > 0);
    }

    private bool WasIssued(string cursor)
    {
        lock (_sync)
        {
            return _issuedCursors.Contains(cursor);
        }
    }

    private static bool TryParseCursor(string cursor, out (long Ticks, string Key) position)
    {
        position = default;
        if (!cursor.StartsWith(CursorPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = cursor[CursorPrefix.Length..].Split('/');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
        {
            return false;
        }

        position = (ticks, parts[1]);
        return true;
    }

    private static void Validate(FlowInstanceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.PurgedAt is not null || record.Payload is null)
        {
            throw new ArgumentException("A written record must not be purged and needs a payload.", nameof(record));
        }
    }

    private static void ValidateTransition(FlowInstanceRecord record, FlowInstanceTransition transition, long revision)
    {
        if (transition.InstanceId != record.InstanceId || transition.Revision != revision)
        {
            throw new ArgumentException("The transition does not match the record.", nameof(transition));
        }
    }

    private static string KeyOf(Guid id) => id.ToString("N");

    private static FlowState StateFrom(string name) =>
        new[] { FlowState.Running, FlowState.Paused, FlowState.Completed, FlowState.Failed }.Single(state => state.Name == name);

    private static DateTime Utc(long ticks) => new(ticks, DateTimeKind.Utc);

    private static string ToJson(FlowInstanceRecord r) => JsonSerializer.Serialize(new RecordRow(
        KeyOf(r.InstanceId), r.State.Name, r.DefinitionKey, r.DefinitionVersion, r.Revision,
        r.CreatedAt.Ticks, r.UpdatedAt.Ticks, r.PurgedAt?.Ticks, r.KeyId,
        r.Payload is null ? null : Convert.ToBase64String(r.Payload),
        r.OutputPayload is null ? null : Convert.ToBase64String(r.OutputPayload)));

    private static FlowInstanceRecord RecordFrom(string json)
    {
        var row = JsonSerializer.Deserialize<RecordRow>(json) ?? throw new InvalidOperationException("Bad record row.");
        return new FlowInstanceRecord(
            Guid.ParseExact(row.Id, "N"), StateFrom(row.State), row.DefinitionKey, row.DefinitionVersion, row.Revision,
            Utc(row.CreatedTicks), Utc(row.UpdatedTicks), row.PurgedTicks is { } purged ? Utc(purged) : null,
            row.KeyId, row.PayloadBase64 is null ? null : Convert.FromBase64String(row.PayloadBase64),
            row.OutputBase64 is null ? null : Convert.FromBase64String(row.OutputBase64));
    }

    private static string ToJson(FlowInstanceTransition t) => JsonSerializer.Serialize(new TransitionRow(
        KeyOf(t.InstanceId), t.PreviousState?.Name, t.NewState.Name, t.Revision, t.ChangedAt.Ticks));

    private static FlowInstanceTransition TransitionFrom(string json)
    {
        var row = JsonSerializer.Deserialize<TransitionRow>(json) ?? throw new InvalidOperationException("Bad transition row.");
        return new FlowInstanceTransition(
            Guid.ParseExact(row.Id, "N"), row.PreviousState is null ? null : StateFrom(row.PreviousState),
            StateFrom(row.NewState), row.Revision, Utc(row.ChangedTicks));
    }

    private static Result Conflict(Guid id, string message) =>
        Result.Failure(message, new FlowInstanceConflictException(id, message));

    private static Result<T> NotFound<T>(Guid id)
    {
        var exception = new FlowInstanceNotFoundException(id);
        return Result<T>.Failure(exception.Message, exception);
    }
}
