using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.StateMachines;
using Magnett.Automation.Core.WorkFlows.Runtimes.Enumerations;
using Magnett.Automation.Core.WorkFlows.Runtimes.Factories;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Represents a flow in the workflow runtime, managing its execution and state transitions.
/// Flow also immplements NodeAsync for asynchronous node execution within the flow to work with sub flows and nodes.
/// </summary>
public class Flow : NodeAsync, IFlow
{ 
    private readonly IFlowRunner _flowRunner;

    /// <summary>
    /// Gets the state machine that manages the flow's states.
    /// </summary>
    protected IMachine? FlowStates { get;  private set; }

    /// <summary>
    /// Gets the states machine that manages the node's states.
    /// </summary>
    protected IMachine? NodeStates { get; private set; }

    /// <summary>
    /// Gets the current state of the flow.
    /// </summary>
    protected IState? CurrentFlowState => FlowStates?.Current;

    /// <summary>
    /// Gets a value indicating whether the flow is currently running.
    /// </summary>
    public bool IsRunning => FlowStates?.Current is not null && FlowStates.Current.Key == FlowState.Running.Name;

    /// <summary>
    /// Gets a value indicating whether the flow has been initialized.
    /// </summary>
    public bool IsFlowInitialized => FlowStates is not null && CurrentFlowState is not null;

    private readonly Guid _id;

    private Flow(
        Guid? id, 
        IFlowRunner? flowRunner, 
        IEventBus? eventBus = null, 
        FlowState state = null!) : base($"Flow-{id}", eventBus)
    {
        _id = id ?? throw new ArgumentNullException(nameof(id));
       
        _flowRunner = flowRunner 
                      ?? throw new ArgumentNullException(nameof(flowRunner));
    }

    private async Task InitFlowAsync(CancellationToken cancellationToken = default)
    {
        FlowStates ??= await FlowStatusMachineFactory.CreateMachine();

        await Task.CompletedTask;
    }

    #region NodeAsync
    /// <inheritdoc cref="NodeAsync.HandleAsync"/>
    protected override Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
    #endregion NodeAsync

    #region IFlow
    /// <inheritdoc cref="IFlow.Id"/>
    Guid IFlow.Id => _id;
        
    /// <inheritdoc cref="IFlow.Context"/>
    Context IFlow.Context => _flowRunner.Context;

    /// <inheritdoc cref="IFlow.State"/>
    FlowState IFlow.State => FlowState.WithName(CurrentFlowState?.Key);

    /// <inheritdoc cref="IFlow.Run"/>
    async Task<NodeExit> IFlow.Run(CancellationToken cancellationToken)
    {
        return await _flowRunner.Start(cancellationToken);
    }

    /// <inheritdoc cref="IFlow.Pause"/>
    Result IFlow.Pause()
    {
        FlowStates?.DispatchAsync(FlowStatusMachineFactory.PauseAction);
        return _flowRunner.RequestPause();
    }

    /// <inheritdoc cref="IFlow.Resume"/>
    Result IFlow.Resume()
    {
        FlowStates?.DispatchAsync(FlowStatusMachineFactory.ResumeAction);
        return _flowRunner.Resume();
    }

    /// <inheritdoc cref="IFlow.CurrentNodeKey"/>
    CommonNamedKey? IFlow.CurrentNodeKey => _flowRunner.CurrentNodeKey;
    #endregion  IFlow

    /// <summary>
    /// Creates a new Flow instance with the specified flow runner and a newly generated id.
    /// </summary>
    /// <param name="flowRunner">The flow runner to execute the flow.</param>
    /// <returns>A new Flow instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="flowRunner"/> is null.</exception>
    public static IFlow Create(IFlowRunner flowRunner)
    {
        return new Flow(Guid.NewGuid(), flowRunner);
    }

    /// <summary>
    /// Creates a Flow instance with the specified id and flow runner. Use it to restore a
    /// flow whose id was already assigned, so the id stays stable across reloads.
    /// </summary>
    /// <param name="id">The id to assign to the flow. It is kept as given.</param>
    /// <param name="flowRunner">The flow runner to execute the flow.</param>
    /// <returns>A new Flow instance with the given id.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="flowRunner"/> is null.</exception>
    public static IFlow Create(Guid id, IFlowRunner flowRunner)
    {
        return new Flow(id, flowRunner);
    }
}