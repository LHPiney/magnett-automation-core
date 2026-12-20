---
id: 003.5
parent: 003
depends-on: [003.2, 003.3]
status: implemented        # draft | in-review | reviewed | approved | implemented
size: standard           # small | standard (see specs/README.md)
---

# 003.5: Transition history

## Problem
003.3 already stores the state transitions of every instance, written in the
same atomic call as the record, and reads them back at repository level
(`IFlowInstanceRepository.GetTransitionsAsync`, 003.3 DEC-12). The vault has no
way to read them, so a SaaS back end cannot show the history of one instance
(parent 003, gap 5).

## Scope
- A paged read of the transition history of one instance through `IFlowVault`.
- Paging of `IFlowInstanceRepository.GetTransitionsAsync`, which 003.3 defined
  as one whole list (OQ-B).
- The folder layout of the Server: models, paging types and exceptions leave
  `Repositories/` and the root for folders of their own, and namespaces follow
  folders (FR-007). Requested by the maintainer on 2026-12-20.
- Docs and tests for the history, including how it behaves across create,
  restore, save and purge.

## Out of scope
- Storing transitions: done in 003.3 (DEC-12, FR-015).
- Event bus delivery to external systems.
- Reporting or dashboards.
- Reading the history of several instances in one call.
- The folder layout of Core (`WorkFlows/Definitions` and others). It gets its own spec.
- Audit data such as a reason or an actor (OQ-A). It gets its own spec if needed.

## User stories
- US-001 (priority: P1): As a SaaS back-end developer, I want to read the
  ordered state history of an instance, so that I can show how it got to its
  current state.
- US-002 (priority: P2): As a SaaS back-end developer, I want the history of a
  purged instance to stay readable, so that I keep a record of finished work.

## Requirements
- FR-001: `IFlowVault` returns the transitions of an instance by id, one page
  at a time, in revision order, for an instance in any state, purged or not.
  The request is a `FlowInstancePageRequest` (page size 1 to 500, the limits
  of 003.3 DEC-6, and a cursor). The page holds the entries and an opaque
  cursor for the next page, or null on the last page. The repository pages the
  same way, so the vault never loads the whole history.
- FR-002: reading the history fails, without throwing, when the instance is
  not stored: the failed `Result` carries a `FlowInstanceNotFoundException`, at
  vault and at repository level (003.3 FR-005, AC-024, read with the paged
  signature). It sends no event and changes nothing. When the instance is not stored and the cursor is also
  invalid, not-found wins.
- FR-003: the history holds one entry per state change and none for a save of
  the stored state, a purge or a failed or conflicting write (003.3 FR-015,
  FR-002). This spec adds no new write path.
- FR-004: the vault returns a read model of the Server, not the repository type
  `FlowInstanceTransition`. The read model is a public sealed record with XML
  docs. The vault maps each stored transition to it; the repository does not
  know it. `FlowState` is reused. In 1.0.0 it carries the same facts as the
  stored transition: instance id, previous state (null at creation or restore),
  new state, revision and time in UTC. The read model can change without
  touching storage (OQ-C); the duplication of fields is the known cost.
- FR-005: the cursor means "the entries after the last revision returned". It is
  never an offset, because revisions have gaps (a save of the same state and a
  purge raise the revision without a transition, 003.3 AC-019). A cursor is
  valid only for the repository that issued it and for the instance it was
  issued for. A cursor that fails this check, or is malformed, fails with an
  `ArgumentException` carried by the failed `Result`, not thrown (003.3 AC-008).
  The in-memory repository signs it like the listing cursor. The vault passes
  the cursor through unchanged.
- FR-006: the history read never opens the snapshot. The vault reads only the
  transitions, so the history stays readable for a purged instance and for an
  instance whose snapshot cannot be decrypted.

- FR-007: the Server types move to folders by role, and each namespace equals
  its folder path. No type changes behaviour, name or members. Target layout:
  - `Models/Vault/`: `FlowState`, `FlowInstance`, `FlowInstanceSummary`,
    `FlowInstanceHistoryEntry`. These are what a vault caller sees.
  - `Models/Storage/`: `FlowInstanceRecord`, `FlowInstanceTransition`. These are
    what an implementer of `IFlowInstanceRepository` sees.
  - `Paging/`: `FlowInstancePageRequest`, `FlowInstancePage`,
    `FlowInstanceTransitionPage`, `FlowInstanceHistoryPage`.
  - `Exceptions/`: `FlowInstanceConflictException`,
    `FlowInstanceNotFoundException`, `FlowSnapshotException`.
  - `Repositories/` keeps `IFlowInstanceRepository` and `Implementations/`;
    `Snapshots/`, `Events/`, `Builders/` and `Implementations/` stay as they are.
  - Unit tests mirror the new folders (`.claude/rules/testing.md`).
  - The layout becomes the repository standard in `.claude/rules/folder-layout.md`,
    which the `architect` and `code-reviewer` agents and the planning skill apply
    to new code.

