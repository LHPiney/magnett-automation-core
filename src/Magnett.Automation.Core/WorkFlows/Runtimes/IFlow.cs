using System.Threading;
using Magnett.Automation.Core.Commons;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

public interface IFlow
{
    Guid Id { get; }
        
    Context Context { get; }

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
}