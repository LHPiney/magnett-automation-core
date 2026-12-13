---
id: 003.6
parent: 003
depends-on: [003.2, 003.3, 003.4, 003.5]
status: draft            # draft | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.6: Events, v1 public API and release

## Problem
The Server exposes fourteen flow events, `IFlowVault`, `FlowVault` and two
static `Create` methods. The v1 public surface, its release notes and its
version are not decided (see parent 003, gap 11, decision D-1).

## Scope
- Decide which flow events stay in v1.
- Decide the v1 public surface: `IFlowVault`, `FlowVault`, `FlowState`, and the
  repository contract as defined by 003.3.
- Decide the version (D-1) and write the release notes entry in
  `RELEASE-NOTES.MD` and `PackageReleaseNotes` when this work is implemented.

## Out of scope
- Changes internal to the children (owned by 003.1 to 003.5).

## Requirements
- FR-001: every public change of the Server has a classification and an XML doc
  comment (`.claude/rules/public-api-changes.md`).
- FR-002: the release entry lists all breaking changes with a migration hint.

## Acceptance criteria
- AC-001 (FR-001): Given the v1 public surface, when a public member is listed
  here, then it has a classification and a migration hint if breaking. (to be
  detailed)

## API impact
- Breaking: depends on the children. This child owns the final list.

## Edge cases
- Events that no longer have a producer.

## Open questions
- [x] D-1 (from parent): resolved as `1.0.0`. The release entry goes under
      `1.0.0` in `RELEASE-NOTES.MD` and `PackageReleaseNotes`.
- [ ] OQ-008: Keep all fourteen events for v1, or reduce them to those a history
      needs?
- [ ] OQ-011: Which Core classes change, and which of those changes need a
      `RELEASE-NOTES.MD` entry?
- [ ] Purge event: 003.3 purges finished instances without an event. Decide the
      purge event (constitution section 4).

- [ ] Packaging: `src/Magnett.Automation.Server/Magnett.Automation.Server.csproj`
      references `..\..\RELEASE-NOTES.md`, but the file is `RELEASE-NOTES.MD`. Packing
      may fail on case-sensitive file systems. Fix it in this spec.

## Exceptions to the constitution
- None
