using System.Threading;
using Magnett.Automation.Core.WorkFlows.Runtimes.Enumerations;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

/// <summary>
/// Represents the base contract for a node within a workflow, providing common properties and initialization logic.
/// </summary>
public interface INodeBase  
{
    /// <summary>
    /// Gets the unique key identifying the node within the workflow.
    /// </summary>
    public CommonNamedKey Key { get; }
    /// <summary>
    /// Gets the name of the node, derived from its key.
    /// </summary>
    public string Name => Key.Name;
    /// <summary>
    /// Gets the current state of the node.
    /// </summary>
    public NodeState State { get; }
    /// <summary>
    /// Indicates whether the node has been initialized.
    /// </summary>
    public bool IsInitialized { get; }
    /// <summary>
    /// Initializes the node asynchronously.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task representing the asynchronous initialization operation.</returns>
    public Task Init(CancellationToken cancellationToken = default);
}    