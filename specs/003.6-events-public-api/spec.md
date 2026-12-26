---
id: 003.6
parent: 003
depends-on: [003.2, 003.3, 003.4, 003.5]
status: implemented # draft |  approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.6: Events, v1 public API and release

## Problem
The Server exposes thirteen flow events, `IFlowVault`, `FlowVault` and a static
`Create` method. The v1 public surface, its release notes and its version are
not recorded in one place (see parent 003, gap 11, decision D-1). One event is
missing (purge), three events have no test, and the package references its
release notes file with the wrong case.

## Scope
- Keep the thirteen existing flow events in v1 and add `FlowInstancePurgedEvent`.
- Record the v1 public surface of the Server with a classification per member.
- Write the `1.0.0` release entry in `RELEASE-NOTES.MD` and
  `PackageReleaseNotes` of the Server project when this work is implemented.
- Fix the release notes path in `Magnett.Automation.Server.csproj` and
  `Magnett.Automation.Core.csproj`.

## Out of scope
- Changes internal to the children (owned by 003.1 to 003.5).
- Bumping `PackageVersion` and `AssemblyVersion`. Releases are a maintainer
  decision (D-1).
- Reducing the event set. Decided on 2026-12-20: all thirteen stay.

## Requirements
- FR-001: every public change of the Server has a classification and an XML doc
  comment (`.claude/rules/public-api-changes.md`).
- FR-002: the release entry lists all breaking changes with a migration hint.
- FR-003: `PurgeInstanceAsync` emits `FlowInstancePurgedEvent` once, after the
  repository confirms a purge, and emits nothing otherwise. The event carries
  `FlowId` and `PurgedAt`, the time the vault gave the repository (`Now()`).
- FR-004: every event of the Server has a test that proves its producer.
- FR-005: packing the Server and the Core projects finds the release notes
  file on a case-sensitive file system.
- FR-006: `docs/flow-vault-events.md` documents `FlowInstancePurgedEvent`, and
  the XML doc of `IFlowVault.PurgeInstanceAsync` states the event contract.

## Acceptance criteria
- AC-001 (FR-001, manual check): Given the list in "API impact", when a public type of the
  Server is checked, then it appears there with a classification, and each
  breaking entry has a migration hint.
- AC-002 (FR-002, manual check): Given the `1.0.0` entry in `RELEASE-NOTES.MD`, when it is
  compared with "API impact", then every breaking item is present, and
  `PackageReleaseNotes` holds the same text.
- AC-003 (FR-003): Given a stored finished instance, when `PurgeInstanceAsync`
  succeeds, then one `FlowInstancePurgedEvent` with that `FlowId` and the vault
  clock as `PurgedAt` is published.
- AC-004 (FR-003): Given an instance that is missing, Running or Paused, whose
  key or snapshot check fails, or whose record changed after it was read, when
  `PurgeInstanceAsync` returns a failure, then no `FlowInstancePurgedEvent` is
  published.
- AC-005 (FR-003): Given an instance that is already purged, when
  `PurgeInstanceAsync` is called again, then it returns success and publishes no
  event (the current idempotent behaviour is kept).
- AC-006 (FR-004): Given each of the fourteen events (thirteen existing plus
  `FlowInstancePurgedEvent`), when its producing vault operation runs, then a
  test in `FlowVaultEventsTest` observes the event. New tests cover
  `FlowInstanceCompletedEvent`, `FlowInstanceFailedEvent` and
  `FlowInstanceResumedEvent`, and a rejected transition emits none of them.
- AC-007 (FR-005): Given the Server and Core csproj files, when `dotnet pack` runs on a
  case-sensitive file system, then the `None` item finds its file. Manual check,
  recorded in the pull request.
- AC-008 (FR-006): Given the docs, when `docs/flow-vault-events.md` is read,
  then it has a section and a table row for `FlowInstancePurgedEvent` and no
  longer says that a purge sends no event. Manual check.

## API impact
- Non-breaking: `FlowInstancePurgedEvent` (new public type, `Events/`).
- Breaking (behaviour): `IFlowVault.PurgeInstanceAsync` sends
  `FlowInstancePurgedEvent` after a confirmed purge; before, it sent no event.
  The signature is unchanged, but the rule classifies a change of observable
  default behaviour as breaking. Migration hint: a subscriber that reacts to
  every event, or counts them, must ignore or handle the new event; a handler
  registered for one event type is not affected. It needs no version bump: the
  Server has no stable release yet (D-1).
