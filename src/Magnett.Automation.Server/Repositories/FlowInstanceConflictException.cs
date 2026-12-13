using System;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// A write was refused because the stored record does not allow it: the revision is
/// stale, the id is already stored, or the instance is purged.
/// </summary>
public sealed class FlowInstanceConflictException : Exception
{
    /// <summary>
    /// Creates the exception for a refused write.
    /// </summary>
    /// <param name="instanceId">Identifier of the instance.</param>
    /// <param name="message">Explanation of the conflict.</param>
    public FlowInstanceConflictException(Guid instanceId, string message) : base(message)
    {
        InstanceId = instanceId;
    }

    /// <summary>
    /// Identifier of the instance.
    /// </summary>
    public Guid InstanceId { get; }
}
