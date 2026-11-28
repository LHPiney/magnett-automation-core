---
id: 002-ci-develop-flow
plan: ./plan.md
---

# 002: Tasks

These tasks change CI configuration, not library code. The test-first rule is
applied as checks that run before the push (YAML lint, static searches) and
checks that run on GitHub after the push. Each task says which applies.

## T-001: Remove Azure pipeline
- Covers: FR-005, AC-007
- Depends on: none
- Files: `azure-pipelines.yml`
- Executor: main
- Done when: `git ls-files azure-pipelines.yml` returns nothing.
- [x] Done

## T-002: Rework build-and-analyze triggers, concurrency and Sonar gate
- Covers: FR-001, FR-003, FR-006, AC-001, AC-002, AC-008
- Depends on: none
- Files: `.github/workflows/build-and-analyze.yml`
- Executor: main
- Done when: triggers are `push` and `pull_request` on `[develop, main]`; the concurrency group is keyed on the PR head SHA or the commit SHA with `cancel-in-progress: true`; JDK, cache, begin and end steps carry the Sonar gate from the plan; `actionlint` reports no errors.
- [x] Done

## T-003: Fix coverage exit code, token handling and cache path
- Covers: FR-002, FR-003, AC-003, AC-004
- Depends on: T-002
- Files: `.github/workflows/build-and-analyze.yml`
- Executor: main
- Done when: the Sonar token is passed through `env:` and `sonar.token`, not interpolated into the script; the cache path is `~/.sonar/cache`; no `continue-on-error` is added. The coverage exit-code change from the plan was dropped: the flag does not exist in dotnet-coverage 18.12.0, and AC-003 is verified in T-903.
- [x] Done

## T-004: Upgrade action versions in build-and-analyze
- Covers: FR-002, NFR-001
- Depends on: T-003
- Files: `.github/workflows/build-and-analyze.yml`
- Executor: main
- Done when: each action is pinned to its current major version; inputs are checked against each action's README for breaking changes; `actionlint` reports no errors.
- [x] Done

## T-005: Rework Pages triggers and deploy gate
- Covers: FR-004, AC-005, AC-006
- Depends on: none
- Files: `.github/workflows/github-pages.yml`
- Executor: main
- Done when: triggers are `push` and `pull_request` on `[develop, main]`; the deploy job has `if: github.event_name == 'push' && github.ref == 'refs/heads/main'`; action versions are current; `actionlint` reports no errors.
- [x] Done

## T-006: Confirm release workflow is unchanged
- Covers: FR-007, AC-009
- Depends on: T-002, T-005
- Files: none modified
- Executor: main
- Done when: `git diff develop -- .github/workflows/release-and-publish.yml` is empty.
- [x] Done

## Final tasks
- [ ] T-900: `actionlint` run on all workflows before the push, output recorded in the PR.
- [ ] T-901: Push branch; check AC-001 (run on `develop` push) and AC-004 (Sonar step log) in the Actions run.
- [ ] T-902: Open PR to `develop`; check AC-002 and AC-005 (deploy skipped on PR).
- [ ] T-903: Throwaway failing test on a scratch branch to confirm AC-003. Requires explicit approval before it runs.
- [ ] T-904: After the next release merge to `main`, check AC-006 (deploy runs) and AC-008 (one run per SHA).