- v1 public surface. Every type below is new in `1.0.0` except `IFlowVault`
  (present in `0.1.0`, whose members changed, see 003.2 to 003.5). The Server
  has no earlier stable release, so the whole list is the baseline and needs no
  migration hint of its own, except the purge behaviour above. Folders are under `src/Magnett.Automation.Server`.
  - Root: `IFlowVault`.
  - `Implementations/`: `FlowVault` (public constructor and one static
    `Create`).
  - `Models/Vault`: `FlowState`, `FlowInstance`, `FlowInstanceSummary`,
    `FlowInstanceHistoryEntry`.
  - `Models/Storage`: `FlowInstanceRecord`, `FlowInstanceTransition`.
  - `Paging/`: `FlowInstancePage`, `FlowInstancePageRequest`,
    `FlowInstanceHistoryPage`, `FlowInstanceTransitionPage`.
  - `Repositories/`: `IFlowInstanceRepository`;
    `Repositories/Implementations/`: `InMemoryFlowRepository`.
  - `Snapshots/`: `FlowSnapshot`, `SnapshotNode`, `SnapshotKey`, `SnapshotType`,
    `IFlowSnapshotFormat`, `IKeyProvider`; `Snapshots/Implementations/`:
    `JsonFlowSnapshotFormat`, `FlowSnapshotRestorer` (kept public: making it
    internal would need `InternalsVisibleTo`, which the project does not use).
  - `Builders/`: `FlowSnapshotBuilder`.
  - `Exceptions/`: `FlowInstanceConflictException`,
    `FlowInstanceNotFoundException`, `FlowSnapshotException`.
  - `Events/`: the fourteen `Flow*Event` records.
  - Internal and not part of the surface: `SnapshotProtector`,
    `SnapshotEnvelope`, `FlowStateTransitions`.
- The Server `1.0.0` requires Magnett.Automation.Core `2.0.0`. Core changes are
  listed under `2.0.0` in `RELEASE-NOTES.MD` with their classification (D-2).
  The Server entry states the requirement and does not repeat them.
- Release notes: `RELEASE-NOTES.MD` is shared by both packages and already has
  a Core `v.1.0.0`. The Server entry is headed
  `Magnett.Automation.Server v.1.0.0 (Unreleased)`. The same text goes in
  `PackageReleaseNotes` of the Server csproj. This extends the rule, which
  names only the Core csproj.

## Edge cases
- A purge of an instance that was already purged returns success and emits no
  event (AC-005).
- The event is emitted after the repository confirms the purge, never before.
  What happens when the emission itself fails or is cancelled is decided in the
  plan.

## Open questions
- [x] D-1 (from parent): resolved as `1.0.0`. The release entry goes under
      `1.0.0` in `RELEASE-NOTES.MD` and `PackageReleaseNotes`.
- [x] OQ-008: keep all thirteen events. Decided on 2026-12-20. Each has a
      producer in `FlowVault`.
- [x] OQ-011: Core changes are already recorded under `2.0.0` with their
      classification. No new Core change is made here.
- [x] Purge event: add `FlowInstancePurgedEvent` (constitution section 4).
      Decided on 2026-12-20.
- [x] Already purged: stays an idempotent success without a second event
      (decided 2026-12-20 as the recommended option; the existing test pins it).
- [x] Release entry heading and requirement on Core 2.0.0: see "API impact".
- [x] `FlowSnapshotRestorer` stays public and is listed.
- [x] OQ-012: the Core csproj had the same wrong-case path. Both csprojs are
      fixed as a one-line exempt change (`.claude/rules/sdd.md`), stated in the
      pull request. Decided on 2026-12-20.
- [x] Packaging: the csproj references `..\..\RELEASE-NOTES.md` but the file is
      `RELEASE-NOTES.MD`. Fixed here (FR-005).

## Exceptions to the constitution
- None

## Changelog
- 2026-12-20: resolved OQ-008, OQ-011, the purge event and the packaging path;
  corrected the event count (thirteen, not fourteen); added FR-003 to FR-005 and
  AC-003 to AC-006.
- 2026-12-20: architect review. Rewrote AC-004 around the real failure paths
  and added AC-005 (already purged is a no-op success); fixed the event count
  and the surface list (folders, `FlowSnapshotRestorer`); added FR-006 (docs and
  XML doc), the purge event fields, the release entry heading and the Core
  2.0.0 requirement; opened and resolved OQ-012 (the Core csproj is fixed too). The parent (003, gap list) still says
  fourteen events; it is corrected when 003 is closed.
- 2026-12-26: implemented. Open verification: AC-007 was checked with
  `dotnet pack` on macOS only (case-insensitive); the case-sensitive check is
  the Linux CI run of this pull request. The parent's "Fourteen flow events"
  line was corrected in the same commit.
- 2026-12-26: review comment on the pull request. The purge behaviour change is
  now classified as breaking, with a migration hint, in "API impact", in
  `RELEASE-NOTES.MD` and in the Server `PackageReleaseNotes`. No change of
  scope: the code and the tests are the same.
