using System;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Models.Storage;

/// <summary>
/// Stored form of one flow instance: its header, its encrypted payload and its clear-text output.
/// </summary>
/// <param name="InstanceId">Identifier of the flow instance.</param>
/// <param name="State">State of the instance.</param>
/// <param name="DefinitionKey">Key of the flow definition.</param>
/// <param name="DefinitionVersion">Version of the flow definition.</param>
/// <param name="Revision">Revision of the record, starting at 1 and growing by one on every write.</param>
/// <param name="CreatedAt">Creation time of the instance, in UTC.</param>
/// <param name="UpdatedAt">Time of the last write, in UTC.</param>
/// <param name="PurgedAt">Time the payload was purged, in UTC, or null when the instance is not purged.</param>
/// <param name="KeyId">Identifier of the key that encrypted the payload.</param>
/// <param name="Payload">Encrypted snapshot, or null once the instance is purged.</param>
/// <param name="OutputPayload">
/// Output of a finished instance, as clear bytes that are not encrypted, or null when there is none.
/// A repository does not read it: it stores it as given and returns it as stored. It is kept when a
/// purge clears <paramref name="Payload"/>, so an implementer must keep it on purge.
/// </param>
public sealed record FlowInstanceRecord(
    Guid InstanceId,
    FlowState State,
    string DefinitionKey,
    int DefinitionVersion,
    long Revision,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? PurgedAt,
    string KeyId,
    byte[]? Payload,
    byte[]? OutputPayload = null);
