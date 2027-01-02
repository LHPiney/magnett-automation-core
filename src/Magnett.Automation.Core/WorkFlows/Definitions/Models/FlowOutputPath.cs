using System.Linq;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Models;

/// <summary>
/// One declared output field of a flow definition: the names to follow from the root context,
/// zero or more subcontext fields and then the field to read. It holds plain data, so a definition
/// built with typed fields and one loaded from a file declare the same path.
/// </summary>
/// <remarks>
/// Declared output is stored in clear text when an instance finishes. Do not declare a field
/// that holds a secret, a credential or personal data that must stay encrypted.
/// </remarks>
public sealed record FlowOutputPath
{
    private readonly CommonNamedKey[] _names;

    /// <summary>
    /// Creates a path from its names. Each name is copied to a plain <see cref="CommonNamedKey"/>
    /// with the same name and scope. The path is not validated here; see the builder and the validator.
    /// </summary>
    /// <param name="names">The names from the root context, in order.</param>
    /// <exception cref="ArgumentNullException">The list or one of its names is null.</exception>
    public FlowOutputPath(IEnumerable<CommonNamedKey> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        var copies = new List<CommonNamedKey>();

        foreach (var name in names)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(names), "A name of the path is null.");
            }

            copies.Add(CommonNamedKey.Create(name.Name, name.Scope));
        }

        _names = copies.ToArray();
    }

    /// <summary>
    /// The names from the root context, in order, each with its scope.
    /// </summary>
    public IReadOnlyList<CommonNamedKey> Names => _names;

    /// <summary>
    /// The names joined with dots, for example <c>order.buyer</c>. It is the key of the value in the output.
    /// </summary>
    public string Key => string.Join('.', _names.Select(name => name.Name));

    /// <inheritdoc />
    public bool Equals(FlowOutputPath? other)
    {
        return other is not null && _names.SequenceEqual(other._names);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();

        foreach (var name in _names)
        {
            hash.Add(name);
        }

        return hash.ToHashCode();
    }
}
