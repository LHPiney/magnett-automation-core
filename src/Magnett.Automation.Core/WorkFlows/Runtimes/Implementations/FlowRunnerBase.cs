using System.Linq;
using System.Threading;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes.Factories;
using Microsoft.Extensions.Logging;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

public abstract class FlowRunnerBase : IFlowRunner
{
    private readonly EventCollection _events = [];
    protected IFlowDefinition Definition { get; }
    protected INodeBase? NodeToRun { get; set; }
    /// <inheritdoc cref="IFlowRunner.CurrentNodeKey"/>
    public CommonNamedKey? CurrentNodeKey => NodeToRun?.Key;
    protected IEventBus? EventBus { get; }
    protected ILogger Logger { get; }
    
    public IReadOnlyCollection<IEvent> Events => _events
        .OrderBy<IEvent, DateTime>(e => e.CreatedAt)
        .ToList()
        .AsReadOnly();

    /// <summary>
    /// Initializes the runner so that its first execution starts at <paramref name="startNodeKey"/>
    /// when given, or at <see cref="IFlowDefinition.InitialNode"/> otherwise.
    /// </summary>
    /// <param name="definition">The flow definition to execute. Must not be null.</param>
    /// <param name="context">The context shared by the nodes of the flow. Must not be null.</param>
    /// <param name="eventBus">Optional event bus used to publish workflow events. Can be null.</param>
    /// <param name="logger">The logger used by the runner. Must not be null.</param>
    /// <param name="startNodeKey">
    /// Optional key of the node to run first. When null, the definition's initial node is used.
    /// The definition is not asked for its initial node when this value is given.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="definition"/>, <paramref name="context"/> or <paramref name="logger"/> is null.
    /// </exception>
    protected FlowRunnerBase(
        IFlowDefinition definition,
        Context context,
        IEventBus? eventBus,
        ILogger logger,
        CommonNamedKey? startNodeKey = null)
    {
        Definition = definition
                     ?? throw new ArgumentNullException(nameof(definition));

        Context = context
                      ?? throw new  ArgumentNullException(nameof(context));

        EventBus = eventBus;

        Logger = logger
                 ?? throw new ArgumentNullException(nameof(logger));

        NodeToRun = InflateNodeDefinition(startNodeKey ?? Definition.InitialNode);
    }

    private INodeBase InflateNodeDefinition(CommonNamedKey nodeName)
    {
        return InflateNodeDefinition(Definition.GetNode(nodeName));
    }
    
    protected virtual INodeBase InflateNodeDefinition(INodeDefinition nodeDefinition)
    {
        return NodeFactory.CreateNode(nodeDefinition, EventBus);
    }
    
    protected virtual async Task PublishEventAsync(IEvent @event)
    {
        _events.Add(@event);
        await EventBus?.PublishAsync(@event)!;
    }

    public Context Context { get; }

    protected async Task<NodeExit> ExecuteNodeAsync(INodeBase node, CancellationToken cancellationToken = default)
    {
        Logger.LogDebug("Executing node [{NodeName}]", node.Name);
        
        if (!node.IsInitialized || node.State == NodeState.Idle) 
        {
            Logger.LogDebug("Node [{NodeName}] initialized", node.Name);
            
            await node.Init(cancellationToken);
        }
        
        return node switch
        {
            INodeAsync nodeAsync => await nodeAsync.ExecuteAsync(Context, cancellationToken),
            INode      nodeSync  => await nodeSync.Execute(Context, cancellationToken),
            _                    => throw new ArgumentOutOfRangeException(nameof(node), node, null)
        };
    }

    public abstract Task<NodeExit> Start(CancellationToken cancellationToken = default);
}