# Magnett Automation Core

.NET library for orchestration: state machines, workflows, events and metrics.
Published on NuGet as `Magnett.Automation.Core` and `Magnett.Automation.Server`.

## Layout
- `src/Magnett.Automation.Core`: modules Events, Metrics, Contexts, StateMachines, WorkFlows (Definitions and Runtimes), Commons.
- `src/Magnett.Automation.Server`: FlowVault, FlowState, repositories, flow events.
- `test/Magnett.Automation.*.UnitTest`, `test/Magnett.Automation.Core.IntegrationTest`: xUnit and Moq. Integration tests double as usage examples.
- `docs/`: Jekyll site published with GitHub Pages.
- `specs/`: Spec-Driven Development. Start here for any non-trivial change. See `specs/README.md`.

## Commands
- Restore: `dotnet restore magnett-automation-core.sln`
- Build: `dotnet build magnett-automation-core.sln --configuration Release`
- Test: `dotnet test magnett-automation-core.sln`
- Coverage: `dotnet test --collect:"XPlat Code Coverage"`
- Library targets net8.0, net9.0, net10.0 and net11.0. Test projects target net10.0 and net11.0.

## Workflow
- Non-trivial work: spec, then plan, then tasks, then implementation. Spec and plan need human approval first.
- Only `spec.md` is committed. `plan.md` and `tasks.md` are local working files in `.specs-work/` (git-ignored). Record changes to an approved spec in its `Changelog`.
- Branches: `feature/NNN-short-name` from `develop`. Pull requests target `develop`. `main` receives release merges only.
- Commits: conventional commits (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`).
- Public API changes follow `.claude/rules/public-api-changes.md`.
- Shared rules live in `.claude/rules/`. Personal preferences live in `CLAUDE.local.md`.

## Known pitfalls
- `src/Magnett.Automation.Core/global.json` pins SDK 8.0.100 with `rollForward: latestMajor`. Newer SDKs are used when installed.
- Release notes are kept in `RELEASE-NOTES.MD` and again in the Core `.csproj` as `PackageReleaseNotes`. Update both in the same change.
- `.idea/`, `.vs/` and `.vscode/` are local IDE state. Do not edit or commit them.
- `Definitions` depends on `Runtimes.Implementations`: `NodeLink.cs` and `FlowDefinition.cs` use the internal `NodeLinkKey` record. The `using` is required. Do not add more dependencies from `Definitions` to `Runtimes`.
- `.sln` solution folders (`Harness`, `Specs`, `Claude`) are maintained by hand. Item paths use backslashes, and each new spec folder must be added under `Specs`. After editing, check with `dotnet sln magnett-automation-core.sln list`.
- Docs site (`docs/`) uses Ruby 3.3. Ruby 3.1 is disabled in Homebrew, and Jekyll 4.3 needs `csv` and `base64` as extra gems on Ruby 3.4. The `docs/Gemfile.lock` file is committed; CI installs with `bundle install --frozen`. Regenerate the lock only with Ruby 3.3.
- Pages and CI workflows only run on GitHub. `actionlint` checks syntax locally, but the real check is a push or a pull request to `develop`.

## Language
- Converse in the user's language. Everything written to the repository is English.
