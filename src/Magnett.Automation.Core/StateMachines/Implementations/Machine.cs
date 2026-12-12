using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.StateMachines.Events;

namespace Magnett.Automation.Core.StateMachines.Implementations;

/// <summary>
/// Represents a state machine IMachine <seealso cref="IMachine"/> default's implementation
/// that handles transitions between states
/// based on provided actions and maintains the current state.
/// If IEventBus is provided, it will be used to publish events.
/// </summary>
public class Machine : EventEmitterEntity, IMachine
{
    private IState State { get; set; } = null!; // set by InitializeAsync, always called from CreateAsync
    private IMachineDefinition Definition { get; }
    public IState Current => State;

    protected Machine(IMachineDefinition definition, IEventBus? eventBus) : base(eventBus)
    {
        Id = Guid.NewGuid();
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
    }

    protected async Task<IMachine> InitializeAsync()
    {
        State = Definition.InitialState;

        await EmitEventAsync(OnMachineInit.Create(Id));

        return this;
    }

    private async Task Transit(ITransition transition)
    {
        var newState = Definition.HasState(transition.ToStateKey)
            ? Definition.GetState(transition.ToStateKey)
            : throw new StateNotFoundException(transition.ToStateKey.Name);

        State = newState;
        
        if (transition.OnTransitionAsync != null)
            await transition.OnTransitionAsync.Invoke(transition);
    }

    # region IMachine
        
    public Guid Id { get; }

    public IState GetState(CommonNamedKey stateName)
    {
        ArgumentNullException.ThrowIfNull(stateName);
        
        return Definition.GetState(stateName);
    }
    
    public async Task<IMachine> DispatchAsync(Enumeration action)
    {
        ArgumentNullException.ThrowIfNull(action);
        
        return await DispatchAsync(action.Name);
    }
        
    public async Task<IMachine> DispatchAsync(string actionName)
    {
        ArgumentNullException.ThrowIfNull(actionName);
        
        if (State == null)
        { 
            throw new InvalidOperationException("Machine is not initialized");
        }
        
        var sourceState = State.Key;

        await Transit(State.ManageAction(CommonNamedKey.Create(actionName)));

        var targetState = State.Key;
        
        await EmitEventAsync(OnMachineChangeState.Create(Id, sourceState, targetState, actionName));
            
        return this;
    }
    
    public async Task<IMachine> ReStartAsync()
    {
        if (State == null)
        {
            throw new InvalidOperationException("Machine is not initialized");
        }
        
        await InitializeAsync();

        return this;
    }

    public IMachineDefinition GetDefinition()
    {
        return Definition;
    }

    public bool Equals(CommonNamedKey obj)
    {
        return State.Key.Equals(obj);
    }
        
    public bool Equals(Enumeration obj)
    {
        return State.Key.Equals(obj);
    }

    #endregion

    /// <summary>
    /// Creates a new machine instance based on the provided definition and optional event bus.
    /// The machine is initialized to its initial state as defined in the definition.
    /// </summary>
    /// <param name="definition">The machine definition.</param>
    /// <param name="eventBus">Optional event bus used to publish machine events.</param>
    /// <returns>The created machine.</returns>
    /// <exception cref="ArgumentNullException"></exception>
    /// <exception cref="InvalidMachineDefinitionException"></exception>
    public async static Task<IMachine> CreateAsync(IMachineDefinition? definition, IEventBus? eventBus = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        
        if (definition.InitialState == null)
        {
            throw new InvalidMachineDefinitionException("Machine definition must have an initial state");
        }
        
        return await new Machine(definition, eventBus)
            .InitializeAsync();
    }

    /// <summary>
    /// Creates a machine positioned in <paramref name="initialState"/> instead of the definition's
    /// initial state. Unlike the overload without a state, it does not publish <see cref="OnMachineInit"/>,
    /// because the machine is placed in an existing position rather than started for the first time.
    /// </summary>
    /// <param name="definition">Definition the machine runs. Must contain <paramref name="initialState"/>.</param>
    /// <param name="initialState">Key of the state the machine starts in.</param>
    /// <param name="eventBus">Optional bus used to publish machine events after creation.</param>
    /// <returns>The machine, positioned in <paramref name="initialState"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> or <paramref name="initialState"/> is null.</exception>
    /// <exception cref="StateNotFoundException"><paramref name="initialState"/> is not a state of <paramref name="definition"/>.</exception>
    public static Task<IMachine> CreateAsync(IMachineDefinition? definition, CommonNamedKey? initialState, IEventBus? eventBus = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(initialState);

        if (!definition.HasState(initialState))
        {
            throw new StateNotFoundException(initialState.Name);
        }

        IMachine machine = new Machine(definition, eventBus) { State = definition.GetState(initialState) };

        return Task.FromResult(machine);
    }
}