---
id: 001-ai-harness
status: implemented
size: standard
---

# 001: AI harness and SDD workflow

## Problem
Development assistance with AI agents has no persistent project context, no
shared procedures and no defined workflow. Each session re-derives conventions,
and features start without an agreed specification.

## Scope
- Project memory (`CLAUDE.md`) and personal memory (`CLAUDE.local.md`, not committed).
- Shared rules under `.claude/rules/`.
- Spec-Driven Development structure under `specs/`: constitution, templates and this spec.
- Phase 1 skills: `spec-new`, `spec-plan`, `spec-tasks`, `verify`.
- Phase 1 agents: `architect`, `code-reviewer`.
- Contributor documentation: `CONTRIBUTING.md` and the pull request template.

## Out of scope
- Execution agents (`coder`, `test-engineer`), the `spec-implement` orchestrator
  and guardrail hooks. Deferred to phase 3, after the flow is tested on a real feature.
- CI changes to build `develop` branches. Spec `002-ci-develop-flow`.
- Unifying release notes into a single source. Spec `003`.
- Extraction into a public plugin.

## User stories
- US-001 (priority: P1): As a maintainer, I want the agent to know the project
  conventions without re-explaining them, so that every session starts consistent.
- US-002 (priority: P1): As a maintainer, I want non-trivial changes to be
  specified and approved before implementation, so that scope is agreed first.
- US-003 (priority: P2): As a contributor, I want a documented workflow, so that
  I can follow the same process with or without AI assistance.

## Requirements
- FR-001: The repository provides `CLAUDE.md` with layout, commands, workflow and known pitfalls.
- FR-002: `CLAUDE.local.md` holds personal preferences and is ignored by git.
- FR-003: `.claude/rules/` provides coding, testing, public-API and SDD rules.
- FR-004: `specs/constitution.md` states eight verifiable principles.
- FR-005: `specs/_templates/` provides spec, plan and tasks templates.
- FR-006: Skill `spec-new` creates a numbered spec folder from the template.
- FR-007: Skill `spec-plan` drafts `plan.md` using the `architect` agent and requires approval.
- FR-008: Skill `spec-tasks` derives `tasks.md` test-first from an approved plan.
- FR-009: Skill `verify` runs build, tests and nullable checks and reports results.
- FR-010: Agent `code-reviewer` reviews a diff against the spec, the constitution and the rules, and is read-only.
- FR-011: `CONTRIBUTING.md` and the pull request template reference the SDD workflow.
- NFR-001: The harness contains no secrets and no personal data.
- NFR-002: All repository content is in English.
- NFR-003: Generic skills and agents contain no project-specific names, so they can be extracted later.
- NFR-004: Building and testing the library is unaffected (no code changes).

## Acceptance criteria
- AC-001 (FR-001): Given a new session, when the agent starts, then `CLAUDE.md` is loaded and lists the build and test commands.
- AC-002 (FR-002): Given `CLAUDE.local.md` exists, when `git status` runs, then the file is not listed.
- AC-003 (FR-003): Given the rules directory, when a file is read, then each rule file states its scope and the rules are not duplicated from `CONTRIBUTING.md`.
- AC-004 (FR-006): Given a feature name, when `spec-new` runs, then `specs/NNN-name/spec.md` is created with the next free number and front matter.
- AC-005 (FR-007): Given an approved spec, when `spec-plan` runs, then `plan.md` exists with a constitution check and is not treated as approved until the user confirms.
- AC-006 (FR-008): Given an approved plan, when `spec-tasks` runs, then every task lists covered FR/AC IDs and a test name before its implementation step.
- AC-007 (FR-009): Given a clean branch, when `verify` runs, then build and test results are reported with the exact commands used.
- AC-008 (FR-010): Given a diff, when `code-reviewer` runs, then it reports findings without editing files.
- AC-009 (FR-011): Given `CONTRIBUTING.md`, when a contributor reads the workflow section, then it links to `specs/README.md` and the pull request template contains a spec checkbox.
- AC-010 (NFR-004): Given the phase 1 change, when `dotnet build` and `dotnet test` run, then results are unchanged from `develop`.

## Edge cases
- A spec number collision when two branches create specs in parallel: resolved at merge by renumbering before approval.
- `spec-plan` run on a spec still in `draft`: must refuse and ask for approval first.
- `verify` run with no `dotnet` SDK installed: must report the missing prerequisite, not fail silently.

## Open questions
- None. Decisions are recorded in the approved harness plan.

## Exceptions to the constitution
- None

## Changelog
- 2026-12-13, implemented: merged into `develop` in #45. T-009 is superseded: the workflow has been used for real on 002, 003.1 and 003.2 instead of a throwaway idea. T-010 is verified: `verify` passes on net10.0 and net11.0. AC-009 fix: the pull request template moved from `.github/pull_request_template/pull_request_template.md` to `.github/pull_request_template.md`, because GitHub fills in a template automatically only from that path. `CONTRIBUTING.md` links to the new path.
- 2026-11-28, approved: plan approved during planning; scope and decisions as recorded in the approved plan.
- 2026-11-28, process change: `plan.md` and `tasks.md` moved out of the repository to the local, git-ignored `.specs-work/001-ai-harness/`. Only `spec.md` is committed from now on. The SDD rules, `specs/README.md` and the `spec-plan` and `spec-tasks` skills were updated to match.
- Open verifications: T-009 (dry run of the workflow on a throwaway idea) and T-010 (net10.0 tests, which need the .NET 10 runtime). Closed on 2026-12-13; see the `implemented` entry above.
