---
name: spec-new
description: Create a new numbered SDD spec folder with spec.md from the template, after a short conversation with the author to fill in the problem, scope and size. Use when starting any non-trivial feature or change in this repository.
---

# spec-new

Creates `specs/NNN-short-name/spec.md`. It does not write a plan or tasks.

## Steps

1. Read `specs/README.md` and `specs/constitution.md`.
2. Determine the next number: the highest existing `specs/NNN-*` folder plus one, zero-padded to three digits. Never reuse a number.
3. Ask the author, in one message, for anything missing: the problem, who is affected, and whether the change touches public API, crosses modules or is breaking.
4. Propose `size` using the rule in `specs/README.md`. The author confirms.
5. Copy `specs/_templates/spec.md` to `specs/NNN-short-name/spec.md`.
6. Fill in: front matter (`id`, `size`, `status: draft`), Problem, Scope, Out of scope, and the requirements the author described. Assign `FR-` and `AC-` IDs in order.
7. For `size: small`, remove the sections that do not apply. For `size: standard`, keep all sections and list open questions.
8. Show the author the file path and the open questions. Stop there. Do not run `spec-plan` unless asked.

## Rules
- Write the spec in English, even when the conversation is in Spanish.
- Leave `status: draft`. Approval is a human decision.
- Do not invent requirements. Anything the author did not state becomes an open question.
- Branch name is `feature/NNN-short-name` from `develop`. Create it only when the author asks.
