---
id: 003
status: implemented      # draft | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003: Magnett.Automation.Server v1 foundation (parent)

## Problem
`Magnett.Automation.Server` is the intended back-end base for a future SaaS that
runs workflows, keeps their history and manages their definitions. Today it has
a `FlowVault` that stores definitions and instances, an `IFlowRepository` with
only an in-memory implementation used as a test double, and a `FlowState`
enumeration. Instances are kept as live `IFlow` objects, and the Core
serialization pieces are not used by Server. The package is at `0.1.0`.

This spec is the parent. It holds the analysis of the current code, the map of
changes, the decisions that affect every part, and the index of child specs.
The detail of each change lives in its child spec. Child specs are approved one
at a time.

## Current state analysis

### What exists
- `IFlowVault` / `FlowVault` (`src/Magnett.Automation.Server/IFlowVault.cs`,
  `Implementations/FlowVault.cs`): definitions are published and read through
  `IFlowDefinitionRegistry` from Core. Instances are created with `FlowRunner`
  and `Flow` from Core, saved through `IFlowRepository`, and paused or resumed
  by changing a stored `FlowState`.
- `IFlowRepository` (`Repositories/IFlowRepository.cs`) with one implementation,
  `InMemoryFlowRepository`, backed by two `ConcurrentDictionary` instances.
- `FlowState` (`FlowState.cs`): `Running`, `Paused`, `Completed`, `Failed`. Only
  `Running` and `Paused` are set by the code.
- Thirteen flow events in `Events/`, emitted through `IEventBus`. 003.6 adds a
  purge event, so the Server has fourteen.
- Unit tests for `FlowState`, `InMemoryFlowRepository` and vault events.

### Gaps found in the code
1. Instances are not persisted as data. The repository stores the live `IFlow`.
   The Core snapshot classes that could represent it are unused. (003.1, 003.2)
2. Instance identity is not controllable. `Flow.Id` is `Guid.NewGuid()` in Core
   (`WorkFlows/Runtimes/Implementations/Flow.cs`). (003.2)
3. Pause and resume only update the stored state. `FlowRunner` is not stopped
   or restarted. (003.2)
4. `SaveInstanceAsync` writes the same object reference already stored, so
   context changes are only visible in memory. (003.2, 003.3)
5. There is no history. Transitions are emitted as events and nothing stores
   them. (003.5)
6. The Server does not record which definition version an instance runs.
   (003.4)
7. `IFlowRepository` is weak: `GetByStateAsync` has no paging or filter, and
   `UpdateStateAsync` and `SaveAsync` are separate calls. (003.3)
8. `CreateInstanceAsync` checks whether the logger is `ILogger<FlowRunner>` and
   creates a console logger otherwise. (003.2)
9. `FlowVault` has two static `Create` methods; one hard-codes
   `InMemoryFlowRepository`. (003.3, 003.6)
10. `SaveAsync` and `UpdateStateAsync` update two dictionaries separately, so
    readers can see inconsistent state. (003.3)
11. Versioning: Server is `0.1.0` in its `.csproj`; Core is `2.0.0` and
    unreleased. The Server has no `RELEASE-NOTES.MD` entry. (003.6, decision D-1)

### Core classes involved
- `Context`, `IFlow`, `Flow`, `FlowRunner`: restore and execution control.
  (003.2)
- `ContextSnapshot`, `ContextFieldSnapshot`, `FlowStateSerialization`,
  `IFlowCodec`, `JsonFlowCodec`, `FlowCodecFactory`: persisted format. Tested
  in Core (`ContextSerializationTest`), not used by Server. (003.1)
- `IFlowDefinitionRegistry` and its loaders and cache: Server depends on its
  contract. (003.4)

## Map of changes

