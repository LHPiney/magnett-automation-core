---
name: spec-tasks
description: Derive tasks.md from an approved SDD plan as an ordered, test-first checklist where every task names the requirements it covers, its dependencies, its files and a verifiable done criterion. Use after plan.md has status approved.
---

# spec-tasks

Produces `.specs-work/NNN-short-name/tasks.md`, a local working file that is git-ignored and never committed.

## Preconditions
- `plan.md` exists with `status: approved`. If not, stop and suggest `spec-plan`.

## Steps

1. Read `spec.md`, `plan.md` and `specs/_templates/tasks.md`.
2. Turn each affected file and each test strategy row into tasks. Order them so that tests come before the implementation they prove.
3. For each task, fill:
   - `Covers`: FR and AC IDs.
   - `Depends on`: task IDs, or `none`.
   - `Files`: exact paths, creating or modifying.
   - `Executor`: `main` for this phase. Every task is `main` until phase 3 is in place.
   - `Test`: the exact test name, following `.claude/rules/testing.md`.
   - `Done when`: a check someone can run, such as a test passing or a command succeeding.
4. Keep each task small enough to finish in one commit.
5. Append the final tasks: docs (T-900 style), release notes when the change is public, and `verify`.
6. Confirm that every AC in the spec is covered by at least one task. List any gaps and fix them before writing the file.
7. Write `.specs-work/NNN-short-name/tasks.md` and report the task count and any gaps.

## Rules
- Write tasks in English.
- Do not edit `plan.md` or `spec.md`. If the plan is wrong, stop and report it.
- Task IDs are `T-001`, `T-002` and so on, never reused.
