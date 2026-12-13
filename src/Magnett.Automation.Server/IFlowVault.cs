using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server;

/// <summary>
/// Vault interface for managing workflow definitions and instances.
/// This is the core interface for server-side workflow orchestration,
/// enabling persistence, recovery, and multi-instance management.
/// Designed as the foundation for SaaS workflow platforms.
/// </summary>
public interface IFlowVault
{
    /// <summary>
    /// Gets a workflow definition by key and optional version (null = latest).
    /// </summary>
    Task<Result<IFlowDefinition>> GetDefinitionAsync(string key, int? version, CancellationToken ct);
    
    /// <summary>
    /// Publishes a workflow definition and returns its effective version.
    /// This may increment the version if the definition already exists.
    /// </summary>
    Task<Result<int>> PublishDefinitionAsync(IFlowDefinition definition, CancellationToken ct);
    
    /// <summary>
    /// Creates a new workflow instance from a published definition.
    /// The instance is persisted and can be recovered later.
    /// </summary>
    Task<Result<IFlow>> CreateInstanceAsync(string definitionKey, Context initialContext, CancellationToken ct);
    
    /// <summary>
    /// Gets a workflow instance by its unique identifier.
    /// Returns null if the instance does not exist.
    /// </summary>
    Task<Result<IFlow>> GetInstanceAsync(Guid id, CancellationToken ct);
    
    /// <summary>
    /// Gets all currently running workflow instances.
    /// Useful for monitoring and management operations.
    /// </summary>
    Task<Result<IEnumerable<IFlow>>> GetRunningInstancesAsync(CancellationToken ct);
    
    /// <summary>
    /// Stores the flow and moves its stored state to <paramref name="state"/>.
    /// The transition from the stored state is validated by the state machine. Saving the
    /// stored state again stores the flow and succeeds. A transition that is not allowed,
    /// or a failed storage write, returns a failure and leaves the stored state unchanged.
    /// </summary>
    /// <remarks>
    /// Breaking change in Core 2.0.0 / Server 1.0.0. Migration: pass the target
    /// <see cref="FlowState"/> explicitly. The previous overload took only the flow.
    /// </remarks>
    Task<Result> SaveInstanceAsync(IFlow flow, FlowState state, CancellationToken ct);
    
    /// <summary>
    /// Rebuilds a workflow instance from a snapshot and stores the snapshot state, so that
    /// later <see cref="SaveInstanceAsync"/> calls validate from it. The restored flow keeps
    /// the snapshot id and context, and starts at the snapshot's current node.
    /// Fails when the snapshot state is <c>Completed</c> or <c>Failed</c>, when the snapshot
    /// has no current node, or when that node is not in the definition version it refers to.
    /// </summary>
    /// <param name="snapshot">Snapshot to restore.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The restored flow, or a failure.</returns>
    Task<Result<IFlow>> RestoreInstanceAsync(FlowSnapshot snapshot, CancellationToken ct);
}
