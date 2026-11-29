---
id: 003.3
parent: 003
depends-on: [003.1, 003.2]
status: draft            # draft | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.3: Repository contract and persistence

## Problem
`IFlowRepository` stores live `IFlow` objects, writes state and flow in two
separate calls, and returns all flows in a state with no paging. A database
implementation cannot be added safely with this contract (see parent 003, gaps
1, 7, 9 and 10).

## Scope
- Repository contract that stores snapshots (from 003.1), not live objects.
- Atomic save of snapshot and state.
- Query by state with paging.
- Keep `InMemoryFlowRepository` as the test implementation.
- Remove the concrete repository from the `FlowVault` construction path, if
  OQ-010 is answered that way.

## Out of scope
- Concrete database implementation (separate spec).
- Multi-tenancy.

## Requirements
- FR-001 (from parent): vault works through repository contracts only.
- FR-002: save of an instance and its state is one operation.
- FR-003: listing by state supports paging.

## Acceptance criteria
- AC-001 (FR-002): Given a saved instance, when a reader queries its state during
  an update, then it sees either the old state with the old data or the new state
  with the new data, never a mix. (to be detailed)
- AC-002 (FR-001): Given a vault built with a test repository other than the
  in-memory one, when an instance is created, saved and loaded, then the result
  equals the in-memory behaviour. (to be detailed)

## API impact
- Breaking: yes, likely. `IFlowRepository` method set changes. To be confirmed.
- Affected types: `IFlowRepository`, `InMemoryFlowRepository`, `FlowVault`.

## Edge cases
- Save of an instance whose id is not stored.
- Two saves of the same instance at the same time.

## Open questions
- [ ] OQ-007: Split `IFlowRepository` into a definition repository and an instance
      repository?
- [ ] OQ-010: Keep `FlowVault.Create` with `InMemoryFlowRepository` as a test
      convenience, or remove it from the public API?
- [ ] Paging: offset or cursor? Ordering by what?

## Exceptions to the constitution
- None
