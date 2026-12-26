using System;
using System.Runtime.CompilerServices;
using Magnett.Automation.Core.Events.Implementations;

namespace Magnett.Automation.Server.Events;

/// <summary>
/// Emitted by <see cref="IFlowVault.PurgeInstanceAsync"/> once, after the repository confirms that the stored
/// snapshot of a finished instance was removed.
/// </summary>
/// <param name="Name">Name of the event.</param>
/// <param name="Caller">Member that created the event.</param>
/// <param name="FlowId">Identifier of the purged instance.</param>
/// <param name="PurgedAt">Time of the purge, in UTC. It is the value the vault gave the repository.</param>
public record FlowInstancePurgedEvent(
    string Name,
    string Caller,
    Guid FlowId,
    DateTime PurgedAt) : Event(Name, Caller)
{
    /// <summary>
    /// Creates the event.
    /// </summary>
    /// <param name="flowId">Identifier of the purged instance.</param>
    /// <param name="purgedAt">Time of the purge, in UTC.</param>
    /// <param name="callerName">Member that creates the event. The compiler fills it in.</param>
    /// <returns>A new event.</returns>
    public static FlowInstancePurgedEvent Create(
        Guid flowId,
        DateTime purgedAt,
        [CallerMemberName] string callerName = "")
    {
        return new FlowInstancePurgedEvent(
            nameof(FlowInstancePurgedEvent),
            callerName,
            flowId,
            purgedAt);
    }
}
