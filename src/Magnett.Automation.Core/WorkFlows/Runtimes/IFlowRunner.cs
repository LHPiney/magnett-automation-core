using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

public interface IFlowRunner
{
    public Context Context { get; }
    public  Task<NodeExit> Start(CancellationToken cancellationToken = default);

    /// <summary>
    /// Key of the node that runs next, or null when the flow has finished.
    /// </summary>
    public CommonNamedKey? CurrentNodeKey { get; }

    /// <summary>
    /// Output declaration of the flow definition, in declaration order. Empty when the definition
    /// declares no output, never null.
    /// </summary>
    public IReadOnlyList<FlowOutputPath> OutputPaths { get; }

    /// <summary>
    /// Requests a pause. The node that is running finishes, and the next node does not start.
    /// The request stays set until <see cref="Resume"/> is called. Calling it again changes nothing.
    /// </summary>
    /// <returns>A successful result. This call always succeeds.</returns>
    public Result RequestPause();

    /// <summary>
    /// Clears the pause request, so the next <see cref="Start"/> runs the pending node first.
    /// It does not run any node by itself.
    /// </summary>
    /// <returns>A failure when no pause request is set.</returns>
    public Result Resume();
}