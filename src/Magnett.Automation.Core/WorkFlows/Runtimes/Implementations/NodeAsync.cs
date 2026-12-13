using System.Threading;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Runtimes.Events;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Represents an asynchronous node within a workflow, providing a base implementation for executing and managing node states asynchronously.           
/// </summary>
public abstract class NodeAsync : NodeBase, INodeAsync
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NodeAsync"/> class with the specified name and event bus.
    /// </summary>
    /// <param name="name">The name of the node.</param>
    /// <param name="eventBus">The event bus for publishing node events.</param>
    protected NodeAsync(string name, IEventBus? eventBus) : base(name, eventBus)
    {
            
    }
    
    /// <summary>
    /// Initializes a new instance of the <see cref="NodeAsync"/> class with the specified key and event bus.
    /// </summary>
    /// <param name="key">The key of the node.</param>
    /// <param name="eventBus">The event bus for publishing node events.</param>
    protected NodeAsync(CommonNamedKey key, IEventBus? eventBus) : base(key, eventBus)
    {
            
    }   

    /// <summary>
    /// Executes the node asynchronously with the given context and cancellation token.
    /// </summary>
    /// <param name="context">The context for the node execution.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the execution.</param>
    /// <returns>A task representing the asynchronous operation, containing the node exit result.</returns>
    public async Task<NodeExit> ExecuteAsync(Context context, CancellationToken cancellationToken)
    {
        NodeExit? result = null;
        try
        {
            await TransitStateAsync(NodeAction.Execute, OnNodeExecuteEvent.Create(Key), cancellationToken);
            
            result = await HandleAsync(context, cancellationToken);
        }
        catch (Exception ex)
        {
            result = NodeExit.Failed(ex.HResult.ToString(), ex.Message);
        }
        finally
        {
            if (result != null)
            { 
                result = await ManageResponse(result, cancellationToken);
            }
        }
        
        return result!; // assigned in try or catch
    }
    
    /// <summary>
    /// Handles the node execution asynchronously with the given context and cancellation token.
    /// This method must be implemented by derived classes to define the node's behavior.
    /// </summary>
    /// <param name="context">The context for the node execution.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the execution.</param>
    /// <returns>A task representing the asynchronous operation, containing the node exit result.</returns>
    protected abstract Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken = default);
}