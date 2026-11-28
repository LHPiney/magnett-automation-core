# Public API changes

Scope: any change to a public type, member, namespace or behaviour exposed by
`Magnett.Automation.Core` or `Magnett.Automation.Server`.

## Classify first
- Non-breaking: adds an optional member, adds an overload, widens an accepted input, fixes a documented bug.
- Breaking: removes or renames a member, changes a signature, changes a return type or nullability, changes an exception type, changes observable default behaviour.
- When in doubt, classify as breaking.

## Checklist for every public change
- [ ] Spec or plan states the classification and the affected members.
- [ ] Breaking change: the spec has an "API impact" section with a migration hint.
- [ ] XML doc comments updated on every changed member.
- [ ] `RELEASE-NOTES.MD` has an entry under the next version, using the existing format.
- [ ] `PackageReleaseNotes` in `src/Magnett.Automation.Core/Magnett.Automation.Core.csproj` matches the same entry.
- [ ] `docs/` updated where the change is user-visible (API, architecture or examples).
- [ ] Tests cover the new behaviour and, for breaking changes, the migration path.

## Versioning
- Follow semantic versioning. Breaking changes require a major version, or a documented exception while the next major is unreleased, as currently done for 2.0.0.
- The current unreleased version is 2.0.0 (see `RELEASE-NOTES.MD`). Add new entries to it until it is released.

## Do not
- Do not make an internal type public to make a test easier. Use `InternalsVisibleTo` only if the project already uses it.
- Do not change `PackageVersion` or `AssemblyVersion` in a feature branch. Releases are maintainer decisions.
