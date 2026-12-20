using System;

namespace Magnett.Automation.Server.Models.Vault;

/// <summary>
/// Header of a stored flow instance, without its payload.
/// </summary>
/// <param name="InstanceId">Identifier of the flow instance.</param>
/// <param name="State">State of the instance.</param>
/// <param name="DefinitionKey">Key of the flow definition.</param>
/// <param name="DefinitionVersion">Version of the flow definition.</param>
/// <param name="Revision">Revision of the record.</param>
/// <param name="CreatedAt">Creation time of the instance, in UTC.</param>
/// <param name="UpdatedAt">Time of the last write, in UTC.</param>
/// <param name="PurgedAt">Time the payload was purged, in UTC, or null when the instance is not purged.</param>
public sealed record FlowInstanceSummary(
    Guid InstanceId,
    FlowState State,
    string DefinitionKey,
    int DefinitionVersion,
    long Revision,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? PurgedAt);
