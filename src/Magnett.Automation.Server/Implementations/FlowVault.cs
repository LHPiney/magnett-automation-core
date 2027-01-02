using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.StateMachines.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;
using Magnett.Automation.Server.Builders;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.Snapshots.Implementations;
using Microsoft.Extensions.Logging;


namespace Magnett.Automation.Server.Implementations;

/// <summary>
/// Vault for managing workflow definitions and instances.
/// Inherits from EventEmitterEntity to provide event emission capabilities.
/// Use EmitEventAsync&lt;TEvent&gt; to emit events for state changes and operations.
/// The vault keeps no state machine in memory: each state change builds a transient machine.
/// Instances are stored only through <see cref="IFlowInstanceRepository"/>, as encrypted snapshots.
/// A finished instance also keeps the output that its definition declares. The output is stored in
/// clear text and survives a purge.
/// </summary>
public class FlowVault : EventEmitterEntity, IFlowVault
{
    private const long FirstRevision = 1;
    private const long TicksPerMicrosecond = 10;

    private const string GetInstanceFailedMessage = "Failed to get flow instance";

    private readonly IFlowDefinitionRepository _definitions;
    private readonly IFlowInstanceRepository _repository;
    private readonly ILogger<FlowVault> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly SnapshotProtector _protector;

    /// <summary>
    /// Creates a vault.
    /// </summary>
    /// <param name="definitions">Where definitions are added and read.</param>
    /// <param name="repository">Where instance records are stored.</param>
    /// <param name="keyProvider">Supplies the keys that encrypt the stored snapshots.</param>
    /// <param name="eventBus">Event bus for the vault events.</param>
    /// <param name="logger">Logger of the vault and of the flows it creates.</param>
    /// <param name="timeProvider">Clock for creation, update, transition and purge times, or null to use <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="PlatformNotSupportedException">The platform does not support AES-GCM.</exception>
    public FlowVault(
        IFlowDefinitionRepository definitions,
        IFlowInstanceRepository repository,
        IKeyProvider keyProvider,
        IEventBus eventBus,
        ILogger<FlowVault> logger,
        TimeProvider? timeProvider = null) : base(eventBus)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        ArgumentNullException.ThrowIfNull(keyProvider);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;

        if (!AesGcm.IsSupported)
        {
            throw new PlatformNotSupportedException("The flow vault needs AES-GCM, which this platform does not support.");
        }

