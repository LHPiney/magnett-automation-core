---
id: 003.3
parent: 003
depends-on: [003.1, 003.2]
status: implemented         # draft | in-review | reviewed | approved | implemented (see specs/README.md)
size: standard           # small | standard (see specs/README.md)
---

# 003.3: Repository contract and persistence

## Problem
`IFlowRepository` stores live `IFlow` objects, writes the flow and its state in
two separate dictionaries, and lists every flow in a state with no paging. The
vault validates a state change and writes it in two calls, so two concurrent
saves can both pass validation (OQ-017 in 003.2). Nothing is encrypted, and
nothing can be removed. A database implementation cannot be added safely with
this contract (parent 003, gaps 1, 4, 7, 9 and 10).

## Scope
- An instance repository contract that stores encrypted snapshots (003.1) with
  the metadata needed to query them, not live objects.
- One atomic write per save, with optimistic concurrency that the caller can
  see.
- State transitions written in the same atomic call as the record, so 003.5
  can build the history on them.
- Listing by state with cursor paging, returning summaries.
- Purge of finished instances: the snapshot is removed, the summary and the
  transitions stay as the record of how the instance ended.
- Encryption of every stored snapshot with a key supplied by the host (OQ-005
  of 003.1).
- `FlowVault` reads and writes instances only through that contract.
- `InMemoryFlowRepository` rewritten for the new contract, kept as the test and
  development implementation.
- `docs/flow-vault-events.md` updated for the changed vault methods.

## Out of scope
- A database implementation (separate spec).
- Where definitions are stored (003.4, OQ-002 of the parent). The record
  already carries the definition key and version, which narrows 003.4.
- The history read model and its vault API (003.5). 003.3 only stores the
  transitions and reads them back at repository level.
- Which events stay in v1, new events, and the release entry (003.6). No event
  is added in 003.3. In particular, a purge sends no event in 003.3; 003.6
  decides the purge event (constitution section 4).
- Automatic retention policies. 003.3 purges one finished instance on request.
- Removing the summary and transitions of an instance. They hold no flow data
  (DEC-2), so they are kept as history.
- A flow output: context fields that the definition declares as the result of
  the flow (for example `field1` and `subcontext1.field2`), kept with the
  summary after a purge. It is a definition concept, related to the output
  mappings between contexts. Deferred to its own spec; see the open questions.
- Key rotation tooling. Records carry the id of the key that encrypted them, so
  a rotation can be added later without a format change.
- Leases or locks between orchestrators. Conflicts are detected (DEC-3), not
  prevented.
- Multi-tenancy.

## User stories
- US-001 (priority: P1): As a host developer, I want to plug in my own storage
  by implementing one small contract, so that the vault works on my database
  without changes.
- US-002 (priority: P1): As a host operator, I want every stored instance to be
  encrypted with a key I control, so that no flow data is kept in clear in a
  repository.
- US-003 (priority: P1): As an orchestrator, I want a save to fail when the
  instance changed after I loaded it, so that I never overwrite newer data.
- US-004 (priority: P2): As an operator, I want to list instances in a state
  page by page, so that the list stays fast with many instances.
- US-005 (priority: P2): As a host operator, I want to purge the data of a
  finished instance and still see that it existed and how it ended, so that
  stored flow data does not grow without limit, personal data can be erased,
  and I keep a history of finished work.

## Decisions
- DEC-1 (OQ-007): 003.3 defines only an instance repository,
  `IFlowInstanceRepository`. It replaces `IFlowRepository`. Definition storage
  is decided in 003.4, which can add its own contract without renaming this one.
- DEC-2: The repository stores bytes it cannot read. The vault builds the
  snapshot (003.1 `FlowSnapshotBuilder`), writes it with
  `JsonFlowSnapshotFormat`, encrypts the bytes and hands a record to the
  repository. A repository implementation never sees a plain snapshot, so it
  cannot store one in clear. Record metadata (id, state, definition key and
  version, times, revision, key id) and transitions are stored in clear by
  design, so they can be queried; only the snapshot is encrypted.
