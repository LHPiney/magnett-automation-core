---
id: 003.3
parent: 003
depends-on: [003.1, 003.2]
status: draft            # draft | in-review | reviewed | approved | implemented (see specs/README.md)
size: standard           # small | standard (see specs/README.md)
---

# 003.3: Repository contract and persistence

## Problem
`IFlowRepository` stores live `IFlow` objects, writes the flow and its state in
two separate dictionaries, and lists every flow in a state with no paging. The
vault validates a state change and writes it in two calls, so two concurrent
saves can both pass validation (OQ-017 in 003.2). Nothing is encrypted. A
database implementation cannot be added safely with this contract (parent 003,
gaps 1, 4, 7, 9 and 10).

## Scope
- An instance repository contract that stores encrypted snapshots (003.1) with
  the metadata needed to query them, not live objects.
- One atomic write per save, with optimistic concurrency.
- Listing by state with cursor paging, returning summaries.
- Encryption of every stored snapshot with a key supplied by the host (OQ-005
  of 003.1).
- `FlowVault` reads and writes instances only through that contract.
- `InMemoryFlowRepository` rewritten for the new contract, kept as the test and
  development implementation.

## Out of scope
- A database implementation (separate spec).
- Where definitions are stored (003.4, OQ-002 of the parent).
- Transition history (003.5).
- Which events stay in v1 and the release entry (003.6).
- Key rotation tooling. Records carry the id of the key that encrypted them, so
  a rotation can be added later without a format change.
- Ownership of an instance across several orchestrators (leases or locks). See
  DEC-3 below.
- Multi-tenancy.

## User stories
- US-001 (priority: P1): As a host developer, I want to plug in my own storage
  by implementing one small contract, so that the vault works on my database
  without changes.
- US-002 (priority: P1): As a host operator, I want every stored instance to be
  encrypted with a key I control, so that no flow data is kept in clear in a
  repository.
- US-003 (priority: P1): As an orchestrator, I want a save to fail when another
  save changed the instance first, so that an invalid transition is never
  stored.
- US-004 (priority: P2): As an operator, I want to list instances in a state
  page by page, so that the list stays fast with many instances.

## Decisions
- DEC-1 (OQ-007): 003.3 defines only an instance repository,
  `IFlowInstanceRepository`. It replaces `IFlowRepository`. Definition storage
  is decided in 003.4, which can add its own contract without renaming this one.
- DEC-2: The repository stores bytes it cannot read. The vault builds the
  snapshot (003.1 `FlowSnapshotBuilder`), writes it with
  `JsonFlowSnapshotFormat`, encrypts the bytes and hands a record to the
  repository. A repository implementation never sees a plain snapshot, so it
  cannot store one in clear.
- DEC-3 (OQ-017 of 003.2): Optimistic concurrency. Every record has a `Revision`.
  An update succeeds only when the stored revision equals the expected one, and
  then the stored revision is the expected one plus one. The vault reads the
  record, validates the transition from the stored state, and writes with the
  revision it read, so a concurrent save makes the second one fail with a
  conflict. The Server assumes one orchestrator owns an instance at a time
  (parent D-6). After a failed save, the orchestrator reloads the instance with
  `GetInstanceAsync`; the stored data wins.
- DEC-4: Encryption is mandatory. `FlowVault` requires an `IKeyProvider`. The
  algorithm is AES-256-GCM with a random 12-byte nonce per write and a 16-byte
  tag. The instance id is the associated data, so a payload copied to another
  record fails to decrypt. The stored payload is nonce, ciphertext and tag, in
  that order. The record keeps the key id.
- DEC-5 (listing): The vault lists summaries, not `IFlow`. A summary has the
  instance id, state, definition key and version, creation and update times.
  To work with an instance, the caller asks for it by id.
- DEC-6 (paging): Cursor paging ordered by creation time, then by instance id.
  The cursor is an opaque string. Creation time never changes, so a page is
  stable while instances are updated. The page size is between 1 and 500.
- DEC-7 (OQ-010): `FlowVault.Create(registry, eventBus, logger)`, which
  hard-codes `InMemoryFlowRepository`, is removed. `InMemoryFlowRepository`
  stays public for tests and development, and the host passes it explicitly.
