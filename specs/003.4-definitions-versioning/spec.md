---
id: 003.4
parent: 003
depends-on: [003.3]
status: implemented       # draft | in-review | reviewed | approved | implemented (see specs/README.md)
size: standard           # small | standard (see specs/README.md)
---

# 003.4: Definition repository and versioning of instances

## Problem
A flow is a definition (a key and a version) plus instances. Instances are
stored as snapshots (003.1, 003.3) and each record already carries its
definition key and version. Definitions have no home. `IFlowDefinitionRegistry`
mixes loading files, validation, configuration and a memory cache, and it keeps
definitions only in memory. A host cannot persist them, and
`InMemoryFlowDefinitionCache.SetAsync` replaces a definition with the same key
and version, so an instance created on version N can be restored on different
content that still says N (parent 003, gap 6). A future designer and a database
or remote store need one abstract place to read and add versioned definitions.
A host also has no public way to give a Core definition a key and a version:
`FlowDefinitionBuilder` always produces a Guid key and version 1, so a host
cannot publish version 2 of a named flow.

## Scope
- Core: `IFlowDefinitionRepository` replaces `IFlowDefinitionRegistry`: read a
  definition by key and optional version, and add a new one. A key and version
  is immutable once added.
- Two implementations in Core: in memory, and a folder of JSON files, so a host
  can work with static files and no database or server.
- Two typed failure exceptions in Core: not found and already exists.
- Core: `FlowDefinitionBuilder.Create(string key, int version)`, so a host can
  build a named, versioned definition and add it to a repository (DEC-12).
- The JSON file format is the existing definition model (`key`, `version`,
  `initialNode`, `nodes`, `links`), which `JsonFlowDefinitionLoader` already
  reads and writes.
- Server: `FlowVault` publishes and reads definitions through the repository.
- Behaviour when the stored version is not in the repository.
- Docs and Core release notes.

## Out of scope
- A database or remote implementation. The contract allows one; it is a
  separate spec.
- Definition editing, drafts or a designer.
- Listing keys or versions, deleting or retiring a version. No use case yet.
- Comparing the content of two definitions with the same key and version.
- Migrating a running instance to a newer version.
- Watching the folder for changes: the file repository reads on every `GetAsync`
  and keeps no cache.
- Making `FlowDefinition` or the model mapper public, or a public way to turn a
  `FlowDefinitionModel` into a definition.
- Server release notes: written in 003.6, as the parent decided.

## User stories
- US-001 (priority: P1): As an orchestrator, I want an instance to run the
  definition version it was created with, so that publishing a new version
  never changes a flow that is already running.
- US-002 (priority: P1): As a host developer, I want to keep definitions as JSON
  files in a folder, so that I can run a static server with no database.
- US-003 (priority: P1): As a host developer, I want to plug my own definition
  store (database, remote) behind one small contract, so that the vault works on
  it without changes.
- US-004 (priority: P2): As a host developer, I want a clear failure when a
  stored version is no longer available, so that I can add it back and retry.
- US-005 (priority: P1): As a host developer, I want to build a definition with
  the key and version I choose, so that I can publish a new version of a named
  flow from code.

## Decisions
- DEC-1 (OQ-002, rename): the abstraction lives in Core, next to the definition
  model and the JSON loader. `IFlowDefinitionRepository` replaces
  `IFlowDefinitionRegistry`, `FlowDefinitionRegistry`, `IFlowDefinitionCache`
  and `InMemoryFlowDefinitionCache`. The Server does not define its own
  contract. Decided by the maintainer on 2026-12-14.
- DEC-2 (contract): in namespace `Magnett.Automation.Core.WorkFlows.Definitions`
  (file `WorkFlows/Definitions/IFlowDefinitionRepository.cs`):
  - `Task<Result<IFlowDefinition>> GetAsync(string key, int? version = null, CancellationToken ct = default)`
    returns the definition, the latest version when `version` is null.
  - `Task<Result> AddAsync(IFlowDefinition definition, CancellationToken ct = default)`
    stores it and fails when the key and version already exist.
  - Not found and already-exists are failures, not exceptions (DEC-10). A key
    that breaks the safe-key rule or a version of zero or less is a failed
    `Result` carrying `ArgumentException`. Only a null argument (null key, null
    definition) throws `ArgumentNullException`
    (`.claude/rules/coding-standards.md`).
  - `AddAsync` is atomic: two concurrent adds of the same key and version leave
    one winner and one failure, within the limits of DEC-4. This replaces the
    check-then-write race.
  - Order of checks on `AddAsync`, in both repositories: null definition
    (throws); cancelled token (throws, DEC-11); safe key and version (invalid
    input); then, in the file repository only, the Core-definition check
    (`NotSupportedException`, DEC-5) and the validator (invalid definition,
    DEC-5). A version of zero or less is therefore always classified as invalid
    input, never as an invalid definition. Order on `GetAsync`: null key
    (throws); cancelled token (throws); safe key and version (invalid input);
    then the read.
- DEC-3 (immutable versions): a definition is never replaced. Adding the same
  content again also fails, with no content comparison. A new version number is
  the only way to change a definition. `FlowVault.PublishDefinitionAsync` passes
  the failure through and sends `FlowDefinitionPublishFailedEvent`.
  Versions need not be contiguous: adding version 3 when only version 1 exists
  is legal, and adding version 1 after version 2 leaves version 2 as the
  latest. The latest version is always the highest number.
