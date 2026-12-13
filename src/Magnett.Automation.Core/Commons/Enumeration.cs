namespace Magnett.Automation.Core.Commons;

/// <summary>
/// Represents a base class for enumeration types.
/// </summary>
public abstract record Enumeration(int Id, string Name)
{
    /// <summary>
    /// Gets the unique identifier of the enumeration.
    /// </summary>
    public int Id { get; private init; } = Id;
   
    /// <summary>
    /// Gets the name of the enumeration.
    /// </summary>
    public string Name { get; private init; } = Name;
}