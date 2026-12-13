---
id: NNN-short-name       # child specs use NNN.n (see specs/README.md)
parent: none             # NNN of the parent spec, or none
depends-on: []           # child ids this spec needs, e.g. [003.1]
status: draft            # draft | in-review | reviewed | approved | implemented (see specs/README.md)
size: small              # small | standard (see specs/README.md)
---

# NNN: Title

## Problem
Why this change exists, who is affected and what happens today. 2 to 5 lines.

## Scope
What this spec covers.

## Out of scope
What this spec explicitly does not cover.

## User stories
<!-- standard only. Format: As a <role>, I want <capability>, so that <benefit>. -->
- US-001 (priority: P1): ...

## Requirements
- FR-001: ...
- NFR-001: ...

## Acceptance criteria
<!-- Each AC references the requirement it verifies. -->
- AC-001 (FR-001):
  - Given ...
  - When ...
  - Then ...

## API impact
<!-- Required when public API changes. Delete the section otherwise. -->
- Breaking: yes | no
- Affected types and members:
- Migration hint:

## Edge cases
<!-- standard only. -->
- ...

## Open questions
<!-- standard only. Blocks approval until resolved or explicitly deferred. -->
- [ ] ...

## Exceptions to the constitution
<!-- Delete the section unless a principle is knowingly violated. -->
- None