## Acceptance criteria
Time is read from a controlled `TimeProvider` (003.3 DEC-8).

- AC-001 (FR-001): Given an instance created, paused and resumed through the
  vault, when its history is read, then it lists none to `Running`, `Running`
  to `Paused`, `Paused` to `Running`, with revisions 1, 2, 3 and the clock times
  of the three writes.
- AC-002 (FR-001): Given a `Completed` instance that is purged, when its
  history is read, then every field of every entry, revisions included, equals
  what it was before the purge (a purge adds no entry).
- AC-003 (FR-001): Given an instance restored from a snapshot, when its history
  is read, then it has one entry with no previous state and the snapshot state.
- AC-007 (FR-001): Given an instance with five transitions, when the history is
  read with page size 2 and the cursor of each page, then the pages hold 2, 2
  and 1 entries in revision order, the last page has a null cursor, and no
  entry is repeated or skipped.
- AC-011 (FR-001): Given an instance with five transitions, when the history is
  read with page size 5, then it is one page with a null cursor.
- AC-009 (FR-001, FR-005): Given a first page of two entries with a non-null
  cursor, and a transition appended through the repository after it, when the
  next page is read with that cursor, then it holds the entries after the last
  revision returned, including the new one, and none is repeated. A null cursor
  ends a read; a new read starts from the first page. (contract suite)
- AC-004 (FR-002): Given an id that is not stored, when the history is read,
  then the result is a failure and no event is sent. At repository level the
  failure is a `FlowInstanceNotFoundException`.
- AC-012 (FR-002): Given an id that is not stored and an invalid cursor, when
  the history is read, then the failure is the not-found one.
- AC-005 (FR-003): Given an instance saved twice with the same state, when its
  history is read, then it has no entry for the second save.
- AC-006 (FR-003): Given a save that fails (not allowed transition or stale
  revision), when the history is read, then it has no entry for that save.
- AC-013 (FR-005): Given a malformed cursor, or a cursor issued for another
  instance or by another repository, when the history is read, then the result
  is a failure carrying an `ArgumentException`, no event is sent and nothing
  changes. (vault and contract suite)
- AC-010 (FR-004): Given stored transitions, when the history is read through the
  vault, then each entry of the page is the read model with the same instance
  id, previous state, new state, revision and time as the stored transition, in
  the same order, and the vault returns no `FlowInstanceTransition`.
- AC-014 (FR-006): Given a `Completed` instance that is purged, and another whose
  stored snapshot is corrupt, when the history of each is read, then both
  succeed with their entries and no `FlowSnapshotException` occurs.

- AC-015 (FR-007): Given the move, when the solution is built and the whole
  suite runs, then it passes with every assertion unchanged, and every Server
  type sits in the folder of the layout above with a namespace equal to that
  folder path. (manual check for the namespaces: a command listed in the tasks)

A page size outside 1 to 500 is rejected by the `FlowInstancePageRequest`
constructor (003.3 AC-008). It is not an acceptance criterion of this spec.

## API impact
Two breaking changes, classified separately (`.claude/rules/public-api-changes.md`):
- (a) `IFlowInstanceRepository.GetTransitionsAsync` changes its parameters and
  return type: it takes a `FlowInstancePageRequest` and returns a page of
  transitions (003.3 DEC-12 returned the whole list). Breaking for callers and
  implementers. Migration hint: pass `new FlowInstancePageRequest(500)` and follow
  `NextCursor` until it is null.
- (b) `IFlowVault` gets a new member to read the history
  (`GetInstanceHistoryAsync`, name to be decided in the plan). Breaking for
  implementers of `IFlowVault` only. Migration hint: implement the member.

Both land in the Server 1.0.0 entry, which is unreleased (parent D-1), so no
published API breaks. The entry in `RELEASE-NOTES.MD` and `PackageReleaseNotes`
is written in 003.6.

- (c) FR-007 changes the namespace of 14 public types (list in the plan).
  Breaking for every caller and implementer. Migration hint: update the `using`
  directives; the old and new names map one to one by folder. The Server is
  unreleased and the maintainer states that nobody uses it yet.

New public types: the read model of a history entry and its page type (names
decided in the plan; the page mirrors `FlowInstancePage`, entries and
`NextCursor`). `FlowInstanceTransition` is unchanged (OQ-A) and stays the
repository type (OQ-C). The XML docs of `FlowInstancePageRequest` stop saying
"instance summaries".

## Impact on existing tests and fakes
The plan must cover these mechanical changes. Existing assertions stay and are
read through pages; none is weakened or removed.
- `Fakes/ObservedFlowInstanceRepository.cs`, `Fakes/SerializingFlowInstanceRepository.cs`
  and `Fakes/VaultHarness.cs` use the whole-list signature.
