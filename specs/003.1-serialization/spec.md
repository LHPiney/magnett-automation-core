---
id: 003.1
parent: 003
depends-on: []
status: implemented        # draft | in-review | reviewed | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.1: Flow snapshot format and serialization

## Problem
A running flow must be stored in a database and restored later (parent 003,
FR-001). Core has a snapshot model for the context only (`ContextSnapshot`,
`ContextFieldSnapshot`). It is flat, does not support nested contexts, does not
keep the type of a simple value after a JSON round trip, and skips unsupported
fields silently. Nothing describes the snapshot of a whole flow: its context,
its current node and the definition it runs.

## Current state analysis (Core)

### How a context becomes a snapshot today
`ContextSerializationHelper.CreateSnapshot` (`Contexts/Serializations/`):
- `ContextSnapshot` holds `Id`, `CreatedAt` and a list of `ContextFieldSnapshot`.
- A field stores `FieldName`, `FieldType` (an assembly-qualified .NET name) and
  either `Value` (`object?`, for simple types) or `SerializedValue` (a JSON
  string inside the JSON document, for complex types).
- No format version, no codec id, no checksum. Only `FlowStateSerialization`
  returns a codec id and a SHA-256, and it is not used for context snapshots.

### Problems found
1. **Simple values lose their type through JSON.** `Value` is `object?`. After a
   JSON round trip an `int`, `Guid`, `DateTime` or enum comes back as a
   `JsonElement`.
2. **Double encoding.** Complex values are JSON strings inside a JSON document.
3. **Nested contexts are not supported.** A `Context` used as a value is treated
   as a complex type through reflection, which does not match its structure.
4. **Silent data loss.** Unsupported fields log a warning and are dropped.
5. **Restore uses reflection on private members** (`_contextVault`, the private
   `Context` constructor). A Core refactoring breaks
   restore at run time. Affects 003.2.
6. **No format version** and no codec id in the stored data.
7. **The current node is not captured.** `FlowRunnerBase.NodeToRun` is an
   inflated `INodeBase` object, not a key. Its key must be stored and the node
   rebuilt from the definition.

## Decisions taken with the author
- The snapshot describes one flow instance: its context tree, its current node
  and the definition it runs. Nothing else is persisted from the runner. Runner
  events stay in memory; history is 003.5.
- Server owns the snapshot model and the serializer. Core exposes only what the
  serializer needs (a read-only view of the context tree, a restore factory and
  the current node key of the runner).
- The output is flat. It is a JSON document made of arrays of records that
  reference each other by id, with no nested trees. It can be stored as a text
  column or split into tables without changing the model.
- Each distinct type is written once, in a `types` collection at the top of the
  snapshot. Nodes refer to a type by id.
- A node without a value keeps its node and its type, with `"value": null`. The
  type is needed to rebuild the field even when it has no value.
- A complex type is always described by its assembly and its name. Enums are
  complex types.
- The format writer is a public interface in Server, with JSON as its only
  implementation in v1. A consumer can supply another format. Once public, it
  is a contract under semantic versioning for 1.0.0.
- Encryption is not part of the format writer. It is applied to the whole
  serialized document by the storage layer (003.3), using a key that the host
  provides through an interface (`IKeyProvider`). The key is never stored in
  the snapshot.
- Every new public type and member has an XML doc comment that states its
  contract (`.claude/rules/coding-standards.md`). Measured on 2026-11-28, Core
  has about 530 public members without one, and Server has about 110 of its
  own. The compiler warning CS1591 is not enabled, so nothing checks this today.
- The first version of the serializer writes values in clear. Encryption is
  applied when the snapshot is saved to a database, in 003.3.

## Proposed format (illustrative)

```json
{
  "formatVersion": 1,
  "instanceId": "2f6c...",
  "definition": { "key": "order-approval", "version": 3 },
  "currentNode": "wait-manager",
  "state": "Running",
  "generatedAt": "2026-11-28T10:00:00Z",
  "contextId": "7c20...",
  "contextCreatedAt": "2026-11-28T09:50:00Z",
  "types": [
    { "id": 1, "kind": "simple",  "name": "decimal" },
    { "id": 2, "kind": "simple",  "name": "string" },
    { "id": 3, "kind": "simple",  "name": "int?" },
    { "id": 4, "kind": "complex", "name": "Shop.Domain.Address", "assembly": "Shop.Domain" },
    { "id": 5, "kind": "context" }
  ],
  "nodes": [
    { "id": 1, "parentId": null, "name": "order",    "typeId": 5, "contextId": "9a1e...", "createdAt": "2026-11-28T09:55:00Z", "value": null },
    { "id": 2, "parentId": 1,    "name": "total",    "typeId": 1, "value": 12.5 },
    { "id": 3, "parentId": 1,    "name": "buyer",    "typeId": 2, "value": "Ana" },
    { "id": 4, "parentId": 1,    "name": "discount", "typeId": 3, "value": null },
    { "id": 5, "parentId": 1,    "name": "shipping", "typeId": 4, "valueTypeId": 4, "value": { "street": "Main 1" } },
    { "id": 6, "parentId": null, "name": "notes",    "typeId": 2, "value": null }
  ]
}
```

