v.0.5.1
- Initial serious release

v.0.6.0
- Split Runtime from Definition in Workflow declaration
- Add support for net Core 8.

v.1.0.0
- Definition of Workflow does not require an instance, just using generic type
- Total separation between Definition and Runtime
- Minor changes in runtime to increase performance
- Add support for net Core 9.0

v.1.1.0 (2025-09-14)
- New: Introduce event subsystem under Magnett.Automation.Core.Events
- New: Introduce metrics subsystem under Magnett.Automation.Core.Metrics
- New: Add node lifecycle events under WorkFlows.Runtimes.Events
- Change: Workflows runtime now emits lifecycle events from NodeBase/Node/NodeAsync and FlowRunner; update IFlow/IFlowRunner/INode*; adjust NodeFactory; refine NodeExit/NodeLinkKey.
- Change: StateMachines add OnMachineInit and OnMachineChangeState events; updates to builders/collections/interfaces/exceptions; minor tweaks to Machine/State/Transition.
- Change: Contexts add OnChangeFieldValueEvent; refactor Context/ContextField/ContextVault; adjust IContextVault.
- Change: Workflow Definitions update FlowDefinition, IFlowDefinition and INodeDefinition; minor builder changes.
- Change: Commons refine CommonNamedKey, DictionaryWrapper, Enumeration.

v.2.0.0 (Unreleased)
- Breaking: Drop support for net6.0 and net7.0. Targets net8.0, net9.0, net10.0 and net11.0.
- Breaking: Enable nullable reference types and annotate the public API:
  Context.Value returns TValue?; NodeExit.Data and OnNode*Event.Data are string?;
  OnChangeFieldValueEvent.Value/PreviousValue are object?; IContextVault stores object?;
  IEventBus.EventReader is IEventReader?; IFlowDefinition.GetNode(key, code) returns INodeDefinition?.
- Breaking: EventHandlerRegistry.Create and CreateWithAutoDiscovery require a logger (it already threw when null).
- Change: Result.Failure accepts a null exception; Result<T> flags Value as not null when IsSuccess.
- Change: Nodes, Machine.CreateAsync, FlowRunner.Create and NodeFactory accept a nullable IEventBus.
- Fix: FlowRunner.Start throws InvalidOperationException when the flow has already finished instead of NullReferenceException.
- Fix: NodeBase throws a clear error when transiting a node that is not initialized.
- Breaking: Context.GetSnapshot and Context.FromSnapshot are removed. Migration: store the flow with the Server snapshot format (IFlowSnapshotFormat). A bare context can be rebuilt with Context.Restore.
- Breaking: ContextSnapshot, ContextFieldSnapshot, IContextSerializable, ISerializationContext, ContextSerializableAttribute and ContextIgnoreAttribute are removed. IContextSerializable has no Core replacement: map the values through the Server snapshot format.
- Breaking: IFlowCodec, JsonFlowCodec, FlowCodecFactory and FlowStateSerialization are removed. Migration: pass an IFlowSnapshotFormat explicitly. The global codec registry is gone.
- Breaking: IFlowRunner gains CurrentNodeKey. Implementers outside this repository add the member. FlowRunnerBase implements it.
- Added: Context.Root (read-only ContextView of the context tree), Context.Restore (rebuilds a context from its id, creation time and ContextFieldView list), and the public records ContextView and ContextFieldView (with an optional Scope, default "default").
- Breaking: IFlow gains Pause() and Resume() (both return Result) and CurrentNodeKey. IFlowRunner gains RequestPause() and Resume() (both return Result). Implementers outside this repository add the members. Migration: call Pause() or Resume() on the flow, then save the state through IFlowVault.
- Breaking: FlowRunnerBase takes an ILogger instead of ILogger<FlowRunnerBase>, and an optional startNodeKey. FlowRunner.Create takes an ILogger instead of ILogger<FlowRunner>. Subclasses change the logger type.
- Added: FlowRunnerBase exposes the protected IsPauseRequested property, so subclasses can honour a pause request before each node.
- Fix: EventHandlerRegistry.CreateWithAutoDiscovery skips dynamic assemblies and ignores types that fail to load, instead of throwing a ReflectionTypeLoadException.
- Breaking: FlowRunner.Create has a new overload that takes a start node key, and Machine.CreateAsync has a new overload that takes an initial state. A literal null as the second argument becomes ambiguous; name the parameter.
- Breaking: FlowRunner.Start checks a pending pause request before each node. Its signature is unchanged; the behaviour changes only when a pause is pending.
- Added: Flow.Create(Guid id, IFlowRunner runner) keeps the id it is given.
- Added: IFlowDefinitionRepository, InMemoryFlowDefinitionRepository, FileFlowDefinitionRepository, DefinitionNotFoundException, DefinitionAlreadyExistsException, and FlowDefinitionBuilder.Create(key, version) to build a definition with a chosen key and version.
- Added: output declaration for flows. FlowOutputPath, FlowDefinitionBuilder.WithOutput(params CommonNamedKey[]) and the optional `output` list of the definition file declare the context fields that are the result of a flow. FlowOutput (Values and Omitted) and FlowOutputReader read it, and IFlow.GetOutput() gives it once the flow has finished. A declared field is stored in clear text by the Server: do not declare secrets.
- Breaking: IFlowDefinition gains OutputPaths. Implementers outside this repository add the member. Migration: return an empty list. A Moq mock of IFlowDefinition must set it up, because a loose mock returns null.
- Breaking: IFlowRunner gains OutputPaths. Implementers outside this repository add the member. Migration: return the output declaration of the definition that the runner uses. FlowRunnerBase does it.
- Breaking: IFlow gains GetOutput(). Implementers outside this repository add the member. Migration: return a failed Result, or call FlowOutputReader.Read with the context and the declaration.

