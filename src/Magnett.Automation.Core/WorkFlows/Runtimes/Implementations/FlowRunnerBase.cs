using System.Linq;
using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Runtimes.Factories;
using Microsoft.Extensions.Logging;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Represents the base class for flow runners that execute nodes within a workflow asynchronously.
/// </summary>
public abstract class FlowRunnerBase : IFlowRunner
{
    private readonly EventCollection _events = [];
    // 0 when no pause is requested, 1 when one is. Changed with Interlocked, read with Volatile.
    private int _pauseRequested;
    /// <summary>
    /// The context shared by the nodes of the flow.
    /// </summary>
    protected IFlowDefinition Definition { get; }
    /// <summary>
    /// The node that is currently set to run.
    /// </summary>
    protected INodeBase? NodeToRun { get; set; }
    /// <summary>
    /// The event bus used to publish workflow events.
    /// </summary>
    protected IEventBus? EventBus { get; }
    /// <summary>
    /// The logger used by the runner.
    /// </summary>
    protected ILogger Logger { get; }
    /// <inheritdoc cref="IFlowRunner.CurrentNodeKey"/>
    public CommonNamedKey? CurrentNodeKey => NodeToRun?.Key;
    /// <inheritdoc cref="IFlowRunner.OutputPaths"/>
    public IReadOnlyList<FlowOutputPath> OutputPaths => Definition.OutputPaths;

    /// <summary>
    /// The collection of events that have been published during the flow execution.
    /// </summary>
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
    
    /// <summary>
    /// Inflates the specified node definition into an executable node.
    /// </summary>
    /// <param name="nodeDefinition">The node definition to inflate.</param>
    /// <returns>The executable node corresponding to the specified definition.</returns>
    protected virtual INodeBase InflateNodeDefinition(INodeDefinition nodeDefinition)
    {
        return NodeFactory.CreateNode(nodeDefinition, EventBus);
    }
    
    /// <summary>
    /// Publishes the specified event to the event bus and adds it to the internal event list.
    /// </summary>
    /// <param name="event">The event to publish.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    protected async virtual Task PublishEventAsync(IEvent @event)
    {
        _events.Add(@event);
        await EventBus?.PublishAsync(@event)!;
    }
    /// <summary>
    /// The context shared by the nodes of the flow.
    /// </summary>
    public Context Context { get; }

    /// <summary>
    /// True while a pause request is set. Read with volatile semantics, so a request made on another
    /// thread is seen before the next node starts.
    /// </summary>
    protected bool IsPauseRequested => Volatile.Read(ref _pauseRequested) == 1;

    /// <inheritdoc cref="IFlowRunner.RequestPause"/>
    public Result RequestPause()
    {
        Interlocked.Exchange(ref _pauseRequested, 1);
        return Result.Success();
    }

    /// <inheritdoc cref="IFlowRunner.Resume"/>
    public Result Resume()
    {
        var wasRequested = Interlocked.CompareExchange(ref _pauseRequested, 0, 1) == 1;

        return wasRequested
            ? Result.Success()
            : Result.Failure("There is no pause request to resume.");
    }

    /// <summary>
    /// Executes the specified node within the flow.
    /// </summary>
    /// <param name="node">The node to execute.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The exit status of the node.</returns>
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
    /// <summary>
    /// Starts the execution of the flow.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The exit status of the flow.</returns>
    public abstract Task<NodeExit> Start(CancellationToken cancellationToken = default);
}