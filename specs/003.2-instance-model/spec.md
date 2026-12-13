---
id: 003.2
parent: 003
depends-on: [003.1]
status: implemented          # draft | in-review | reviewed | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.2: Instance model and restore

## Problem
A flow snapshot (003.1) holds the instance id, the instance state, the context
tree, the key of the current node and the definition reference. Nothing can
rebuild a running instance from it today:

- `Flow.Id` is always `Guid.NewGuid()` in Core, and `Flow.Create` takes only an
  `IFlowRunner` (`WorkFlows/Runtimes/Implementations/Flow.cs`).
- `FlowRunnerBase` always starts at `Definition.InitialNode`. It has no parameter
  for a starting node, and its current node is `NodeToRun`, an inflated object.
- `FlowRunner.Start` runs every node until the flow ends. It has no pause check.
- Pause and resume only change the stored state (`FlowVault.PauseInstanceAsync`,
  `ResumeInstanceAsync`). Nothing stops the running `FlowRunner`.
- `FlowVault.CreateInstanceAsync` picks the logger by a type check and falls back
  to a console logger, because `FlowRunner` requires `ILogger<FlowRunner>`.
- The state of an instance is an `Enumeration` record (`FlowState`). No rules say
  which transitions are allowed, and `Completed` and `Failed` are never set.
- The only way to put a context back is reflection over private Core members
  (see 003.1, problem 5). Restore must not depend on it.

## Scope
- Rebuild a `Flow` with a given id, context and current node, from a snapshot.
- Rebuild `FlowRunner` so it can start at a node given by key.
- Make `FlowRunner.Start` stop between two nodes when a pause is requested, and
  continue with the next node after resume.
- Validate instance state transitions with the state machine class of Core
  (`StateMachines.Machine`), inside the vault.
- Remove the logger type check in `FlowVault`.
- Restore uses only public Core API.

## Out of scope
- Snapshot format and serialization (003.1).
- Storage and atomic save (003.3), including what happens after a failed save.
- Definition version rules (003.4). This spec only uses the version to find the
  definition.
- Transition history (003.5). Each transition emits a state machine event here;
  storing them is 003.5.
- Orchestration: who calls `Run`, `Pause` or `Resume`, and when. That belongs to a
  layer above the Server (API, orchestrator). It is not part of the vault.
- The final list of vault members and their names beyond those named here (003.6).

## Roles (decided)
- **Orchestrator** (above the Server, not defined here): holds the running `Flow`
  objects, calls `Run`, requests pause and resume, and reports the outcome of a
  flow to the vault.
- **Vault** (`FlowVault`): stores and restores instances. It validates every state
  change with the state machine. It never runs a flow and never reaches a running
  `Flow`.

## Pause semantics (decided)
The runner keeps two separate marks. They are never the same flag.

- **Pause request** (`RequestPause()`): set by the orchestrator at any time. `Start`
  checks it before each node, including the first. A node that is running always
  finishes. The next node does not start, and `Run` returns `NodeExit` with
  `ExitState.Paused` (`WorkFlows/Runtimes/ExitState.cs`, already in Core; not a new type). The exit code is the key name of the pending node. If a
  request is pending when `Run` is called, `Run` returns `ExitState.Paused` without
  running a node. Only `Resume()` clears this mark. `Run` never clears it.
- A restored instance in stored state `Paused` has no pause request. `Run` runs its pending
  node (FR-009). No separate mark is kept.
- `Resume()` clears the pause request. It returns a `Result` failure when no pause request is set. It does not run anything by itself, and no node is run twice.
- The flag is set from any thread (volatile or `Interlocked`).
- Node-level pause (already in Core for nodes) is a separate mechanism and is not
  changed.
- The orchestrator pauses the running `Flow`, waits for `Run` to return with
  `ExitState.Paused`, and then calls `SaveInstanceAsync` with state `Paused`.

## State transitions (decided)
- The instance state is validated with a `Machine` from Core. The vault owns the
  machine, because `FlowState` is a Server type. `Flow` does not know states.
- The vault builds one `IMachineDefinition` for the four states. It is built with
  `MachineDefinitionBuilder` inside the vault.
- States: `Running` (initial), `Paused`, `Completed` (final), `Failed` (final).
- Actions: `Pause` (Running to Paused), `Resume` (Paused to Running), `Complete`
  (Running to Completed), `Fail` (Running to Failed).
- Every other pair is rejected with a `Result` failure, including `Paused` to
  `Completed` or `Failed`, and any move out of `Completed` or `Failed`.
- The machine's exceptions (`StateNotFoundException`, `ActionNotFoundException`) are
  wrapped in a `Result` at the vault boundary. Constitution section 2 applies.