- The header `contextId` is the id of the root context. Node 1 is a subcontext with
  its own `contextId`. Every context id in a snapshot is unique.
- A node with a `parentId` belongs to the context of its parent node. A node whose
  type is `context` has children, `contextId` and `createdAt`, and no value. The
  node `id` is always the position of the node in the file, never a context id.
- `typeId` is the declared type of the field. `valueTypeId` is the runtime type of
  the value, and it is present only when it differs from `typeId`. For example, a
  field declared `IAddress` that holds an `Address`.
- `value` is the JSON encoding of the value, read with the type in `types`. A
  complex value is any JSON value its type serializes to, usually an object.
- A nullable value type is named `T?` in `types` (for example `int?`). `T?` is used
  only for value types.
- Fields are written sorted by name, ordinal, so the output is deterministic.

## Scope
- Format of the flow snapshot: version, instance id, definition reference,
  current node key, context tree in flat form, type collection.
- Serializer and deserializer for the format, in Server.
- Core additions the serializer needs: a read-only view of the context tree, a
  restore factory, and the current node key of the runner.

## Out of scope
- Storage technology (003.3).
- Restore of `Flow` and `FlowRunner` as running objects, and the `IFlow` change
  (003.2). This spec only produces and reads the data.
- Definition versioning rules (003.4). This spec only stores the key and
  version.
- Encryption of values at rest, and key management. Both move to 003.3 (see
  OQ-005).

## Requirements
- FR-001 (from parent): a flow snapshot can be written and read back with no
  loss of instance id, context values, current node or definition reference.
- FR-002: the format is flat: a single JSON document of arrays of records with
  references by id, with no nested trees.
- FR-003: each type appears once in the `types` collection; nodes refer to it.
- FR-004: the snapshot is plain and encryption is not part of it. Encryption
  when stored is a 003.3 requirement.
- FR-005: a value that cannot be serialized makes the snapshot fail with a typed
  error. It is not skipped silently (OQ-001).
- FR-006: the header carries `formatVersion` and `generatedAt`. A reader rejects
  a `formatVersion` it does not support.
- FR-007: a context can be the value of a field at any depth. Each subcontext is a
  node of kind `context` in the same `nodes` collection, linked by `parentId`.
  There is no depth limit. A context that appears more than once in the tree,
  whether by a cycle or by being reachable from two fields, makes the snapshot
  build fail with a typed error. Every context id in a snapshot is unique.
- FR-008: the format writer is a public Server interface. JSON is its only
  implementation in v1, and a consumer can supply another format.
- FR-009: restore builds a context with the id and creation time stored in the
  snapshot, through the public Core factory `Context.Restore`.
- FR-010: every subcontext node stores its own `contextId` and `createdAt`, so the
  identity of each subcontext survives a round trip.
- FR-011: the simple types are a closed list: the primitive types (including `char`, `nint` and `nuint`), `string`,
  `decimal`, `Guid`, `DateTime`, `DateTimeOffset`, `TimeSpan` and `Uri`. Enums are
  stored by member name. `DateTime` is stored in UTC: a `Local` value is converted
  to UTC, and an `Unspecified` value is rejected with a typed error. `decimal`
  keeps its scale. `double` and `float` values of NaN or infinity fail with a typed
  error. The scope of `CommonNamedKey` is not stored in v1. A nullable value type
  `T?` keeps its declared type `T?` in `types`, and it is restored as
  `ContextField<T?>`. Generic and nested complex types fail to write with a `FlowSnapshotException` in v1 (P1-2). A field whose key has a non-default scope also fails to write with a `FlowSnapshotException`, because the scope is not stored and two fields would merge on restore (P1-3).