- DEC-3 (OQ-017 of 003.2, OQ-C): Optimistic concurrency, visible to the
  caller. Every record has a `Revision`. `AddAsync` ignores `record.Revision`
  and stores revision 1. `UpdateAsync(record, expectedRevision, ...)` and
  `PurgeAsync(id, expectedRevision, ...)` succeed only when the stored revision
  equals `expectedRevision`; both ignore `record.Revision` and store
  `expectedRevision + 1`. `UpdateAsync` on a purged record fails with a
  `FlowInstanceConflictException`. The vault returns each instance as a
  `FlowInstance` (the `IFlow` and the revision it was read at), and
  `SaveInstanceAsync` takes that `FlowInstance`. A save made with an instance
  read before another save fails with a conflict, so no update is lost. After a
  conflict, the orchestrator reloads the instance with `GetInstanceAsync`. The
  revision is an optimistic-concurrency token, not a security boundary.
- DEC-4: Encryption is mandatory. `FlowVault` requires an `IKeyProvider` and
  fails at construction when `AesGcm.IsSupported` is false. The algorithm is
  AES-256-GCM with a random 12-byte nonce per write and a 16-byte tag. The
  stored payload is an envelope version byte, the nonce, the ciphertext and the
  tag, in that order. The associated data is the envelope version byte, the
  instance id (16 bytes) and the UTF-8 key id, so a payload moved to another
  record or relabelled with another key fails to decrypt. After decryption the
  vault checks that the snapshot's instance id, state, and definition key and
  version equal the record's; a mismatch is a `FlowSnapshotException`, so a
  change to the clear metadata is detected. The vault decrypts and checks
  before every read and before every purge.
- DEC-5 (listing): The vault lists summaries, not `IFlow`. A summary has the
  instance id, state, definition key and version, revision, creation and update
  times, and the purge time (null while the snapshot is stored). To work with
  an instance, the caller asks for it by id.
- DEC-6 (paging): Cursor paging ordered by creation time, then by instance id.
  Each repository defines the order of the id and keeps it stable. The cursor
  is an opaque string. Creation time never changes, so a page is stable while
  instances are updated without a change of state. An instance that changes
  state during a listing may appear in, or be missing from, later pages. The
  page size is between 1 and 500, validated by the `FlowInstancePageRequest`
  constructor.
- DEC-7 (OQ-010): `FlowVault.Create(registry, eventBus, logger)`, which
  hard-codes `InMemoryFlowRepository`, is removed. `InMemoryFlowRepository`
  stays public for tests and development, and the host passes it explicitly.
- DEC-8 (time): The vault takes a `TimeProvider` for creation, update,
  transition and purge times, so tests control the clock
  (`.claude/rules/testing.md`). It defaults to `TimeProvider.System`. A purge
  sets `UpdatedAt` to `PurgedAt`. `FlowSnapshotBuilder.Build` gains an optional
  `TimeProvider` for `GeneratedAt`, and the vault passes its own. The vault
  truncates times to whole microseconds before writing, so database precision
  cannot reorder the cursor. A restored record's `CreatedAt` is the restore
  time. Event timestamps keep `DateTime.UtcNow`; moving them to the clock
  belongs to 003.6.
- DEC-9: A finished instance (`Completed` or `Failed`) has no node to run, so
  `GetInstanceAsync` cannot rebuild it as an `IFlow`. It returns a failure,
  with no exception, whose message names the state. The data of any instance
  that is not purged is read with `GetSnapshotAsync`, which returns the
  decrypted `FlowSnapshot`. `FlowSnapshotRestorer` (003.1) rebuilds its context.
