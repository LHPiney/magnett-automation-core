using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;

namespace Magnett.Automation.Core.WorkFlows.Runtimes;

public interface IFlowRunner
{
    public Context Context { get; }
    public  Task<NodeExit> Start(CancellationToken cancellationToken = default);

    /// <summary>
    /// Key of the node that runs next, or null when the flow has finished.
    /// </summary>
    public CommonNamedKey? CurrentNodeKey { get; }
}