---
id: 004
parent: none
depends-on: []
status: implemented         # draft | in-review | reviewed | approved | implemented (see specs/README.md)
size: standard           # small | standard (see specs/README.md)
---

# 004: Flow output

## Problem
A flow ends with a state and nothing else. Its result lives in the context, and
the context is inside the stored snapshot. A purge removes that snapshot, so an
instance that was purged keeps only its summary and transitions, and the result
of the flow is lost. The maintainer does not want a purge to throw the result
away (OQ-D of spec 003.3, deferred to this spec). The people affected are the
host developers who read what a finished flow produced.

## Scope
- A flow definition can declare the output of its flow: a list of context
  fields, given as paths of field names.
- A finished `IFlow` of the Core runtime reads the output from its own context,
  without a vault.
- When an instance finishes (`Completed` or `Failed`), the vault reads the
  declared fields from its context and stores them with the instance record.
- `IFlowVault.GetInstanceOutputAsync` returns that output, also after a purge.
- A purge keeps the output.
- The definition formats that persist definitions carry the declaration.

## Out of scope
- Output mappings between contexts and sub-flows. They belong to the sub-flow
  spec.
- Exit codes of a sub-flow.
- Retention policies or removing the output of an instance.
- Encrypting the output. A future option, for example an `encryptOutput` flag
  in the flow declaration, may encrypt it like the snapshot. It needs its own
  spec and is not closed by this one.
- Reading a declared field by its type. The output is read by name. A typed
  read can be added later on top of it.