- FR-012: a finished flow stores `currentNode` as `null`.
- FR-013: a field is identified by its name and its declared type. Two fields with
  the same name and different types are both stored. Their order is by name, then
  by the full name of the declared type.
- FR-014: the header carries the instance `state` (`Running`, `Paused`, `Completed` or `Failed`).
  An unknown state name fails the read with a `FlowSnapshotException`
  Restore keeps it, so a paused instance comes back paused.
- NFR-001: a snapshot written by one build of Server can be read by a later
  build with the same format version.
- NFR-002: complex types need their assembly to be loaded when the snapshot is
  read. A missing assembly, or any type that System.Text.Json cannot read, is a
  typed error, not a silent skip.

## Acceptance criteria
- AC-001 (FR-001, FR-010): Given a flow whose context holds a `string`, an `int`,
  a `decimal`, a `Guid`, a `DateTime`, an enum value, a complex object, a subcontext
  with its own values, and a null field, when it is serialized and deserialized,
  then the instance id, the context id and creation time of the root and of every
  subcontext, every value with its type, the null field, the current node and the
  definition reference equal the originals.
- AC-002 (FR-002, FR-003): Given a snapshot, when it is serialized, then the
  output has no nested trees and each type id appears once in `types`.
- AC-003 (FR-004): Given a snapshot, when it is written, then the output is plain
  JSON and contains no encryption envelope. Encryption at rest is tested in 003.3.
- AC-004 (FR-005): Given a value that cannot be serialized, when the snapshot is
  written, then the operation returns a failure with a `FlowSnapshotException`
  and nothing is written.
- AC-005 (FR-006): Given a snapshot with an unsupported `formatVersion`, when it
  is read, then the read fails with a `FlowSnapshotException`.
- AC-006 (FR-008): Given a snapshot and a consumer-supplied format writer, when the
  snapshot is written with it, then the output is the writer's format and the
  snapshot is read back with the same writer without loss.
- AC-007 (FR-007): Given a context whose subcontext refers to an ancestor, when the
  snapshot is built, then it fails with a `FlowSnapshotException`. Given a
  subcontext reachable from two fields, the build fails the same way. Given a chain
  of 1000 levels, it is built and restored with the same depth.
- AC-008 (NFR-002): Given a snapshot whose complex type's assembly is not loaded,
  when it is restored, then the restore fails with a `FlowSnapshotException` and no
  context is returned.
- AC-009 (NFR-001): Given a golden JSON file written by version 1, when the current
  build reads it, then the restored snapshot equals the expected values.
- AC-010 (FR-011): Given a value of each supported simple type, when it is written
  and read, then its type and value are equal. A `DateTime` comes back with kind
  UTC. A `decimal` of `12.50` keeps its scale. An enum comes back by member name,
  and an unknown name fails. A `Local` `DateTime` is stored in UTC. An
  `Unspecified` `DateTime` fails. Given `double.NaN`, `double.PositiveInfinity` or
  `double.NegativeInfinity`, when written, then the write fails with a
  `FlowSnapshotException`. The same holds for `float`.
- AC-011 (FR-012): Given a finished flow, when it is written, then `currentNode` is
  `null`.
- AC-012 (FR-006): Given a snapshot, when it is written, then its header contains
  `formatVersion` equal to 1 and `generatedAt` in UTC ISO 8601.
- AC-013 (FR-009): Given a snapshot, when `Context.Restore` builds the context from its fields,
  then the context has the stored id and creation time, and the stored fields.
- AC-014 (FR-011): Given a field declared as `ContextField<IAddress>` that holds an
  `Address`, when it is written and read, then the restored key is
  `ContextField<IAddress>` and the value is an `Address`. The node has `typeId` for
  `IAddress` and `valueTypeId` for `Address`.
- AC-015 (FR-013): Given two fields with the same name and different declared types,
  when the snapshot is written, then both are present, in name then type order.
- AC-016 (FR-014): Given a paused instance, when its snapshot is written and read back
  with `IFlowSnapshotFormat`, then `State` is `Paused`. Given an unknown state name in
  the header, the read fails with a `FlowSnapshotException`.
- AC-017 (FR-011): Given a field of a generic complex type, a nested complex type, or a key
  with a non-default scope, when the snapshot is built, then the build fails with a
  `FlowSnapshotException` and nothing is written.
- AC-018 (FR-001): Given a context built by `FlowSnapshotBuilder` with no vault involved,
  when `FlowSnapshotRestorer` restores it, then the restored context equals the original
  values and identities.