- DEC-4 (file repository): `FileFlowDefinitionRepository` stores one file per
  version at `<directory>/<folder>/<version>.json`, where `<folder>` is the key
  in lower case (invariant).
  - Construction: the constructor resolves `directory` to a full path once
    (`Path.GetFullPath`) and does not touch the file system. A null directory
    throws `ArgumentNullException`; an empty or white-space directory throws
    `ArgumentException`. The directory does not need to exist: `AddAsync`
    creates it and the key folder (tolerating that they exist), and `GetAsync`
    on a missing directory or key folder returns the not-found failure.
  - Version file names: when `GetAsync` looks for the latest version it lists
    `*.json` in the key folder and keeps a file only when its stem parses as an
    `int` with `NumberStyles.None` and `CultureInfo.InvariantCulture`, the value
    is greater than zero, and the stem equals
    `value.ToString(CultureInfo.InvariantCulture)`. So `01.json`, `+1.json`,
    `-1.json`, `0.json`, ` 1.json` and a stem above `int.MaxValue` (parse
    overflow) are not versions and are ignored, as are `.<guid>.tmp` and
    `.<version>.lock` files. The
    latest version is the highest value. `GetAsync(key, n)` opens `<n>.json`
    directly and lists nothing.
  - Add, after the checks of DEC-2: create the folders; write the JSON to a
    temporary file in the key folder named `.<guid>.tmp` (never a version name),
    opened with `FileMode.CreateNew`; flush it to disk
    (`FileStream.Flush(true)`) and dispose it before the move, so a crash never
    leaves a truncated file under a version name; then publish it with the
    lock-file protocol below. The exclusive step is the `FileMode.CreateNew`
    lock file, not the move.
  - Temporary file cleanup: a `finally` block deletes the temporary file on
    every failure and on cancellation, once it exists. The delete is best
    effort: an exception from it is swallowed and never replaces the original
    failure or `OperationCanceledException`. A temporary file left by a crash
    or a failed delete is never removed by the repository; `GetAsync` ignores
    it (version file names above).
  - Mapping a failed move: on `IOException` or `UnauthorizedAccessException`,
    if `File.Exists(final)` the result is the already-exists failure; otherwise
    it is an I/O failure carrying the original exception (DEC-10). Any other
    I/O error on add (creating folders, writing the temporary file) is an I/O
    failure too.
  - Exclusiveness of `File.Move(overwrite: false)`: it is not exclusive on
    Unix. A plan-phase experiment on macOS (APFS; .NET 8, 10 and 11) with N
    concurrent callers moving different temporary files to the same final path
    saw two or more callers succeed in 2,686 of 2,700 trials: the last rename
    wins and the content of one winner remains; the losers get an `IOException`
    (EEXIST) with `File.Exists(final)` true. The likely cause, not verified in
    the .NET source, is a check of the destination followed by `rename()`,
    which overwrites. With a destination that already exists before the call
    the move throws `IOException` and `File.Exists(final)` is true; with a
    directory named `1.json` as destination it throws `IOException` and
    `File.Exists(final)` is false. On Windows, `MoveFileEx` without
    `MOVEFILE_REPLACE_EXISTING` is documented as exclusive. The repository
    therefore never relies on the move for exclusiveness and always uses this
    protocol, after the temporary file is written, flushed (`Flush(true)`) and
    disposed:
    1. Acquire an in-process stripe: one of 32 static `SemaphoreSlim`
       instances, chosen by a `StringComparer.OrdinalIgnoreCase` hash of the
       final path. The stripes are static so two repository instances on the
       same folder in one process still serialise; without them, in-process
       losers would hit the lock file and report an I/O failure instead of
       already-exists.
    2. Open `<key folder>/.<version>.lock` with `FileMode.CreateNew`,
       `FileShare.None` and `FileOptions.DeleteOnClose`. If that throws
       `IOException` and the lock file exists, return an I/O failure whose
       message names the key, the version and the lock path, and says that
       another process is adding that version or a crash left the lock.
    3. If `File.Exists(final)`, return the already-exists failure.
    4. `File.Move(temp, final, overwrite: false)`, with the failure mapping
       above.
    5. Dispose the lock (which deletes it), release the stripe, and delete the
       temporary file in the existing `finally`.
    The lock name never matches a version file name, so `GetAsync` ignores it.
    The repository never removes a stale lock left by a crash, the same rule as
    for stray temporary files; a stale lock blocks only `AddAsync` of that one
    version (AC-025). In the experiment `FileMode.CreateNew` on a lock path was
    exclusive in every trial (N=16, 300 trials), and the protocol gave exactly
    one success and 15 already-exists failures in every trial, leaving only the
    winner's file and no temporary file. Verified only on macOS; Linux is
    expected to behave the same (shared Unix code in .NET). FR-003 under
    concurrent calls holds wherever `CreateNew` is exclusive (local file
    systems); network file systems are a documented limit.
  - Cross-process safety: concurrency is tested in-process (AC-004); safety
    across processes sharing a folder relies on `FileMode.CreateNew`
    (`O_EXCL` on Unix) on the lock file, not on `File.Move`, and is not
    tested.
  - Get: the repository opens the version file itself (`FileMode.Open`,
    `FileAccess.Read`, `FileShare.Read`) and passes the stream to
    `JsonFlowDefinitionLoader.LoadDocumentAsync(Stream)`; it never calls the
    path overload, whose failures carry no usable type. Then it validates and
    maps (DEC-5). Mapping: `FileNotFoundException` or
    `DirectoryNotFoundException` while listing or opening is the not-found
    failure (this covers a file that disappears between listing and opening);
    any other `IOException` or `UnauthorizedAccessException` while listing or
    opening is an I/O failure; a failure of the loader, validator or mapper is
    a corrupt file (DEC-10). An I/O error raised while the loader reads the
    open stream is caught by the loader and is therefore reported as a corrupt
    file; accepted, as it is rare once the file is open. The key and version inside the file must equal the
    folder and file name (key case-insensitive); a mismatch is a corrupt file.
    `GetAsync` reads without locking. When the highest-version file is corrupt,
    `GetAsync(key, null)` fails; there is no fallback to a lower version, for
    the same reason as DEC-6.
  - A full path longer than the platform limit is an I/O failure
    (`PathTooLongException` is an `IOException`).
  - Writing: nodes and links are written sorted by key (ordinal), so two writes
    of the same definition produce the same file and files diff cleanly.
  - Safe key (portable, same on every platform): 1 to 100 characters from ASCII
    letters (`A`-`Z`, `a`-`z`), ASCII digits, `-`, `_` and `.`, not starting or
    ending with `.`, and not a Windows reserved name (`CON`, `PRN`, `AUX`, `NUL`,
    `COM1`-`COM9`, `LPT1`-`LPT9`, with or without extension). The reserved-name
    check compares the part before the first `.` case-insensitively, so `nul`,
    `nul.txt` and `com1` are rejected. Non-ASCII letters are rejected because
    macOS normalises Unicode file names, so two different keys could map to the
    same folder. A key in Guid string form (the default `FlowDefinition` key) is
    valid. Anything else is invalid input and never reaches the file system. The
    in-memory repository applies the same rule, so the contract suite is
    identical. This means the in-memory repository rejects keys the old cache
    accepted, such as keys with spaces (API impact).
  - Keys are case-insensitive in both repositories (`Order` and `order` are the
    same key). This is a file-system portability rule: Windows and macOS file
    systems are case-insensitive by default, so the folder name is the key in
    lower case, and the in-memory repository follows it so both pass one suite.
    On a case-sensitive file system, a file written by hand under a mixed-case
    folder (`Order/1.json`) is ignored, because the repository only looks in
    the lower-case folder.
  - A version is an integer greater than zero.
