---
id: 004
parent: none
depends-on: []
status: in-review          # draft | in-review | reviewed | approved | implemented (see specs/README.md)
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
  fields.
- When an instance finishes (`Completed` or `Failed`), the vault reads the
  declared fields from its context and stores them with the instance record.
- `IFlowVault.GetInstanceOutputAsync` returns that output, also after a purge.
- A finished `IFlow` of the Core runtime reads the same output from its own
  context, without a vault.
- A purge keeps the output.
- The definition formats that persist definitions carry the declaration.
- Housekeeping carried by the pull request of this spec, tracked as tasks and
  without requirements of their own: close the parent spec 003 (status
  `implemented`, Changelog, deferred items written down) and add to
  `specs/README.md` the rule that the pull request of the last child spec also
  closes its parent.

## Out of scope
- Output mappings between contexts and sub-flows. They belong to the sub-flow
  spec.
- Exit codes of a sub-flow.
- Retention policies or removing the output of an instance.
- Encrypting the output. A future option, for example an `encryptOutput` flag
  in the flow declaration, may encrypt it like the snapshot. It needs its own
  spec and is not closed by this one.
- Releasing the Server: it stays `0.1.0` until a SaaS or SaaS skeleton exists.

## User stories
- US-001 (priority: P1): As a host developer, I want to declare which context
  fields are the result of a flow, so that the result is defined with the flow.
- US-002 (priority: P1): As a host developer, I want to read the result of a
  finished instance after its snapshot was purged, so that cleaning data does
  not lose what the flow produced.

## Requirements
- FR-001: a flow definition can declare an output as a list of context field
  references. `IFlowDefinition` stays non-generic. The builder takes typed
  fields (`ContextField<T>`), so the compiler checks what is declared. A
  definition without a declaration has an empty output.
  A reference is a path of typed fields from the root context: zero or more
  fields that hold a subcontext, then the field to read. The path has no
  `root` element and no depth limit. In the file format the path is a list of
  field names with their scope. The key of the value in the output is the names
  joined with dots (`order.buyer`).
- FR-002: when `SaveInstanceAsync` moves an instance to `Completed` or `Failed`,
  the vault reads the declared fields from the context of the saved snapshot and
  stores their values with the instance record, in the same write as the state
  change.
- FR-003: a declared field that is not in the context is left out of the output
  and a warning is logged. The save does not fail because of it.
- FR-004: `IFlowVault.GetInstanceOutputAsync(Guid id, CancellationToken ct)`
  returns the stored output of a finished instance, purged or not, without
  reading the snapshot. For a `Running` or `Paused` instance it returns a
  failed `Result` that names the state, because the output only exists once the
  flow finishes. A finished instance with no stored output (created before this
  change, or with no declaration) returns an empty output as a success.
- FR-005: `PurgeInstanceAsync` keeps the stored output.
- FR-006: the output is stored in clear (not encrypted) next to the summary, so
  it can be read and listed without a key. Declaring a field as output is the
  decision that its value may be readable and may survive a purge, so a host
  must not declare secrets as output. The XML docs of the declaration and
  `docs/` state this warning.
- FR-008: a finished `IFlow` (`CurrentNodeKey` is null) returns its output from
  its context with the same rules as the vault: the declared fields, keyed by
  the dotted path, a missing field left out. Before it finishes, it returns a
  failed `Result` that says the flow has not finished. The Server captures the
  output of FR-002 with the same read, so both paths give the same values.
- FR-007: the definition formats that persist definitions (the file repository)
  carry the output declaration, and an old file without it loads with an empty
  output.

## Acceptance criteria
- AC-001 (FR-001): Given a definition built with two output fields, when its
  declaration is read, then it lists both. Given a definition built without
  them, then the list is empty.
- AC-002 (FR-002): Given an instance whose definition declares an output, when
  it is saved as `Completed` or as `Failed`, then its output holds the declared
  values of the saved context.
- AC-003 (FR-002): Given an instance that is saved as `Running` or `Paused`,
  then no output is stored.
- AC-004 (FR-003): Given a declared field that the context does not have, when
  the instance is saved as `Completed`, then the save succeeds, the other fields
  are in the output and a warning is logged.
- AC-005 (FR-004): Given a finished instance, when `GetInstanceOutputAsync` is
  called, then it returns the stored output and does not open the snapshot.
- AC-006 (FR-004, FR-005): Given a finished instance that was purged, when
  `GetInstanceOutputAsync` is called, then it returns the same output as before
  the purge.
- AC-007 (FR-004): Given an unknown id, then `GetInstanceOutputAsync` returns a
  failed `Result` with a `FlowInstanceNotFoundException`.
