using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.Snapshots.Implementations;

namespace Magnett.Automation.Server.Implementations;

/// <summary>
/// Turns a snapshot into the encrypted payload that a repository stores, and back. On the way
/// back it checks the snapshot against the record header, so a change to the clear metadata
/// of a record is detected.
/// </summary>
internal sealed class SnapshotProtector(IKeyProvider keyProvider, IFlowSnapshotFormat format)
{
    /// <summary>
    /// An encrypted snapshot with the id of the key that encrypted it.
    /// </summary>
    public sealed record Protected(string KeyId, byte[] Payload);

    public async Task<Result<Protected>> ProtectAsync(FlowSnapshot snapshot, CancellationToken ct)
    {
        var written = format.Write(snapshot);
        if (written.IsFailure)
        {
            return Result<Protected>.Failure(written.ErrorMessage ?? "Failed to write the flow snapshot", written.Exception);
        }

        var keyResult = await keyProvider.GetCurrentKeyAsync(ct);
        if (keyResult.IsFailure)
        {
            return Result<Protected>.Failure(keyResult.ErrorMessage ?? "Failed to get the current key", keyResult.Exception);
        }

        try
        {
            var payload = SnapshotEnvelope.Seal(written.Value.Span, keyResult.Value, snapshot.InstanceId);
            return Result<Protected>.Success(new Protected(keyResult.Value.KeyId, payload));
        }
        catch (FlowSnapshotException exception)
        {
            return Result<Protected>.Failure(exception.Message, exception);
        }
    }

    public async Task<Result<FlowSnapshot>> UnprotectAsync(FlowInstanceRecord record, CancellationToken ct)
    {
        if (record.Payload is null)
        {
            return Failure($"The flow instance '{record.InstanceId}' has no stored snapshot.");
        }

        var keyResult = await keyProvider.GetKeyAsync(record.KeyId, ct);
        if (keyResult.IsFailure)
        {
            return Failure(
                $"The key '{record.KeyId}' of flow instance '{record.InstanceId}' is not available: {keyResult.ErrorMessage}",
                keyResult.Exception);
        }

        if (keyResult.Value.KeyId != record.KeyId)
        {
            return Failure($"The key provider returned another key than '{record.KeyId}'.");
        }

        byte[] plaintext;
        try
        {
            plaintext = SnapshotEnvelope.Open(record.Payload, keyResult.Value, record.InstanceId);
        }
        catch (FlowSnapshotException exception)
        {
            return Result<FlowSnapshot>.Failure(exception.Message, exception);
        }

        var read = format.Read(plaintext);
        if (read.IsFailure)
        {
            return read;
        }

        return CheckAgainstRecord(read.Value, record);
    }

    private static Result<FlowSnapshot> CheckAgainstRecord(FlowSnapshot snapshot, FlowInstanceRecord record)
    {
        if (snapshot.InstanceId != record.InstanceId
            || snapshot.State != record.State
            || snapshot.DefinitionKey != record.DefinitionKey
            || snapshot.DefinitionVersion != record.DefinitionVersion)
        {
            return Failure($"The stored snapshot of flow instance '{record.InstanceId}' does not match its record.");
        }

        return Result<FlowSnapshot>.Success(snapshot);
    }

    private static Result<FlowSnapshot> Failure(string message, Exception? inner = null)
    {
        var exception = inner is null ? new FlowSnapshotException(message) : new FlowSnapshotException(message, inner);
        return Result<FlowSnapshot>.Failure(message, exception);
    }
}