- DEC-5 (format and mapping): the JSON is `FlowDefinitionModel`, written and read
  by the existing `JsonFlowDefinitionLoader` (`SaveDocumentAsync` and
  `LoadDocumentAsync`, both on a stream the repository owns). A mapper from
  definition to model is added, internal, next to `FlowDefinitionModelMapper`.
  `IFlowDefinition` does not enumerate nodes or links and stays unchanged:
  changing it would break every implementer and mock. The mapper works on
  Core's `FlowDefinition` through an internal member that returns its nodes and
  links. Neither the new member nor the mapper adds a `using` from
  `Definitions` to `Runtimes` beyond the existing `NodeLinkKey` one. A
  definition of any other implementation, such as a mock, cannot be stored by
  the file repository: `AddAsync` returns a failure carrying
  `NotSupportedException` that says only Core definitions can be stored. The
  in-memory repository accepts any `IFlowDefinition` and runs no validator. The
  pipeline on add is definition, model, `FlowDefinitionValidator` (schema,
  references, types), loader. On get it is loader, validator,
  `ToFlowDefinition`. The validator runs on add as well because it checks that
  the node types can be loaded again. A node type is stored as
  `Type.AssemblyQualifiedName`, as the reader expects through `Type.GetType`.
  Accepted limitation: a host that upgrades a strong-named node assembly, or
  loads it in another context, can no longer read old files; the failure names
  the type. Accepted risk: `Type.GetType` runs on a type name read from a file;
  the folder is trusted host configuration, as with the existing loader. No
  other node data exists in the model (D-9 of the parent).
  - One wrapping rule: in the file repository, every failure of the loader, the
    validator or the mapper (a failed `Result` or a thrown exception other than
    `OperationCanceledException`) becomes a failed `Result` carrying a new
    `InvalidFlowDefinitionSchemaException` whose message names the key and the
    version and whose inner exception is the original exception, when there is
    one. On `GetAsync` this is the corrupt-file failure; on `AddAsync` a
    validator failure is the invalid-definition failure. On `AddAsync` a failed
    `SaveDocumentAsync` comes after validation, so the stream failed, not the
    definition: it is an I/O failure carrying a new `IOException` whose message
    names the key and the version and whose inner exception is the loader's
    exception. A raw `ArgumentException`, `JsonException`,
    `FileLoadException`, `InvalidOperationException` (thrown by
    `FlowDefinitionModelMapper` for an unknown node type) or validator exception
    is never carried as the top-level exception of these failures. A key or
    version mismatch on get is an `InvalidFlowDefinitionSchemaException` with no
    inner exception.
- DEC-6 (missing version, OQ-003): when the repository does not return the
  stored version, `GetInstanceAsync` and `RestoreInstanceAsync` fail with a
  `Result` failure carrying the repository message and exception, as 003.3
  does. There is no fallback to another version, because running different
  logic on stored data is unsafe. `GetSnapshotAsync` needs no definition and
  keeps working.
  - `RestoreInstanceAsync(FlowSnapshot, ct)` rebuilds the flow before it
    writes, so a missing definition writes nothing and sends no event
    (`FailSaveAsync` and `FlowInstanceSaveFailedEvent` are only for protect and
    add failures). `GetInstanceAsync` leaves the stored record untouched and
    sends no event either, so the instance can be restored once the host adds
    the version. This is kept on purpose; the event set is revisited in 003.6.
  - `CreateInstanceAsync` with a key that has no definition sends
    `FlowInstanceCreationFailedEvent`, as today.
- DEC-7 (create): `CreateInstanceAsync` keeps creating from the latest version.
  The version it finds is the one recorded in the instance, as in 003.3.
- DEC-8 (what happens to the loader and validator): `IFlowDefinitionLoader`,
  `JsonFlowDefinitionLoader`, `IFlowDefinitionValidator` and
  `FlowDefinitionValidator` stay unchanged and public. `RegisterLoader`,
  `SetCache`, `SetValidator` and `LoadAsync(path)` disappear with the registry.
  The loader returns a `FlowDefinitionModel`, and turning a model into a
  definition is internal, so the loader alone does not produce something
  `AddAsync` accepts. A host gets a definition into a repository in one of two
  ways: it writes the JSON file into the file repository's folder as
  `<directory>/<lower-case key>/<version>.json`, or it builds the definition
  with `FlowDefinitionBuilder.Create(key, version)` (DEC-12) and calls
  `AddAsync`.
- DEC-9 (construction): both repositories are plain constructors
  (`InMemoryFlowDefinitionRepository()`,
  `FileFlowDefinitionRepository(string directory, IFlowDefinitionValidator? validator = null)`).
  The file repository's validator defaults to `FlowDefinitionValidator` when
  null. The vault takes the repository where it takes the registry today, and
  still returns a failure for a null definition before calling it. The
  repositories throw `ArgumentNullException` for a null definition or key
  (programmer error, DEC-2).