- AC-010 (FR-004): Given an instance in `Running` or `Paused`, then
  `GetInstanceOutputAsync` returns a failed `Result` whose message names the
  state, and it does not open the snapshot.
- AC-011 (FR-004): Given a finished instance with no stored output, then
  `GetInstanceOutputAsync` returns a success with an empty output.
- AC-012 (FR-008): Given a finished `IFlow` whose definition declares an
  output, then reading the output returns the declared values of its context,
  and the same values as the vault stores for the same context.
- AC-013 (FR-008): Given an `IFlow` that has not finished (not started, running
  or paused), then reading the output returns a failed `Result`. Given a
  declared field that the context does not have, then it is left out.
- AC-008 (FR-006): Given a stored record of a finished instance, then its
  output is readable from the record without a key.
- AC-009 (FR-007): Given a definition with an output declaration saved to a
  file, when it is loaded again, then the declaration is the same. Given a file
  without the declaration, then it loads with an empty output.

## API impact
Public API changes in Core and in the Server. The Server has no stable release
and Core `2.0.0` is unreleased, so the changes go in the existing unreleased
entries. Classification to confirm in the plan:
- Core, breaking for implementers: `IFlowDefinition` gains the output
  declaration. Implementers outside this repository add the member. Migration
  hint: return an empty list.
- Core, breaking for implementers: `IFlow` gains the output read. Implementers
  outside this repository add the member. Migration hint: return a failed
  `Result`, or read the declared fields from their context.
- Core, non-breaking: `FlowDefinitionBuilder` gains a way to declare the output
  with typed `ContextField<T>`.
- Server, breaking for implementers: `IFlowInstanceRepository` gains the output
  in its write and read contract, and `FlowInstanceRecord` carries it. Migration
  hint: store and return the output next to the summary.
- Server, non-breaking: `IFlowVault.GetInstanceOutputAsync` and the output
  model.
- Release notes: an entry in the `2.0.0` Core block and in the Server `1.0.0`
  block, with the migration hints.

## Edge cases
- A flow that fails before it writes any declared field: the output has no
  entries and the instance still finishes.
- The same field declared twice: one entry.
- A declared field whose value is `null`: the output keeps it as null.
- A save of an already finished instance with the same state (no transition):
  the output is not written again.
- An instance created before this change, with no output stored: reads as an
  empty output.
- A value that the snapshot format cannot represent: same rule as the snapshot
  (003.1).

## Open questions
- [x] OQ-001: `IFlowDefinition` stays non-generic and the output is a list of
      field references; the builder takes typed `ContextField<T>`. Decided on
      2026-12-26. A generic `IFlowDefinition<TResult>` would reach the
      repositories, the vault, the snapshot and the definition files, and would
      need a type name in the stored data. A typed read can be added later on top
      of the list.
- [x] OQ-002: a reference is a path of typed `ContextField<T>` from the root
      context, with no `root` element. The output key joins the names with dots.
      Decided on 2026-12-26. No depth limit here; a nesting limit belongs to the
      sub-flow spec.
- [x] OQ-003: `GetInstanceOutputAsync` fails for a `Running` or `Paused`
      instance and names the state. Decided on 2026-12-26. A success with an
      empty or partial output was rejected: it would hide a flow that is still
      running, or force the snapshot to be opened on every call.
- [x] OQ-004: the output is stored in clear. Decided on 2026-12-26 (option A).
      The host must not declare secrets as output, and the spec and docs say
      so. An opt-in encryption (for example an `encryptOutput` flag in the
      flow declaration) is a possible later option, out of scope here.
- [x] OQ-005: the Core runtime reads the output too: `IFlow` gains a read that
      works once the flow has finished (FR-008, AC-012, AC-013). Decided on
      2026-12-26. The maintainer chose it over a Server-only read, so Core
      users without a vault get the result and both paths share one read.
      Where the output model and the shared read live is a plan decision.

## Exceptions to the constitution
- None

## Changelog
- 2026-12-26: draft. Decisions taken by the maintainer: the output is captured
  when the instance is saved as finished, a missing field is omitted and
  logged, and it is read with `GetInstanceOutputAsync`.
- 2026-12-26: OQ-001 resolved: non-generic definition, typed fields in the
  builder.
- 2026-12-26: OQ-002 resolved: typed field paths, no `root` element.
- 2026-12-26: OQ-003 resolved: a failed `Result` for unfinished instances
  (FR-004, AC-010, AC-011).
- 2026-12-26: OQ-004 resolved: the output is stored in clear, with a written
  warning (FR-006); optional encryption is out of scope.
- 2026-12-26: OQ-005 resolved: `IFlow` reads the output too (FR-008, AC-012,
  AC-013, API impact). No open questions remain.
