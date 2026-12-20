using System;

namespace Magnett.Automation.Server.Models.Vault;

/// <summary>
/// One entry of the state history of a flow instance, as the vault reports it.
/// </summary>
/// <param name="InstanceId">Identifier of the flow instance.</param>
/// <param name="PreviousState">State before the change, or null for the creation or restore of the instance.</param>
/// <param name="NewState">State after the change.</param>
/// <param name="Revision">Revision of the instance after the change.</param>
/// <param name="ChangedAt">Time of the change, in UTC.</param>
public sealed record FlowInstanceHistoryEntry(
    Guid InstanceId,
    FlowState? PreviousState,
    FlowState NewState,
    long Revision,
    DateTime ChangedAt);