## API impact
- Core additions (non-breaking):
  - `Context.Root`: returns a `ContextView`, a read-only view of the context. It
    builds one level at a time, so it does not recurse on a cyclic context. Cycle
    detection is done by the builder.
  - `Context.Restore(Guid id, DateTime createdAt, IEnumerable<ContextFieldView> fields, IEventBus? eventBus = null)`:
    static factory that returns a `Context`. A `ContextView` inside a field value is
    converted to a `Context`, recursively. Core builds each `ContextField<T>` from
    `ContextFieldView.ValueType` with one private helper, tested in Core. Server
    calls only this factory.
  - `ContextView(Guid Id, DateTime CreatedAt, IReadOnlyList<ContextFieldView> Fields)`
    and `ContextFieldView(string Name, Type ValueType, object? Value)`: public
    records. A subcontext is a `ContextView` inside `Value`. `ValueType` is the
    generic argument of the field key.
  - `FlowRunner.CurrentNodeKey` is inherited from `FlowRunnerBase`, which
    implements `IFlowRunner`. It is not a separate addition.
- Core members that change (breaking for classes outside this repository,
  allowed in Core 2.0.0):
  - `IFlowRunner.CurrentNodeKey` (`CommonNamedKey?`). `IFlow.CurrentNodeKey` is
    owned by 003.2, which reads it from this member.
- Core removals (breaking, Core 2.0.0). Public and removed: `ContextSnapshot`,
  `ContextFieldSnapshot`, `IContextSerializable`, `ISerializationContext`,
  `ContextSerializableAttribute`, `ContextIgnoreAttribute`, `IFlowCodec`,
  `JsonFlowCodec`, `FlowCodecFactory`, `FlowStateSerialization`,
  `Context.GetSnapshot`, `Context.FromSnapshot`. Internal, removed without
  breaking: `ContextSerializationHelper`, `SerializationContext`, and the private
  `Context.GetDefaultCodec`.
- Server additions (non-breaking, all new):
  - `IFlowSnapshotFormat` (public, `src/Magnett.Automation.Server/Snapshots/IFlowSnapshotFormat.cs`): `Write(FlowSnapshot)` returns
    `Result<ReadOnlyMemory<byte>>`, and `Read(ReadOnlyMemory<byte>)` returns
    `Result<FlowSnapshot>`. The name does not clash with Core, because Core's
    `IFlowCodec` is removed.
  - `JsonFlowSnapshotFormat.Create()` (public): the only v1 implementation.
  - `FlowSnapshot` (public record) has a `State` property of type `FlowState`.
  - `FlowSnapshot`, `SnapshotType`, `SnapshotNode` (public records): a consumer
    format needs them.
  - `FlowSnapshotException` (public): every snapshot failure.
  - `FlowSnapshotBuilder` (public, `src/Magnett.Automation.Server/Builders/FlowSnapshotBuilder.cs`): builds a `FlowSnapshot` from an instance id, a
    `Context`, the instance `FlowState`, the current node key (`CommonNamedKey?`), and
    the definition key and version. It returns `Result<FlowSnapshot>`. Its use case is a host application
    that keeps snapshots in its own storage and does not use the vault.
  - `FlowSnapshotRestorer` (public, `src/Magnett.Automation.Server/Snapshots/FlowSnapshotRestorer.cs`): restores a `Context` from a `FlowSnapshot`. It
    returns `Result<Context>` and only the context. The instance id, state, current node
    and definition reference come from the `FlowSnapshot` itself. Its use case is the same
    host application.
  - The definition key and version are given by the caller. The vault provides them
    (003.4).
- Server release notes: the Server entry is written in 003.6, under 1.0.0 (D-1).
- Migration hints (release notes, under v.2.0.0):
  - `Context.GetSnapshot` and `Context.FromSnapshot`: store the flow with the Server
    format (`IFlowSnapshotFormat`). A bare context can be rebuilt with
    `Context.Restore`, but Core no longer produces its serialized form.
  - `IFlowCodec` and `FlowCodecFactory`: pass an `IFlowSnapshotFormat` explicitly.
    The global registry is gone.
  - `IContextSerializable`: no Core replacement. Map the values to snapshot nodes
    through the Server format.
- Failures: write, build and restore failures return `Result` with a
  `FlowSnapshotException`. One exception type carries every snapshot failure. A new
  type is created only when a failure needs data that this one cannot carry.

## Edge cases
- A node with no value and a known type: stored with `"value": null`.
- A complex type whose assembly is not loaded on read: AC-008.
- A type renamed between two builds: the read fails with a typed error (AC-008
  covers unresolved type names). v1 has no rename map.
