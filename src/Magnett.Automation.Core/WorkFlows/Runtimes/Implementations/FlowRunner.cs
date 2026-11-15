using System.Threading;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes.Events;
using Microsoft.Extensions.Logging;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

public sealed class FlowRunner : FlowRunnerBase
{
    private FlowRunner(
        IFlowDefinition definition, 
        Context context, 
        IEventBus eventBus,
        ILogger<FlowRunner> logger) : base(definition, context, eventBus, logger)
    {
    }

    #region IFlowRunner
    
    public override async Task<NodeExit> Start(CancellationToken cancellationToken = default)
    {
        var nodeToRun = NodeToRun 
                        ?? throw new InvalidOperationException("There is no node to run, the flow has already finished");
            
        while (true)
        {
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
    public static IFlowRunner  Create(
        IFlowDefinition definition, 
        Context context, 
        IEventBus? eventBus = null,
        ILogger<FlowRunner>? logger = null)
    {
        logger ??= LoggerFactory    
            .Create(builder => builder.AddConsole(opt => 
                opt.LogToStandardErrorThreshold = LogLevel.Information))
            .CreateLogger<FlowRunner>();

        if (eventBus is not null) return new FlowRunner(definition, context, eventBus, logger);
        {
            var eventbusLogger = LoggerFactory
                .Create(builder => builder.AddConsole(opt => 
                    opt.LogToStandardErrorThreshold = LogLevel.Information))
                .CreateLogger<EventBus>();

            eventBus = Core.Events.Implementations.EventBus.Create(eventbusLogger);
        }

        return new FlowRunner(definition, context, eventBus, logger);
    }
}