- DEC-10 (failure model), as 003.3 DEC-10: every expected failure is a failed
  `Result` whose `Exception` tells the kind; nothing in this list is thrown.
  | Kind | Exception carried | Repositories | When |
  |------|-------------------|--------------|------|
  | Invalid input | `ArgumentException` | both | unsafe key, version zero or less (checked first, DEC-2) |
  | Not found | `DefinitionNotFoundException` | both | key never added, version missing, directory or key folder missing, file gone between listing and opening |
  | Already exists | `DefinitionAlreadyExistsException` | both | the key and version are stored (DEC-3, DEC-4) |
  | Not a Core definition | `NotSupportedException` | file only | `AddAsync` given another `IFlowDefinition` (DEC-5) |
  | Invalid definition | `InvalidFlowDefinitionSchemaException`, inner: the validator's exception | file only | `AddAsync` of a definition that fails validation (DEC-5 wrapping rule) |
  | Corrupt file | `InvalidFlowDefinitionSchemaException`, inner: the loader's, validator's or mapper's exception; no inner for a key or version mismatch | file only | invalid, truncated or schema-invalid JSON, unknown node type, path mismatch |
  | I/O failure | the original `IOException` or `UnauthorizedAccessException`; for a failed save, an `IOException` wrapping the loader's exception (DEC-5) | file only | any other file-system error while listing, opening, creating folders, writing or moving; lock file present (another process adding the same version, or a stale lock after a crash) (DEC-4) |
  - `DefinitionNotFoundException` and `DefinitionAlreadyExistsException` are
    public, in `Magnett.Automation.Core.WorkFlows.Definitions.Exceptions`, with
    XML docs. They derive from `Exception`, not from
    `FlowDefinitionSchemaException`: they describe the state of a store, not a
    malformed definition, and keeping them outside that hierarchy keeps AC-011
    unambiguous (a corrupt file is never mistaken for not found).
  - Constructors: `DefinitionNotFoundException(string key, int? version)` and
    `DefinitionAlreadyExistsException(string key, int version)`. They expose
    `Key` (string) and `Version` (`int?` for not found, null meaning the latest;
    `int` for already exists). Their message names the key and the version, or
    says "latest version" when none was asked.
  - New types against "reuse the existing exception types"
    (`.claude/rules/coding-standards.md`): no existing type in the module
    means "not in the store" or "already in the store"; every existing one
    reports a malformed definition.
  - Both are `sealed`. This is a deliberate choice that differs from the
    existing exceptions in the module, which are not sealed: these two are leaf
    kinds that a host matches on, and nothing in the spec needs to derive from
    them.
  - Every failure message names the key, and the version when one is known.
- DEC-11 (cancellation): an already cancelled token throws
  `OperationCanceledException` before any work, as the framework does, so no
  folder or file is created. `JsonFlowDefinitionLoader` catches every
  exception, including `OperationCanceledException`, and returns a failure; so
  both repositories call `ct.ThrowIfCancellationRequested()` after each loader
  call, and a cancel during a read or write throws `OperationCanceledException`
  instead of surfacing as a failure. The temporary file is deleted on cancel
  (DEC-4). Cleanup after a cancel in the middle of a write is not tested: the
  point where the token is observed is not deterministic.
- DEC-12 (builder with key and version): `FlowDefinitionBuilder` gets one new
  public static overload, `FlowDefinitionBuilder Create(string key, int version)`,
  beside the existing `Create()`. `BuildDefinition` then returns a definition
  with that key and version, through the existing internal
  `FlowDefinition.Create(key, version, ...)`. This is the smallest public
  surface for US-005: `FlowDefinition`, the model mapper and the builder's
  other members stay as they are. Decided by the maintainer on 2026-12-20.
  - Validation, in `Create` (programmer error, so it throws,
    `.claude/rules/coding-standards.md`): a null key throws
    `ArgumentNullException`; an empty or white-space key throws
    `ArgumentException`; a version of zero or less throws
    `ArgumentOutOfRangeException`.
  - The builder does not apply the repository's safe-key rule (DEC-4): that
    rule belongs to storage. A key such as `a/b` builds, and `AddAsync` rejects
    it as invalid input (AC-010).
  - `Create()` is unchanged: a Guid string key and version 1.

## Public API
New public members, all with XML doc comments that state their contract:

| Member | Location | Use case |
|--------|----------|----------|
| `IFlowDefinitionRepository` | `WorkFlows/Definitions/IFlowDefinitionRepository.cs` | US-003: one contract for any store (DEC-1) |
| `IFlowDefinitionRepository.GetAsync(string, int?, CancellationToken)` | same | US-001: the vault reads the stored version on get, restore and create |
| `IFlowDefinitionRepository.AddAsync(IFlowDefinition, CancellationToken)` | same | US-002, US-005, DEC-3: publish a definition |
| `InMemoryFlowDefinitionRepository()` | `WorkFlows/Definitions/Implementations/InMemoryFlowDefinitionRepository.cs` | tests and development; replaces `FlowDefinitionRegistry.Create()` |
| `FileFlowDefinitionRepository(string, IFlowDefinitionValidator?)` | `WorkFlows/Definitions/Implementations/FileFlowDefinitionRepository.cs` | US-002: static server with JSON files |
| `DefinitionNotFoundException(string, int?)`, `Key`, `Version` | `WorkFlows/Definitions/Exceptions/DefinitionNotFoundException.cs` | US-004: the host tells a missing version from other failures |
| `DefinitionAlreadyExistsException(string, int)`, `Key`, `Version` | `WorkFlows/Definitions/Exceptions/DefinitionAlreadyExistsException.cs` | DEC-3: the publisher tells an existing version from other failures |
| `FlowDefinitionBuilder.Create(string key, int version)` | `WorkFlows/Definitions/Builders/FlowDefinitionBuilder.cs` | US-005: build a named, versioned definition to pass to `AddAsync` (DEC-12) |

Both implementations are in namespace
`Magnett.Automation.Core.WorkFlows.Definitions.Implementations`. The
`WorkFlows/Definitions/Cache/` folder and its namespace disappear.

## Requirements
- FR-001: a stored instance records its definition key and version. Done in
  003.3 (`FlowInstanceRecord`, `FlowSnapshot`); 003.4 proves it with a
  regression test.
- FR-002: a restored instance uses the definition version it was created with,
  also after a newer version is added.
- FR-003: adding a definition whose key and version already exist fails and
  changes nothing, in both repositories, also under concurrent calls; in the
  file repository this is exclusive wherever `FileMode.CreateNew` is exclusive
  (local file systems); network file systems are a documented limit (DEC-4).
