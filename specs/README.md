# Specs

Spec-Driven Development (SDD) for this repository. Every non-trivial change is
described in a spec before any code is written.

## Layout

```
specs/                         committed
  README.md                    this file
  constitution.md              non-negotiable principles
  _templates/                  spec.md, plan.md, tasks.md templates
  NNN-short-name/
    spec.md                    what and why; versioned, the contract for the feature

.specs-work/                   local only, git-ignored
  NNN-short-name/
    plan.md                    how (design, files, risks); working document
    tasks.md                   ordered, test-first checklist; working document
```

Only `spec.md` is committed. `plan.md` and `tasks.md` are working files for the
author. They exist on the author's machine so the work can be resumed, and they
are never pushed. Decisions that matter to the project go into the spec.

Numbers are sequential and never reused. `001-ai-harness` is the first spec.

## Lifecycle

1. **Spec** (`spec-new`): write `spec.md`. Status `draft`, then `approved` after human review.
2. **Plan** (`spec-plan`): draft `.specs-work/NNN-short-name/plan.md` from the approved spec, check the constitution. Approval is given in the conversation, and the spec records any decision that changes it.
3. **Tasks** (`spec-tasks`): write `.specs-work/NNN-short-name/tasks.md`, each task test-first and linked to FR/AC IDs.
4. **Implement**: work on `feature/NNN-short-name` from `develop`. Tick tasks in the local file. Run `verify` before opening the pull request.
5. **Close**: the pull request references the spec. Set `status: implemented` and record open verifications in the spec's Changelog.

## Changes after approval

Record every change to an approved spec in its `Changelog` section, with the date
and the reason. Use the same spec when the goal is the same. Create a new spec
(next number, `supersedes: NNN` in its front matter) when the goal changes.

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
- Do not commit `plan.md` or `tasks.md`. They live in `.specs-work/`, which is git-ignored.
- Do not edit an approved spec to track progress. Progress belongs in the local `tasks.md`.
