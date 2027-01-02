using System.Threading;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

/// <summary>
/// Defines the interface for a flow in the workflow runtime.
/// </summary>
public interface IFlow
{
    /// <summary>
    /// Gets the unique identifier of the flow.
    /// </summary>
    Guid Id { get; }

    /// <summary>
    /// Gets the context associated with the flow.
    /// </summary>
    Context Context { get; }

    /// <summary>
    /// Runs the flow, executing the nodes in the workflow until completion or cancellation.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The exit state of the node.</returns>
    Task<NodeExit> Run(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a pause. The running node finishes and the next node does not start, so
    /// <see cref="Run"/> returns <see cref="ExitState.Paused"/>. Calling it again changes nothing.
    /// </summary>
    /// <returns>A successful result. This call always succeeds.</returns>
    Result Pause();

    /// <summary>
    /// Clears the pause request, so the next <see cref="Run"/> starts from the pending node.
    /// </summary>
    /// <returns>A failure when no pause request is set.</returns>
    Result Resume();

    /// <summary>
    /// Key of the node that runs next, or null when the flow has finished.
    /// </summary>
    CommonNamedKey? CurrentNodeKey { get; }

    /// <summary>
    /// Reads the output that the flow definition declares from the context of a finished flow.
    /// </summary>
    /// <remarks>
    /// The flow has finished when <see cref="CurrentNodeKey"/> is null: the last node exited with no link
    /// to follow, whatever its exit state (completed, failed, paused or cancelled). A flow that has not
    /// started, is running, stopped on a pause request or stopped on an exception that escaped
    /// <see cref="Run"/> has not finished. A declared field that cannot be read is not a failure: it is
    /// reported in <see cref="FlowOutput.Omitted"/>.
    /// </remarks>
    /// <returns>
    /// The output, which is empty when the definition declares none, or a failure when the flow has not finished.
    /// </returns>
    Result<FlowOutput> GetOutput();
}