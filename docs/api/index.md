---
layout: default
title: API Reference
nav_order: 5
permalink: /api/
---

# API Reference

This page provides complete documentation of the Magnett Automation Core API.

## Event Bus

### EventBus

The EventBus is the core of the event system.

```csharp
public class EventBus : IEventBus
{
    public static EventBus Create(ILogger<EventBus> logger);
    public void Start();
    public Task StopAsync();
    public Task PublishAsync<T>(T @event) where T : IEvent;
    public IEventHandlerRegistry EventHandlerRegistry { get; }
}
```

#### Methods

- **Create(ILogger<EventBus> logger)**: Creates a new EventBus instance
- **Start()**: Starts the EventBus
- **StopAsync()**: Stops the EventBus asynchronously
- **PublishAsync<T>(T @event)**: Publishes an event asynchronously
- **EventHandlerRegistry**: Gets the event handler registry

### IEventHandlerRegistry

Event handler registry.

```csharp
public interface IEventHandlerRegistry
{
    void Register<T>() where T : class, IEventHandler;
    void Register<T>(T handler) where T : class, IEventHandler;
    void RegisterFromNamespace(string @namespace);
    void RegisterFromAssembly(Assembly assembly);
    IEnumerable<IEventHandler> GetHandlers<T>() where T : IEvent;
}
```

#### Methods

- **Register<T>()**: Registers an event handler by type
- **Register<T>(T handler)**: Registers a handler instance
- **RegisterFromNamespace(string @namespace)**: Registers all handlers from a namespace
- **RegisterFromAssembly(Assembly assembly)**: Registers all handlers from an assembly
- **GetHandlers<T>()**: Gets all handlers for an event type

## State Machines

### MachineDefinitionBuilder

Builder for defining state machines.

```csharp
public class MachineDefinitionBuilder
{
    public static MachineDefinitionBuilder Create();
    public MachineDefinitionBuilder WithInitialState(string stateName);
    public StateBuilder WithState(string stateName);
    public IMachineDefinition Build();
}
```

#### Methods

- **Create()**: Creates a new builder instance
- **WithInitialState(string stateName)**: Defines the initial state
- **WithState(string stateName)**: Defines a state
- **Build()**: Builds the machine definition

### StateBuilder

Builder for defining states.

```csharp
public class StateBuilder
{
    public StateBuilder OnAction(string actionName);
    public StateBuilder GoTo(string targetState);
    public StateBuilder Build();
}
```

#### Methods

- **OnAction(string actionName)**: Defines an action for the state
- **GoTo(string targetState)**: Defines the target state
- **Build()**: Builds the state

### Machine

State machine implementation.

```csharp
public class Machine : IMachine
{
    public static Machine Create(IMachineDefinition definition, IEventBus eventBus);
    public Task DispatchAsync(string action);
    public string CurrentState { get; }
    public IMachineDefinition Definition { get; }
}
```

#### Methods

- **Create(IMachineDefinition definition, IEventBus eventBus)**: Creates a new instance
- **DispatchAsync(string action)**: Executes an action asynchronously
- **CurrentState**: Gets the current state
- **Definition**: Gets the machine definition

## Workflows

### IFlow and Flow

A flow instance. It runs the nodes of a definition through an `IFlowRunner`.

```csharp
public interface IFlow
{
    Guid Id { get; }
    Context Context { get; }
    CommonNamedKey? CurrentNodeKey { get; }
    Task<NodeExit> Run(CancellationToken cancellationToken = default);
    Result Pause();
    Result Resume();
    Result<FlowOutput> GetOutput();
}

public class Flow : IFlow
{
    public static IFlow Create(IFlowRunner flowRunner);
    public static IFlow Create(Guid id, IFlowRunner flowRunner);
}
```

#### Methods