| Child spec | Scope | Depends on |
|---|---|---|
| 003.1-serialization | Persisted format of an instance snapshot and codec choice | none |
| 003.2-instance-model | Restore with same id and context; pause and resume that control execution; logger injection | 003.1 |
| 003.3-repository-persistence | `IFlowInstanceRepository` contract: encrypted records, optimistic concurrency, paging, purge, persistence-neutral | 003.1, 003.2 |
| 003.4-definitions-versioning | Definition repository in Core (memory and JSON files) replacing the registry; an instance runs the version it was created with | 003.3 |
| 003.5-transition-history | History model of state transitions | 003.2, 003.3 |
| 003.6-events-public-api | Event set kept for v1; v1 public surface; release and versioning | 003.2 to 003.5 |

## Decisions shared by every child spec
- D-1: The Server's target version for this work is `1.0.0`. Decided by the
  maintainer on 2026-11-28. The version bump in `PackageVersion` and
  `AssemblyVersion` happens at release, not in a feature branch
  (`.claude/rules/public-api-changes.md`). Owned by 003.6, which records the
  release entry.
- D-2: Core changes are listed in the child spec that needs them. A change
  shared by two children is owned by the earlier one in the table. Any Core
  change is classified as breaking or non-breaking in that child spec, following
  `.claude/rules/public-api-changes.md`.
- D-3: Definitions stay free of runtime dependencies (constitution section 3).
- D-4: Nothing is implemented from this parent. Each child has its own plan,
  tasks and implementation branch.
- D-5: The snapshot is plain. Encryption happens in the storage layer, with a key
  from the host through `IKeyProvider` (003.1, 003.3).
- D-6: Orchestration is outside the Server. The vault stores and restores
  instances and never runs or reaches a running flow (003.2).
- D-7: Instance state transitions use Core's state machine (003.2).
- D-8: Every new public type and member has an XML doc comment. CS1591 is a
  warning, and the backlog is a separate spec.
- D-9: The persistence children treat every node the same. An instance is
  stored as its definition reference (key and version), the node where it
  stopped and its context, as the 003.1 snapshot already does. No child spec
  adds cases for a particular kind of node. Decided by the maintainer on
  2026-12-13.

## Requirements (parent level)
- FR-001: A flow instance can be stored as data and restored later with the same
  id, context values and state. Detail in 003.1 and 003.2.
- FR-002: The vault stores definitions and instances through repository
  contracts, so a persistence technology can be added without changing the
  vault. Detail in 003.3.
- NFR-001: The Server builds for net8.0, net9.0, net10.0 and net11.0, and tests
  run on net10.0 and net11.0.
- NFR-002: Definitions keep no runtime dependency (D-3).

## Index of child specs

| Id | Folder | Status |
|---|---|---|
| 003.1 | `specs/003.1-serialization` | implemented |
| 003.2 | `specs/003.2-instance-model` | implemented |
| 003.3 | `specs/003.3-repository-persistence` | implemented |
| 003.4 | `specs/003.4-definitions-versioning` | implemented |
| 003.5 | `specs/003.5-transition-history` | implemented |
| 003.6 | `specs/003.6-events-public-api` | implemented |

## Open questions (parent)
- [x] D-1: Resolved, `1.0.0` (see Decisions). Core's `2.0.0` exception is not
      needed for the Server.

Questions that belong to one child are listed in that child's spec.

## Exceptions to the constitution
- None

## Deferred items
Not part of the v1 foundation. Each one is tracked outside this spec.
- Flow output: context fields that a definition declares as the result of a
  flow. Spec `004-flow-output` (in progress).
- Sub-flows: their own future spec.
- The CS1591 missing XML doc backlog, a separate spec (D-8).
- Reorganizing the Core folder layout: needs its own spec
  (`.claude/rules/folder-layout.md`).
- The Server `1.0.0` release (D-1): waits until a SaaS or SaaS skeleton exists.
  The Server stays at `0.1.0` until then, so gap 11 is not closed by a version
  bump.

## Changelog
- 2027-01-02: status set to `implemented`: children 003.1 to 003.6 are all
  `implemented`. The parent was closed directly, without passing through
  `approved`, because it is an index and is never implemented on its own (D-4).
  Deferred items written down.
