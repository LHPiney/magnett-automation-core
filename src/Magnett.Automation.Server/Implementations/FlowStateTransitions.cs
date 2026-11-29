using System.Collections.Generic;
using Magnett.Automation.Core.StateMachines;
using Magnett.Automation.Core.StateMachines.Builders;

namespace Magnett.Automation.Server.Implementations;

/// <summary>
/// The state machine that validates instance state changes in <see cref="FlowVault"/>.
/// Only the four moves below are allowed. Every other move, including any move out of
/// <c>Completed</c> or <c>Failed</c>, is rejected.
/// </summary>
internal static class FlowStateTransitions
{
    private const string PauseAction = "Pause";
    private const string ResumeAction = "Resume";
    private const string CompleteAction = "Complete";
    private const string FailAction = "Fail";

    private static readonly IReadOnlyDictionary<(FlowState From, FlowState To), string> Actions =
        new Dictionary<(FlowState From, FlowState To), string>
        {
            [(FlowState.Running, FlowState.Paused)] = PauseAction,
            [(FlowState.Paused, FlowState.Running)] = ResumeAction,
            [(FlowState.Running, FlowState.Completed)] = CompleteAction,
            [(FlowState.Running, FlowState.Failed)] = FailAction,
        };

    /// <summary>
    /// The machine definition shared by all vault calls. It holds no state, so it is safe to share.
    /// </summary>
    public static IMachineDefinition Definition { get; } = Build();

    /// <summary>
    /// Finds the action that moves an instance from <paramref name="from"/> to <paramref name="to"/>.
    /// </summary>
    /// <param name="from">Stored state of the instance.</param>
    /// <param name="to">Requested state.</param>
    /// <param name="action">The action name, when the move is allowed.</param>
    /// <returns>True when the move is one of the allowed transitions.</returns>
    public static bool TryGetAction(FlowState from, FlowState to, out string action)
    {
        if (Actions.TryGetValue((from, to), out var found))
        {
            action = found;
            return true;
        }

        action = string.Empty;
        return false;
    }

    private static IMachineDefinition Build()
    {
        return MachineDefinitionBuilder.Create()
            .InitialState(FlowState.Running.Name)
                .OnAction(PauseAction).ToState(FlowState.Paused.Name)
                .OnAction(CompleteAction).ToState(FlowState.Completed.Name)
                .OnAction(FailAction).ToState(FlowState.Failed.Name)
                .Build()
            .AddState(FlowState.Paused.Name)
                .OnAction(ResumeAction).ToState(FlowState.Running.Name)
                .Build()
            .AddState(FlowState.Completed.Name)
                .Build()
            .AddState(FlowState.Failed.Name)
                .Build()
            .BuildDefinition();
    }
}