- DEC-8: The vault takes a `TimeProvider` for creation and update times, so tests
  control the clock (`.claude/rules/testing.md`). It defaults to
  `TimeProvider.System`.
- DEC-9: A finished instance (`Completed` or `Failed`) has no node to run, so
  `GetInstanceAsync` cannot rebuild it as an `IFlow` and returns a failure. Its
  data is read with `GetSnapshotAsync`, which returns the decrypted
  `FlowSnapshot` for any state. `FlowSnapshotRestorer` (003.1) rebuilds its
  context.

## Requirements
- FR-001 (from parent): the vault reads and writes instances only through
  `IFlowInstanceRepository`.
- FR-002: a save of an instance writes its snapshot, state and metadata in one
  repository call. A reader sees the record before or after that call, never a
  mix.
- FR-003: an update with a revision that is not the stored one fails with a
  `FlowInstanceConflictException` and changes nothing.
- FR-004: adding an instance whose id is already stored fails with a
  `FlowInstanceConflictException` and changes nothing.
- FR-005: reading, updating or getting the snapshot of an id that is not
  stored fails with a `FlowInstanceNotFoundException`.
- FR-006: listing by state returns at most the page size of summaries, ordered
  by creation time then id, and a cursor for the next page, or null on the last
  page.
- FR-007: every payload handed to a repository is encrypted (DEC-4).
- FR-008: a payload that cannot be decrypted (unknown key id, wrong key,
  altered bytes, or payload of another instance) makes the read fail with a
  `FlowSnapshotException`. No partial instance is returned.
- FR-009: `GetInstanceAsync` rebuilds a `Running` or `Paused` instance from its
  stored snapshot, with the stored id, context and current node (same rules as
  `RestoreInstanceAsync` in 003.2).
- FR-010: `GetSnapshotAsync` returns the decrypted snapshot of an instance in
  any state.
- NFR-001: one contract test suite runs against every repository
  implementation in the test projects, so a new implementation proves the same
  behaviour.
- NFR-002: tests use a fixed clock and fixed keys. No sleeps, no wall-clock
  assertions.
- NFR-003: the Server builds for net8.0 to net11.0 and tests run on net10.0 and
  net11.0 (parent NFR-001). AES-GCM is available on all of them.

## Acceptance criteria
- AC-001 (FR-002, FR-003): Given a stored instance at revision 1, when two
  saves of it run with expected revision 1, then exactly one succeeds, the
  other fails with a `FlowInstanceConflictException`, and the stored record is
  the one written by the successful save, at revision 2.
- AC-002 (FR-001, NFR-001): Given the contract test suite, when it runs against
  `InMemoryFlowRepository` and against a second test implementation, then every
  test passes on both.
- AC-003 (FR-001): Given a vault built with a test repository other than the
  in-memory one, when an instance is created, saved as `Paused` and read back,
  then the result equals the in-memory behaviour.
- AC-004 (FR-004): Given a stored instance, when `RestoreInstanceAsync` is
  called with a snapshot of the same id, then it fails with a
  `FlowInstanceConflictException` and the stored record does not change.
- AC-005 (FR-005): Given an id that is not stored, when `GetInstanceAsync`,
  `GetSnapshotAsync` or `SaveInstanceAsync` is called, then the result is a
  failure with a `FlowInstanceNotFoundException`.
- AC-006 (FR-006): Given five `Running` instances and three `Paused` ones,
  created at known times, when `Running` instances are listed with page size
  2, then the pages hold 2, 2 and 1 summaries in creation order, the last page
  has a null cursor, and no `Paused` instance appears.
- AC-007 (FR-006): Given a listing in progress, when an instance of the first
  page is updated, then the next page neither repeats nor skips an instance.
- AC-008 (FR-006): Given a page size of 0 or 501, when a listing is requested,
  then it throws `ArgumentOutOfRangeException`. Given a cursor that was not
  produced by the repository, then the result is a failure.
- AC-009 (FR-007, DEC-2): Given a context field whose value is a known string,
  when the instance is created and saved, then no payload handed to the
  repository contains that string in UTF-8, and each record carries the id of
  the current key.