- A context that appears twice in the tree, by a cycle or by sharing: AC-007.
- A `currentNode` that is not in the definition version: restore fails in 003.2
  (its AC-005). The snapshot format does not check it.
- A complex type that System.Text.Json cannot read: typed error (NFR-002).

## Removal inventory
Found by searching the repository on 2026-11-28. Nothing is removed by this
spec file itself. Removal is an implementation task after approval.

Core source, to remove:
- `Contexts/Serializations/`: `ContextSnapshot`, `ContextFieldSnapshot`,
  `IContextSerializable`, `ISerializationContext`, `ContextSerializationHelper`,
  `Implementations/SerializationContext`, attributes `ContextSerializable` and
  `ContextIgnore`.
- `Contexts/Context.cs`: `GetSnapshot` and `FromSnapshot` (public), and the private
  `GetDefaultCodec`.
- `WorkFlows/Serialization/`: all four files, `FlowCodecFactory`,
  `FlowStateSerialization`, `IFlowCodec` and `JsonFlowCodec`. The Server writes its
  own format (OQ-008). Core keeps no codec type, so there is no second `IFlowCodec`.

Tests, to remove or rewrite:
- Unit: `test/Magnett.Automation.Core.UnitTest/Contexts/ContextSerializationTest.cs`
  and `Contexts/Serializations/` (including its Fakes).
- Integration: `Contexts/ContextSerializationIntegrationTest.cs`,
  `Contexts/DebugContextSerializationTest.cs`, and the saga example
  `test/Magnett.Automation.Core.IntegrationTest/WorkFlows/SagaPattern/Saga.cs` and
  `test/Magnett.Automation.Core.IntegrationTest/WorkFlows/SagaPattern/Definitions/Entities/Payment.cs`.
  The saga is also a usage example (`CLAUDE.md`), so it is rewritten, not deleted.
  The rewritten saga shows the flow with plain contexts and no snapshot code.
- Tests are removed only because the feature they prove is removed. The pull
  request must say so (`.claude/rules/testing.md`).
- Round-trip tests live in `test/Magnett.Automation.Server.UnitTest`, which already
  references Core. The pull request says so, because `testing.md` puts integration
  tests in Core.IntegrationTest, and Server has none.

Docs and release:
- `docs/patterns/event-sourcing.md`: check first whether it refers to the removed
  API. Change only the lines that do (constitution section 7).
- `RELEASE-NOTES.MD` and `PackageReleaseNotes` in Core: entry under 2.0.0 with
  the removed members and the migration hint.

## Open questions
- [x] OQ-001: Resolved. A value that cannot be serialized fails the snapshot
      with a typed error. There is no option to skip it. A skip option is added
      only when a real use case appears (no speculative options,
      `.claude/rules/coding-standards.md`).
- [x] OQ-002: Resolved. A null value keeps its node and its type, with
      `"value": null`, because the type is needed to rebuild the field.
- [x] OQ-003: Resolved. Enums are complex types with assembly and name.
- [x] OQ-004: Resolved. The old Core serialization is removed in Core 2.0.0
      (see Removal inventory). Breaking, with a migration hint. Core 2.0.0 is
      unreleased, so the removal goes into that version.
- [x] OQ-005: Deferred to 003.3. Decision: the first version stores values in
      clear and encrypts when saving to the database. Reason: speed of the first
      version. Risk: any other exporter of the snapshot would write values in
      clear, so the storage layer must be the only place that persists them.
      003.3 owns the algorithm, the key source and the rule that a snapshot is
      never written unencrypted to a database.
- [x] OQ-006: Resolved. One integer `formatVersion` for the whole snapshot, and
      a `generatedAt` timestamp in the header. The creation time of the context
      is kept apart as `contextCreatedAt`.
- [x] OQ-007: Resolved. Nesting is represented by nodes, not by recursion in the
      format. The builder detects repeated contexts with its own visited set.
      `Context.Restore` recurses, and a depth of 1000 is tested (AC-007).
- [x] OQ-008: Resolved. The codec idea is kept and refactored, not removed. A
      public format interface in Server writes and reads the snapshot. JSON is its
      only implementation in v1. Core's `FlowCodecFactory` (static, global
      registry) and `FlowStateSerialization` are removed, and the format is passed
      explicitly.

