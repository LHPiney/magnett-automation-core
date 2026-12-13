using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.StateMachines.Exceptions;
using Magnett.Automation.Core.StateMachines.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.Snapshots.Implementations;
using Microsoft.Extensions.Logging;


namespace Magnett.Automation.Server.Implementations;

/// <summary>
/// Vault for managing workflow definitions and instances.
/// Inherits from EventEmitterEntity to provide event emission capabilities.
/// Use EmitEventAsync&lt;TEvent&gt; to emit events for state changes and operations.
/// The vault keeps no state machine in memory: each state change builds a transient machine.
/// </summary>
public class FlowVault(
    IFlowDefinitionRegistry definitionRegistry,
    IFlowRepository repository,
    IEventBus eventBus,
    ILogger<FlowVault> logger) : EventEmitterEntity(eventBus), IFlowVault
{
    private readonly IFlowDefinitionRegistry _definitionRegistry = definitionRegistry ?? throw new ArgumentNullException(nameof(definitionRegistry));
    private readonly IFlowRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly ILogger<FlowVault> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<Result<IFlowDefinition>> GetDefinitionAsync(string key, int? version, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return Result<IFlowDefinition>.Failure("Key cannot be null or empty");
        }

        var result = await _definitionRegistry.GetAsync(key, version, ct);
        
        if (result.IsSuccess)
        {
            await EmitEventAsync(
                FlowDefinitionRetrievedEvent.Create(
                    key,
                    version,
                    DateTime.UtcNow),
                ct);
        }

        return result;
    }

    public async Task<Result<int>> PublishDefinitionAsync(IFlowDefinition definition, CancellationToken ct)
    {
        if (definition == null)
        {
            return Result<int>.Failure("Definition cannot be null");
        }

        var registerResult = await _definitionRegistry.RegisterAsync(definition, ct);
        if (registerResult.IsFailure)
        {
            await EmitEventAsync(
                FlowDefinitionPublishFailedEvent.Create(
                    definition.Key.Name,
                    definition.Version,
                    registerResult.ErrorMessage ?? "Failed to publish definition",
                    registerResult.Exception),
                ct);
            
            return Result<int>.Failure(registerResult.ErrorMessage ?? "Failed to publish definition", registerResult.Exception);
        }

        await EmitEventAsync(
            FlowDefinitionPublishedEvent.Create(
                definition.Key.Name,
                definition.Version,
                DateTime.UtcNow),
            ct);

        return Result<int>.Success(definition.Version);
    }

    public async Task<Result<IFlow>> CreateInstanceAsync(string definitionKey, Context initialContext, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(definitionKey))
        {
            return Result<IFlow>.Failure("Definition key cannot be null or empty");
        }

        if (initialContext == null)
        {
            return Result<IFlow>.Failure("Initial context cannot be null");
        }

        var definitionResult = await _definitionRegistry.GetAsync(definitionKey, null, ct);
        if (definitionResult.IsFailure)
        {
            await EmitEventAsync(
                FlowInstanceCreationFailedEvent.Create(
                    definitionKey,
                    definitionResult.ErrorMessage ?? "Failed to get definition",
                    definitionResult.Exception),
                ct);
            
            return Result<IFlow>.Failure(definitionResult.ErrorMessage ?? "Failed to get definition", definitionResult.Exception);
        }

        var definition = definitionResult.Value!;
        
        var flowRunner = FlowRunner.Create(definition, initialContext, EventBus, _logger);
        var flow = Flow.Create(flowRunner);

        var saveResult = await _repository.SaveAsync(flow, FlowState.Running, ct);
        if (saveResult.IsFailure)
        {
            await EmitEventAsync(
                FlowInstanceCreationFailedEvent.Create(
                    definitionKey,
                    saveResult.ErrorMessage ?? "Failed to save flow instance",
                    saveResult.Exception),
                ct);
            
            return Result<IFlow>.Failure(saveResult.ErrorMessage ?? "Failed to save flow instance", saveResult.Exception);
        }

        await EmitEventAsync(
            FlowInstanceCreatedEvent.Create(
                flow.Id,
                definitionKey,
                definition.Version),
            ct);

        _logger.LogInformation("Created workflow instance {FlowId} from definition {DefinitionKey}", flow.Id, definitionKey);

        return Result<IFlow>.Success(flow);
    }

    public async Task<Result<IFlow>> GetInstanceAsync(Guid id, CancellationToken ct)
    {
        var result = await _repository.GetAsync(id, ct);
        
        if (result.IsSuccess)
        {
            await EmitEventAsync(
                FlowInstanceRetrievedEvent.Create(
                    id,
                    DateTime.UtcNow),
                ct);
        }

        return result;
    }

    public async Task<Result<IEnumerable<IFlow>>> GetRunningInstancesAsync(CancellationToken ct)
    {
        return await _repository.GetByStateAsync(FlowState.Running, ct);
    }

    public async Task<Result> SaveInstanceAsync(IFlow flow, FlowState state, CancellationToken ct)
    {
        if (flow == null)
        {
            return Result.Failure("Flow cannot be null");
        }

        var existsResult = await _repository.ExistsAsync(flow.Id, ct);
        if (existsResult.IsFailure)
        {
            return Result.Failure(existsResult.ErrorMessage ?? "Failed to check if flow exists", existsResult.Exception);
        }

        if (!existsResult.Value)
        {
            return Result.Failure($"Flow instance with id '{flow.Id}' not found");
        }

        // Validation reads the stored state and the save writes it in two calls, so two
        // concurrent saves can both pass validation. Deferred to 003.3 (OQ-017).
        var stateResult = await _repository.GetStateAsync(flow.Id, ct);
        if (stateResult.IsFailure || stateResult.Value is not { } storedState)
        {
            await EmitEventAsync(
                FlowInstanceSaveFailedEvent.Create(
                    flow.Id,
                    stateResult.ErrorMessage ?? "Failed to get flow state",
                    stateResult.Exception),
                ct);
            
            return Result.Failure(stateResult.ErrorMessage ?? "Failed to get flow state", stateResult.Exception);
        }

        var transitionResult = await ValidateTransitionAsync(storedState, state);
        if (transitionResult.IsFailure)
        {
            return transitionResult;
        }

        var saveResult = await _repository.SaveAsync(flow, state, ct);
        if (saveResult.IsFailure)
        {
            await EmitEventAsync(
                FlowInstanceSaveFailedEvent.Create(
                    flow.Id,
                    saveResult.ErrorMessage ?? "Failed to save flow instance",
                    saveResult.Exception),
                ct);
            
            return Result.Failure(saveResult.ErrorMessage ?? "Failed to save flow instance", saveResult.Exception);
        }

        if (state != storedState)
        {
            await EmitStateChangedEventsAsync(flow.Id, storedState, state, ct);
        }

        await EmitEventAsync(
            FlowInstanceSavedEvent.Create(
                flow.Id,
                state.Name,
                DateTime.UtcNow),
            ct);

        _logger.LogDebug("Saved workflow instance {FlowId} in state {State}", flow.Id, state.Name);

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result<IFlow>> RestoreInstanceAsync(FlowSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot == null)
        {
            return Result<IFlow>.Failure("Snapshot cannot be null");
        }

        if (snapshot.State == FlowState.Completed || snapshot.State == FlowState.Failed)
        {
            return Result<IFlow>.Failure($"Flow instance '{snapshot.InstanceId}' is {snapshot.State.Name} and cannot be restored");
        }

        if (snapshot.CurrentNode is not { Length: > 0 } currentNodeName)
        {
            return Result<IFlow>.Failure($"Snapshot of flow instance '{snapshot.InstanceId}' has no current node");
        }

        var existsResult = await _repository.ExistsAsync(snapshot.InstanceId, ct);
        if (existsResult.IsFailure)
        {
            return Result<IFlow>.Failure(existsResult.ErrorMessage ?? "Failed to check the flow instance", existsResult.Exception);
        }

        if (existsResult.Value)
        {
            return Result<IFlow>.Failure($"Flow instance '{snapshot.InstanceId}' is already stored and cannot be restored over it");
        }

        var definitionResult = await _definitionRegistry.GetAsync(snapshot.DefinitionKey, snapshot.DefinitionVersion, ct);
        if (definitionResult.IsFailure || definitionResult.Value is not { } definition)
        {
            return Result<IFlow>.Failure(definitionResult.ErrorMessage ?? "Failed to get definition", definitionResult.Exception);
        }

        var currentNodeKey = CommonNamedKey.Create(currentNodeName);
        if (!definition.HasNode(currentNodeKey))
        {
            return Result<IFlow>.Failure(
                $"Node '{currentNodeName}' is not in definition '{snapshot.DefinitionKey}' version {snapshot.DefinitionVersion}");
        }

        var contextResult = new FlowSnapshotRestorer().Restore(snapshot);
        if (contextResult.IsFailure || contextResult.Value is not { } context)
        {
            return Result<IFlow>.Failure(contextResult.ErrorMessage ?? "Failed to restore context", contextResult.Exception);
        }

        var flowRunner = FlowRunner.Create(definition, context, currentNodeKey, EventBus, _logger);
        var flow = Flow.Create(snapshot.InstanceId, flowRunner);

        var saveResult = await _repository.SaveAsync(flow, snapshot.State, ct);
        if (saveResult.IsFailure)
        {
            await EmitEventAsync(
                FlowInstanceSaveFailedEvent.Create(
                    snapshot.InstanceId,
                    saveResult.ErrorMessage ?? "Failed to save restored flow instance",
                    saveResult.Exception),
                ct);

            return Result<IFlow>.Failure(saveResult.ErrorMessage ?? "Failed to save restored flow instance", saveResult.Exception);
        }

        _logger.LogInformation("Restored workflow instance {FlowId} at node {NodeKey}", flow.Id, currentNodeName);

        return Result<IFlow>.Success(flow);
    }

    /// <summary>
    /// Checks a move from the stored state to the requested state with a transient machine.
    /// Saving the stored state again is always allowed and needs no action.
    /// </summary>
    private async Task<Result> ValidateTransitionAsync(FlowState from, FlowState to)
    {
        if (from == to)
        {
            return Result.Success();
        }

        if (!FlowStateTransitions.TryGetAction(from, to, out var action))
        {
            return Result.Failure($"Transition from {from.Name} to {to.Name} is not allowed");
        }

        try
        {
            var machine = await Machine.CreateAsync(FlowStateTransitions.Definition, CommonNamedKey.Create(from.Name), EventBus);
            await machine.DispatchAsync(action);
            return Result.Success();
        }
        catch (Exception exception) when (exception is StateNotFoundException or ActionNotFoundException)
        {
            return Result.Failure(exception.Message, exception);
        }
    }

    private async Task EmitStateChangedEventsAsync(Guid flowId, FlowState from, FlowState to, CancellationToken ct)
    {
        if (to == FlowState.Paused)
        {
            await EmitEventAsync(FlowInstancePausedEvent.Create(flowId, DateTime.UtcNow), ct);
        }
        else if (to == FlowState.Running)
        {
            await EmitEventAsync(FlowInstanceResumedEvent.Create(flowId, DateTime.UtcNow), ct);
        }
        else if (to == FlowState.Completed)
        {
            await EmitEventAsync(FlowInstanceCompletedEvent.Create(flowId, DateTime.UtcNow, success: true), ct);
        }
        else if (to == FlowState.Failed)
        {
            await EmitEventAsync(
                FlowInstanceFailedEvent.Create(flowId, "Flow instance reported as failed by the orchestrator"),
                ct);
        }

        await EmitEventAsync(
            FlowInstanceStateChangedEvent.Create(flowId, from.Name, to.Name, DateTime.UtcNow),
            ct);
    }

    public static FlowVault Create(
        IFlowDefinitionRegistry definitionRegistry,
        IFlowRepository repository,
        IEventBus eventBus,
        ILogger<FlowVault> logger)
    {
        return new FlowVault(definitionRegistry, repository, eventBus, logger);
    }

    public static FlowVault Create(
        IFlowDefinitionRegistry definitionRegistry,
        IEventBus eventBus,
        ILogger<FlowVault> logger)
    {
        var repository = InMemoryFlowRepository.Create();
        return new FlowVault(definitionRegistry, repository, eventBus, logger);
    }
}
