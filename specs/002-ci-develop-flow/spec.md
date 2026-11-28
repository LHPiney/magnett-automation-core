---
id: 002-ci-develop-flow
status: implemented
size: standard
---

# 002: CI and pipelines for the develop flow

## Problem
The repository follows gitflow: `feature/*` branches merge into `develop`, and `develop` merges into `main` for releases. The CI pipelines still assume the old flow. `build-and-analyze.yml` runs only on pushes and pull requests to `main`, so feature work merged to `develop` is never built or analysed until release. `github-pages.yml` runs its deploy job on any event, including pull requests. `azure-pipelines.yml` targets `master`, which does not exist, and has a typo. This was observed when pull request #45 was opened against `develop` and no build ran.

## Scope
- `build-and-analyze.yml`: build and test on pushes and pull requests to `develop` and `main`.
- SonarCloud analysis on pushes and pull requests to `develop`, using the existing `SONAR_TOKEN` secret.
- `github-pages.yml`: build the site on every relevant event, deploy only from `main`.
- `azure-pipelines.yml`: remove the file.
- Concurrency control so a push and its pull request do not run the same build twice.

## Out of scope
- `release-and-publish.yml`. It is not changed in this spec.
- Publishing to NuGet.org, which stays commented out. Whether to automate it is a separate decision, to be taken after the develop flow works. Until then, packages are published manually.
- Branch protection rules and required status checks in GitHub settings. These are configured outside the repository and are not verified here.
- Changing the .NET versions tested.

## User stories
- US-001 (priority: P1): As a maintainer, I want feature work merged to `develop` to be built and tested immediately, so that breaks are found before release.
- US-002 (priority: P1): As a maintainer, I want the site to be deployed only from `main`, so that work in progress never reaches GitHub Pages.
- US-003 (priority: P2): As a maintainer, I want code quality on `develop` to be visible before merging to `main`.

## Requirements
- FR-001: The build workflow runs on pushes and pull requests targeting `develop` and `main`.
- FR-002: The build workflow runs build and test on the solution with the existing .NET matrix.
- FR-003: SonarCloud analysis runs on pushes and pull requests targeting `develop`.
- FR-004: The Pages build job runs on pushes and pull requests targeting `develop` and `main`. Its deploy job runs only on pushes to `main`.
- FR-005: `azure-pipelines.yml` is removed from the repository.
- FR-006: A push and a pull request for the same commit do not run the same workflow twice.
- FR-007: `release-and-publish.yml` is unchanged.
- NFR-001: No new secrets are introduced. The workflows reuse `SONAR_TOKEN` and `GITHUB_TOKEN`.
- NFR-002: Workflow changes are visible in a single pull request and reviewable as YAML diffs.

## Acceptance criteria
- AC-001 (FR-001): Given a push to `develop`, when the build workflow starts, then it runs build and test and reports the result on the commit.
- AC-002 (FR-001): Given a pull request targeting `develop`, when it is opened or updated, then the build workflow runs on it.
- AC-003 (FR-002): Given the build workflow runs, when the build step fails, then the workflow fails. A failing test also fails the workflow.
- AC-004 (FR-003): Given a push to `develop`, when the build workflow runs, then the SonarCloud analysis step runs and uploads results.
- AC-005 (FR-004): Given a pull request targeting `main` or `develop`, when the Pages workflow runs, then the build job runs and the deploy job is skipped.
- AC-006 (FR-004): Given a push to `main`, when the Pages workflow runs, then the deploy job runs.
- AC-007 (FR-005): Given the branch after the change, when the repository is searched, then `azure-pipelines.yml` does not exist.
- AC-008 (FR-006): Given a pull request from a branch in this repository, when both push and pull request events fire, then only one run per commit is active.
- AC-009 (FR-007): Given the diff of this change, when `release-and-publish.yml` is compared with `develop`, then there is no difference.

## API impact
Not applicable. No public API changes.

## Edge cases
- A pull request from a fork has no access to `SONAR_TOKEN`. The Sonar step must be skipped for forks rather than fail.
- A push to `main` runs build, Sonar analysis for `main` and the Pages deploy. The Sonar step keeps its existing behaviour for `main`.
- `dotnet-coverage` requires `libxml2` on Ubuntu. This dependency is kept as it is.

## Open questions
- [x] Removal of `azure-pipelines.yml`: confirmed by the maintainer (2026-11-28).
- [x] SonarCloud analyses `develop` as well as `main`: confirmed by the maintainer (2026-11-28).

## Exceptions to the constitution
- None

## Changelog
- 2026-11-28, approved: open questions resolved by the maintainer. Sonar analyses `develop`; `azure-pipelines.yml` removed. Plan approved with Sonar limited to `develop` and same-repository PRs, Pages triggers on `develop` and `main`, and action versions updated in this spec.
- 2026-11-28, implementation deviations:
  - The coverage exit-code fix in the plan was dropped. The flag `--return-target-code` does not exist in dotnet-coverage 18.12.0. AC-003 is verified by a throwaway failing test instead (see below).
  - Added: the Pages build failed because `ruby/setup-ruby` reads the Gemfile at the repository root, while the Gemfile lives in `docs/`. The dependencies are now installed explicitly in `docs/`. This was needed for FR-004.
  - Added: SonarCloud rule S8547 flagged Pages dependencies as not reproducible. `docs/Gemfile.lock` is committed and CI installs with `bundle install --frozen`.
  - Changed: Ruby 3.1 is no longer available from Homebrew. Pages uses Ruby 3.3. Jekyll 4.3 fails on Ruby 3.4 without extra gems (`csv`, `base64`).
  - Removed: the `libxml2` install from the coverage step. The package is not available on the current `ubuntu-latest` image.
  - Operational: the previous `SONAR_TOKEN` was rejected by SonarCloud (HTTP 401). The maintainer generated a new token and updated the repository secret.
- 2026-11-28, verification status when merged to `develop` (PR #46):
  - Verified on PR #46: AC-002, AC-005, AC-007, AC-009. AC-003 verified with a throwaway PR that was closed without merging. Its failing test made the workflow fail at the test step.
  - Pending after the merge to `develop`: AC-001 and AC-004 (push run and Sonar analysis on `develop`).
  - Pending at the next merge to `main`: AC-006 (Pages deploy from `main`) and AC-008 (one run per SHA on a `develop` to `main` PR).
  - Out of scope, still manual: NuGet publishing.