- DEC-10 (failure model): Repository and key provider methods take a
  `CancellationToken` and return `Result` or `Result<T>`. A not-found or
  conflict outcome is a failure carrying `FlowInstanceNotFoundException` or
  `FlowInstanceConflictException`; it is not thrown. Invalid arguments (a null
  record, a page size out of range, a transition that does not match its
  record) throw, as programmer errors (`.claude/rules/coding-standards.md`).
- DEC-11 (vault sequences): success and state-change events, and the state
  machine dispatch, happen only after a successful write (OQ-016 of 003.2). A
  failed or conflicting write sends only the existing failure event
  (`FlowInstanceSaveFailedEvent` for save and restore,
  `FlowInstanceCreationFailedEvent` for create), as in 003.2 AC-013. The event
  set is revisited in 003.6.
  - Create: get the latest definition; build the snapshot (`Running`, initial
    node); write, encrypt; `AddAsync` with the transition none → `Running`;
    then send the vault events. Returns the `FlowInstance` at revision 1.
  - Restore: the 003.2 checks; encrypt the caller's snapshot as given, so it
    keeps its `GeneratedAt`; build the record from it; `AddAsync` with the
    transition none → snapshot state; a conflict means the id is already
    stored, purged or not (the `ExistsAsync` pre-check is removed). Then the
    vault events. Returns the `FlowInstance` at revision 1.
  - Save: `GetAsync(id)` (not found → `FlowInstanceNotFoundException`); the
    stored record is purged → failure naming the purge, no write; the stored
    revision differs from the instance revision → conflict, no write; when the
    state changes, check it with `FlowStateTransitions.TryGetAction` (rejected
    → failure, no write); saving the stored state again needs no check (003.2);
    for `Running` or `Paused`, a null `CurrentNodeKey` is a failure; build the
    snapshot with the record's definition key and version; write, encrypt with
    the current key; `UpdateAsync(record, instance.Revision, transition)` with
    the record's `DefinitionKey`, `DefinitionVersion` and `CreatedAt` copied
    unchanged, and with the transition stored state → new state only when the
    state changes; only then dispatch the transient machine and send the vault
    events. Returns a `FlowInstance` with the same `IFlow` and the new
    revision.
  - Get and GetSnapshot: `GetAsync`; `PurgedAt` set → failure naming the
    purge, no decryption; decrypt and check (DEC-4); for `GetInstanceAsync`, a
    finished state is a failure (DEC-9), and `Running` or `Paused` is restored
    as in 003.2 FR-009; each call returns a new `IFlow`.
  - Purge: `GetAsync`; a state other than `Completed` or `Failed` → failure,
    nothing changed; already purged → success without calling `PurgeAsync`;
    decrypt and check (DEC-4), a mismatch is a `FlowSnapshotException` and
    nothing is purged; `PurgeAsync(id, stored.Revision, purgedAt)`, which
    removes the payload, sets `PurgedAt` and `UpdatedAt` and stores the next
    revision in one call. `PurgeAsync` does not check the state; the vault
    does. A purge appends no transition, because it changes no state. A purge
    that loses a race to a save fails with `FlowInstanceConflictException`.
- DEC-12 (OQ-B, transitions): `AddAsync` takes one transition and
  `UpdateAsync` takes an optional one, and the repository writes it in the same
  atomic call as the record. A transition (`FlowInstanceTransition`) has the
  instance id, the previous state (null at creation or restore), the new state,
  the revision it produced and the time. The repository throws
  `ArgumentException` when a transition's instance id differs from the
  record's, or its revision differs from the revision being stored (1 for add,
  `expectedRevision + 1` for update). The repository reads them back with
  `GetTransitionsAsync(id)`, which returns
  `Result<IReadOnlyList<FlowInstanceTransition>>` in revision order; a purged
  instance keeps its transitions. This answers OQ-005 of 003.5 at storage level
  (append-only transitions); 003.5 keeps the read model and the vault API, and
  adds any field it needs before the 1.0.0 release.

