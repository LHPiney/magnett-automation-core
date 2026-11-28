---
id: 001-ai-harness
plan: ./plan.md
---

# 001: Tasks

This is a documentation and configuration feature, so the test-first rule is
applied as acceptance checks rather than unit tests. Each task states how it is verified.

## T-001: Ignore personal harness files
- Covers: FR-002, AC-002
- Depends on: none
- Files: `.gitignore`, `CLAUDE.local.md`
- Executor: main
- Done when: `git check-ignore CLAUDE.local.md .claude/settings.local.json` lists both.
- [x] Done

## T-002: Constitution, specs README and templates
- Covers: FR-004, FR-005
- Depends on: none
- Files: `specs/constitution.md`, `specs/README.md`, `specs/_templates/*.md`
- Executor: main
- Done when: the three templates parse as Markdown with valid front matter.
- [x] Done

## T-003: Project memory
- Covers: FR-001, AC-001
- Depends on: T-002
- Files: `CLAUDE.md`
- Executor: main
- Done when: a new session reports the build and test commands from `CLAUDE.md` without reading `CONTRIBUTING.md`.
- [x] Done

## T-004: Rules
- Covers: FR-003, AC-003
- Depends on: T-003
- Files: `.claude/rules/coding-standards.md`, `testing.md`, `public-api-changes.md`, `sdd.md`, `.claude/settings.json`
- Executor: main
- Done when: each rule file states its scope and does not duplicate `CONTRIBUTING.md`.
- [x] Done

## T-005: Skills spec-new, spec-plan, spec-tasks
- Covers: FR-006, FR-007, FR-008, AC-004, AC-005, AC-006
- Depends on: T-002, T-004
- Files: `.claude/skills/spec-new/SKILL.md`, `spec-plan/SKILL.md`, `spec-tasks/SKILL.md`
- Executor: main
- Done when: the dry run in T-009 produces a spec, plan and tasks that pass the acceptance criteria.
- [x] Done

## T-006: Skill verify
- Covers: FR-009, AC-007
- Depends on: T-004
- Files: `.claude/skills/verify/SKILL.md`
- Executor: main
- Done when: it reports the exact commands and results, and reports a missing SDK instead of failing silently.
- [x] Done

## T-007: Agents architect and code-reviewer
- Covers: FR-010, AC-008, NFR-003
- Depends on: T-004
- Files: `.claude/agents/architect.md`, `.claude/agents/code-reviewer.md`
- Executor: main
- Done when: both agents declare read-only tools and contain no project-specific names.
- [x] Done

## T-008: Contributor documentation
- Covers: FR-011, AC-009
- Depends on: T-005
- Files: `CONTRIBUTING.md`, `.github/pull_request_template/pull_request_template.md`
- Executor: main
- Done when: the workflow section links to `specs/README.md` and the PR template has a spec checkbox.
- [x] Done

## Final tasks
- [ ] T-009: Dry run of the workflow on a throwaway idea; record friction in this file.
- [ ] T-010: `verify` passes; `dotnet build` and `dotnet test` unchanged from `develop` (AC-010).
- [ ] T-011: Commit by logical group with conventional messages; open PR to `develop`.
