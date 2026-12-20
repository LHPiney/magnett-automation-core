using System;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Models.Storage;

/// <summary>
/// One entry of the state history of a flow instance.
/// </summary>
/// <param name="InstanceId">Identifier of the flow instance.</param>
/// <param name="PreviousState">State before the change, or null for the creation of the instance.</param>
/// <param name="NewState">State after the change.</param>
/// <param name="Revision">Revision of the record after the change.</param>
/// <param name="ChangedAt">Time of the change, in UTC.</param>
public sealed record FlowInstanceTransition(
    Guid InstanceId,
    FlowState? PreviousState,
    FlowState NewState,
    long Revision,
    DateTime ChangedAt);