## Requirements
- FR-001 (from parent): the vault reads and writes instances only through
  `IFlowInstanceRepository`.
- FR-002: a save of an instance writes its snapshot, state, metadata and
  transition in one repository call. A reader sees the record before or after
  that call, never a mix. Records are immutable; `InMemoryFlowRepository`
  copies payload bytes on write and on read.
- FR-003: an update or a purge with a revision that is not the stored one
  fails with a `FlowInstanceConflictException` and changes nothing.
- FR-004: adding an instance whose id is already stored, purged or not, fails
  with a `FlowInstanceConflictException` and changes nothing.
- FR-005: reading, updating, purging, getting the snapshot of, or reading the
  transitions of an id that is not stored fails with a
  `FlowInstanceNotFoundException`.
- FR-006: listing by state returns at most the page size of summaries, ordered
  by creation time then id, and a cursor for the next page, or null on the last
  page.
- FR-007: every payload handed to a repository is encrypted (DEC-4).
- FR-008: a payload that cannot be decrypted (unknown key id, wrong key,
  altered bytes, payload of another instance) or whose snapshot does not match
  its record makes the read or the purge fail with a `FlowSnapshotException`.
  No partial instance is returned and nothing is purged.
- FR-009: `GetInstanceAsync` rebuilds a `Running` or `Paused` instance from its
  stored snapshot, with the stored id, context, current node and revision (same
  rules as `RestoreInstanceAsync` in 003.2).
- FR-010: `GetSnapshotAsync` returns the decrypted snapshot of an instance in
  any state, unless it is purged.
- FR-011: an update never changes the stored `DefinitionKey`,
  `DefinitionVersion` or `CreatedAt`.
- FR-012: saving `Running` or `Paused` when the flow's `CurrentNodeKey` is null
  fails, and nothing is written.
- FR-013: a save made with a `FlowInstance` whose revision is not the stored one
  fails with a `FlowInstanceConflictException`, and nothing is written.
- FR-014: `PurgeInstanceAsync` removes the stored snapshot of a `Completed` or
  `Failed` instance and keeps its summary and transitions. A purged instance is
  still listed by its state, with its purge time. For any other state the purge
  fails and nothing changes. A second purge succeeds without calling
  `PurgeAsync`, and changes nothing.
- FR-015: every write that creates an instance or changes its state appends one
  transition in the same repository call. A failed or conflicting write, and a
  purge, append none.
- FR-016: `GetSnapshotAsync`, `GetInstanceAsync` and `SaveInstanceAsync` on a
  purged instance fail without an exception, with a message that names the
  purge, and write nothing.
- NFR-001: one contract test suite runs against every repository
  implementation in the test projects, so a new implementation proves the same
  behaviour.
- NFR-002: tests use a fixed clock and fixed keys. No sleeps, no wall-clock
  assertions.
- NFR-003: the Server builds for net8.0 to net11.0 and tests run on net10.0 and
  net11.0 (parent NFR-001). Verified by the CI build matrix (manual check).

## Acceptance criteria
- AC-001a (FR-003): Given a stored record at revision 1, when `UpdateAsync` is
  called twice with expected revision 1, one after the other, then the first
  succeeds and stores revision 2, and the second fails with a
  `FlowInstanceConflictException` and changes nothing.
- AC-001b (FR-013, DEC-3): Given an instance read at revision 1 by two callers,
  when the first saves it and then the second saves its copy, then the first
  save returns revision 2 and the second fails with a
  `FlowInstanceConflictException`, the stored record is the first caller's, no
  success or state-change event and no state machine event is sent for the
  second save, and a `FlowInstanceSaveFailedEvent` is sent.
- AC-001c (FR-013, DEC-3): Given a test repository that changes the record
  between `GetAsync` and `UpdateAsync`, when `SaveInstanceAsync` runs, then it
  fails with a `FlowInstanceConflictException`, no success or state-change
  event and no state machine event is sent, and a
  `FlowInstanceSaveFailedEvent` is sent.