- FR-004: a restore or get whose stored version is not in the repository fails
  without an exception and changes nothing.
- FR-005: the file repository writes a definition as JSON and reads it back
  equal, reads hand-written files in the same layout, never writes outside its
  directory, leaves no temporary file after a failed or successful add, and
  validates its directory argument at construction (DEC-4).
- FR-006: the in-memory and file repositories pass one shared contract test
  suite, so a new implementation proves the same behaviour.
- FR-007: every failure carries a typed exception that distinguishes invalid
  input, not found, already exists, not a Core definition, invalid definition,
  corrupt file and I/O failure (DEC-10).
- FR-008: a host builds a Core definition with a chosen key and version through
  the public `FlowDefinitionBuilder`, adds it and reads it back through the
  public API; invalid keys and versions are rejected; `Create()` keeps its
  behaviour (DEC-12).
- NFR-001: Core builds for net8.0 to net11.0, tests run on net10.0 and net11.0.
  Verified by the CI matrix (manual check).
- NFR-002: tests are deterministic and use a temporary directory per test.

## Acceptance criteria
- AC-001 (FR-001, regression test of 003.3): Given a definition added as
  version 1, when an instance is created, then `ListInstancesAsync` and
  `GetSnapshotAsync` report its key and version 1.
- AC-002 (FR-002): Given an instance created on version 1 and then version 2 of
  the same key added, when the instance is loaded with `GetInstanceAsync`, then
  its flow runs the nodes of version 1 and the summary reports version 1.
- AC-003 (FR-003, FR-005, FR-007): Given version 1 of a key added, when a
  different definition with the same key and version 1 is added, then it fails
  with `DefinitionAlreadyExistsException` whose message names key and version,
  and `GetAsync` still returns the first. (contract suite) In the file
  repository, the key folder then holds only `1.json`, with the first
  definition's content, and no `.tmp` file.
- AC-004 (FR-003, FR-005): Given N tasks (N at least 8) that add the same key and
  version after a shared barrier, then exactly one succeeds and N-1 fail with
  `DefinitionAlreadyExistsException`. (contract suite, in-process, on the test
  machine's temporary directory) In the file repository, the key folder then
  holds only the version file, whose content is the winner's, and no `.tmp`
  file.
- AC-005 (FR-003): Given version 1 added, when the same key with version 2 is
  added, then it succeeds, `GetAsync(key, null)` returns version 2 and
  `GetAsync(key, 1)` returns version 1. (contract suite)
- AC-006 (FR-003): Given `PublishDefinitionAsync` of an existing key and version,
  then it returns a failure carrying `DefinitionAlreadyExistsException`, a
  `FlowDefinitionPublishFailedEvent` is sent and no
  `FlowDefinitionPublishedEvent`.
- AC-007 (FR-004): Given a snapshot whose instance id is not stored and whose
  definition version is not in the repository, when `RestoreInstanceAsync`
  runs, then it returns a failure with the repository's message and
  `DefinitionNotFoundException`, throws nothing, creates no record (the
  instance repository has no record for the id) and sends no event.
- AC-008 (FR-004): Given a stored instance whose version is not in the
  repository, when `GetSnapshotAsync` runs, then it succeeds.
- AC-009 (FR-005): Given a Core definition with several nodes and links, whose
  node types include a type from the test assembly and a nested type, when it
  is added to a file repository and read back, then key, version and initial
  node are equal, and for every known node key `HasNode` is true and `GetNode`
  returns the same type, and `HasLink` is true for every known link; the file
  is the JSON model with nodes and links sorted by key. The test compares only
  through `IFlowDefinition` and knows the keys.
- AC-010 (FR-005, FR-006, FR-007): Given a key that is `../x`, `a/b`, `a\b`,
  `.x`, `x.`, `CON`, `com1`, `nul.txt`, `my flow` (a space), `ordén`
  (non-ASCII), or longer than 100 characters, or a version of zero or less,
  when `AddAsync` or `GetAsync` runs, then it returns a failed `Result`
  carrying `ArgumentException`, throws nothing, and in the file repository no
  folder or file is created or read. An empty key gives the same result on
  `GetAsync` only: `CommonNamedKey.Create("")` throws, so no
  `IFlowDefinition` with an empty key can reach `AddAsync`. A version of zero on `AddAsync` is built
  with the internal `FlowDefinition.Create(key, 0, ...)`, since the builder
  rejects it (DEC-12). A key in Guid string form succeeds. A null key on
  `GetAsync` and a null definition on `AddAsync` throw `ArgumentNullException`.
  (contract suite) Given a null directory, the file repository constructor
  throws `ArgumentNullException`; given an empty or white-space directory, it
  throws `ArgumentException`; given a directory that does not exist,
  construction creates nothing, `GetAsync` returns the not-found failure, and
  the first `AddAsync` creates it.
- AC-011 (FR-005, FR-007): Given a file written by hand in the JSON model under
  the lower-case key folder, when `GetAsync` runs, then the definition is
  returned. Given an invalid, truncated or schema-invalid file, a file with an
  unknown node type, or a file whose key or version differs from its path,
  then `GetAsync` returns a failed `Result` carrying
  `InvalidFlowDefinitionSchemaException` (not `DefinitionNotFoundException`)
  whose message names key and version, with the original exception as inner
  exception for the first four cases, and throws nothing. Given a valid
  version 1 and a corrupt version 2, then `GetAsync(key, null)` fails and does
  not return version 1.
- AC-012 (FR-006, FR-007): Given a key never added, or an existing key and a
  missing version, `GetAsync` fails with `DefinitionNotFoundException` whose
  message names the key and the version, or "latest version" when none was
  asked. (contract suite)
- AC-013 (FR-006): Given `Order` added, when `GetAsync("order")` runs, then it
  returns it, and adding `order` with the same version fails. (contract suite)
- AC-014 (FR-005, FR-007): Given a definition that fails validation, when
  `AddAsync` runs on the file repository, then it fails with
  `InvalidFlowDefinitionSchemaException` whose inner exception is the
  validator's, and no key folder is created (validation runs before any file
  system work). Given, in the key folder of a stored version 1, a stray
  `.<guid>.tmp` file and files `01.json`, `+1.json`, `0.json`, `-1.json` and
  `99999999999.json` (above `int.MaxValue`), then `GetAsync(key, null)`
  returns version 1 and ignores them all.
