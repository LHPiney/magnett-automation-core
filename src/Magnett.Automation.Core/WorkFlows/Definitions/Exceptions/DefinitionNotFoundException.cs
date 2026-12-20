namespace Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;

/// <summary>
/// Describes a definition that a repository does not hold: the key was never
/// added, or the requested version is missing.
/// </summary>
/// <remarks>
/// Sealed on purpose, unlike the other exceptions of this module: it is a leaf
/// kind that a host matches on, and nothing needs to derive from it. It does not
/// derive from <see cref="FlowDefinitionSchemaException"/> because it describes
/// the state of a store, not a malformed definition.
/// </remarks>
public sealed class DefinitionNotFoundException : Exception
{
    /// <summary>
    /// The definition key that was requested.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// The version that was requested, or null when the latest version was requested.
    /// </summary>
    public int? Version { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="DefinitionNotFoundException"/>.
    /// </summary>
    /// <param name="key">The definition key that was requested.</param>
    /// <param name="version">The version that was requested, or null for the latest version.</param>
    public DefinitionNotFoundException(string key, int? version)
        : base(BuildMessage(key, version))
    {
        Key = key;
        Version = version;
    }

    private static string BuildMessage(string key, int? version)
    {
        return version.HasValue
            ? $"Flow definition '{key}' version {version.Value} was not found."
            : $"Flow definition '{key}' (latest version) was not found.";
    }
}