- AC-002 (FR-001, NFR-001): Given the contract test suite, when it runs against
  `InMemoryFlowRepository` and against a second test implementation that
  serializes records, then every test passes on both.
- AC-003 (FR-001): Given a vault built with a test repository other than the
  in-memory one, when an instance is created, saved as `Paused` and read back,
  then the read-back flow has the same id, context values and current node, and
  listing `Paused` returns its summary at revision 2.
- AC-004 (FR-004): Given a stored instance, when `RestoreInstanceAsync` is
  called with a snapshot of the same id, then it fails with a
  `FlowInstanceConflictException` and the stored record does not change.
- AC-005 (FR-005): Given an id that is not stored, when `GetInstanceAsync`,
  `GetSnapshotAsync`, `SaveInstanceAsync` or `PurgeInstanceAsync` is called,
  then the result is a failure with a `FlowInstanceNotFoundException`.
- AC-006 (FR-006): Given five `Running` instances and three `Paused` ones,
  created at known times, when `Running` instances are listed with page size
  2, then the pages hold 2, 2 and 1 summaries in creation order, the last page
  has a null cursor, and no `Paused` instance appears.
- AC-007 (FR-006, FR-011): Given a listing in progress, when an instance of the
  first page is updated without a change of state, then the next page neither
  repeats nor skips an instance.
- AC-008 (FR-006): Given a page size of 0 or 501, when a
  `FlowInstancePageRequest` is built, then it throws
  `ArgumentOutOfRangeException`. Given a cursor that the repository did not
  produce, when a listing is requested, then the result is a failure carrying
  an `ArgumentException`.
- AC-009 (FR-007, DEC-2): Given a context field whose value is a known ASCII
  string of at least 16 characters, when the instance is created and saved,
  then no payload handed to the repository contains that string in UTF-8, and
  each record carries the id of the current key.
- AC-010 (FR-008): Given a stored record, when its payload is decrypted with
  another key, when one byte of the payload is changed, when the payload is
  moved to a record with another id, or when the record's state is changed in
  storage, then the read fails with a `FlowSnapshotException`.
- AC-011 (FR-008): Given a record encrypted with key A, when the current key
  becomes B and the provider still knows A, then the record is read with A and
  the next save encrypts it with B.
- AC-012 (FR-009): Given a stored `Paused` instance at node N, when
  `GetInstanceAsync` is called and the flow is run, then the first node executed
  is N.
- AC-013 (FR-010, DEC-9): Given a stored `Completed` instance, when
  `GetInstanceAsync` is called, then it fails without an exception and the
  message names the state; when `GetSnapshotAsync` is called, then it returns
  the snapshot with the stored context values and a null current node.
- AC-014 (DEC-8, NFR-002): Given a vault with a fixed clock, when an instance is
  created, later saved and then purged, then its summary shows the creation,
  update and purge times from that clock, and the snapshot's `GeneratedAt` and
  the transitions use the clock time.
- AC-015 (FR-011): Given a stored record, when it is updated, then its
  `DefinitionKey`, `DefinitionVersion` and `CreatedAt` are unchanged (contract
  suite).
- AC-016 (FR-012): Given a flow whose `CurrentNodeKey` is null, when it is saved
  as `Running` or `Paused`, then the save fails and the stored record does not
  change.
- AC-017 (DEC-11): Given a save that the state machine rejects, or that fails
  in the repository, then no success or state-change event and no state
  machine event is sent, and a `FlowInstanceSaveFailedEvent` is sent.
- AC-018 (FR-014, FR-016): Given a `Completed` instance, when it is purged,
  then listing `Completed` instances still returns its summary with the purge
  time, its transitions are unchanged, and `GetSnapshotAsync`,
  `GetInstanceAsync` and `SaveInstanceAsync` fail without an exception, with a
  message that names the purge. Given a `Running` or `Paused` instance, when
  its purge is requested, then it fails and the instance is unchanged.