Magnett.Automation.Server v.1.0.0 (Unreleased)
- Requires Magnett.Automation.Core 2.0.0. The Core changes it depends on are listed under v.2.0.0 in RELEASE-NOTES.MD.
- First stable surface of the Server. The 0.1.0 package only had IFlowVault, so the whole surface below is the baseline, and only the entries listed as Breaking carry a migration hint.
- Added: IFlowVault and FlowVault to publish and read definitions, and to create, save, restore, list, read and purge flow instances. Failures are returned as Result.
- Added: instances are stored as encrypted snapshots (IFlowSnapshotFormat, IKeyProvider, FlowSnapshot) with optimistic concurrency, through the IFlowInstanceRepository contract and InMemoryFlowRepository; the output of a finished instance is the exception (see below).
- Added: paged listing of instances (FlowInstancePage) and paged transition history (FlowInstanceHistoryPage).
- Added: thirteen flow events and FlowInstancePurgedEvent.
- Breaking: PurgeInstanceAsync sends FlowInstancePurgedEvent once after a confirmed purge; before, it sent no event. A failed purge, and a purge of an instance that is already purged, send none. Migration: a subscriber that reacts to every event, or counts them, must ignore or handle FlowInstancePurgedEvent; a handler registered for one event type is not affected.
- Added: FlowInstanceConflictException, FlowInstanceNotFoundException and FlowSnapshotException.
- Added: IFlowVault.GetInstanceOutputAsync reads the output of a finished instance. A finished instance keeps its declared output as clear text next to its summary, and the output survives a purge. It is the exception to the encrypted snapshots: do not declare secrets.
- Breaking: IFlowVault gains GetInstanceOutputAsync. Implementers outside this repository add the member. Migration: implement it, or delegate to FlowVault.
- Breaking: FlowInstanceRecord gains the optional last parameter OutputPayload. It is a binary break: recompile the code that uses the record. Migration: store it and return it.
- Breaking: the IFlowInstanceRepository contract stores and returns OutputPayload, and keeps it when a purge clears the payload. Migration: add a column or field for it. InMemoryFlowRepository does it.
- Breaking: behaviour: a finished instance now keeps a clear-text output that survives a purge.
