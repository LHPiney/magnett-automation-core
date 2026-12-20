using System.Linq;
namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

/// <summary>
/// The key and version rule that every repository applies before it touches its store.
/// The key must be usable as a folder name on any platform.
/// </summary>
internal static class FlowDefinitionKeyRule
{
    private const int MaxKeyLength = 100;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// Checks a key and an optional version.
    /// </summary>
    /// <returns>Null when both are valid; otherwise the exception that describes the problem.</returns>
    public static ArgumentException? Validate(string key, int? version)
    {
        if (!IsSafeKey(key))
        {
            return new ArgumentException(
                $"Flow definition key '{key}' is not valid: use 1 to {MaxKeyLength} ASCII letters, digits, '-', '_' or '.', " +
                "not starting or ending with '.' and not a reserved device name.",
                nameof(key));
        }

        if (version is <= 0)
        {
            return new ArgumentException(
                $"Flow definition '{key}' version {version} is not valid: a version must be greater than zero.",
                nameof(version));
        }

        return null;
    }

    private static bool IsSafeKey(string key)
    {
        if (key.Length is 0 or > MaxKeyLength) return false;
        if (key[0] == '.' || key[^1] == '.') return false;
        if (!key.All(IsAllowedCharacter)) return false;

        var firstDot = key.IndexOf('.');
        var baseName = firstDot < 0 ? key : key[..firstDot];

        return !ReservedNames.Contains(baseName);
    }

    private static bool IsAllowedCharacter(char c)
    {
        return c is >= 'a' and <= 'z'
            or >= 'A' and <= 'Z'
            or >= '0' and <= '9'
            or '-' or '_' or '.';
    }
}
