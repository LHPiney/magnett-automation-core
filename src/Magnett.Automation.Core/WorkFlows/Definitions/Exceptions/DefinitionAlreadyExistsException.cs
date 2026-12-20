namespace Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;

/// <summary>
/// Describes an attempt to add a definition whose key and version a repository
/// already holds. A stored version is immutable, so the add never replaces it.
/// </summary>
/// <remarks>
/// Sealed on purpose, unlike the other exceptions of this module: it is a leaf
/// kind that a host matches on, and nothing needs to derive from it. It does not
/// derive from <see cref="FlowDefinitionSchemaException"/> because it describes
/// the state of a store, not a malformed definition.
/// </remarks>
public sealed class DefinitionAlreadyExistsException : Exception
{
    /// <summary>
    /// The key of the definition that already exists.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// The version of the definition that already exists.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="DefinitionAlreadyExistsException"/>.
    /// </summary>
    /// <param name="key">The key of the definition that already exists.</param>
    /// <param name="version">The version of the definition that already exists.</param>
    public DefinitionAlreadyExistsException(string key, int version)
        : base($"Flow definition '{key}' version {version} already exists.")
    {
        Key = key;
        Version = version;
    }
}