- AC-019 (FR-015, DEC-12): Given an instance created, saved as `Paused`, saved
  again as `Paused` and saved as `Running`, when its transitions are read from
  the repository, then they are none → `Running` (revision 1), `Running` →
  `Paused` (revision 2) and `Paused` → `Running` (revision 4), in that order.
- AC-020 (FR-015): Given an update that fails with a conflict, and a purge,
  when the transitions are read, then neither appended one (contract suite).
- AC-021 (FR-014): Given a purged instance, when `PurgeInstanceAsync` is called
  again, then it succeeds and the stored revision and `PurgedAt` do not change.
- AC-022 (FR-003, DEC-3): Given a stored record, when `PurgeAsync` is called
  with a stale revision, or `UpdateAsync` is called on a purged record, then it
  fails with a `FlowInstanceConflictException` and changes nothing (contract
  suite).
- AC-023 (FR-002): Given a record added with payload P, when the caller changes
  P afterwards, or changes the payload returned by `GetAsync`, then a new
  `GetAsync` returns the original bytes (contract suite).
- AC-024 (FR-005, DEC-12): Given an id that is not stored, when
  `GetTransitionsAsync` is called, then it fails with a
  `FlowInstanceNotFoundException` (contract suite).
- AC-025 (DEC-12, DEC-10): Given a transition whose instance id or revision
  does not match the record being written, when `AddAsync` or `UpdateAsync` is
  called, then it throws `ArgumentException` and nothing is written (contract
  suite).
- AC-026 (FR-008, DEC-4): Given a `Running` record whose state was changed to
  `Completed` in storage, when it is purged, then the purge fails with a
  `FlowSnapshotException` and the payload is kept.

## API impact
All changes are in `Magnett.Automation.Server`, which is unreleased (`0.1.0`,
target `1.0.0`, parent D-1). Breaking changes are allowed there; the release
entry is written in 003.6, as the parent decided. Core does not change.

- Breaking:
  - `IFlowRepository` is removed. Replaced by `IFlowInstanceRepository`:
    - `Task<Result> AddAsync(FlowInstanceRecord, FlowInstanceTransition,
      CancellationToken)`
    - `Task<Result<FlowInstanceRecord>> GetAsync(Guid, CancellationToken)`
    - `Task<Result> UpdateAsync(FlowInstanceRecord, long expectedRevision,
      FlowInstanceTransition?, CancellationToken)`
    - `Task<Result> PurgeAsync(Guid, long expectedRevision, DateTime purgedAt,
      CancellationToken)`
    - `Task<Result<FlowInstancePage>> ListByStateAsync(FlowState,
      FlowInstancePageRequest, CancellationToken)`
    - `Task<Result<IReadOnlyList<FlowInstanceTransition>>>
      GetTransitionsAsync(Guid, CancellationToken)`

    `GetStateAsync`, `UpdateStateAsync` and `ExistsAsync` have no use case and
    are not kept. Migration: implement the new contract; run the contract test
    suite against it.
  - `InMemoryFlowRepository` implements `IFlowInstanceRepository`.
  - `FlowVault` constructor and `Create` take an `IKeyProvider` and an optional
    `TimeProvider`. The `Create` overload without a repository is removed
    (DEC-7). Migration: pass `InMemoryFlowRepository.Create()` explicitly.
  - `CreateInstanceAsync`, `GetInstanceAsync` and `RestoreInstanceAsync` return
    `Task<Result<FlowInstance>>` instead of `Task<Result<IFlow>>`. Migration:
    use `FlowInstance.Flow`, and keep the `FlowInstance` to save it.
  - `SaveInstanceAsync(IFlow, FlowState, CancellationToken)` becomes
    `SaveInstanceAsync(FlowInstance, FlowState, CancellationToken)` and returns
    `Task<Result<FlowInstance>>` with the same `IFlow` and the new revision.
    Migration: pass the instance returned by the last create, get, restore or
    save.
  - `IFlowVault.GetRunningInstancesAsync` is replaced by
    `ListInstancesAsync(FlowState, FlowInstancePageRequest, CancellationToken)`,
    which returns `Task<Result<FlowInstancePage>>`. Migration: list `Running`
    and follow `NextCursor`.
  - `IFlowVault.GetInstanceAsync` fails for a finished instance (DEC-9) and
    returns a new `IFlow` on each call; a pause request made on an earlier
    `IFlow` is not kept.
  - `CreateInstanceAsync` and `SaveInstanceAsync` fail for a context that the
    snapshot rejects (generic, nested or scoped fields, 003.1).
  - Every `FlowVault` test that mocks `IFlowRepository` is rewritten against the
    new contract. Tests of `FlowInstanceSaveFailedEvent` keep their assertions.
