using System;
using System.Collections.Generic;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// Snapshot of one flow instance: its header and its context tree in flat form.
/// </summary>
/// <param name="InstanceId">Identifier of the flow instance.</param>
/// <param name="State">State of the instance when the snapshot was taken.</param>
/// <param name="CurrentNode">Key of the node that runs next, or null when the flow has finished.</param>
/// <param name="DefinitionKey">Key of the flow definition.</param>
/// <param name="DefinitionVersion">Version of the flow definition.</param>
/// <param name="ContextId">Identifier of the root context.</param>
/// <param name="ContextCreatedAt">Creation time of the root context.</param>
/// <param name="GeneratedAt">Time when the snapshot was generated, in UTC.</param>
/// <param name="Nodes">Fields and subcontexts, in file order.</param>
public record FlowSnapshot(
    Guid InstanceId,
    FlowState State,
    string? CurrentNode,
    string DefinitionKey,
    int DefinitionVersion,
    Guid ContextId,
    DateTime ContextCreatedAt,
    DateTime GeneratedAt,
    IReadOnlyList<SnapshotNode> Nodes);
