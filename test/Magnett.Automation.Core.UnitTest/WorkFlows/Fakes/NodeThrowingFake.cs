using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Runtimes;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;

/// <summary>
/// Node that implements <see cref="INodeAsync"/> directly, so nothing catches its exception and it
/// escapes the run of the flow.
/// </summary>
public class NodeThrowingFake : INodeAsync
{
    // The node factory needs this signature; the fake publishes no event.
    public NodeThrowingFake(CommonNamedKey key, IEventBus eventBus)
    {
        Key = key;
    }

    public CommonNamedKey Key { get; }
    public NodeState State => NodeState.Ready;
    public bool IsInitialized => true;

    public Task Init(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task<NodeExit> ExecuteAsync(Context context, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("Simulated exception");
    }
}
