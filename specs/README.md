# Specs

Spec-Driven Development (SDD) for this repository. Every non-trivial change is
described in a spec before any code is written.

## Layout

```
specs/
  README.md            this file
  constitution.md      non-negotiable principles
  _templates/          spec.md, plan.md, tasks.md templates
  NNN-short-name/      one folder per feature
    spec.md            what and why (requirements, acceptance criteria)
    plan.md            how (design, files, risks); approved before tasks
    tasks.md           ordered, test-first checklist; changes during implementation
```

Numbers are sequential and never reused. `001-ai-harness` is the first spec.

## Lifecycle

1. **Spec** (`spec-new`): write `spec.md`. Status `draft`, then `approved` after human review.
2. **Plan** (`spec-plan`): draft `plan.md` from the approved spec, check the constitution. Status `approved` after human review.
3. **Tasks** (`spec-tasks`): break the approved plan into `tasks.md`, each task test-first and linked to FR/AC IDs.
4. **Implement**: work on `feature/NNN-short-name` from `develop`. Tick tasks as they are completed. Run `verify` before opening the pull request.
5. **Close**: the pull request references the spec. Set `status: implemented`.

## Size

- `size: small`: a change that touches no public API, stays in one module and is not breaking.
  Only the required sections are needed.
- `size: standard`: anything that changes public API, crosses modules or is breaking.
  All sections are needed, including user stories and open questions.

The author chooses the size. The agent proposes one and the author confirms.

## Identifiers

- Requirements: `FR-001` (functional), `NFR-001` (non-functional).
- Acceptance criteria: `AC-001`, each referencing the requirement it verifies.
- Tasks: `T-001`, each referencing the ACs it covers.
- Tests reference the AC they prove in their name or in a comment.

## Rules

- A spec with unresolved open questions cannot be approved.
- Specs and plans are written in English.
- Do not edit an approved plan to track progress. Progress belongs in `tasks.md`.