- Added:
  - `IFlowVault.GetSnapshotAsync(Guid, CancellationToken)` returning
    `Task<Result<FlowSnapshot>>` (FR-010), and
    `IFlowVault.PurgeInstanceAsync(Guid, CancellationToken)` returning
    `Task<Result>` (FR-014).
  - `public sealed record FlowInstance(IFlow Flow, long Revision)`; the
    constructor throws on a null flow or a revision below 1.
  - `FlowInstanceRecord`, `FlowInstanceSummary`, `FlowInstancePage`,
    `FlowInstancePageRequest`, `FlowInstanceTransition`. `FlowInstanceRecord`
    and `FlowInstanceSummary` carry a nullable `PurgedAt`; the record's payload
    is null once purged.
  - `IKeyProvider` (current key and key by id, both async with a
    `CancellationToken`) and `SnapshotKey`. `SnapshotKey` is a class, not a
    record; it validates a non-empty key id and exactly 32 bytes of key
    material, and its `ToString` never prints the material.
  - `FlowInstanceNotFoundException`, `FlowInstanceConflictException`.
  - Optional `TimeProvider` parameter on `FlowSnapshotBuilder.Build`
    (non-breaking).
- Every new public type and member has an XML doc comment (parent D-8).

## Test assets
- An abstract contract suite in
  `test/Magnett.Automation.Server.UnitTest/Repositories/`, run by
  `InMemoryFlowRepository` and by a second fake that serializes records.
- A fixed `TimeProvider` fake and a fixed `IKeyProvider` fake in the test
  project's `Fakes/` folder. No new package is added.

## Edge cases
- Save of an id that is not stored: not-found failure (AC-005).
- Two saves from the same read: one conflict (AC-001b).
- A save that the state machine rejects: a failure, no write, no success
  event, no transition, the revision does not change (AC-017).
- Saving the stored state again: the revision grows, no transition is appended
  (AC-019).
- Purging an instance that is not finished: a failure (AC-018).
- Purging twice: success, no change (AC-021).
- Saving a purged instance: failure naming the purge; nothing is written
  (FR-016).
- Restoring a snapshot whose id belongs to a purged record: conflict (FR-004);
  a purged id is never reused.
- `AddAsync` with an existing id appends no transition (FR-015).
- The key provider fails or returns no current key: the operation fails and
  nothing is written.
- An empty page: no summaries and a null cursor.
- An instance created and listed in the same tick: the id breaks the tie.

## Risks
- Replaying an older payload of the same instance, together with its older
  metadata, is not detected; the revision is in clear and is not authenticated.
- Random nonces: a key must be rotated well before 2^32 writes.
- 003.5 may need more fields in `FlowInstanceTransition`; it changes the type
  before the 1.0.0 release, which breaks no published API.

