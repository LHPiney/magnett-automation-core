using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.StateMachines;
using Magnett.Automation.Core.StateMachines.Builders;
using Magnett.Automation.Server.Models.Vault;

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
        action = string.Empty;
        var fromKey = CommonNamedKey.Create(from.Name);
        if (!Definition.HasState(fromKey))
        {
            return false;
        }
        
        var state = Definition.GetState(fromKey);
        foreach (var actionKey in state.AvaliableActions())
        {
            if (state.ManageAction(actionKey).ToStateKey.Name != to.Name) continue;

            action = actionKey.Name;
            return true;
        }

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