- AC-015 (FR-005, FR-007): Given a mock `IFlowDefinition`, when `AddAsync` runs
  on the file repository, then it fails with `NotSupportedException` saying
  only Core definitions can be stored; the in-memory repository stores it.
- AC-016 (FR-006): Given an already cancelled token, `AddAsync` and `GetAsync`
  throw `OperationCanceledException`. (contract suite) In the file repository,
  `AddAsync` with an already cancelled token creates no folder and no file.
- AC-017 (US-003, FR-004): Given a fake `IFlowDefinitionRepository` that is not
  one of the two shipped, when it is passed to `FlowVault`, then publish, create
  and restore work through it.
- AC-018 (FR-003, FR-006): Given version 1 added, when version 3 is added, then
  it succeeds and `GetAsync(key, null)` returns version 3; given versions 2
  then 1 added, `GetAsync(key, null)` returns version 2. (contract suite)
- AC-019 (FR-004): Given a stored instance on version 1 and a repository that
  does not return version 1, when `GetInstanceAsync` runs, then it returns a
  failure with the repository's message and `DefinitionNotFoundException`,
  throws nothing, sends no event, and the stored record keeps its revision.
- AC-020 (FR-004, DEC-6): Given a key with no definition, when
  `CreateInstanceAsync` runs, then it fails with `DefinitionNotFoundException`
  and sends `FlowInstanceCreationFailedEvent`.
- AC-021 (FR-003, FR-005, FR-007): Given a regular file where the key folder
  should be, when `AddAsync` runs on the file repository, then it fails with
  an I/O failure carrying `IOException`, not `DefinitionAlreadyExistsException`.
  Given a directory named `1.json` in the key folder, when version 1 is added,
  then the move fails, the result is an I/O failure carrying `IOException` or
  `UnauthorizedAccessException` (`File.Exists` is false for a directory), not
  `DefinitionAlreadyExistsException`, and no `.tmp` file remains in the key
  folder.
- AC-022 (FR-008, US-005): Given a definition built with
  `FlowDefinitionBuilder.Create("order", 2)`, when it is added with `AddAsync`
  and read with `GetAsync("order", 2)`, then the result has key `order`,
  version 2 and the built initial node, nodes and links. (contract suite, public
  API only)
- AC-023 (FR-008): Given `FlowDefinitionBuilder.Create(key, version)` with a
  null key, then it throws `ArgumentNullException`; with an empty or white-space
  key, `ArgumentException`; with a version of zero or less,
  `ArgumentOutOfRangeException`. Given `Create("a/b", 1)`, the definition
  builds and `AddAsync` returns the invalid-input failure (AC-010).
- AC-024 (FR-008): Given `FlowDefinitionBuilder.Create()`, when a definition is
  built, then its key is in Guid string form and its version is 1.
- AC-025 (FR-003): Given a stale `.1.lock` file in the key folder, when
  `AddAsync` of version 1 is called on the file repository, then it fails with
  an I/O failure carrying `IOException` whose message names the lock file, no
  version file is written and no `.tmp` file remains in the key folder.

Not tested, with the reason:
- The I/O branch of `GetAsync` (an `IOException` other than not found, or an
  `UnauthorizedAccessException`, while listing or opening): there is no
  portable, deterministic way to make an existing file or folder unreadable.
  Permissions differ between Windows and Unix, CI may run as root, and sharing
  locks exist only on Windows. The mapping is covered by review.
- Temporary-file cleanup after a cancel in the middle of a write (DEC-11).

## Test locations
- Contract suite (AC-003, AC-004, AC-005, AC-010 keys and versions, AC-012,
  AC-013, AC-016, AC-018, AC-022):
  `test/Magnett.Automation.Core.UnitTest/WorkFlows/Definitions/`, an abstract
  base `FlowDefinitionRepositoryContractTest` with two subclasses,
  `InMemoryFlowDefinitionRepositoryTest` and `FileFlowDefinitionRepositoryTest`.
  The file-only checks inside AC-003, AC-004 and AC-016 (folder contents, no
  `.tmp` file) are in `FileFlowDefinitionRepositoryTest`.
- File repository only (AC-009, AC-010 constructor, AC-011, AC-014, AC-015,
  AC-021, AC-025): `FileFlowDefinitionRepositoryTest` in Core.UnitTest. AC-015 and the
  version-zero case of AC-010 need internals (`FlowDefinition` is internal) and
  Core.UnitTest has `InternalsVisibleTo`. The in-memory half of AC-015 is in
  `InMemoryFlowDefinitionRepositoryTest`.
- Builder (AC-023, AC-024): `FlowDefinitionBuilderTest` in
  `test/Magnett.Automation.Core.UnitTest/WorkFlows/Definitions/Builders/`.
- Server unit tests (AC-001, AC-002, AC-006, AC-007, AC-008, AC-017, AC-019,
  AC-020): `test/Magnett.Automation.Server.UnitTest/Implementations/` vault
  tests. Named, versioned definitions are built with
  `FlowDefinitionBuilder.Create(key, version)`; the Server tests have no access
  to Core internals. The fake repository for AC-017 is in
  `test/Magnett.Automation.Server.UnitTest/Fakes/`.
