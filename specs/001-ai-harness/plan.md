---
id: 001-ai-harness
status: approved
spec: ./spec.md
---

# 001: Plan

## Approach
Documentation and configuration only. Memory lives in `CLAUDE.md` (shared) and
`CLAUDE.local.md` (personal). Procedures are skills, specialised roles are
agents, and constraints are short rule files. The SDD structure lives in
`specs/`. Phase 1 ships the minimum that delivers US-001 to US-003. Execution
agents and orchestration wait for phase 3.

## Discarded alternatives
- Single large `CLAUDE.md` with everything: discarded, it loads every session and goes stale.
- Spec writing as a subagent: discarded, spec writing needs a conversation with the author.
- Execution agents in phase 1: discarded until the flow has been tested on a real feature.
- Generic plus .NET plugin pair: discarded, a single .NET-aware plugin is enough for now.

## Affected projects and files
| Path | Change |
|---|---|
| `CLAUDE.md` | create |
| `CLAUDE.local.md` | create (personal, ignored) |
| `.gitignore` | modify: ignore `CLAUDE.local.md`, `.claude/settings.local.json` |
| `.claude/settings.json` | create |
| `.claude/rules/*.md` | create: coding-standards, testing, public-api-changes, sdd |
| `.claude/skills/*/SKILL.md` | create: spec-new, spec-plan, spec-tasks, verify |
| `.claude/agents/*.md` | create: architect, code-reviewer |
| `specs/**` | create: README, constitution, templates, `001-ai-harness` |
| `CONTRIBUTING.md` | modify: SDD workflow section, target branch `develop` |
| `.github/pull_request_template/pull_request_template.md` | modify: spec checkbox |

No file under `src/` or `test/` changes.

## API changes
None.

## Test strategy
| AC | Level | Verification |
|---|---|---|
| AC-001 to AC-009 | manual | Dry run: `spec-new` on a throwaway idea, then `spec-plan` and `spec-tasks`, then `code-reviewer` on a sample diff |
| AC-002 | manual | `git check-ignore CLAUDE.local.md` |
| AC-010 | automated | `dotnet build magnett-automation-core.sln` and `dotnet test` |

## Risks
| Risk | Likelihood | Mitigation |
|---|---|---|
| Harness content drifts from `CONTRIBUTING.md` | medium | Rules link to `CONTRIBUTING.md` for shared guidance instead of copying it |
| Over-engineering for a single maintainer | medium | Phase 1 scope; phase 3 only after measured need |
| Skill or agent frontmatter invalid | low | Dry run in AC verification |
| Agent restrictions only enforced by instructions | medium | Documented; hooks are a phase 3 decision |

## Constitution check
- 1 Public API: no public API touched.
- 2 Nullability and failures: no code touched.
- 5 Tests: AC-010 confirms the existing suite is unaffected.
- 6 Spec before code: this spec and plan were approved in planning before implementation.
- 7 Documentation: `CONTRIBUTING.md` and PR template updated; no release note needed (no public change).
- 8 Small and reversible: one feature branch, commits grouped by logical change.

## Approval
- [x] Approved by: repository maintainer, in planning session (2026-11-28)
