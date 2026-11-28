# Constitution

Non-negotiable principles for Magnett Automation Core. A spec, plan or pull
request that violates one must declare it in an "Exceptions to the constitution"
section and be approved by the maintainer.

## 1. The public API is a contract
- Every change to a public type or member is classified as non-breaking or breaking.
- Breaking changes require a spec, a version note in `RELEASE-NOTES.MD` and a migration hint.
- Prefer additive changes. Do not add public surface without a concrete use case.

## 2. Nullability and failure handling
- Nullable reference types stay enabled. Do not introduce warnings.
- Do not use `!` to silence nullable warnings unless a comment explains why it is safe.
- Expected failures at runtime return `Result` or `Result<T>`.
- Invalid definitions or configuration, and programmer errors, throw typed exceptions.

## 3. Definitions and runtime stay separate
- Definitions (builders and definition types) must not depend on runtime state.
- New modules follow the existing layout: interface, `Implementations/`, `Builders/`, `Events/`.

## 4. Observable by default
- Modules that execute work emit events on relevant state changes through `IEventBus`.
- Logging complements events; it does not replace them.

## 5. Tests prove the specification
- Every acceptance criterion maps to at least one test (unit, or integration when it crosses modules).
- Success and failure paths are both covered.
- Coverage is maintained above 80%. A drop must be justified in the pull request.
- Tests target net10.0 and net11.0. The library builds for net8.0 through net11.0.

## 6. Specification before code
- Non-trivial work follows spec, plan, tasks, then implementation.
- Spec and plan require explicit human approval before implementation starts.
- Trivial changes (typos, one-line fixes) are exempt. The pull request must say so.

## 7. Documentation and release notes ship with the change
- A public change updates `docs/`, `RELEASE-NOTES.MD` and `PackageReleaseNotes` in
  `src/Magnett.Automation.Core/Magnett.Automation.Core.csproj` in the same change.

## 8. Small, reversible, reviewable
- One feature per `feature/*` branch, created from `develop`.
- Conventional commit messages.
- No unrelated refactors inside a feature.
- Dependencies are added only with a stated reason.