- `Repositories/FlowInstanceRepositoryContractTest.cs`: 003.3 AC-019, AC-020,
  AC-024 and AC-025 read transitions.
- Docs: the page that describes the vault and persistence names the history
  read; the plan names the page.

## Edge cases
- A transition whose state write fails leaves no entry (003.3 FR-002, AC-006).
- Saving the stored state again appends nothing (003.3 FR-015, AC-005).
- Purge appends nothing and keeps the history (003.3 FR-014, AC-002).
- Every stored instance has at least its creation entry, so an empty history
  never occurs for a stored id. A cursor is issued only when a later entry
  exists and entries are never deleted, so a cursor past the last revision
  cannot be issued; the repository would answer it with zero entries and a null
  cursor, but no test reaches it through the public contract.
- Long-lived instances paused and resumed many times: paging bounds the read.

## Open questions
- [x] OQ-A: An entry keeps instance id, previous state, new state, revision and
      time. No reason or actor in 1.0.0: nothing in the requirements asks for
      them and the vault has no input for them. Audit data, if needed later,
      gets its own spec and can add optional fields. Decided by the maintainer
      on 2026-12-20.
- [x] OQ-B: Paged, like `ListInstancesAsync`, with `FlowInstancePageRequest`.
      The repository method pages too, so 003.3's whole-list contract changes
      before 1.0.0. Decided by the maintainer on 2026-12-20.
- [x] OQ-C: The vault returns a read model of the Server that maps the stored
      transition, and does not expose `FlowInstanceTransition`. It gives
      flexibility to change what the vault shows without changing storage.
      Changed by the maintainer on 2026-12-20 (the first proposal was to reuse
      the repository type).

## Changelog
- 2026-12-20: spec rewritten after 003.3 stored the transitions (DEC-12). OQ-005
  and the append-only question are closed by 003.3; the scope is now the vault
  read. OQ-A closed on 2026-12-20: no new fields.
- 2026-12-20: OQ-B decided as paged (FR-001, AC-007 to AC-009), which changes
  `GetTransitionsAsync` of 003.3; OQ-C first decided as the same type, then changed
  the same day to a read model of the Server that maps the stored transition
  (FR-004, AC-010).
- 2026-12-20: architect review applied. Added FR-005 (cursor after the last
  revision, bound to repository and instance, `ArgumentException` failure,
  passed through by the vault), FR-006 (the history never opens the snapshot),
  the not-found precedence in FR-002, AC-011 to AC-014, a fixed clock, the two
  breaking changes classified separately with a migration hint, and the impact
  on existing tests and fakes. Page size limits stay 1 to 500. No new open
  questions: the cursor and failure details are design decisions of the spec.
- 2026-12-20: approved by the maintainer.
- 2026-12-20: edge case on an empty page reworded during T-002. It cannot be
  reached with a cursor the repository issued, so it is a design guarantee and
  not an acceptance criterion; no AC changes.
- 2026-12-20: scope change requested by the maintainer: the folder layout of the
  Server moves into this spec (FR-007, AC-015, API impact (c)), because the
  models, paging types and exceptions are mixed under `Repositories/` and the
  root. The two model groups get a subfolder each (`Models/Vault`,
  `Models/Storage`); the folder names are a design decision of this change.
  The layout is also written as a shared rule (`.claude/rules/folder-layout.md`).
  Approved by the maintainer on 2026-12-20.
- 2026-12-20: implemented on `feature/003.5-transition-history`. Every acceptance
  criterion (AC-001 to AC-007, AC-009 to AC-015) maps to a test or, for AC-015
  namespaces, to a script check (42 Server files, no mismatch); AC-008 was
  removed. Server line coverage is 95.5%. Open verifications: the Server
  release notes entry, with the breaking changes (a), (b) and (c), is written
  in 003.6 (D-1); no test proves that the cursor signature covers the revision
  (the code does); the serializing fake binds a cursor to its repository only
  through its issued set; the empty-page case is a design guarantee with no test.
- 2026-12-20: review of PR 56 closed two open verifications: a test now proves
  that the cursor signature covers the revision, and the serializing fake binds
  its cursors to the repository with a nonce. The in-memory read no longer
  buffers the whole remaining history under the lock (binary search, page-size
  copy). The empty-page case stays a design guarantee with no test.
- 2026-12-20: wording of FR-002 and the XML docs of `GetInstanceHistoryAsync`
  corrected after the PR 56 review: "without an exception" meant "not thrown";
  the failed result carries a `FlowInstanceNotFoundException`. No behaviour or
  test changes (AC-004 already asserts the type).

## Exceptions to the constitution
- None