        _protector = new SnapshotProtector(keyProvider, JsonFlowSnapshotFormat.Create());
    }

    /// <inheritdoc />
    public async Task<Result<IFlowDefinition>> GetDefinitionAsync(string key, int? version, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return Result<IFlowDefinition>.Failure("Key cannot be null or empty");
        }

        var result = await _definitions.GetAsync(key, version, ct);
        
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

    /// <inheritdoc />
    public async Task<Result<int>> PublishDefinitionAsync(IFlowDefinition definition, CancellationToken ct)
    {
        if (definition == null)
        {
            return Result<int>.Failure("Definition cannot be null");
        }

        var addResult = await _definitions.AddAsync(definition, ct);
        if (addResult.IsFailure)
        {
            await EmitEventAsync(
                FlowDefinitionPublishFailedEvent.Create(
                    definition.Key.Name,
                    definition.Version,
                    addResult.ErrorMessage ?? "Failed to publish definition",
                    addResult.Exception),
                ct);
            
            return Result<int>.Failure(addResult.ErrorMessage ?? "Failed to publish definition", addResult.Exception);
        }

        await EmitEventAsync(
            FlowDefinitionPublishedEvent.Create(
                definition.Key.Name,
                definition.Version,
                DateTime.UtcNow),
            ct);

        return Result<int>.Success(definition.Version);
    }



    /// <inheritdoc />
    public async Task<Result<FlowInstance>> CreateInstanceAsync(string definitionKey, Context initialContext, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(definitionKey))
        {
            return Result<FlowInstance>.Failure("Definition key cannot be null or empty");
        }

        if (initialContext == null)
        {
            return Result<FlowInstance>.Failure("Initial context cannot be null");
        }

        var definitionResult = await _definitions.GetAsync(definitionKey, null, ct);
        if (definitionResult.IsFailure)
        {
            return await FailCreationAsync(
                definitionKey, definitionResult.ErrorMessage ?? "Failed to get definition", definitionResult.Exception, ct);
        }

        var definition = definitionResult.Value;

        var flowRunner = FlowRunner.Create(definition, initialContext, EventBus, _logger);
        var flow = Flow.Create(flowRunner);

        var snapshotResult = FlowSnapshotBuilder.Build(
            flow.Id,
            flow.Context,
            FlowState.Running,
            flow.CurrentNodeKey,
            definition.Key.Name,
            definition.Version,
            _timeProvider);
        if (snapshotResult.IsFailure)
        {
            return await FailCreationAsync(
                definitionKey, snapshotResult.ErrorMessage ?? "Failed to build the flow snapshot", snapshotResult.Exception, ct);
        }

        var protectedResult = await _protector.ProtectAsync(snapshotResult.Value, ct);
        if (protectedResult.IsFailure)
        {
            return await FailCreationAsync(
                definitionKey, protectedResult.ErrorMessage ?? "Failed to encrypt the flow snapshot", protectedResult.Exception, ct);
        }

        var now = Now();
        var record = new FlowInstanceRecord(
            flow.Id,
            FlowState.Running,
            definition.Key.Name,
            definition.Version,
            FirstRevision,
            now,
            now,
            null,
            protectedResult.Value.KeyId,
            protectedResult.Value.Payload);
        var transition = new FlowInstanceTransition(flow.Id, null, FlowState.Running, FirstRevision, now);

        var addResult = await _repository.AddAsync(record, transition, ct);
        if (addResult.IsFailure)
        {
            return await FailCreationAsync(
                definitionKey, addResult.ErrorMessage ?? "Failed to save flow instance", addResult.Exception, ct);
        }

        await EmitEventAsync(
            FlowInstanceCreatedEvent.Create(
                flow.Id,
                definitionKey,
                definition.Version),
            ct);

        _logger.LogInformation("Created workflow instance {FlowId} from definition {DefinitionKey}", flow.Id, definitionKey);

        return Result<FlowInstance>.Success(new FlowInstance(flow, FirstRevision));
    }

    /// <inheritdoc />
    public async Task<Result<FlowInstance>> GetInstanceAsync(Guid id, CancellationToken ct)
    {
        var loaded = await LoadSnapshotAsync(id, ct);
        if (loaded.IsFailure)
        {
            return Result<FlowInstance>.Failure(loaded.ErrorMessage ?? GetInstanceFailedMessage, loaded.Exception);
        }

        var (record, snapshot) = loaded.Value;
        if (record.State == FlowState.Completed || record.State == FlowState.Failed)
        {
            return Result<FlowInstance>.Failure(
                $"Flow instance '{id}' is {record.State.Name} and has no node to run; read its data with GetSnapshotAsync");
        }

        var flowResult = await RebuildFlowAsync(snapshot, ct);
        if (flowResult.IsFailure)
        {
            return Result<FlowInstance>.Failure(flowResult.ErrorMessage ?? "Failed to rebuild the flow", flowResult.Exception);
        }

        await EmitEventAsync(
            FlowInstanceRetrievedEvent.Create(
                id,
                DateTime.UtcNow),
            ct);

        return Result<FlowInstance>.Success(new FlowInstance(flowResult.Value, record.Revision));
    }

    /// <inheritdoc />
    public async Task<Result<FlowSnapshot>> GetSnapshotAsync(Guid id, CancellationToken ct)
    {
        var loaded = await LoadSnapshotAsync(id, ct);
        if (loaded.IsFailure)
        {
            return Result<FlowSnapshot>.Failure(loaded.ErrorMessage ?? "Failed to get flow snapshot", loaded.Exception);
        }

        return Result<FlowSnapshot>.Success(loaded.Value.Snapshot);
    }

    /// <inheritdoc />
    public async Task<Result<FlowInstancePage>> ListInstancesAsync(
        FlowState state,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        if (state == null)
        {
            return Result<FlowInstancePage>.Failure("State cannot be null");
        }

        if (request == null)
        {
            return Result<FlowInstancePage>.Failure("Page request cannot be null");
        }

        return await _repository.ListByStateAsync(state, request, ct);
    }

    /// <inheritdoc />
    public async Task<Result<FlowInstanceHistoryPage>> GetInstanceHistoryAsync(
        Guid id,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        if (request == null)
        {
            return Result<FlowInstanceHistoryPage>.Failure("Page request cannot be null");
        }

        var transitionsResult = await _repository.GetTransitionsAsync(id, request, ct);
        if (transitionsResult.IsFailure)
        {
            return Result<FlowInstanceHistoryPage>.Failure(
                transitionsResult.ErrorMessage ?? "Failed to read the flow instance history", transitionsResult.Exception);
        }

        var page = transitionsResult.Value;
        var entries = page.Transitions.Select(ToHistoryEntry).ToList();
        return Result<FlowInstanceHistoryPage>.Success(new FlowInstanceHistoryPage(entries, page.NextCursor));
    }

    /// <inheritdoc />
    public async Task<Result<FlowOutput>> GetInstanceOutputAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var storedResult = await _repository.GetAsync(id, cancellationToken);
        if (storedResult.IsFailure)
        {
            return Result<FlowOutput>.Failure(storedResult.ErrorMessage ?? GetInstanceFailedMessage, storedResult.Exception);
        }

        var stored = storedResult.Value;
        if (stored.State != FlowState.Completed && stored.State != FlowState.Failed)
        {
            return Result<FlowOutput>.Failure(
                $"Flow instance '{id}' is {stored.State.Name} and has no output until it finishes");
        }

        return stored.OutputPayload is null
            ? Result<FlowOutput>.Success(FlowOutput.Empty)
            : FlowOutputSerializer.Read(stored.OutputPayload);
    }

    /// <inheritdoc />
    public async Task<Result<FlowInstance>> SaveInstanceAsync(FlowInstance instance, FlowState state, CancellationToken ct)
    {
        if (instance == null)
        {
            return Result<FlowInstance>.Failure("Flow instance cannot be null");
        }

        if (state == null)
        {
            return Result<FlowInstance>.Failure("State cannot be null");
        }

        var flow = instance.Flow;
        var storedResult = await _repository.GetAsync(flow.Id, ct);
        if (storedResult.IsFailure)
        {
            return await FailSaveAsync(flow.Id, storedResult.ErrorMessage ?? GetInstanceFailedMessage, storedResult.Exception, ct);
        }

        var stored = storedResult.Value;
        var rejection = await CheckSavePreconditionsAsync(instance, state, stored, ct);
        if (rejection is not null)
        {
            return rejection;
        }

        var stateChanges = state != stored.State;
        var action = string.Empty;
        if (stateChanges)
        {
            FlowStateTransitions.TryGetAction(stored.State, state, out action);
        }

        var isFinished = state == FlowState.Completed || state == FlowState.Failed;

        var snapshotResult = FlowSnapshotBuilder.Build(
            flow.Id,
            flow.Context,
            state,
            isFinished ? null : flow.CurrentNodeKey,
            stored.DefinitionKey,
            stored.DefinitionVersion,
            _timeProvider);
        if (snapshotResult.IsFailure)
        {
            return await FailSaveAsync(
                flow.Id, snapshotResult.ErrorMessage ?? "Failed to build the flow snapshot", snapshotResult.Exception, ct);
        }

        var protectedResult = await _protector.ProtectAsync(snapshotResult.Value, ct);
        if (protectedResult.IsFailure)
        {
            return await FailSaveAsync(
                flow.Id, protectedResult.ErrorMessage ?? "Failed to encrypt the flow snapshot", protectedResult.Exception, ct);
        }

        var outputPayload = stateChanges && isFinished
            ? await CaptureOutputAsync(flow, stored, ct)
            : stored.OutputPayload;

        var now = Now();
        var newRevision = instance.Revision + 1;
        var record = stored with
        {
            State = state,
            UpdatedAt = now,
            KeyId = protectedResult.Value.KeyId,
            Payload = protectedResult.Value.Payload,
            OutputPayload = outputPayload,
        };
        var transition = stateChanges
            ? new FlowInstanceTransition(flow.Id, stored.State, state, newRevision, now)
            : null;

        var updateResult = await _repository.UpdateAsync(record, instance.Revision, transition, ct);
        if (updateResult.IsFailure)
        {
            return await FailSaveAsync(
                flow.Id, updateResult.ErrorMessage ?? "Failed to save flow instance", updateResult.Exception, ct);
        }

        if (stateChanges)
        {
            await DispatchTransitionAsync(stored.State, action);
            await EmitStateChangedEventsAsync(flow.Id, stored.State, state, ct);
        }

        await EmitEventAsync(
            FlowInstanceSavedEvent.Create(
                flow.Id,
                state.Name,
                DateTime.UtcNow),
            ct);

        _logger.LogDebug("Saved workflow instance {FlowId} in state {State}", flow.Id, state.Name);

        return Result<FlowInstance>.Success(instance with { Revision = newRevision });
    }

    /// <summary>
    /// Reads the output that the definition of the instance declares from the context that is being saved.
    /// It does not use the current node, so a flow that stopped on an exception has an output too.
    /// </summary>
    /// <remarks>
    /// A fault of the output never fails the save: it is logged, and what cannot be read is not stored.
    /// Only the cancellation of the save itself is thrown.
    /// </remarks>
    /// <returns>The clear payload to store, or null when there is no value to store.</returns>
    private async Task<byte[]?> CaptureOutputAsync(IFlow flow, FlowInstanceRecord stored, CancellationToken ct)
    {
        try
        {
            var definitionResult = await _definitions.GetAsync(stored.DefinitionKey, stored.DefinitionVersion, ct);

            // OutputPaths is not nullable, but an implementer or a mock can still return null.
            if (definitionResult.IsFailure || definitionResult.Value.OutputPaths is not { } outputPaths)
            {
                _logger.LogWarning(
                    definitionResult.Exception,
                    "Saving workflow instance {FlowId} without output, because its output declaration could not be loaded: {Reason}",
                    flow.Id,
                    definitionResult.ErrorMessage ?? "the definition has no output declaration");
                return null;
            }

            var output = FlowOutputReader.Read(flow.Context, outputPaths);
            LogPathsLeftOut(flow.Id, output.Omitted, "were not found as a single value in the context");

            var (payload, unsupported) = FlowOutputSerializer.Write(output.Values);
            LogPathsLeftOut(flow.Id, unsupported, "have values that cannot be stored");

            return payload;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Saving workflow instance {FlowId} without output, because reading it failed", flow.Id);
            return null;
        }
    }

    private void LogPathsLeftOut(Guid id, IReadOnlyList<string> paths, string reason)
    {
        if (paths.Count > 0)
        {
            _logger.LogWarning(
                "Saving the output of workflow instance {FlowId} without {Paths}, which {Reason}",
                id,
                string.Join(", ", paths),
                reason);
        }
    }

    private async Task<Result<FlowInstance>?> CheckSavePreconditionsAsync(
        FlowInstance instance,
        FlowState state,
        FlowInstanceRecord stored,
        CancellationToken ct)
    {
        var flow = instance.Flow;
        if (stored.PurgedAt is not null)
        {
            return await FailSaveAsync(
                flow.Id, $"Flow instance '{flow.Id}' is purged and cannot be saved", null, ct);
        }

        if (stored.Revision != instance.Revision)
        {
            var message = $"Flow instance '{flow.Id}' is at revision {stored.Revision}, not {instance.Revision}";
            return await FailSaveAsync(flow.Id, message, new FlowInstanceConflictException(flow.Id, message), ct);
        }

        if (state != stored.State && !FlowStateTransitions.TryGetAction(stored.State, state, out _))
        {
            return await FailSaveAsync(
                flow.Id, $"Transition from {stored.State.Name} to {state.Name} is not allowed", null, ct);
        }

        var isFinished = state == FlowState.Completed || state == FlowState.Failed;
        if (!isFinished && flow.CurrentNodeKey is null)
        {
            return await FailSaveAsync(
                flow.Id, $"Flow instance '{flow.Id}' has no current node and cannot be saved as {state.Name}", null, ct);
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<Result<FlowInstance>> RestoreInstanceAsync(FlowSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot == null)
        {
            return Result<FlowInstance>.Failure("Snapshot cannot be null");
        }

        if (snapshot.State == FlowState.Completed || snapshot.State == FlowState.Failed)
        {
            return Result<FlowInstance>.Failure($"Flow instance '{snapshot.InstanceId}' is {snapshot.State.Name} and cannot be restored");
        }

        var flowResult = await RebuildFlowAsync(snapshot, ct);
        if (flowResult.IsFailure)
        {
            return Result<FlowInstance>.Failure(flowResult.ErrorMessage ?? "Failed to rebuild the flow", flowResult.Exception);
        }

        var protectedResult = await _protector.ProtectAsync(snapshot, ct);
        if (protectedResult.IsFailure)
        {
            return await FailSaveAsync(
                snapshot.InstanceId, protectedResult.ErrorMessage ?? "Failed to encrypt the flow snapshot", protectedResult.Exception, ct);
        }

        var now = Now();
        var record = new FlowInstanceRecord(
            snapshot.InstanceId,
            snapshot.State,
            snapshot.DefinitionKey,
            snapshot.DefinitionVersion,
            FirstRevision,
            now,
            now,
            null,
            protectedResult.Value.KeyId,
            protectedResult.Value.Payload);
        var transition = new FlowInstanceTransition(snapshot.InstanceId, null, snapshot.State, FirstRevision, now);

        var addResult = await _repository.AddAsync(record, transition, ct);
        if (addResult.IsFailure)
        {
            return await FailSaveAsync(
                snapshot.InstanceId, addResult.ErrorMessage ?? "Failed to save restored flow instance", addResult.Exception, ct);
        }

        _logger.LogInformation("Restored workflow instance {FlowId} at node {NodeKey}", snapshot.InstanceId, snapshot.CurrentNode);

        return Result<FlowInstance>.Success(new FlowInstance(flowResult.Value, FirstRevision));
    }

    /// <inheritdoc />
    public async Task<Result> PurgeInstanceAsync(Guid id, CancellationToken ct)
    {
        var storedResult = await _repository.GetAsync(id, ct);
        if (storedResult.IsFailure)
        {
            return Result.Failure(storedResult.ErrorMessage ?? GetInstanceFailedMessage, storedResult.Exception);
        }

        var stored = storedResult.Value;
        if (stored.State != FlowState.Completed && stored.State != FlowState.Failed)
        {
            return Result.Failure($"Flow instance '{id}' is {stored.State.Name} and cannot be purged; only Completed or Failed instances can");
        }

        if (stored.PurgedAt is not null)
        {
            return Result.Success();
        }

        var checkResult = await _protector.UnprotectAsync(stored, ct);
        if (checkResult.IsFailure)
        {
            return Result.Failure(checkResult.ErrorMessage ?? "Failed to read the flow snapshot", checkResult.Exception);
        }

        var purgedAt = Now();
        var purgeResult = await _repository.PurgeAsync(id, stored.Revision, purgedAt, ct);
        if (purgeResult.IsSuccess)
        {
            _logger.LogInformation("Purged workflow instance {FlowId}", id);
            await EmitPurgedEventAsync(id, purgedAt);
        }

        return purgeResult;
    }

    /// <summary>
    /// Announces a purge that the repository already confirmed. The purge cannot be undone, so the event
    /// ignores the caller's token (an emission under a cancelled token is silently dropped) and a failure to
    /// publish it is logged instead of turning a finished purge into an error.
    /// </summary>
    private async Task EmitPurgedEventAsync(Guid id, DateTime purgedAt)
    {
        try
        {
            await EmitEventAsync(FlowInstancePurgedEvent.Create(id, purgedAt), CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Purged workflow instance {FlowId}, but sending the purge event failed", id);
        }
    }

    /// <summary>
    /// Reads a record and decrypts its snapshot. A purged instance fails before any decryption.
    /// </summary>
    private async Task<Result<(FlowInstanceRecord Record, FlowSnapshot Snapshot)>> LoadSnapshotAsync(Guid id, CancellationToken ct)
    {
        var storedResult = await _repository.GetAsync(id, ct);
        if (storedResult.IsFailure)
        {
            return Result<(FlowInstanceRecord, FlowSnapshot)>.Failure(
                storedResult.ErrorMessage ?? GetInstanceFailedMessage, storedResult.Exception);
        }

        var stored = storedResult.Value;
        if (stored.PurgedAt is not null)
        {
            return Result<(FlowInstanceRecord, FlowSnapshot)>.Failure(
                $"Flow instance '{id}' is purged and its snapshot is no longer stored");
        }

        var snapshotResult = await _protector.UnprotectAsync(stored, ct);
        if (snapshotResult.IsFailure)
        {
            return Result<(FlowInstanceRecord, FlowSnapshot)>.Failure(
                snapshotResult.ErrorMessage ?? "Failed to read the flow snapshot", snapshotResult.Exception);
        }

        return Result<(FlowInstanceRecord, FlowSnapshot)>.Success((stored, snapshotResult.Value));
    }

    /// <summary>
    /// Builds a flow at the snapshot's current node, with the snapshot's id and context.
    /// </summary>
    private async Task<Result<IFlow>> RebuildFlowAsync(FlowSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.CurrentNode is not { Length: > 0 } currentNodeName)
        {
            return Result<IFlow>.Failure($"Snapshot of flow instance '{snapshot.InstanceId}' has no current node");
        }

        var definitionResult = await _definitions.GetAsync(snapshot.DefinitionKey, snapshot.DefinitionVersion, ct);
        if (definitionResult.IsFailure)
        {
            return Result<IFlow>.Failure(definitionResult.ErrorMessage ?? "Failed to get definition", definitionResult.Exception);
        }

        var definition = definitionResult.Value;
        var currentNodeKey = CommonNamedKey.Create(currentNodeName);
        if (!definition.HasNode(currentNodeKey))
        {
            return Result<IFlow>.Failure(
                $"Node '{currentNodeName}' is not in definition '{snapshot.DefinitionKey}' version {snapshot.DefinitionVersion}");
        }

        var contextResult = new FlowSnapshotRestorer().Restore(snapshot);
        if (contextResult.IsFailure)
        {
            return Result<IFlow>.Failure(contextResult.ErrorMessage ?? "Failed to restore context", contextResult.Exception);
        }

        var flowRunner = FlowRunner.Create(definition, contextResult.Value, currentNodeKey, EventBus, _logger);
        return Result<IFlow>.Success(Flow.Create(snapshot.InstanceId, flowRunner));
    }

    private static FlowInstanceHistoryEntry ToHistoryEntry(FlowInstanceTransition transition)
    {
        return new FlowInstanceHistoryEntry(
            transition.InstanceId,
            transition.PreviousState,
            transition.NewState,
            transition.Revision,
            transition.ChangedAt);
    }

    private async Task<Result<FlowInstance>> FailCreationAsync(
        string definitionKey,
        string message,
        Exception? exception,
        CancellationToken ct)
    {
        await EmitEventAsync(FlowInstanceCreationFailedEvent.Create(definitionKey, message, exception), ct);

        return Result<FlowInstance>.Failure(message, exception);
    }

    private async Task<Result<FlowInstance>> FailSaveAsync(
        Guid flowId,
        string message,
        Exception? exception,
        CancellationToken ct)
    {
        await EmitEventAsync(FlowInstanceSaveFailedEvent.Create(flowId, message, exception), ct);

        return Result<FlowInstance>.Failure(message, exception);
    }

    /// <summary>
    /// Runs the transient machine for a state change that is already stored, so its machine events are
    /// sent only for committed writes. The pair was validated before the write.
    /// </summary>
    private async Task DispatchTransitionAsync(FlowState from, string action)
    {
        var machine = await Machine.CreateAsync(FlowStateTransitions.Definition, CommonNamedKey.Create(from.Name), EventBus);
        await machine.DispatchAsync(action);
    }

    /// <summary>
    /// The current time in UTC, cut to whole microseconds so a database cannot reorder the paging cursor.
    /// </summary>
    private DateTime Now()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - now.Ticks % TicksPerMicrosecond, DateTimeKind.Utc);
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

    /// <summary>
    /// Creates a vault. See <see cref="FlowVault(IFlowDefinitionRepository, IFlowInstanceRepository, IKeyProvider, IEventBus, ILogger{FlowVault}, TimeProvider)"/>.
    /// </summary>
    /// <param name="definitions">Where definitions are added and read.</param>
    /// <param name="repository">Where instance records are stored. Pass <c>InMemoryFlowRepository.Create()</c> for tests.</param>
    /// <param name="keyProvider">Supplies the keys that encrypt the stored snapshots.</param>
    /// <param name="eventBus">Event bus for the vault events.</param>
    /// <param name="logger">Logger of the vault and of the flows it creates.</param>
    /// <param name="timeProvider">Clock, or null to use <see cref="TimeProvider.System"/>.</param>
    /// <returns>A new vault.</returns>
    public static FlowVault Create(
        IFlowDefinitionRepository definitions,
        IFlowInstanceRepository repository,
        IKeyProvider keyProvider,
        IEventBus eventBus,
        ILogger<FlowVault> logger,
        TimeProvider? timeProvider = null)
    {
        return new FlowVault(definitions, repository, keyProvider, eventBus, logger, timeProvider);
    }
}