- **Create(IFlowRunner flowRunner)**: Creates a flow with a new id.
- **Create(Guid id, IFlowRunner flowRunner)**: Creates a flow that keeps the given id. Use it to restore a stored instance.
- **Run(CancellationToken cancellationToken)**: Runs nodes until the flow ends or a pause is requested. Returns the exit of the last node, or `ExitState.Paused` when it stops for a pause.
- **Pause()**: Requests a pause. The running node finishes and the next node does not start. Always succeeds.
- **Resume()**: Clears the pause request, so the next `Run` starts from the pending node. Fails when no pause is requested.
- **CurrentNodeKey**: Key of the node that runs next, or `null` when the flow has finished.
- **GetOutput()**: Reads the output that the definition declares (see [Flow output](#flow-output)) from the context of a finished flow. The flow has finished when `CurrentNodeKey` is `null`: the last node exited with no link to follow, whatever its exit state (`Completed`, `Failed`, `Paused` or `Cancelled`). It returns a failed `Result` when the flow has not started, is running, stopped for a pause request, or stopped on an exception that escaped `Run`.

```csharp
var flow = Flow.Create(FlowRunner.Create(definition, context));

flow.Pause();
var exit = await flow.Run();      // exit.State == ExitState.Paused, no node ran

flow.Resume();
exit = await flow.Run();          // starts from flow.CurrentNodeKey
```

### FlowRunner

Executes the nodes of a definition with a shared context.

```csharp
public sealed class FlowRunner : FlowRunnerBase
{
    public static IFlowRunner Create(IFlowDefinition definition, Context context,
        IEventBus? eventBus = null, ILogger? logger = null);
    public static IFlowRunner Create(IFlowDefinition definition, Context context,
        CommonNamedKey startNodeKey, IEventBus? eventBus = null, ILogger? logger = null);
}
```

#### Methods

- **Create(definition, context, eventBus, logger)**: Starts at the definition's initial node.
- **Create(definition, context, startNodeKey, eventBus, logger)**: Starts at `startNodeKey`. Use it to restore an instance at its pending node. Pass `null` arguments by name, because a literal `null` as the third argument is ambiguous.

Custom runners derive from `FlowRunnerBase` and check the protected `IsPauseRequested` property before each node.

### NodeAsync

Base class for asynchronous workflow nodes.

```csharp
public abstract class NodeAsync : INode
{
    protected NodeAsync(CommonNamedKey name, IEventBus eventBus);
    protected abstract Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken = default);
    public CommonNamedKey Name { get; }
    public IEventBus EventBus { get; }
}
```

#### Properties

- **Name**: Node name
- **EventBus**: Associated event bus

#### Methods

- **HandleAsync(Context context, CancellationToken cancellationToken)**: Handles node logic

### NodeExit

Workflow node execution result.

```csharp
public record NodeExit
{
    public static NodeExit Completed(ExitCode code, string message = null);
    public static NodeExit Failed(ExitCode code, string message = null);
    public static NodeExit Paused(ExitCode code, string message = null);
    public static NodeExit Cancelled(ExitCode code, string message = null);
    
    public ExitCode Code { get; }
    public ExitState State { get; }
    public string Message { get; }
    public object Data { get; }
}
```

#### Static Methods

- **Completed(ExitCode code, string message)**: Creates a completed result
- **Failed(ExitCode code, string message)**: Creates a failed result
- **Paused(ExitCode code, string message)**: Creates a paused result
- **Cancelled(ExitCode code, string message)**: Creates a cancelled result

### ExitCode

Exit codes for workflow nodes.

```csharp
public record ExitCode : Enumeration
{
    public static readonly ExitCode Done = new(1, nameof(Done));
    public static readonly ExitCode Created = new(2, nameof(Created));
    public static readonly ExitCode PreAuthorized = new(3, nameof(PreAuthorized));
    public static readonly ExitCode Denied = new(4, nameof(Denied));
    public static readonly ExitCode Cancelled = new(5, nameof(Cancelled));
    public static readonly ExitCode Failed = new(6, nameof(Failed));
}
```

### ExitState

Exit states for workflow nodes.

```csharp
public record ExitState : Enumeration
{
    public static readonly ExitState Completed = new(1, nameof(Completed));
    public static readonly ExitState Failed = new(2, nameof(Failed));
    public static readonly ExitState Paused = new(3, nameof(Paused));
    public static readonly ExitState Cancelled = new(4, nameof(Cancelled));
}
```

## Flow definitions

### IFlowDefinitionRepository

A store of flow definitions, addressed by key and version.

```csharp
public interface IFlowDefinitionRepository
{
    Task<Result<IFlowDefinition>> GetAsync(string key, int? version = null,
        CancellationToken ct = default);
    Task<Result> AddAsync(IFlowDefinition definition, CancellationToken ct = default);
}
```

#### Methods

- **GetAsync(key, version, ct)**: Reads a definition. With `version` null it returns the latest version, which is the highest stored version number.
- **AddAsync(definition, ct)**: Stores a definition under its own key and version. It never replaces a stored definition. Of several concurrent adds of the same key and version, one succeeds and the others fail with `DefinitionAlreadyExistsException`.

Both methods return a failed `Result` for expected failures, so the caller checks `IsFailure` and the `Exception` of the result. Only a null argument or an already cancelled token throws.

#### Implementations

- **InMemoryFlowDefinitionRepository**: Keeps definitions in memory. It is thread-safe and accepts any `IFlowDefinition`. Use it in tests and for development. It keeps the definition instance it was given, so do not keep modifying the builder after `AddAsync`: a later change would alter the stored version.
- **FileFlowDefinitionRepository**: Keeps one JSON file per version. It only stores Core definitions. `new FileFlowDefinitionRepository(directory, validator)` takes the root folder and an optional `IFlowDefinitionValidator`. The constructor does not touch the file system; the folders are created on the first add.

#### Keys and versions

- A key has 1 to 100 ASCII letters, digits, `-`, `_` or `.`. It cannot start or end with `.`, and its first dot-separated part cannot be a reserved device name (`CON`, `PRN`, `AUX`, `NUL`, `COM1` to `COM9`, `LPT1` to `LPT9`, in any case). Keys are case-insensitive: `Order` and `order` are the same key.
- A version is an integer greater than zero.
- A stored key and version is immutable. To change a definition, add it under a new version number.
- Versions do not have to be contiguous or added in order. The latest version is always the highest number.
- An invalid key or version fails with `ArgumentException`, and nothing is created.

#### File layout

```text
<directory>/
  order/
    1.json
    3.json
```

The file for a version is `<directory>/<lower-case key>/<version>.json`. The JSON format has no scope field: a node key with a scope other than `default` is written as `scope.name`, and reading does not rebuild the scope. Node references in a file (initial node and link ends) must match a node key exactly, including case. The repository only reads files whose name is a plain version number, so `01.json`, `notes.txt` and the temporary and lock files are ignored. When the highest version file is corrupt, `GetAsync` for the latest version fails and does not fall back to a lower version.

#### JSON format

The file is the definition model that `JsonFlowDefinitionLoader` reads and writes. Nodes and links are written sorted by key. `nodeType` is the assembly-qualified name of the node type.

```json
{
  "key": "order",
  "version": 2,
  "initialNode": "validate",
  "nodes": [
    { "key": "validate", "nodeType": "MyApp.ValidateOrder, MyApp" },
    { "key": "ship", "nodeType": "MyApp.ShipOrder, MyApp" }
  ],
  "links": [
    { "fromNodeKey": "validate", "toNodeKey": "ship", "code": "ok" }
  ]
}
```

The `key` and `version` in the file must match its path. A file written by hand is read as is, and the repository validates it on every read.

#### Failures

| Failure | Exception in `Result.Exception` | Repository | When |
|---------|---------------------------------|------------|------|
| Invalid input | `ArgumentException` | both | Unsafe key, or version zero or less |
| Not found | `DefinitionNotFoundException` | both | The key or the version is not stored |
| Already exists | `DefinitionAlreadyExistsException` | both | The key and version are already stored |
| Not a Core definition | `NotSupportedException` | file | `AddAsync` of another `IFlowDefinition` |
| Invalid definition | `InvalidFlowDefinitionSchemaException` | file | `AddAsync` of a definition that fails validation |
| Corrupt file | `InvalidFlowDefinitionSchemaException` | file | Invalid JSON, unknown node type, or a file whose key or version does not match its path |
| I/O failure | `IOException` or `UnauthorizedAccessException` | file | Any other file-system error, or a lock file that exists |

`DefinitionNotFoundException` and `DefinitionAlreadyExistsException` expose `Key` and `Version`. Every failure message names the key, and the version when one is known.

#### Lock file

`AddAsync` writes the JSON to a temporary file and then publishes it while holding a lock file `<directory>/<lower-case key>/.<version>.lock`. This makes the add exclusive across threads and across processes that share a local folder. The repository removes its own lock when the add ends.

A crash can leave a stale lock on Unix. A stale lock blocks only adding that version, which fails with an `IOException` that names the lock file. Delete the file by hand to unblock it. `GetAsync` ignores lock files, and other versions are not affected. Network file systems do not guarantee the exclusive create that the lock relies on, so they are not supported.

### FlowDefinitionBuilder.Create(key, version)

`FlowDefinitionBuilder.Create(string key, int version)` builds a definition with a chosen key and version. `Create()` without arguments is unchanged: the caller does not choose the key and version. The builder does not apply the safe-key rule: the repository rejects an unsafe key when the definition is added.

```csharp
IFlowDefinitionRepository repository = new FileFlowDefinitionRepository("definitions");

var definition = FlowDefinitionBuilder
    .Create("order", 2)
    .WithInitialNode<ValidateOrder>("validate")
        .OnExitCode("ok").GoTo("ship")
        .Build()
    .WithNode<ShipOrder>("ship")
        .Build()
    .BuildDefinition();

var added = await repository.AddAsync(definition);
if (added.IsFailure && added.Exception is DefinitionAlreadyExistsException)
{
    // Version 2 of "order" is already stored. Add the changes as version 3.
}

var latest = await repository.GetAsync("order");          // highest version
var second = await repository.GetAsync("order", 2);       // a specific version
if (second.IsFailure && second.Exception is DefinitionNotFoundException)
{
    // The key or the version is not stored.
}
```

### Flow output

A definition can declare which context fields are the result of its flow. The declaration holds names only, so a definition built with typed fields and one loaded from a file declare the same output.

```csharp
private readonly ContextField<Context> _order = ContextField<Context>.WithName("order");
private readonly ContextField<string> _buyer = ContextField<string>.WithName("buyer");
private readonly ContextField<string> _status = ContextField<string>.WithName("status");

var definition = FlowDefinitionBuilder
    .Create("order", 3)
    .WithInitialNode<ValidateOrder>("validate")
        .Build()
    .WithOutput(_order, _buyer)     // key "order.buyer"
    .WithOutput(_status)            // key "status"
    .BuildDefinition();

var flow = Flow.Create(FlowRunner.Create(definition, context));
await flow.Run();

var output = flow.GetOutput();      // Result<FlowOutput>
if (output.IsSuccess)
{
    var buyer = output.Value.Values["order.buyer"];
    var missing = output.Value.Omitted;
}
```

> **Warning:** the output of an instance is stored in clear text when the instance finishes, and it survives a purge. Do not declare a field that holds a secret, a credential or personal data that must stay encrypted.

#### Declaration

- **FlowDefinitionBuilder.WithOutput(params CommonNamedKey[] path)**: Declares one output field. The path is zero or more `ContextField<Context>` keys (subcontexts), then the field to read. Only the name and scope of each key are stored.
- **IFlowDefinition.OutputPaths**: The declared `FlowOutputPath` list in declaration order. It is empty when the definition declares none, and it is never null.
- **FlowOutputPath**: The names of one path (`Names`, each with its scope) and its `Key`, the names joined with dots (`order.buyer`). The `Key` is the key of the value in the output.

`WithOutput` throws `InvalidFlowDefinitionSchemaException` for an empty path, a blank name, a name that contains a dot, a path declared twice, a key that is not a `ContextField<T>`, a middle field that is not a `ContextField<Context>`, and a last field that is a `ContextField<Context>`. A definition loaded from a file is checked by the same rules, with the same exception.

#### FlowOutput and FlowOutputReader

`FlowOutputReader.Read(context, paths)` is the only read of the output: `IFlow.GetOutput()` and the Server use it, so they give the same values for the same context. It looks up each name in turn from the root context and returns a `FlowOutput`:

- **Values**: The values keyed by the dotted path. A value that is `null` is kept as `null`. The value objects are shared with the context, not copied.
- **Omitted**: The declared paths that could not be read, in declaration order: a name that is not found, a name that matches more than one field (different types), a middle value that is not a subcontext, or a final value that is a `Context`. The other entries are kept.

`FlowOutput.Empty` is an output with no values and no omitted paths.

#### File format

The definition file carries the declaration as an optional `output` list. Each entry has a `fields` list of names, and each field has a `name` and an optional `scope` (`default` when missing). A file without `output` loads with an empty output.

```json
{
  "key": "order",
  "version": 3,
  "initialNode": "validate",
  "nodes": [ { "key": "validate", "nodeType": "MyApp.ValidateOrder, MyApp" } ],
  "links": [],
  "output": [
    { "fields": [ { "name": "order" }, { "name": "buyer" } ] },
    { "fields": [ { "name": "status", "scope": "default" } ] }
  ]
}
```

#### Reading the output after a finish

With the Server, a finished instance keeps its output next to its summary. See the section "Reading the Instance Output" in `docs/flow-vault-events.md` (`IFlowVault.GetInstanceOutputAsync`).

## Context Management

### Context

Shared context for workflows.

```csharp
public class Context : IContext
{
    public T Value<T>(ContextField<T> field);
    public Task StoreAsync<T>(ContextField<T> field, T value);
    public bool HasValue<T>(ContextField<T> field);
    public void Remove<T>(ContextField<T> field);
}
```

#### Methods

- **Value<T>(ContextField<T> field)**: Gets a value from context
- **StoreAsync<T>(ContextField<T> field, T value)**: Stores a value in context
- **HasValue<T>(ContextField<T> field)**: Checks if a value exists
- **Remove<T>(ContextField<T> field)**: Removes a value from context

### ContextField

Typed context field.

```csharp
public class ContextField<T> : CommonNamedKey
{
    public static ContextField<T> WithName(string name);
    public static ContextField<T> WithKey(CommonNamedKey key);
}
```

#### Static Methods

- **WithName(string name)**: Creates a field with name
- **WithKey(CommonNamedKey key)**: Creates a field with key

## Events

### Event

Base class for events.

```csharp
public abstract record Event : IEvent
{
    protected Event(string name, string source);
    public string Name { get; }
    public string Source { get; }
    public DateTime Timestamp { get; }
    public string Id { get; }
}
```

#### Properties

- **Name**: Event name
- **Source**: Event source
- **Timestamp**: Timestamp
- **Id**: Unique identifier

### IEventHandler

Interface for event handlers.

```csharp
public interface IEventHandler<T> where T : IEvent
{
    Task Handle(T @event, ILogger logger, CancellationToken cancellationToken = default);
}
```

#### Methods

- **Handle(T @event, ILogger logger, CancellationToken cancellationToken)**: Handles an event

## Metrics

### IMetricsCollector

Interface for metrics collection.

```csharp
public interface IMetricsCollector
{
    void IncrementCounter(string name, int value = 1);
    void RecordDuration(string name, TimeSpan duration);
    void RecordGauge(string name, double value);
    void RecordHistogram(string name, double value);
}
```

#### Methods

- **IncrementCounter(string name, int value)**: Increments a counter
- **RecordDuration(string name, TimeSpan duration)**: Records a duration
- **RecordGauge(string name, double value)**: Records a gauge
- **RecordHistogram(string name, double value)**: Records a histogram

### IMetricsRegistry

Metrics registry.

```csharp
public interface IMetricsRegistry
{
    void RegisterCounter(string name);
    void RegisterDuration(string name);
    void RegisterGauge(string name);
    void RegisterHistogram(string name);
    IMetricsViewer GetViewer();
}
```

#### Methods

- **RegisterCounter(string name)**: Registers a counter
- **RegisterDuration(string name)**: Registers a duration
- **RegisterGauge(string name)**: Registers a gauge
- **RegisterHistogram(string name)**: Registers a histogram
- **GetViewer()**: Gets a metrics viewer

## Commons

### Enumeration

Base class for enumerations.

```csharp
public abstract record Enumeration
{
    protected Enumeration(int id, string name);
    public int Id { get; }
    public string Name { get; }
    public override string ToString();
    public override bool Equals(object obj);
    public override int GetHashCode();
}
```

#### Properties

- **Id**: Numeric identifier
- **Name**: Enumeration name

### CommonNamedKey

Common named key.

```csharp
public record CommonNamedKey
{
    public static CommonNamedKey WithName(string name);
    public static CommonNamedKey WithKey(string key);
    public string Name { get; }
    public string Key { get; }
}
```

#### Static Methods

- **WithName(string name)**: Creates a key with name
- **WithKey(string key)**: Creates a key with key

## Exceptions

### StateMachineException

Exception for state machine errors.

```csharp
public class StateMachineException : Exception
{
    public StateMachineException(string message);
    public StateMachineException(string message, Exception innerException);
}
```

### WorkflowException

Exception for workflow errors.

```csharp
public class WorkflowException : Exception
{
    public WorkflowException(string message);
    public WorkflowException(string message, Exception innerException);
}
```

### EventBusException

Exception for event bus errors.

```csharp
public class EventBusException : Exception
{
    public EventBusException(string message);
    public EventBusException(string message, Exception innerException);
}
```

## Usage Examples

### Create Event Bus

```csharp
var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
var eventBus = EventBus.Create(loggerFactory.CreateLogger<EventBus>());
eventBus.EventHandlerRegistry.Register<MyEventHandler>();
eventBus.Start();
```

### Create State Machine

```csharp
var definition = MachineDefinitionBuilder.Create()
    .WithInitialState("Initial")
    .WithState("Initial")
        .OnAction("Next").GoTo("Next")
        .Build()
    .Build();

var machine = Machine.Create(definition, eventBus);
await machine.DispatchAsync("Next");
```

### Create Workflow Node

```csharp
public class MyNode : NodeAsync
{
    private readonly ContextField<string> _fieldField = ContextField<string>.WithName("Field");
    
    protected override async Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken = default)
    {
        var value = context.Value(_fieldField);
        return NodeExit.Completed(ExitCode.Done, $"Processed: {value}");
    }
}
```

### Create Event

```csharp
public record MyEvent(string Data) : Event("MyEvent", "MyService");

public class MyEventHandler : IEventHandler<MyEvent>
{
    public Task Handle(MyEvent @event, ILogger logger, CancellationToken cancellationToken)
    {
        logger.LogInformation("Event received: {@event}", @event);
        return Task.CompletedTask;
    }
}
```
