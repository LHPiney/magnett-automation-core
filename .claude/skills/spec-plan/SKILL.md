---
name: spec-plan
description: Draft plan.md for an approved SDD spec by exploring the codebase with the architect agent, then ask the author to approve it. Use after a spec has status approved and before writing tasks.
---

# spec-plan

Produces `specs/NNN-short-name/plan.md`. It does not write tasks.

## Preconditions
- The spec exists at `specs/NNN-short-name/spec.md` and has `status: approved`.
- If the spec is `draft`, stop and ask the author to approve it first. Do not proceed.
- If the spec has open questions, stop and list them.

## Steps

1. Read the approved `spec.md`, `specs/constitution.md` and `.claude/rules/`.
2. Launch the `architect` agent with the spec path and the list of FR/AC IDs. It returns a draft of the plan sections: approach, affected files, API changes, test strategy, risks and constitution check.
3. Review its draft against the spec. Reject any part that adds scope the spec does not state.
4. Write `specs/NNN-short-name/plan.md` from `specs/_templates/plan.md`, with `status: draft`.
5. Present to the author: the approach in three lines, the list of affected files, any API change, and the constitution check.
6. Ask for approval. On explicit approval only, set `status: approved` and tick the approval line with the author's name as given and today's date.

## Rules
- Write the plan in English.
- Every AC in the spec appears in the test strategy table.
- A breaking API change must be listed with a migration hint.
- Do not start `spec-tasks` in this skill. Stop after approval and suggest it.
