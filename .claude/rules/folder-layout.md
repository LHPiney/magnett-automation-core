# Folder layout

Scope: all C# under `src/`, and the test projects that mirror it.

## Rule
A type lives in the folder of its role, never in the folder of the module that
uses it. The namespace equals the folder path under the project namespace.

## Folders of a module
- Module root: the public interfaces of the module, and nothing else.
- `Implementations/`: classes that implement the root interfaces, and internal helpers.
- `Builders/`: builders and factories of the module.
- `Events/`: event records.
- `Exceptions/`: every exception type the module throws or carries in a `Result`.
- `Models/`: records and classes that only carry data. When two audiences use
  them, split by audience: `Models/Vault` for what a caller of the public
  interface sees, `Models/Storage` for what an implementer of a persistence
  contract sees. Otherwise keep `Models/` flat.
- `Paging/`: page requests and page results.

## Rules
- A persistence folder such as `Repositories/` holds the contract and its
  `Implementations/`. It does not hold models, exceptions or paging types.
- Create a folder only when it has two or more types or a clear role. Do not
  create empty folders for symmetry.
- Tests mirror the source folders (`testing.md`).
- A move of a type is a public API change when the type is public: classify it
  as breaking and give the migration hint (update the `using`).

## Existing code
`Magnett.Automation.Server` follows this layout from spec 003.5 (FR-007).
`Magnett.Automation.Core` does not yet. Do not reorganize Core inside an
unrelated feature; it needs its own spec.