- Closing the parent spec 003 and the README rule for closing parents. They go
  in their own documentation pull request (#58).
- Releasing the Server: it stays `0.1.0` until a SaaS or SaaS skeleton exists.

## User stories
- US-001 (priority: P1): As a host developer, I want to declare which context
  fields are the result of a flow, so that the result is defined with the flow.
- US-002 (priority: P1): As a host developer, I want to read the result of a
  finished instance after its snapshot was purged, so that cleaning data does
  not lose what the flow produced.
- US-003 (priority: P2): As a host developer who runs flows without a vault, I
  want to read the result from the finished flow, so that I do not depend on the
  Server to get it.

## Requirements
- FR-001: a flow definition declares its output as a list of field paths.
  `IFlowDefinition` stays non-generic and gains the declaration. A definition
  without a declaration has an empty output. The declaration holds plain data
  (names), so `Definitions` keeps no dependency on the runtime.
- FR-002: a field path is a list of field names from the root context: zero or
  more fields that hold a subcontext, then the field to read. Each name comes
  with its scope, which is `default` today. The path has no `root` element and
  no depth limit. The key of the value in the output is the names joined with
  dots (`order.buyer`). The builder takes typed `ContextField<T>` so the
  compiler checks what is declared, and it stores only the names. A definition
  loaded from a file and one built with typed fields give the same output.
- FR-003: the builder and the file loader reject an invalid declaration with
  `InvalidFlowDefinitionSchemaException`, the same type for the same fault: a
  name that contains a dot, a path declared twice, an empty path, a middle
  field of the path that is not a subcontext (builder) and a last field whose
  type is a `Context` (builder).
- FR-004: reading the output is a read of a `Context` plus a declaration, in
  Core and outside `Definitions`. It looks up each name in turn from the root
  context and returns a `FlowOutput`: the values keyed by the dotted path. A
  value that is `null` is kept. A declared path is left out, and reported in the
  output as omitted, when a name is not found, when more than one field of the
  context has that name (different types), or when the final value is a
  `Context`.
- FR-005: a finished `IFlow` returns its output. `IFlow` gains that read.
  Finished means `CurrentNodeKey` is null: the last node exited with no link to
  follow, so the flow ended. That covers `Completed` and `Failed`, and also a
  `Paused` or `Cancelled` exit with no link, because the runtime already treats
  a null `CurrentNodeKey` as an ended flow. A pause requested with `Pause()`
  keeps the pending node, so that flow is not finished. Both give the
  output. A node built on `Node` or `NodeAsync` that throws exits `Failed`, so
  it follows the same rule: with no link to follow the flow is finished. Only
  an exception that escapes `Run` (a node that implements `INode` or
  `INodeAsync` directly, or a failure of the node machinery) leaves the flow
  on the failing node, unfinished. The host marks such an instance `Failed` in
  the vault, and the vault reads the output from the flow context (FR-006),
  not through `IFlow`. Before it finishes (not started, running, paused or
  stopped by an exception that escaped `Run`), `IFlow` returns a failed
  `Result` that says the flow has not finished. `IFlowRunner` exposes the
  output declaration of its definition so that `Flow` can read it. The read of
  FR-004 is the only one: the Server uses it too.
- FR-006: when `SaveInstanceAsync` moves an instance to `Completed` or `Failed`,
  the vault loads the definition of the instance from the definition repository
  by key and version, reads the declared fields from the context of the flow
  being saved (the same context that goes into the snapshot) and stores the
  values with the instance record, in the same write as the state change. A
  declared path that the read omits, or whose value the format cannot
  represent, is left out of the stored output and a warning is logged. The vault
  reads the context with the shared read of FR-004 and does not depend on
  `CurrentNodeKey`, so a flow that stopped on an exception and is saved as
  `Failed` also stores its output. A declaration that is null or throws is
  treated like a definition that cannot be loaded. If the definition cannot be loaded, the save still
  succeeds with an empty output and a warning is logged. The save never fails
  because of the output.
- FR-007: `IFlowVault.GetInstanceOutputAsync(Guid id, CancellationToken ct)`
  returns `Result<FlowOutput>` with the stored output of a finished instance,
  purged or not, without reading the snapshot. For a `Running` or `Paused`
  instance it returns a failed `Result` whose message names the state, because
  the output only exists once the flow finishes. For an unknown id it returns a
  failed `Result` with a `FlowInstanceNotFoundException`. A finished instance
  with no stored output (created before this change, or with no declaration)
  returns an empty output as a success.
- FR-008: `PurgeInstanceAsync` keeps the stored output. The repository contract
  says that an implementer keeps the output when it clears the payload of a
  purge, and that an update of a finished instance with the same state does not
  write the output again.
- FR-009: the output is stored in clear (not encrypted) as its own field of
  `FlowInstanceRecord` (not the encrypted `Payload`), a payload that the
  repository keeps without interpreting it. An internal serializer of the Server
  writes and reads it. It does not change `IFlowSnapshotFormat`. A value keeps
  its type through the round trip, but only simple values are supported: text,
  booleans, numbers, `Guid`, dates and times, durations and enumerations. The
  type of each stored value comes from a fixed list of simple types, or is an
  enumeration type, and the type of any other value is never resolved from the
  payload. A value of any other type is left out of the stored output (see the
  edge cases). Unlike the snapshot, the payload is not encrypted or
  authenticated, so it must never choose which type is created, and it never
  makes the host load an assembly: an enumeration is resolved only in assemblies
  that are already loaded. An enumeration whose type cannot be found that way
  (for example right after a restart, before anything used its assembly) is left
  out of the read output and its path is reported in `FlowOutput.Omitted`, and
  the other values are returned. Anything else in the payload that cannot be
  read (corrupt data, a type that is not in the fixed list and is not an
  enumeration) makes the read fail with a `FlowSnapshotException`.
  The output can be read from the record without a key. The
  summaries of `ListInstancesAsync` carry no output. `FlowOutput` is a Core
  model: the values keyed by the dotted path and a read-only list of omitted
  paths. Declaring a field as output is the
  decision that its value may be readable and may survive a purge, so a host
  must not declare secrets as output. The XML docs of the declaration and
  `docs/` state this warning.
- FR-010: the definition formats that persist definitions (the file repository)
  carry the output declaration as a list of names with their scope, and an old
  file without it loads with an empty output.
- FR-011: the change adds no event. A `FlowInstancePurgedEvent` and the other
  events stay as they are.

## Acceptance criteria
- AC-001 (FR-001): Given a definition built with two output fields, when its
  declaration is read, then it lists both paths. Given a definition built
  without them, then the list is empty.
- AC-002 (FR-002): Given a field `buyer` inside the subcontext field `order`,
  when the output is declared with typed fields, then the declaration holds the
  names `order` and `buyer` with scope `default`, and the output key is
  `order.buyer`.
- AC-003 (FR-002, FR-010): Given the same output declared with typed fields and
  loaded from a file of names, when the same context is read, then both give
  the same output.
- AC-004 (FR-003): Given a name with a dot, a path declared twice, an empty path
  a middle field that is not a subcontext or a last field of type `Context`,
  then the builder throws `InvalidFlowDefinitionSchemaException`.
  Given a file with a name that has a dot, a repeated path or an empty path, then
  loading it fails with a typed exception.
- AC-005 (FR-004): Given a context that holds the declared fields, when the
  output is read, then it has one entry per path with its dotted key and the
  value, and a `null` value is kept.
- AC-006 (FR-004): Given a declared path whose name is not found, or found more
  than once with different types, or whose value is a `Context`, then the entry
  is left out of the output and the path is reported as omitted. The other
  entries are kept.
- AC-007 (FR-005): Given a finished `IFlow` whose definition declares an
  output, then reading the output returns the declared values of its context,
  and the same values as the vault stores for the same context.
- AC-008 (FR-005): Given an `IFlow` that has not finished (not started, running,
  paused or stopped by an exception that escaped `Run`), then reading the output
  returns a failed `Result`. Given a node built on `NodeAsync` that throws and
  has no link, then the flow is finished as `Failed` and returns its output.
- AC-009 (FR-005): Given an `IFlow` whose last node exits `Completed` and another
  whose last node exits `Failed` with no link to follow, then both are finished
  and both return their output. Given a node that exits `Paused` or `Cancelled`
  with no link, then the flow is finished and returns its output too.
- AC-010 (FR-006): Given an instance whose definition declares an output, when
  it is saved as `Completed` or as `Failed`, then its stored output holds the
  declared values of the saved context, in the same write as the state change.
  This also holds for a flow that stopped on an exception that escaped `Run`
  and is saved as `Failed`.
- AC-011 (FR-006): Given an instance that is saved as `Running` or `Paused`,
  then no output is stored.
- AC-012 (FR-006): Given a declared path that the read omits, when the instance
  is saved as `Completed`, then the save succeeds, the other entries are in the
  output and a warning is logged (checked with a logger mock and a level, not
  the message text).
- AC-013 (FR-006): Given a definition that cannot be loaded when the instance is
  saved as `Completed`, then the save succeeds, the output is empty and a warning
  is logged.
- AC-014 (FR-006, FR-008): Given a finished instance saved again with the same
  state, then the vault keeps its stored output. Given a purged instance, then the
  save is rejected as before.
- AC-015 (FR-007): Given a finished instance, when `GetInstanceOutputAsync` is
  called, then it returns the stored output and does not open the snapshot
  (checked with a key provider that fails if it is used).
- AC-016 (FR-007, FR-008): Given a finished instance that was purged, when
  `GetInstanceOutputAsync` is called, then it returns the same output as before
  the purge.
- AC-017 (FR-007): Given an unknown id, then `GetInstanceOutputAsync` returns a
  failed `Result` with a `FlowInstanceNotFoundException`.
- AC-018 (FR-007): Given an instance in `Running` or `Paused`, then
  `GetInstanceOutputAsync` returns a failed `Result` whose message names the
  state, and it does not open the snapshot.
- AC-019 (FR-007): Given a finished instance with no stored output, then
  `GetInstanceOutputAsync` returns a success with an empty output.
- AC-020 (FR-008): Given the in-memory repository, when a finished instance
  with an output is purged, then the record still holds the output and the
  payload is cleared. The validation of a write still rejects a purged record,
  as before.
- AC-021 (FR-009): Given a stored record of a finished instance, then its
  output is readable from the record without a key, and a value of each
  supported simple type keeps its type after a round trip. Given a value of any
  other type (for example a complex object), then its path is left out and a
  warning is logged. Given a payload with a type name that is not in the fixed
  list and is not an enumeration, or a corrupt payload, then reading the output
  fails with a `FlowSnapshotException`. Given an enumeration whose assembly is
  not loaded, then reading returns the other values, its path is in `Omitted`,
  and no assembly is loaded.
- AC-022 (FR-009): The XML docs of the output declaration and `docs/` carry the
  warning about secrets (manual check).
- AC-023 (FR-010): Given a definition with an output declaration saved to a
  file, when it is loaded again, then the declaration is the same. Given a file
  without the declaration, then it loads with an empty output.
- AC-024 (FR-011): Given a finish, a failure and a purge, then the events
  published are the same as before this change (existing event tests still
  pass).
- AC-025 (FR-006): Given a definition whose declaration is null or throws when
  it is read, when the instance is saved as `Completed`, then the save succeeds,
  the output is empty and a warning is logged.

## API impact
Public API changes in Core and in the Server. The Server has no stable release
and Core `2.0.0` is unreleased, so the changes go in the existing unreleased
entries. Classification to confirm in the plan:
- Core, breaking for implementers: `IFlowDefinition` gains the output
  declaration. Migration hint: return an empty list.
- Core, breaking for implementers: `IFlow` gains the output read. Migration
  hint: return a failed `Result`, or read the declared fields from the context
  with the shared read.
- Core, breaking for implementers: `IFlowRunner` exposes the output declaration.
  Migration hint: return the declaration of the definition that the runner uses.
  `FlowRunnerBase` gives it to the runners of this repository.
- Core, non-breaking: the builder gains a way to declare the output with typed
  `ContextField<T>`, the definition file model gains an optional list, and the
  `FlowOutput` model and the shared read are new.
- Server, breaking for implementers: `IFlowInstanceRepository` gains the output
  in its write and read contract, and `FlowInstanceRecord` carries it in a field
  of its own. Migration hint: store and return the output next to the summary,
  keep it on purge. The in-memory repository and the repository fakes of the
  tests change too.
- Server, observable behaviour: a finished instance now keeps a clear-text
  output that survives a purge. The doc of `FlowVault` says that instances are
  stored only as encrypted snapshots, and it is updated.
- Core, breaking for implementers and mocks: a mock of `IFlowDefinition` must
  return an empty declaration, not null. The vault tolerates a null one
  (FR-006).
- Server, breaking for implementers and mocks: `IFlowVault` gains
  `GetInstanceOutputAsync`.
- Release notes: an entry in the Core `2.0.0` block and in the Server unreleased
  block (`Magnett.Automation.Server v.1.0.0 (Unreleased)`), with the migration
  hints, using the same text in `RELEASE-NOTES.MD` and `PackageReleaseNotes`.

## Edge cases
- A flow that fails before it writes any declared field: the output has no
  entries (all paths reported as omitted) and the instance still finishes.
- A declared field whose value is `null`: the output keeps it as null.
- An instance created before this change, with no output stored: reads as an
  empty output.
- A value of a type that the output does not support (a complex object, a
  collection, any type outside the simple values and enumerations): that path is
  left out with a warning, and the save succeeds (FR-006, FR-009). Support for
  complex values can come later, for example with types registered by the host.
- A definition that cannot be loaded at a finish stores an empty output, the
  same as a flow with no declaration. Only the log tells them apart.
- A declaration with a path whose first name is a subcontext that holds no such
  field: omitted, as any name not found.

## Open questions
- [x] OQ-001: `IFlowDefinition` stays non-generic and the output is a list of
      field references; the builder takes typed `ContextField<T>`. Decided on
      2026-12-26. A generic `IFlowDefinition<TResult>` would reach the
      repositories, the vault, the snapshot and the definition files, and would
      need a type name in the stored data. A typed read can be added later on top
      of the list.
- [x] OQ-002: a reference is a path of names from the root context, with no
      `root` element. The output key joins the names with dots. Decided on
      2026-12-26. No depth limit here; a nesting limit belongs to the sub-flow
      spec.
- [x] OQ-003: `GetInstanceOutputAsync` fails for a `Running` or `Paused`
      instance and names the state. Decided on 2026-12-26. A success with an
      empty or partial output was rejected: it would hide a flow that is still
      running, or force the snapshot to be opened on every call.
- [x] OQ-004: the output is stored in clear. Decided on 2026-12-26 (option A).
      The host must not declare secrets as output, and the spec and docs say
      so. An opt-in encryption (for example an `encryptOutput` flag in the
      flow declaration) is a possible later option, out of scope here.
- [x] OQ-005: the Core runtime reads the output too: `IFlow` gains a read that
      works once the flow has finished (FR-005). Decided on 2026-12-26. The
      maintainer chose it over a Server-only read, so Core users without a
      vault get the result and both paths share one read.
- [x] OQ-006: `IFlow` reaches the declaration through `IFlowRunner`, which
      exposes it (option A). Decided on 2027-01-02. The other option, passing
      the definition to `Flow.Create`, was rejected: a flow created without it
      would lose its output silently. The cost is a breaking change for
      implementers of `IFlowRunner`.
- [x] OQ-007: the declaration stores only names with their scope, whether it
      comes from typed fields or from a file. Decided on 2027-01-02. A name that
      matches more than one field of the context (different types) is omitted
      with a warning. Storing the type name too was rejected for now: it
      complicates the file and breaks saved definitions when a type changes. It
      can be added later without breaking what is saved.
- [x] OQ-008: a path that ends in a subcontext is rejected by the builder and
      omitted at read time. Decided on 2027-01-02.
- [x] OQ-010: a finished `IFlow` covers `Completed` and a last node that exits
      `Failed` with no link. A `Node` or `NodeAsync` that throws exits `Failed`, so
      it is finished too; only an exception that escapes `Run` leaves the flow
      unfinished.
      Decided on 2027-01-02 (the maintainer kept `Failed` in scope). No new
      state is added to `IFlow`: the flow ends by the same signal, a null
      `CurrentNodeKey`. The vault reads the context directly, so an exception
      that the host saves as `Failed` also keeps its output.
- [x] OQ-009: the closing of spec 003 and the README rule go in their own
      documentation pull request (#58), not in this one. Decided on 2027-01-02.

## Exceptions to the constitution
- None

## Changelog
- 2026-12-26: draft. Decisions taken by the maintainer: the output is captured
  when the instance is saved as finished, a missing field is omitted and
  logged, and it is read with `GetInstanceOutputAsync`.
- 2026-12-26: OQ-001 resolved: non-generic definition, typed fields in the
  builder.
- 2026-12-26: OQ-002 resolved: typed field paths, no `root` element.
- 2026-12-26: OQ-003 resolved: a failed `Result` for unfinished instances.
- 2026-12-26: OQ-004 resolved: the output is stored in clear, with a written
  warning; optional encryption is out of scope.
- 2026-12-26: OQ-005 resolved: `IFlow` reads the output too.
- 2027-01-02: architect review found three blockers and five majors. The spec
  went back to draft and was rewritten: requirements split and renumbered
  (FR-001 to FR-011, AC-001 to AC-024) because nothing was approved yet; names
  only in the declaration, with scope (OQ-007); `IFlowRunner` exposes the
  declaration (OQ-006); the stored output is a clear payload with the types of
  the snapshot rules (FR-009); the vault loads the definition at a finish and
  never fails the save because of the output (FR-006); validation of the
  declaration (FR-003); the output read is shared and omits ambiguous names
  (FR-004); the housekeeping of spec 003 moved to its own pull request (OQ-009);
  `IFlowRunner`, `IFlowVault` and the file model added to the API impact; no new
  event (FR-011).
- 2027-01-02: second architect review. `IFlow` finished covers `Completed` and a
  `Failed` exit with no link, while an exception leaves it unfinished (OQ-010,
  FR-005, AC-008, AC-009). The output has its own record field and an internal
  serializer (FR-009). The builder and the loader reuse
  `InvalidFlowDefinitionSchemaException` (FR-003). Summaries carry no output.
  The API impact lists the repository fakes, the mocks, the vault doc and the
  Server release notes block. An unserializable value and a definition that
  does not load are accepted edge cases. AC-025 added.
- 2027-01-02: third architect review, no blockers. Finished also covers a `Paused`
  or `Cancelled` exit with no link (FR-005, AC-009); AC-020 no longer claims that
  validation accepts a purged record; AC-004 covers a middle field that is not a
  subcontext. For the plan: the in-memory repository copy must clone the new
  output payload, and the Server `PackageReleaseNotes` must match.
- 2027-01-02: plan review. A blank field name in a declaration is also rejected
  with `InvalidFlowDefinitionSchemaException` (one more invalid case under
  FR-003, same principle and AC-004). No other change to the approved scope.
- 2027-01-02: correction found while implementing T-004. `Node` and `NodeAsync`
  catch exceptions and exit `Failed`, so a flow whose node throws and has no link
  is finished. The spec said a node that throws leaves the flow unfinished. The
  design does not change (finished is still a null `CurrentNodeKey`, and the vault
  reads the context directly); FR-005, AC-008, AC-010 and OQ-010 now describe the
  runtime as it is. Approved by the maintainer.
- 2027-01-02: found while implementing the serializer. The snapshot reader resolves
  any type name, which is safe only because the snapshot is encrypted. The output
  is clear and unauthenticated, so its payload must not choose types. FR-009 and
  AC-021 now limit the output to simple values and enumerations, with the type
  from a fixed list, and a complex value is left out like any unsupported value.
  This narrows what FR-009 said (the value rules of the snapshot). Approved by the
  maintainer.
- 2027-01-02: code review. An enumeration is resolved only in assemblies that are
  already loaded, so the payload can never make the host load an assembly. Right
  after a restart an enumeration may not be resolvable yet: that value is left
  out of the read and reported in `Omitted`, and the rest is returned (FR-009,
  AC-021). Approved by the maintainer.
- 2027-01-02: implemented. All requirements and acceptance criteria have tests (AC-022 is a
  manual check of the docs). Known limits: an enumeration is readable only when its assembly
  is loaded; a complex value cannot be part of the output; encrypting the output is a future
  option.