## Changelog
- 2026-12-13: implemented in PR #49 (merged into develop as 238afb5). Every acceptance criterion maps to a test. Open verifications: the Server release notes entry is written in 003.6 (D-1); Core line coverage is 62.8% across all test projects, below the 80% target but up from 50.5% on develop.
- 2026-12-13: fix from the review of PR #49. The rule "the node `id` is always the position of the node in the file" was not enforced: a reordered document was restored with fields under the wrong context, and a broken `parentId` dropped fields silently. The JSON reader now rejects a node whose id is not its position, and `FlowSnapshotRestorer` rejects a `parentId` that is not a subcontext node and nodes not reachable from the root. Both fail with a `FlowSnapshotException`. No change to the format or the API.
- 2026-12-13: API impact completed after the implementation audit, approved by the author. `ContextFieldView` has a fourth parameter, `string Scope = "default"`, which carries the scope of the field key. `Context.Root` fills it, so the snapshot builder can reject a key with a non-default scope (AC-017). The release notes already list it. Non-breaking: the parameter is optional.
- 2026-11-29: decisions from the plan review of 003.2. The header carries the instance state (FR-014, AC-016), so a paused instance can be restored as paused. Status is `in-review` until the architect checks the change.
- 2026-11-29: correction to the earlier review entry. This entry is superseded. The status is `in-review` now. The plan draft for this spec is in `.specs-work/003.1-serialization/plan.md`. Problem 5 says `ContextField<T>.WithName` is private, but it is public (`src/Magnett.Automation.Core/Contexts/ContextField.cs:22`). Reflection is still needed for `MakeGenericType`, and it is confined to one Core helper.
- 2026-11-29: correction. Earlier entries that describe status changes or approvals ("the author then approved", "status back to draft") were written by the agent from what it saw in the file. They are not a record of the author's decision. The current status is `review`, and approval is the author's decision.
- 2026-11-29: the second architect review raised 14 points. Decided and written
  into the spec: the builder is public, with a stated use case (a host with its own
  storage), so the Server tests need no `InternalsVisibleTo`. Nullable fields keep
  their declared type `T?`. An interface-declared field stores the declared type
  in `typeId` and the runtime type in `valueTypeId`. The builder detects every
  repeated context with one visited set, and `Root` is lazy. Write, build and
  restore return `Result`. `Context.Restore` converts nested views recursively. The
  header `contextId` is the root context id, and each subcontext has its own id.
  `IFlow.CurrentNodeKey` is owned by 003.2, and 003.1 needs only
  `IFlowRunner.CurrentNodeKey`. The builder takes the instance id, context, node
  key, definition key and version as parameters. The Server release entry goes to
  003.6 under 1.0.0. Fields are sorted by name. Local, Unspecified, float and
  non-readable types have explicit rules. Status is `review` for a new check and
  approval.
- 2026-11-28: review fixes after the architect check. Names are fixed: `Context.Restore`,
  `ContextView`, `ContextFieldView`, `IFlowSnapshotFormat`, `JsonFlowSnapshotFormat`,
  `FlowSnapshot`, `SnapshotType`, `SnapshotNode`, `FlowSnapshotException`. The IFlow and
  IFlowRunner members are breaking, and the FlowRunner line is removed. Acceptance
  criteria now cover FR-006, FR-007, FR-009, FR-010, FR-011 and the null field type
  (AC-012 to AC-014). Removed public types are listed with their classification. Core
  copies of the codec types are listed with their removal.
- 2026-11-28: the author confirmed the seven decisions. Failures use one exception
  type, `FlowSnapshotException`, and a new type is added only if a failure needs data
  it cannot carry. The docs page is checked first and changed only where it refers to
  the removed API. The packaging issue with `RELEASE-NOTES.md` is recorded in 003.6.
- 2026-11-28: after approval, the plan review found gaps in this spec. The author
  confirmed these decisions: public restore factory on `Context`, `CurrentNodeKey`
  on `IFlow`, subcontext `id` and `createdAt` stored, a closed list of simple types
  with enums by name, UTC dates, `decimal` scale kept, `NaN` and infinity rejected,
  `currentNode` null when finished, Core copies of `IFlowCodec` removed, and criteria
  added for FR-007, FR-011, FR-012, NFR-001 and NFR-002. The author then approved the
  spec again.
- 2026-11-28: removal inventory corrected. It lists the Core copies of `IFlowCodec`
  and `JsonFlowCodec` for removal, as decided above. The "not removed" wording was a
  leftover from the earlier OQ-008 answer.

## Exceptions to the constitution
- None
