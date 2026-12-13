using System;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// The repository holds no record for the requested flow instance.
/// </summary>
public sealed class FlowInstanceNotFoundException : Exception
{
    /// <summary>
    /// Creates the exception for an instance that is not stored.
    /// </summary>
    /// <param name="instanceId">Identifier of the missing instance.</param>
    public FlowInstanceNotFoundException(Guid instanceId)
        : base($"The flow instance '{instanceId}' was not found.")
    {
        InstanceId = instanceId;
    }

    /// <summary>
    /// Identifier of the missing instance.
    /// </summary>
    public Guid InstanceId { get; }
}
