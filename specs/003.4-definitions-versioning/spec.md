---
id: 003.4
parent: 003
depends-on: [003.3]
status: draft            # draft | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.4: Definitions and versioning of instances

## Problem
An instance does not record which definition key and version it runs. The
Server reads definitions from Core's `IFlowDefinitionRegistry` and does not
store them (see parent 003, gap 6).

## Scope
- Instance stores definition key and version (FR-005 from the parent, pending).
- Decide whether the Server stores definitions or reads them from the registry.
- Behaviour when a stored version is no longer available.

## Out of scope
- Definition validation and loaders in Core (unchanged unless required here).

## Requirements
- FR-001: a stored instance records its definition key and version.
- FR-002: a restored instance uses the definition version it was created with.

## Acceptance criteria
- AC-001 (FR-001): Given an instance created from version N, when it is stored
  and loaded, then it reports definition key and version N. (to be detailed)
- AC-002 (FR-002): Given a newer version N+1 is published, when an instance on N
  is restored, then it still runs N. (to be detailed)

## API impact
- Breaking: to be decided.
- Affected types: `IFlowVault`, `FlowVault`, `IFlowDefinitionRegistry` usage.

## Edge cases
- Stored version missing from the registry.
- Definition published again with the same version number.

## Open questions
- [ ] OQ-002: Should the Server store definitions itself, or keep reading them
      from the Core registry?
- [ ] Missing version on restore: fail with a Result, or keep a fallback?

## Exceptions to the constitution
- None
