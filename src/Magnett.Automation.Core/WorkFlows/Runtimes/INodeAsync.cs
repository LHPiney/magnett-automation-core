using System.Threading;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

/// <summary>
/// Represents an asynchronous node within a workflow, providing a contract for executing and managing node states asynchronously.
/// </summary>
public interface INodeAsync : INodeBase
{
    /// <summary>
    /// Executes the node asynchronously within the given context.
    /// </summary>
    /// <param name="context">The context in which the node is executed.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task representing the asynchronous operation, containing the node exit result.</returns>
    public Task<NodeExit> ExecuteAsync(Context context, CancellationToken cancellationToken);
}