- `FlowDefinitionRegistryIntegrationTest` (9 tests, all through
  `registry.LoadAsync(path)` on `saga-pattern.json`) is rewritten, not deleted:
  - the 5 structure tests (definition loaded, all nodes, initial node, all
    links, structure) copy `saga-pattern.json` to
    `<temporary directory>/saga-pattern/1.json` (lower-case key, version) and
    read it with `FileFlowDefinitionRepository.GetAsync("saga-pattern", 1)`,
    which exercises loader, validator and mapper through the public API, in
    `test/Magnett.Automation.Core.IntegrationTest`;
  - `GetAsync_AfterLoading` and `GetAsync_WithVersion` now live in the
    contract suite (AC-005, AC-012); they are moved, not deleted;
  - the invalid-path and invalid-JSON tests become failure tests of
    `JsonFlowDefinitionLoader` in `test/Magnett.Automation.Core.IntegrationTest`;
    the repository's corrupt-file handling is AC-011.
  - The `AddAsync` round trip through the file repository stays in
    Core.UnitTest (AC-009).
  - The shared `saga-pattern.json` asset stays. Extension dispatch has no test
    today and disappears with the registry. Because this rewrites existing
    tests (`.claude/rules/testing.md`, "do not weaken or delete"), the pull
    request carries a note with this mapping, including that
    `GetAsync_AfterLoading` and `GetAsync_WithVersion` now live in the contract
    suite.

## API impact
- Classification: `IFlowDefinitionRegistry`, `FlowDefinitionRegistry`,
  `IFlowDefinitionCache` and `InMemoryFlowDefinitionCache` were never released:
  no tag (`v0.5.x`, `v1.0.0`, `v.1.1.0`) contains them, they were added after
  `v.1.1.0` (commit `2c113bf`) and no release note mentions them. Removing them
  is unreleased 2.0.0 work replacing unreleased 2.0.0 work and breaks no
  published consumer, so nothing is added to the list of breaking changes of
  Core 2.0.0.
- `FlowDefinitionBuilder.Create(string key, int version)` is a non-breaking
  addition: a new overload on a released public type; `Create()` and every
  other member keep their signature and behaviour (DEC-12).
- Removed with the registry: `RegisterLoader`, `SetCache`, `SetValidator`,
  `LoadAsync(path)`, `RegisterAsync` and `GetAsync(CommonNamedKey, ...)`.
  Nothing in the repository uses the last one.
- Added in Core: the members in "Public API", all with XML docs.
- Behaviour changes (against the unreleased registry): adding an existing key
  and version fails instead of replacing it (DEC-3); keys are restricted to the
  safe-key rule in both repositories, so keys the old cache accepted, such as
  keys with spaces or non-ASCII letters, are now rejected (DEC-4).
- Server (unreleased, target `1.0.0`): `FlowVault` constructor and `Create`
  take `IFlowDefinitionRepository` instead of the registry, and publishing an
  existing key and version now fails. Release notes for the Server belong to
  003.6.
- Affected: `FlowVault` constructor, `Create` and the XML doc that refers to
  them, `IFlowVault.PublishDefinitionAsync` (XML doc), the XML docs of
  `IFlowVault.GetInstanceAsync` and `IFlowVault.RestoreInstanceAsync` (one
  line each mentioning the `DefinitionNotFoundException` failure, DEC-6; no
  new scope),
  `FlowDefinitionRegistryIntegrationTest`, `VaultHarness`, `FlowVaultEventsTest`,
  `FlowDefinitionBuilder` (new overload and XML docs).
- Work items for release notes (Core only): add to `v.2.0.0 (Unreleased)` in
  `RELEASE-NOTES.MD` and in `PackageReleaseNotes` of
  `src/Magnett.Automation.Core/Magnett.Automation.Core.csproj` the same entry:
  "Added: IFlowDefinitionRepository, InMemoryFlowDefinitionRepository,
  FileFlowDefinitionRepository, DefinitionNotFoundException,
  DefinitionAlreadyExistsException, and FlowDefinitionBuilder.Create(key,
  version) to build a definition with a chosen key and version."
- Docs (constitution 7): `docs/` and the README never mention the registry, so
  nothing is removed. A new "Flow definitions" section is added to
  `docs/api/index.md`, which has none: the repository contract, both
  implementations, the file layout, the lock file used by `AddAsync` and the
  note that a stale lock left by a crash blocks adding that version until the
  host removes it, the safe-key rule, immutable versions, the failure kinds,
  and building a versioned definition with
  `FlowDefinitionBuilder.Create(key, version)`.
- Migration hint, for in-repo callers only (`FlowVault`, Server tests):
  replace `FlowDefinitionRegistry.Create()` with
  `new InMemoryFlowDefinitionRepository()` or
  `new FileFlowDefinitionRepository(folder)`; replace `RegisterAsync` with
  `AddAsync`; replace `LoadAsync(path)` by placing the JSON file at
  `<folder>/<lower-case key>/<version>.json` of a file repository, or by
  building the definition with `FlowDefinitionBuilder.Create(key, version)`
  and calling `AddAsync`; publish a changed definition under a new version
  number.

## Edge cases
- Stored version missing: AC-007, AC-008, AC-019, AC-020.
- Same version added again: AC-003, AC-004, AC-006.
- Versions not contiguous or added out of order: AC-018.
- File repository: unsafe key or version (AC-010), invalid, truncated or
  mismatched file and corrupt latest version (AC-011), file names that are not
  versions and stray temporary files (AC-014), a definition that is not Core's
  (AC-015), case-only key differences (AC-013), an I/O error that is not an
  existing version, on folder creation and on the move (AC-021).
- A crash during `AddAsync` leaves at most a temporary file and a lock file.
  The repository never removes them; `GetAsync` ignores both (DEC-4, AC-014).
  A stale lock makes `AddAsync` of that one version an I/O failure that names
  the lock file (AC-025).
- A hand-written file under a mixed-case folder on a case-sensitive file
  system is ignored (DEC-4). Not tested: the outcome depends on the file
  system.
- Two processes sharing a folder: the `FileMode.CreateNew` lock file makes
  `AddAsync` safe where `CreateNew` is exclusive (DEC-4); not tested across
  processes. There is no locking on reads, and `GetAsync` of the latest
  version can miss a file being added at that moment. Accepted.
- Concurrent adds are exclusive wherever `CreateNew` is exclusive (local file
  systems); network file systems are a documented limit (DEC-4, FR-003).
- A full path above the platform limit: I/O failure (DEC-4). Not tested: the
  limit differs per platform.

## Open questions
- [x] OQ-002: abstraction in Core, registry renamed (DEC-1).
- [x] Missing version on restore: failure, no fallback, no event (DEC-6).
- [x] Validator on a mapped definition: yes, no overload needed (DEC-5).
- [x] Mapper access to nodes and links: internal member on `FlowDefinition`,
      `IFlowDefinition` unchanged (DEC-5).
