# Spec-Driven Development

Scope: any work that changes code, tests, docs or configuration in this repository.

## Gates
1. No implementation starts until the feature has an approved `spec.md` and an approved `plan.md` under `specs/NNN-name/`.
2. A spec with open questions is not approved. Resolve each question or record it as deferred with a reason.
3. A plan is approved by a human. Do not mark a plan `approved` on the author's behalf.
4. Tasks in `tasks.md` are derived from the approved plan. If the plan turns out to be wrong, stop and update the plan for approval. Do not silently diverge.

## Exemptions
- Trivial changes are exempt: typos, comment fixes, formatting, one-line bug fixes that change no public behaviour.
- The pull request states the exemption explicitly.

## Traceability
- Every task names the requirement (`FR-`/`NFR-`) and acceptance criteria (`AC-`) it covers.
- Every acceptance criterion maps to a test or to a documented manual check.
- The pull request references the spec folder.

## Editing approved documents
- Do not edit an approved `spec.md` or `plan.md` to track progress. Progress goes in `tasks.md`.
- A change of scope or design after approval needs a new approval. Record it in the spec or plan with a dated note.

## Specs are English
- Specs, plans and tasks are written in English, even when the discussion happened in another language.