- The vault creates a transient `Machine` for each call, from the stored state. It keeps no
  machine in memory, so the vault stays stateless.
- `Machine.Id` is a new `Guid` on every create, so it is not stable. History (003.5)
  keys by instance id, not by machine id.
- `FlowState` stays as the stored value, mapped from the machine state.

## Vault members (decided here)
- `IFlowVault.SaveInstanceAsync(IFlow flow, FlowState state, CancellationToken ct)`:
  replaces the current `SaveInstanceAsync(IFlow flow, ...)`. It validates the
  transition from the stored state to `state`, then stores the flow and the state.
  Saving the stored state again is a successful no-op. A failed save returns a
  `Result` failure and emits `FlowInstanceSaveFailedEvent`. Breaking, with a
  migration hint.
- `IFlowVault.RestoreInstanceAsync(FlowSnapshot snapshot, CancellationToken ct)`:
  returns `Result<IFlow>`. It reads the context with `FlowSnapshotRestorer` (003.1),
  checks that the node key exists in the definition version (FR-005), creates the
  `Machine` in the saved state (OQ-015), builds the `Flow`, and stores the snapshot
  state so that later `SaveInstanceAsync` calls can validate from it. The restored flow starts with
  no pause request, whatever the stored state. Additive.
- `IFlowVault.PauseInstanceAsync` and `ResumeInstanceAsync` are removed from
  `IFlowVault`. Pause and resume are requests to the `Flow` made by the
  orchestrator. Breaking, with a migration hint.

## Requirements
- FR-001 (from parent): a restored instance keeps its id, context values and
  definition reference.
- FR-002 (from 003.1): a restored instance is placed on the current node stored in
  the snapshot, and `Run` starts from there.
- FR-003: a pause request stops `FlowRunner` before the next node starts. The node
  running at the time of the request finishes first.
- FR-004: resume makes a paused instance runnable again from the pending node. It
  does not re-run the node that finished before the pause.
- FR-005: restore fails with a `Result` failure when the node key is not in the
  definition version it refers to. The check is `HasNode` before the runner is
  built.
- FR-006: restore uses public Core API only. No reflection on private members.
- FR-007: the instance state changes only through the state machine. A transition
  that is not allowed fails with a `Result` failure.
- FR-008: when the orchestrator reports that a flow ended, the vault records
  `Completed` or `Failed` through `SaveInstanceAsync`.
- FR-009: `Run` on a restored instance whose stored state is `Paused` runs the pending node
  (P2-3, no separate mark).
- FR-010: a failed save returns a `Result` failure (P2-7).
- NFR-001: Core changes are additive where possible. Where a change is not
  additive, it is listed under API impact and allowed only in Core 2.0.0, which is
  unreleased.
- NFR-002: `FlowVault` does not select its logger by type.
- NFR-003: the Core public API changes in this spec are exactly those listed under
  API impact. A review of the public API diff confirms it.

## Acceptance criteria
- AC-001 (FR-001): Given a snapshot with id X, when the instance is restored, then
  the restored `Flow.Id` equals X and its context values equal the snapshot.
- AC-002 (FR-002): Given a snapshot whose current node is N, when the instance is
  restored and run, then the first node executed is N.
- AC-003 (FR-003): Given a running instance whose current node A is executing, when
  a pause is requested, then A completes, the next node does not start, `Run`
  returns `ExitState.Paused`, and after `SaveInstanceAsync` with `Paused` the stored
  state is `Paused`.
- AC-004 (FR-004): Given a paused instance whose pending node is B, when it is
  resumed and run, then B is the first node executed after the resume.
- AC-005 (FR-005): Given a snapshot whose node key is not in its definition
  version, when the instance is restored, then the result is a failure and no
  instance is returned.
- AC-006 (FR-007): Given a stored `Completed` instance, when `SaveInstanceAsync`
  is called with `Paused`, then the result is a failure and the stored state does not
  change.
- AC-007 (FR-008): Given a running instance, when the orchestrator saves it with
  `Failed`, then the stored state is `Failed`.
- AC-008 (FR-006): Given the restore path, when it is reviewed, then it calls only
  public members of Core. This is a documented manual check in the pull request
  (`sdd.md`, traceability). A reflection call in the restore path fails that review.
- AC-009 (FR-009): Given a restored instance whose stored state is `Paused`, when
  `Run` is called, then the pending node runs and `Run` returns its exit.
- AC-010 (FR-007): Given a stored `Paused` instance, when `Resume` is requested
  twice, then the second request fails with a `Result` failure.
- AC-011 (FR-002, FR-009): Given a snapshot whose state is `Paused`, when it is
  restored, then the stored state is `Paused` and the first `Run` executes the
  pending node.
- AC-012 (NFR-003): Given the Core public API diff for this spec, when it is
  reviewed, then it contains only the members listed under API impact.
