namespace Magnett.Automation.Core.StateMachines;

/// <summary>
/// Represents a state machine interface that defines the core functionalities
/// for managing state transitions and maintaining the current state.
/// Provides methods to dispatch actions, restart the machine, and determine equality with other objects.
/// Library provides a default implementation Machine <seealso cref="Machine"/> 
/// </summary>
public interface IMachine
{
    /// <summary>
    /// Gets the unique identifier of the state machine.
    /// </summary>
    public Guid Id { get; }
    
    /// <summary>
    /// Gets the current state of the state machine.
    /// </summary>  
    public IState Current { get; }
    /// <summary>
    /// Dispatches an action to the state machine asynchronously.
    /// </summary>
    /// <param name="action">The action to dispatch.</param>
    /// <returns>A task representing the asynchronous operation, containing the updated state machine.</returns>
    public Task<IMachine> DispatchAsync(Enumeration action);
    /// <summary>
    /// Dispatches an action to the state machine asynchronously by its name.
    /// </summary>
    /// <param name="actionName">The name of the action to dispatch.</param>
    /// <returns>A task representing the asynchronous operation, containing the updated state machine.</returns>
    public Task<IMachine> DispatchAsync(string actionName);
    /// <summary>
    /// Gets the definition of the state machine.
    /// </summary>
    /// <returns>The state machine definition.</returns>
    public IMachineDefinition GetDefinition();
    /// <summary>
    /// Restarts the state machine asynchronously.
    /// </summary>
    /// <returns>A task representing the asynchronous operation, containing the restarted state machine.</returns>
    public Task<IMachine> ReStartAsync();
    /// <summary>
    /// Determines whether the state machine is equal to the specified common named key.
    /// </summary>
    /// <param name="obj">The common named key to compare with.</param>
    /// <returns>True if equal; otherwise, false.</returns>
    public bool Equals(CommonNamedKey obj);
    /// <summary>
    /// Determines whether the state machine is equal to the specified enumeration.
    /// </summary>
    /// <param name="obj">The enumeration to compare with.</param>
    /// <returns>True if equal; otherwise, false.</returns>
    public bool Equals(Enumeration obj);
}