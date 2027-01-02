using System.Linq;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Reads the declared output of a flow from a context. It is the only read of the output, so a flow
/// and a vault give the same values for the same context.
/// </summary>
public static class FlowOutputReader
{
    /// <summary>
    /// Reads each declared path from the root context. A name matches a field with the same name and scope.
    /// </summary>
    /// <remarks>
    /// A path is left out of the values and reported in <see cref="FlowOutput.Omitted"/> when a name is
    /// not found, when more than one field matches a name (different types), when a middle value is not a
    /// <see cref="Context"/>, or when the final value is a <see cref="Context"/>. A path that goes back to a
    /// context that it already went through is also omitted, because <see cref="Context.Root"/> returns a
    /// view with no fields for a repeated context. Values and omitted paths follow the order of
    /// <paramref name="paths"/>. Value objects are shared with the context, not copied.
    /// </remarks>
    /// <param name="context">The root context of the flow.</param>
    /// <param name="paths">The output declaration of the flow definition.</param>
    /// <returns>The values by dotted path, and the paths that were omitted.</returns>
    /// <exception cref="ArgumentNullException">The context or the declaration is null.</exception>
    public static FlowOutput Read(Context context, IReadOnlyList<FlowOutputPath> paths)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paths);

        if (paths.Count == 0)
        {
            return FlowOutput.Empty;
        }

        // Root builds the whole tree, so it is taken once for all the paths.
        var root = context.Root;
        var values = new Dictionary<string, object?>();
        var omitted = new List<string>();

        foreach (var path in paths)
        {
            if (TryReadValue(root, path, out var value))
            {
                values[path.Key] = value;
            }
            else
            {
                omitted.Add(path.Key);
            }
        }

        return new FlowOutput(values, omitted);
    }

    private static bool TryReadValue(ContextView root, FlowOutputPath path, out object? value)
    {
        value = root;

        foreach (var name in path.Names)
        {
            if (value is not ContextView view || !TryFindField(view, name, out value))
            {
                return false;
            }
        }

        return value is not ContextView;
    }

    private static bool TryFindField(ContextView view, CommonNamedKey name, out object? value)
    {
        var matches = view.Fields
            .Where(field => field.Name == name.Name && field.Scope == name.Scope)
            .Take(2)
            .ToList();

        value = matches.Count == 1 ? matches[0].Value : null;
        return matches.Count == 1;
    }
}
