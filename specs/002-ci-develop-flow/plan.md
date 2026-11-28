---
id: 002-ci-develop-flow
status: approved
spec: ./spec.md
---

# 002: Plan

## Approach
Keep the single build job in `build-and-analyze.yml` and extend its triggers to `develop` and `main`. Gate only the SonarCloud steps (JDK, cache, begin, end) so they run on pushes and on same-repository pull requests targeting `develop`. Fork pull requests and Dependabot pull requests build and test but skip Sonar. A concurrency group keyed on the commit SHA makes a push and its pull request share one run. In `github-pages.yml`, replace `master` with `develop` in the triggers and limit the deploy job to pushes to `main`. Delete `azure-pipelines.yml`. Leave `release-and-publish.yml` untouched.

Two fixes that come with the change, because AC-003 and the fork gate depend on them:
- `dotnet-coverage collect` must return the test exit code, otherwise a failing test can pass the workflow.
- The Sonar token moves from inline shell interpolation to an `env:` variable and `sonar.token`, replacing the deprecated `sonar.login`.

## Discarded alternatives
- Concurrency keyed on `github.ref`: a pull request's ref and a push's ref never match, so duplicates would not be caught.
- A separate Sonar workflow: splits the build across two files and duplicates the matrix.
- `continue-on-error` on the Sonar step for forks: hides real Sonar failures.
- Gating on `secrets.SONAR_TOKEN` in `if:`: the secrets context is not available there, so the gate uses event fields.

## Affected projects and files
| Path | Change |
|---|---|
| `.github/workflows/build-and-analyze.yml` | modify: triggers, concurrency, Sonar gate, coverage exit code, token handling, cache path |
| `.github/workflows/github-pages.yml` | modify: triggers `master` to `develop`, deploy gate on `main` |
| `azure-pipelines.yml` | delete |
| `.github/workflows/release-and-publish.yml` | no change (FR-007) |

No file under `src/` or `test/` changes.

## Workflow design

### build-and-analyze.yml
- Triggers: `push` and `pull_request`, both with branches `[develop, main]`.
- Concurrency: `group: ${{ github.workflow }}-${{ github.event.pull_request.head.sha || github.sha }}`, `cancel-in-progress: true`.
- Sonar gate on JDK, cache, begin and end steps:
  `github.event_name == 'push' || (github.event_name == 'pull_request' && github.base_ref == 'develop' && github.event.pull_request.head.repo.full_name == github.repository && github.actor != 'dependabot[bot]')`
- Ungated: tool install, restore, build, test.
- Fixes: cache path uses the Linux path `~/.sonar/cache` (the current `~\sonar\cache` is Windows syntax and is silently ignored on Ubuntu); coverage collection returns the test exit code; token passed via `env:` and `sonar.token`.

### github-pages.yml
- Triggers: `push` and `pull_request`, both with branches `[develop, main]`.
- Build job: no `if:`.
- Deploy job: `if: github.event_name == 'push' && github.ref == 'refs/heads/main'`, keeps `needs: build`.
- Concurrency group `pages` unchanged.

### azure-pipelines.yml
- Delete. No other reference exists in the repository (checked: only `github-pages.yml` and `azure-pipelines.yml` mention `master`).

## Test strategy
| AC | Verification |
|---|---|
| AC-001 | `actionlint` on both workflows before push; then a push to `develop` and a green run |
| AC-002 | After push, open a PR to `develop` and check that the build runs |
| AC-003 | Static check that no `continue-on-error` is added; after push, a throwaway failing test on a scratch branch must fail the run (needs approval before doing it) |
| AC-004 | Read the Sonar step log of the `develop` push run |
| AC-005 | PR to `develop`: build job runs, deploy job shows as skipped |
| AC-006 | Push to `main` (at the next release merge): deploy runs |
| AC-007 | `git ls-files azure-pipelines.yml` returns nothing |
| AC-008 | On a `develop`-to-`main` PR, one active run per SHA |
| AC-009 | `git diff develop -- .github/workflows/release-and-publish.yml` is empty |

Items marked "after push" can only be checked once the branch is on GitHub. Nothing is verified by running the workflows locally.

## Risks
| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Coverage wrapper hides test failures | medium | high | Return-code flag, verified with a failing test (AC-003) |
| Scanner does not detect PR metadata on `develop` PRs | medium | medium | Check the first PR run; add `sonar.pullrequest.*` only if needed |
| Gate expression wrong (for example `base_ref` empty on push) | low | medium | Check skipped steps in the run log |
| Fork and Dependabot PRs have no secret | certain | low | Gated; they build and test only |
| Concurrency cancels an in-flight Sonar analysis | low | low | Acceptable; the next push re-analyses |
| Pages PRs queue on the shared `pages` group | low | low | Unchanged behaviour |

## Constitution check
- 5 Tests: no code tests added; coverage behaviour is preserved, and the coverage fix makes failures visible.
- 6 Spec before code: spec approved; no exception.
- 7 Documentation: not a public change; no release note needed.
- 8 Small and reversible: one branch; reverts cleanly.
- Principles 1 to 4 do not apply: no public API, nullability or runtime change.

## Decisions
Answered by the maintainer during planning (2026-11-28):
1. **Sonar on PRs to `main`:** removed. Sonar runs only on pushes and PRs to `develop`, as FR-003 states.
2. **Pages triggers:** `develop` and `main` only.
3. **Coverage return-code fix and token move to `env:`:** the token move is included. The coverage fix was dropped during implementation: `dotnet-coverage` 18.12.0 has no `--return-target-code` flag, so the proposed fix does not exist. Whether a failing test fails the workflow is verified by the throwaway failing test in T-903 (AC-003), and a plain `dotnet test` step is added if it does not.
4. **Action version bumps** (`actions/checkout`, `actions/setup-dotnet`, `actions/setup-java`, `actions/cache`, `ruby/setup-ruby`, `actions/configure-pages`, `actions/upload-pages-artifact`, `actions/deploy-pages`): included in this spec. Every bumped action must be checked for input changes before merging.

Assumed, not asked:
5. **Dependabot PRs:** skip Sonar, because they have no access to `SONAR_TOKEN`.

## Approval
- [x] Approved by: repository maintainer, 2026-11-28
