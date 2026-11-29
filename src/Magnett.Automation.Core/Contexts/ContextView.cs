namespace Magnett.Automation.Core.Contexts;

/// <summary>
/// Read-only view of a context and its fields. Used to read a context tree without
/// exposing the vault.
/// </summary>
/// <param name="Id">Identifier of the context.</param>
/// <param name="CreatedAt">Creation time of the context, in UTC.</param>
/// <param name="Fields">Fields of the context, in the order the vault returns them.</param>
public record ContextView(Guid Id, DateTime CreatedAt, IReadOnlyList<ContextFieldView> Fields);
