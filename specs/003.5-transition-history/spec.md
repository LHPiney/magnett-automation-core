---
id: 003.5
parent: 003
depends-on: [003.2, 003.3]
status: draft            # draft | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.5: Transition history

## Problem
Only the current state of an instance is kept. Transitions are emitted as
events, but nothing stores them. A SaaS back end needs the history of one
instance (see parent 003, gap 5).

## Scope
- Decide whether the Server stores a history of state transitions.
- If yes: the model of a transition record and how it is written with the
  state change (see 003.3, atomicity).

## Out of scope
- Event bus delivery to external systems.
- Reporting or dashboards.

## Requirements
- FR-001 (pending OQ-005): the Server records each state transition of an
  instance, with time and previous and new state.

## Acceptance criteria
- AC-001 (FR-001): Given an instance is paused and then resumed, when its history
  is read, then it shows Running, Paused, Running in order. (to be detailed,
  only if FR-001 is accepted)

## API impact
- Breaking: no existing API for history. Would be a new surface.

## Edge cases
- A transition whose state write fails must not leave a history record.
- Transitions to the same state.

## Open questions
- [x] OQ-005: Answered at storage level by 003.3 DEC-12: the repository stores
      append-only transitions, written atomically with each record. 003.5 keeps
      the read model and the vault API.
- [x] Append-only table of transitions, or a snapshot per transition? Append-only
      transitions (003.3 DEC-12); purge keeps them (003.3 FR-014).

## Exceptions to the constitution
- None
