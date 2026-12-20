using System;
using Magnett.Automation.Core.WorkFlows.Runtimes;

namespace Magnett.Automation.Server.Models.Vault;

/// <summary>
/// A flow together with the revision of the stored record it was read at. Pass the last
/// returned instance back to the vault when saving.
/// </summary>
public sealed record FlowInstance
{
    private readonly IFlow _flow;
    private readonly long _revision;

    /// <summary>
    /// Creates an instance.
    /// </summary>
    /// <param name="flow">The flow.</param>
    /// <param name="revision">Revision of the stored record, at least 1.</param>
    /// <exception cref="ArgumentNullException">The flow is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The revision is below 1.</exception>
    public FlowInstance(IFlow flow, long revision)
    {
        _flow = RequireFlow(flow);
        _revision = RequireRevision(revision);
    }

    /// <summary>
    /// The flow. Setting it through <c>with</c> rejects null.
    /// </summary>
    public IFlow Flow
    {
        get => _flow;
        init => _flow = RequireFlow(value);
    }

    /// <summary>
    /// Revision of the stored record. Setting it through <c>with</c> rejects values below 1.
    /// </summary>
    public long Revision
    {
        get => _revision;
        init => _revision = RequireRevision(value);
    }

    private static IFlow RequireFlow(IFlow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        return flow;
    }

    private static long RequireRevision(long revision)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        return revision;
    }
}