- [x] Exclusive and atomic add: temporary file, `FileMode.CreateNew` lock
      file and in-process stripe, then `File.Move` without overwrite, with
      failure mapping (DEC-4).
- [x] Key case and safe-key rule (DEC-4); cancellation (DEC-11).
- [x] Failure kinds: typed exceptions (DEC-10), decided by the maintainer on
      2026-12-20.
- [x] Fate of `FlowDefinitionRegistryIntegrationTest`: mapped in "Test
      locations".
- [x] Public way to build a definition with a key and version: a builder
      overload (DEC-12), decided by the maintainer on 2026-12-20.
- [x] Exclusiveness of `File.Move(overwrite: false)` and the lock file
      (deferred to the plan, now closed): a plan-phase experiment on macOS
      (.NET 8, 10 and 11) showed the move is not exclusive on Unix (two or more
      winners in 2,686 of 2,700 trials), while `FileMode.CreateNew` on a lock
      path was exclusive in every trial and the protocol gave exactly one
      winner in every trial. The repository always uses the lock file and an
      in-process stripe (DEC-4). Verified only on macOS; Linux expected the
      same; Windows documented as exclusive; network file systems and
      cross-process concurrency not verified. Approved by the maintainer on
      2026-12-20.

## Exceptions to the constitution
- None

## Changelog
- 2026-12-13: spec detailed with the registry kept.
- 2026-12-14: first round of findings applied to the registry-based design:
  mapper access, file add protocol, safe keys and case, validation on get, more
  ACs (AC-013 to AC-017). The design in entry 3 had not been reviewed yet.
- 2026-12-14: reworked after the maintainer asked for an abstract definition
  repository with a JSON file implementation (DEC-1). Scope grew to Core.
- 2026-12-20: architect review applied. The registry was never released, so
  its removal is not a breaking entry; Core release notes get an "Added" item.
  Exact public API and member table; typed failures (DEC-10,
  `DefinitionNotFoundException`, `DefinitionAlreadyExistsException`, decided
  by the maintainer); `File.Move` limits, flush before move and failure
  mapping; ASCII-only safe keys; case rule justified by portability;
  cancellation after loader calls (DEC-11); non-contiguous versions, corrupt
  latest version, sorted output, constructor rules; restore and get send no
  event on a missing version (DEC-6); test locations and the mapping of the
  registry integration tests; docs page named. New AC-018 to AC-021 and
  FR-007.
- 2026-12-20: second architect review applied. Blocker: the loader returns a
  model and the mapper is internal, so "load with the loader, then `AddAsync`"
  was not possible through the public API. The maintainer decided to add a
  public builder route: `FlowDefinitionBuilder.Create(key, version)` (DEC-12,
  US-005, FR-008, AC-022 to AC-024), a non-breaking addition; scope, public API
  table, API impact, release-notes entry and docs grow accordingly. The loader
  route is removed from DEC-8 and the migration hint; the registry integration
  tests now read `saga-pattern.json` through the file repository. Also: new
  exceptions derive from `Exception`, with stated constructors, a reason for
  new types and for `sealed` (DEC-10); one wrapping rule for loader, validator
  and mapper failures into `InvalidFlowDefinitionSchemaException` (DEC-5);
  order of checks on add and get, validator only in the file repository,
  version zero always invalid input (DEC-2); temporary-file cleanup is best
  effort and asserted in AC-003, AC-004, AC-014, AC-016 and AC-021 (new case:
  a directory in place of the version file); strict version file-name parsing
  (DEC-4, AC-014); the repository opens the stream and maps open errors, with
  the get I/O branch marked untested; Unix `unlink` failure accepted;
  case-insensitive reserved names (`com1`, `nul.txt`); long paths are I/O
  failures; `ArgumentException` failures versus thrown null arguments (DEC-2);
  loader failure tests in the integration project; PR note on moved tests.
- 2026-12-20: approved by the maintainer.
- 2026-12-20: plan-phase experiment showed `File.Move` is not exclusive on
  Unix; lock-file protocol and stripe adopted (DEC-4, FR-003, DEC-10, AC-010,
  AC-025). Also: lock files ignored by `GetAsync`, edge cases and docs item
  updated, `IFlowVault.GetInstanceAsync` and `RestoreInstanceAsync` XML docs
  mention the not-found failure, deferred open question closed; the Unix
  `link()`/`unlink()` claim and its accepted `unlink` failure (previous entry)
  are withdrawn, as the premise was wrong. Approved by
  the maintainer.
- 2026-12-20: implemented in PR #54. Every acceptance criterion (AC-001 to AC-025) maps to a test; one contract suite runs on the in-memory and the file repository. Open verifications: Windows, Linux and cross-process behaviour of the lock file are not exercised (macOS only locally; CI runs on ubuntu-latest); the in-memory repository keeps the definition instance it was given (documented in `docs/api/index.md`); Server release notes are written in 003.6 (D-1).
- 2026-12-20: Copilot review on PR #54, decided by the maintainer. (1) The JSON
  format has no scope field, so the file repository writes a node key, the
  initial node and link endpoints with a scope other than `default` as
  `scope.name`; reading does not rebuild the scope (the reloaded key is the name
  `scope.name` in the default scope). Nodes with the same name in different
  scopes no longer collide. (2) `FlowDefinitionValidator.ValidateReferences`
  compares node references with ordinal equality, as the runtime does, instead of
  ignoring case; a file whose references differ from a node key only by case is
  now invalid. The validator has never been released, so no breaking entry.
  A third Copilot finding: a scoped key (`start`, scope `a`) and the plain name
  `a.start` would both be written as `a.start`, so `AddAsync` now fails with
  `InvalidFlowDefinitionSchemaException` when two nodes share an encoded key.
- 2026-12-20: fourth Copilot finding, same cause for links: a link from a scoped
  node and a link from a dotted default-scope node can share the stored key
  `from.code`, so `AddAsync` now also fails with `InvalidFlowDefinitionSchemaException`
  when two links share it.
