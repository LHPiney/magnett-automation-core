---
id: NNN-short-name
plan: ./plan.md
---

# NNN: Tasks

Test-first: each task writes its test before the implementation, and is done
when that test passes and the verifiable criterion holds.

## T-001: Title
- Covers: FR-001, AC-001
- Depends on: none
- Files: `test/...`, `src/...`
- Executor: main            # main | coder (coder is used from phase 3 onward)
- Test: `Namespace.ClassTest.Method_Scenario_Expected`
- Done when: the test passes and `dotnet test` is green for the affected project.
- [ ] Test written and failing
- [ ] Implementation done, test passing
- [ ] Reviewed

## Final tasks
- [ ] T-900: Docs updated under `docs/` (if public behaviour changed)
- [ ] T-901: `RELEASE-NOTES.MD` and `PackageReleaseNotes` updated (if public change)
- [ ] T-902: `verify` passes (build, tests, coverage, nullable warnings)
