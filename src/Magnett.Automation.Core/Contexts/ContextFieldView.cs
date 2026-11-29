namespace Magnett.Automation.Core.Contexts;

/// <summary>
/// Read-only view of one field of a context.
/// <see cref="ValueType"/> is the generic argument of the field key. <see cref="Value"/>
/// is the stored value, or a <see cref="ContextView"/> when the field holds a subcontext.
/// </summary>
/// <param name="Name">Name of the field.</param>
/// <param name="ValueType">Declared type of the field.</param>
/// <param name="Value">Stored value, or null when the field has no value.</param>
/// <param name="Scope">Scope of the field key. The default scope is "default".</param>
public record ContextFieldView(string Name, Type ValueType, object? Value, string Scope = "default");
