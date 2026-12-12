using System.Threading;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.StateMachines;
using Magnett.Automation.Core.StateMachines.Builders;
using Magnett.Automation.Core.WorkFlows.Runtimes.Enumerations;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Factories;

internal static class FlowStatusMachineFactory
{
    public const string PauseAction = "Pause";
    public const string ResumeAction = "Resume";
    public const string CompleteAction = "Complete";
    public const string FailAction = "Fail";

    private static readonly IMachineDefinition _definition = GetDefinition();

    private static IMachineDefinition GetDefinition()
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
            .AddState(FlowState.Completed.Name).Build()
            .AddState(FlowState.Failed.Name).Build()
            .BuildDefinition(); 
    }

    public async static Task<IMachine> CreateMachine(
        string? initialState = null,
        IEventBus? eventBus = null)
    {
        return await Machine.CreateAsync(
           definition:  _definition,
           initialState: initialState is not null ? CommonNamedKey.Create(initialState) : null,
           eventBus: eventBus);
    }
}