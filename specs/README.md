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

### Parent and child specs

A large change can be split into child specs. A child takes the parent's number
followed by a dot and a sequence number: `003.1-serialization`, `003.2-instance-model`.
The parent keeps its own folder and number (`003-server-v1-foundation`).

- The child's front matter has `parent: 003` and `depends-on: [003.1]` (empty
  list when none).
- The parent holds the analysis, the map of changes, the decisions shared by
  every child and an index of its children. It is not implemented directly.
- Each child is approved and implemented on its own. Its plan, tasks and branch
  are separate.
- A cross-cutting decision is recorded in the parent and referenced from the
  children.

## Lifecycle

1. **Spec** (`spec-new`): write `spec.md`. Status `draft`.
2. **Review**: the agent sets `status: in-review` and launches the `architect` on the spec. When it finishes, the status is `reviewed`. If the review leaves open questions, the agent sets `status: draft` and lists the new questions in the spec. Otherwise the status stays `reviewed`.
3. **Approval**: only the author sets `status: approved`, from `reviewed`. The author never sets `in-review`, and the agent never sets `approved`.
4. **Plan** (`spec-plan`): draft `.specs-work/NNN-short-name/plan.md` from the approved spec, check the constitution. Approval is given in the conversation, and the spec records any decision that changes it.
5. **Tasks** (`spec-tasks`): write `.specs-work/NNN-short-name/tasks.md`, each task test-first and linked to FR/AC IDs.
6. **Implement**: work on `feature/NNN-short-name` from `develop`. Tick tasks in the local file. Run `verify` before opening the pull request.
7. **Close**: the pull request references the spec. Close the spec in the same pull request, as its last commit, once the review is finished and before the merge: set `status: implemented`, update the status in the parent's index for a child spec, and record open verifications in the spec's Changelog. If the review then asks for more changes, the spec stays `implemented` only if they are within its scope; otherwise move it back to `approved`. Do not open a separate pull request to close a spec.
8. **Close the parent**: the pull request of the last child spec also closes its parent: status `implemented`, a Changelog entry and the deferred items written down.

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