## Open questions
- [x] OQ-007: Resolved by DEC-1.
- [x] OQ-010: Resolved by DEC-7.
- [x] Paging: resolved by DEC-6.
- [x] OQ-017 (from 003.2): resolved by DEC-3 and DEC-11.
- [x] Encryption mandatory or optional: mandatory (DEC-4). Decided by the
      maintainer on 2026-12-13.
- [x] Listing returns `IFlow` or summaries: summaries (DEC-5). Decided by the
      maintainer on 2026-12-13.
- [x] OQ-A: Finished instances can be purged in 003.3 (FR-014): the snapshot
      is removed, the summary and transitions are kept as history. Retention
      policies are out of scope. Decided by the maintainer on 2026-12-13.
- [x] OQ-B: Transitions are written in the same atomic call as the record
      (DEC-12). Decided by the maintainer on 2026-12-13.
- [x] OQ-C: The revision is exposed through `FlowInstance`, so a stale save is a
      conflict (DEC-3). Decided by the maintainer on 2026-12-13.
- [x] OQ-D (deferred): Should a finished flow keep a declared output besides its
      state, so that a purge keeps more than the summary? Deferred by the
      maintainer on 2026-12-13 to a later spec, together with the output
      mappings between contexts. The purge in 003.3 may be revisited then; the
      summary and transitions it keeps do not block an output field.

## Exceptions to the constitution
- None. The Server release entry is written in 003.6 by parent D-1. The purge
  event is deferred to 003.6 (Out of scope).

## Changelog
- 2026-12-20: 003.5 pages `GetTransitionsAsync` (it takes a `FlowInstancePageRequest`
  and returns a page of transitions instead of the whole list). DEC-12 and AC-019,
  AC-024 are read with that change; see 003.5 FR-001.
- 2026-12-13: implemented in PR #53. Every acceptance criterion (AC-001a to
  AC-026) maps to a test; the repository contract suite runs on the in-memory
  repository and on a serializing fake. Server line coverage is 95.0%. Open
  verifications: the Server release notes entry is written in 003.6; the
  `AesGcm.IsSupported == false` path is checked by review only.
- 2026-12-13: plan approval. Save checks the purge before the revision, so a
  save on a purged instance reaches the purge message (FR-016, AC-018); with
  the revision first it was always a conflict.
- 2026-12-13: approved by the maintainer.
- 2026-12-13: flow output after purge recorded as out of scope and deferred
  (OQ-D), at the maintainer's request.
- 2026-12-13: second architect review applied. Failed writes keep sending the
  existing failure events (003.2 AC-013); same-state saves need no transition
  check; saving, reading or updating a purged record fails; repository purge
  semantics defined (no state check, no transition, idempotent at vault
  level); purge decrypts and checks first; one transition per write, validated
  by the repository; `GetTransitionsAsync` return type and not-found failure;
  restore encrypts the caller's snapshot as given; `FlowInstance` shape and
  return types stated; AC-022 to AC-026 added; 003.5 OQ-005 answered at
  storage level and the purge event deferred to 003.6.
- 2026-12-13: maintainer answers. OQ-A: purge of finished instances added,
  keeping the summary and transitions as history (FR-014, FR-016, AC-018,
  AC-021). OQ-B: transitions written atomically with the record and
  read back at repository level (DEC-12, FR-015, AC-019, AC-020). OQ-C: the
  revision is exposed through `FlowInstance` (DEC-3, FR-013, AC-001b). Ready for
  a second review.
- 2026-12-13: architect review applied. AC-001 split into a contract test and a
  vault test; DEC-10 (failure model) and DEC-11 (vault sequences, events after
  the write) added; encryption authenticates the key id and checks the record
  metadata after decryption; FR-011, FR-012, AC-015 to AC-017, test assets and
  risks added; `FlowSnapshotBuilder.Build` gains an optional `TimeProvider`.
- 2026-12-13: spec detailed from the skeleton. Encryption mandatory and listing
  by summaries decided by the maintainer.