- AC-010 (FR-008): Given a stored record, when its payload is decrypted with
  another key, when one byte of the payload is changed, or when the payload is
  moved to a record with another id, then the read fails with a
  `FlowSnapshotException`.
- AC-011 (FR-008): Given a record encrypted with key A, when the current key
  becomes B and the provider still knows A, then the record is read with A and
  the next save encrypts it with B.
- AC-012 (FR-009): Given a stored `Paused` instance at node N, when
  `GetInstanceAsync` is called and the flow is run, then the first node executed
  is N.
- AC-013 (FR-010, DEC-9): Given a stored `Completed` instance, when
  `GetInstanceAsync` is called, then it fails; when `GetSnapshotAsync` is
  called, then it returns the snapshot with the stored context values and a
  null current node.
- AC-014 (DEC-8, NFR-002): Given a vault with a fixed clock, when an instance is
  created and later saved, then its summary shows the creation time and the
  update time from that clock.

## API impact
All changes are in `Magnett.Automation.Server`, which is unreleased (`0.1.0`,
target `1.0.0`, parent D-1). Breaking changes are allowed there; the release
entry is written in 003.6. Core does not change.

- Breaking:
  - `IFlowRepository` is removed. Replaced by `IFlowInstanceRepository`:
    `AddAsync(FlowInstanceRecord)`, `GetAsync(Guid)`,
    `UpdateAsync(FlowInstanceRecord, long expectedRevision)`,
    `ListByStateAsync(FlowState, FlowInstancePageRequest)`. `GetStateAsync`,
    `UpdateStateAsync`, `ExistsAsync` and `DeleteAsync` have no use case and are
    not kept. Migration: implement the new contract; run the contract test
    suite against it.
  - `InMemoryFlowRepository` implements `IFlowInstanceRepository`.
  - `FlowVault` constructor and `Create` take an `IKeyProvider` and an optional
    `TimeProvider`. The `Create` overload without a repository is removed (DEC-7).
    Migration: pass `InMemoryFlowRepository.Create()` explicitly.
  - `IFlowVault.GetRunningInstancesAsync` is replaced by
    `ListInstancesAsync(FlowState, FlowInstancePageRequest, CancellationToken)`,
    which returns `Result<FlowInstancePage>`. Migration: list `Running` and
    follow `NextCursor`.
  - `IFlowVault.GetInstanceAsync` fails for a finished instance (DEC-9).
- Added:
  - `IFlowVault.GetSnapshotAsync(Guid, CancellationToken)` (FR-010).
  - `FlowInstanceRecord`, `FlowInstanceSummary`, `FlowInstancePage`,
    `FlowInstancePageRequest`.
  - `IKeyProvider` (current key and key by id, both async) and `SnapshotKey`
    (id and 32 bytes of key material).
  - `FlowInstanceNotFoundException`, `FlowInstanceConflictException`.
- Every new public type and member has an XML doc comment (parent D-8).

## Edge cases
- Save of an id that is not stored: not-found failure (AC-005).
- Two saves at the same time: one conflict (AC-001).
- A save that the state machine rejects: a failure, no write, the revision does
  not change (as in 003.2).
- The key provider fails or returns no current key: the operation fails and
  nothing is written.
- An empty page: no summaries and a null cursor.
- An instance created and listed in the same tick: the id breaks the tie in the
  order.

## Open questions
- [x] OQ-007: Resolved by DEC-1.
- [x] OQ-010: Resolved by DEC-7.
- [x] Paging: resolved by DEC-6.
- [x] OQ-017 (from 003.2): resolved by DEC-3.
- [x] Encryption mandatory or optional: mandatory (DEC-4). Decided by the
      maintainer on 2026-12-13.
- [x] Listing returns `IFlow` or summaries: summaries (DEC-5). Decided by the
      maintainer on 2026-12-13.

## Exceptions to the constitution
- None

## Changelog
- 2026-12-13: spec detailed from the skeleton. Encryption mandatory and listing
  by summaries decided by the maintainer; DEC-1 to DEC-9 proposed for review.
