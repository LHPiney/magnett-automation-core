namespace Magnett.Automation.Core.WorkFlows.Runtimes.Enumerations;

/// <summary>
///  Represents the state of a flow in the workflow runtime.
///  This enumeration defines the possible states a flow can be in during its execution.
/// </summary>
public record FlowState : Enumeration
{
    private const int RunningId   = 1;
    private const int PausedId    = 2;
    private const int CompletedId = 3;
    private const int FailedId    = 4;
    
    /// <summary>
    /// The flow is currently running.
    /// </summary>
    public static readonly FlowState Running = new FlowState(RunningId, nameof(Running));
    /// <summary>
    /// The flow is currently paused.
    /// </summary>
    public static readonly FlowState Paused = new FlowState(PausedId, nameof(Paused));
    /// <summary>
    /// The flow has completed successfully.
    /// </summary>
    public static readonly FlowState Completed = new FlowState(CompletedId, nameof(Completed));
    /// <summary>
    /// The flow has failed.
    /// </summary>
    public static readonly FlowState Failed = new FlowState(FailedId, nameof(Failed));

    private FlowState(int id, string name) : base(id, name)
    {
    }

    /// <summary>
    /// Returns the <see cref="FlowState"/> with the given name.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    public static FlowState WithName(CommonNamedKey? name)
    {   
        if (name is null) return Failed;

        return name.Name switch
        {
            nameof(Running) => Running,
            nameof(Paused) => Paused,
            nameof(Completed) => Completed,
            nameof(Failed) => Failed,

            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
        };
    }
}