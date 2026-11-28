---
name: verify
description: Run the build, the full test suite and the nullable-warning check for this .NET solution and report the exact commands and results. Use before opening or updating a pull request, or when asked whether the change is green.
---

# verify

Reports whether the solution builds and tests pass. It does not fix anything.

## Steps

1. Confirm the SDK is available: `dotnet --list-sdks`. If none is installed, report that as the blocker and stop.
2. Restore: `dotnet restore magnett-automation-core.sln`
3. Build in Release with warnings shown: `dotnet build magnett-automation-core.sln --configuration Release --no-restore`
   - Count nullable warnings (`CS86`) in the output and report the count.
4. Test: `dotnet test magnett-automation-core.sln --configuration Release --no-build`
5. Coverage, when the author asks for it or the change touches tests: `dotnet test magnett-automation-core.sln --collect:"XPlat Code Coverage"`. Report the percentage only if the tool output provides it.
6. Summarise: one line per step with pass or fail, the nullable warning count, the failing test names if any, and the exact commands run.

## Rules
- Report failures with the relevant output. Do not claim green without a passing run.
- Do not modify files, commit, or change configuration to make a step pass.
- If a step is skipped, say so and why.