- AC-013 (FR-010): Given a save that fails in storage, when `SaveInstanceAsync` is
  called, then it returns a `Result` failure and emits `FlowInstanceSaveFailedEvent`.
- AC-014 (FR-005): Given a snapshot whose state is `Completed` or `Failed`, when it is
  restored, then the restore returns a `Result` failure and no flow is returned.
- AC-015 (FR-003): Given a pause request set before `Run`, when `Run` is called, then
  no node is executed, `Run` returns `ExitState.Paused`, and the request stays set
  until `Resume`.
- AC-016 (NFR-002): Given a `FlowVault` built with an `ILogger<FlowVault>`, when
  `CreateInstanceAsync` runs, then the runner receives that logger and no console logger
  is created. A unit test in `FlowVaultTest` proves it.

## API impact
- Core changes (breaking, allowed in Core 2.0.0, with a release notes entry):
  1. `IFlow` gains `Pause()`, `Resume()` and `CurrentNodeKey` (`CommonNamedKey?`).
     `Pause()` and `Resume()` return `Result`; only `Resume()` can fail (see Decisions). `CurrentNodeKey` reads
     `IFlowRunner.CurrentNodeKey` (003.1). Any class that implements `IFlow` outside
     this repository must add the members.
  2. `IFlowRunner` gains `RequestPause()` and `Resume()`, both returning `Result`.
     Any class that implements `IFlowRunner` outside this repository must add the
     members. `FlowRunnerBase` implements them.
  3. The logger of `FlowRunner.Create` and of the `FlowRunnerBase` constructor
     changes from `ILogger<T>` to `ILogger` (OQ-012). Subclasses of `FlowRunnerBase`
     outside this repository must change their constructor parameter. In this
     repository, `FlowRunnerBaseFake` is one such subclass.
  4. The `FlowRunnerBase` constructor gains an optional `CommonNamedKey? startNodeKey`
     parameter. Callers are not affected. Subclasses are affected through item 3, which changes
     the logger parameter type, so they update their constructor call.
  5. `FlowRunner.Start` checks the pause request before each node. Its signature does
     not change. Its behaviour is the same unless a pause is requested.
- Core additions (non-breaking):
  - `Flow.Create(Guid id, IFlowRunner runner)`: returns `IFlow`. The starting node is
    set inside the runner. The existing `Flow.Create(IFlowRunner)` overload stays.
- Core overloads that are breaking for external callers (P2-9): because
  `CommonNamedKey` converts from `string` and `IEventBus` is a reference type, a
  literal `null` second argument becomes ambiguous. Both overloads are classified as
  breaking, with a migration hint for Core 2.0.0.
  - `Machine.CreateAsync(IMachineDefinition definition, CommonNamedKey initialState, IEventBus? eventBus = null)`:
    creates the machine in a given state. It throws `StateNotFoundException` when the
    state is not in the definition. The existing overload is unchanged.
  - The `FlowRunner.Create` overload that takes a starting node key (see above).
- Server changes (breaking, in 2.0.0 of Core and in the Server release under 1.0.0):
  - `IFlowVault.SaveInstanceAsync` takes a `FlowState`. Migration: pass the state
    explicitly.
  - `IFlowVault.PauseInstanceAsync` and `ResumeInstanceAsync` are removed. Migration:
    call `Pause()` or `Resume()` on the `IFlow` the orchestrator holds, then save the
    state.
  - `IFlowVault.RestoreInstanceAsync` is added. It is additive for `FlowVault`, but a
    breaking change for external implementers of `IFlowVault`.
- Migration hints (release notes):
  - Implementers of `IFlow` and `IFlowRunner` add the new members.
  - `FlowRunnerBase` subclasses change the logger parameter to `ILogger` and pass the
    optional start key.
  - Callers of the `Machine` and `FlowRunner` overloads with a literal `null` name the
    parameter type.
- The Server release entry is written in 003.6, under 1.0.0 (D-1).

## Decisions from the plan review
- A restored instance whose stored state is `Paused` has no pause request. `Run` runs its
  pending node (FR-009, P2-3). No separate mark is kept.
- `Flow.Create(Guid id, IFlowRunner runner)` is the factory for restore. The starting
  node is set inside the runner (P2-2).
- Saving a state equal to the stored state is a successful no-op.
- `Pause` and `RequestPause` always succeed, and a second request changes nothing. `Resume`
  fails with a `Result` failure when neither mark is set.
- A failed save returns a `Result` failure (P2-7).
- `SaveInstanceAsync` emits the existing events: `Paused`, `Resumed`, `Completed` and
  `Failed`.
- Restore does not emit `OnMachineInit` (P2-8).

