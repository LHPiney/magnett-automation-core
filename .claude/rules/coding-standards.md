# Coding standards

Scope: all C# under `src/`. Test code follows `testing.md` instead where they differ.
General C# conventions are in `CONTRIBUTING.md`. This file lists what is enforced here.

## Nullability
- Keep nullable reference types enabled. A change must not add nullable warnings.
- Do not use the `!` operator to silence a warning without a comment that explains why it is safe.

## Errors
- Expected runtime failures return `Result` or `Result<T>` from `Commons/`.
- Invalid definitions, invalid configuration and programmer errors throw typed exceptions.
  Reuse the existing exception types in the module before creating new ones.

## Structure
- Follow the module layout in `folder-layout.md`: interface in the module root, `Implementations/`, `Builders/`, `Events/`, `Exceptions/`, `Models/`, `Paging/`.
- Keep definitions free of runtime dependencies. See `specs/constitution.md` section 3.
- Do not add a `using` for a namespace the file does not use.

## Public API
- Every public type and member has an XML doc comment that states its contract.
- Do not expose a new public member without a use case in the spec.

## Clean code
- Methods do one thing. Split a method when its name needs "and".
- Names state intent. Avoid abbreviations unless they are widely known (`Id` is fine; `Ctx` is not).
- Comments explain why, not what. Delete a comment that restates the code.
- No speculative parameters, options or abstractions. Add them when a requirement needs them.
- No unrelated refactors inside a feature branch.
