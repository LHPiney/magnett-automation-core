using System.Threading;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes.Events;
using Microsoft.Extensions.Logging;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Represents a flow runner that executes nodes within a workflow asynchronously.
/// </summary>
public sealed class FlowRunner : FlowRunnerBase
{
    private FlowRunner(
        IFlowDefinition definition, 
        Context context, 
        IEventBus eventBus,
        ILogger logger,
        CommonNamedKey? startNodeKey = null) : base(definition, context, eventBus, logger, startNodeKey)
    {
    }

    #region IFlowRunner
    /// <summary>
    /// Starts the execution of the flow asynchronously.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token to cancel the execution.</param>
    /// <returns>A task representing the asynchronous operation, containing the node exit result.</returns>
    public async override Task<NodeExit> Start(CancellationToken cancellationToken = default)
    {
        var nodeToRun = NodeToRun 
                        ?? throw new InvalidOperationException("There is no node to run, the flow has already finished");
            
        while (true)
        {
            // The pending node is kept in NodeToRun, so Resume followed by Start runs it first.
            if (IsPauseRequested) return NodeExit.Paused(nodeToRun.Key.Name);

            var nodeExit = await ExecuteNodeAsync(nodeToRun, cancellationToken);
            NodeToRun = NextNode(nodeToRun, nodeExit);

            if (NodeToRun is null) return nodeExit;

            nodeToRun = NodeToRun;
        }

        INodeBase? NextNode(INodeBase node, NodeExit nodeExit)
        {
            var nextNodeDefinition = Definition
                .GetNode(node.Key, nodeExit.Code);
            
            return nextNodeDefinition is null 
                ? null 
                : InflateNodeDefinition(nextNodeDefinition);
        }
    }
        
    #endregion
        
    /// <summary>
    /// Creates a new FlowRunner instance with the provided flow definition and context.
    /// </summary>
    /// <param name="definition">The flow definition to execute.</param>
    /// <param name="context">The context to use during execution.</param>
    /// <param name="eventBus">Optional event bus for workflow events.</param>
    /// <param name="logger">Optional logger for the flow runner.</param>
    /// <returns>A new FlowRunner instance.</returns>
    public static IFlowRunner Create(
        IFlowDefinition definition, 
        Context context, 
        IEventBus? eventBus = null,
        ILogger? logger = null)
    {
        return CreateRunner(definition, context, eventBus, logger, startNodeKey: null);
    }

    /// <summary>
    /// Creates a new FlowRunner instance that starts at the node identified by <paramref name="startNodeKey"/>
    /// instead of the definition's initial node.
    /// </summary>
    /// <param name="definition">The flow definition to execute.</param>
    /// <param name="context">The context to use during execution.</param>
    /// <param name="startNodeKey">The key of the node to run first. The initial node is not used.</param>
    /// <param name="eventBus">Optional event bus for workflow events.</param>
    /// <param name="logger">Optional logger for the flow runner.</param>
    /// <returns>A new FlowRunner instance.</returns>
    public static IFlowRunner Create(
        IFlowDefinition definition,
        Context context,
        CommonNamedKey startNodeKey,
        IEventBus? eventBus = null,
        ILogger? logger = null)
    {
        return CreateRunner(definition, context, eventBus, logger, startNodeKey);
    }

    private static IFlowRunner CreateRunner(
        IFlowDefinition definition,
        Context context,
        IEventBus? eventBus,
        ILogger? logger,
        CommonNamedKey? startNodeKey)
    {
        logger ??= LoggerFactory    
            .Create(builder => builder.AddConsole(opt => 
                opt.LogToStandardErrorThreshold = LogLevel.Information))
            .CreateLogger<FlowRunner>();

        if (eventBus is not null) return new FlowRunner(definition, context, eventBus, logger, startNodeKey);
        {
            var eventbusLogger = LoggerFactory
                .Create(builder => builder.AddConsole(opt => 
                    opt.LogToStandardErrorThreshold = LogLevel.Information))
                .CreateLogger<EventBus>();

            eventBus = Core.Events.Implementations.EventBus.Create(eventbusLogger);
        }

        return new FlowRunner(definition, context, eventBus, logger, startNodeKey);
    }
}