## Edge cases
- A pause request while no node is running (flow waiting between nodes): the next
  node does not start, and `Run` returns `ExitState.Paused`.
- `Resume` of an instance with no pause mark set: a `Result` failure (AC-010).
- `SaveInstanceAsync` with `Paused` on a `Completed` or `Failed` instance: a `Result`
  failure (AC-006).
- A pause request after the last node has finished: `Run` returns the last node's exit,
  the flow ends as `Completed`, and the pause has no effect.
- Restore of a snapshot whose definition version is no longer published (003.4).
- Restore of a `Completed` or `Failed` snapshot: the restore returns a `Result` failure (AC-014).
- Restore of an instance whose stored state is `Paused`: `Run` runs its pending node (AC-011).
- Two threads calling `RequestPause` and `Run` at the same time: the flag is read with
  volatile semantics, so the pause takes effect before the next node starts.

## Open questions
- [x] OQ-012: Resolved. `FlowRunner` takes a non-generic `ILogger`.
- [x] OQ-014: Resolved. `Run` on a paused instance resumes it and runs the pending node
      (FR-009, AC-009).
- [x] OQ-015: Resolved. `Machine.CreateAsync` has an overload with an initial state. A
      restored instance is created in its saved state without replaying transitions.
- [x] OQ-016: Resolved. State machine events are emitted to `IEventBus`. They are the
      input for the history in 003.5.
- OQ-017: Resolved as a Result failure (P2-7). Deferred to 003.3: what the orchestrator
      does when the stored state and the in-memory flow diverge after a failed save.
      Reason: that policy depends on the storage design.
- [x] OQ-018: Resolved. Restore does not emit `OnMachineInit` (P2-8).
- [x] OQ-019: Resolved. The overloads with a literal `null` are breaking for external
      callers (P2-9).

## Changelog
- 2026-12-13: implemented in PR #49 (merged into develop as 238afb5). Every acceptance criterion maps to a test; the manual checks AC-008 and AC-012 are recorded in the pull request. Open verifications: the Server release notes entry is written in 003.6 (D-1); Core line coverage is 62.8% across all test projects, below the 80% target but up from 50.5% on develop.
- 2026-12-13: API impact completed after the implementation audit, approved by the author. `FlowRunnerBase` exposes `protected bool IsPauseRequested`, so a subclass can check the pause request before each node, as `FlowRunner.Start` does (FR-003). Non-breaking: it adds a protected member. Release notes updated.
- 2026-11-29: implementation decisions recorded during T-026. (1) Saving the stored state again writes it and emits FlowInstanceSavedEvent: the existing vault events tests require it, so "no-op" means no state change, not no write. (2) RestoreInstanceAsync emits FlowInstanceSaveFailedEvent when its store fails, for consistency with FR-010. (3) An invalid transition returns a Result failure and emits no event. Status is unchanged; the author decides whether these need a new approval.
- 2026-11-29: plan 003.2 approved by the author, with D1 removed. No started-paused mark is kept: a restored paused instance has no pause request, so `Run` runs its pending node. D2 to D5 accepted. Updated: FR-009, AC-009, the restore bullets and the decisions.
- 2026-11-29: second architect check. Decided: `Run` keeps `Task<NodeExit>`, so a finished snapshot is rejected at restore (AC-014). `Resume` clears both marks. The `FlowRunner.Create` start-key overload is breaking only. Item 4 states its real reason. `Pause` and `RequestPause` always succeed; `Resume` fails when neither mark is set. `ExitState` is an existing Core type (the reviewer reported it missing; it is in `WorkFlows/Runtimes/ExitState.cs`). A transient `Machine` is created per call. AC-016 covers the logger (NFR-002). Status is `reviewed` after this check.
- 2026-11-29: P2-7 decided as `Result` (not an exception). P2-3 decided as two separate
  marks: a pause request that `Run` honours, and a started-paused mark that the first
  `Run` clears. Review fixes applied: the `IFlow` and `IFlowRunner` return types are
  `Result`; the `FlowRunnerBase` constructor change is listed as breaking; the overloads
  are classified as breaking (P2-9); restore stores the snapshot state; restore of a
  finished snapshot is covered (AC-014); the pending node key is the exit code; the
  pause request and the started-paused mark are separate; `Machine.Id` is documented as
  unstable; the `FlowState` description is corrected; new AC-013, AC-014 and AC-015.
  Status is `reviewed`.
- 2026-11-29: the agent set this spec to `in-review` for the architect check. It was
  `approved` on disk without passing review. Earlier changelog entries that describe the
  status were written from the file state.
- 2026-11-28: `CurrentNodeKey` is added to `IFlow` as well, so the 003.1 snapshot builder
  can read the current node (decided in 003.1).

## Exceptions to the constitution
- None
