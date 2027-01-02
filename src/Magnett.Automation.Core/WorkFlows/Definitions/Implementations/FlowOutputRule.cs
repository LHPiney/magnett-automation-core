using System.Linq;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

/// <summary>
/// The rule that every output declaration obeys, whether it comes from the builder or from a file.
/// The checks that need the field types belong to the builder.
/// </summary>
internal static class FlowOutputRule
{
    /// <summary>
    /// Checks a whole declaration: no empty path, no blank name, no dot in a name and no path
    /// declared twice. Two paths are the same when their dotted keys are equal, whatever the scope.
    /// </summary>
    /// <returns>Null when the declaration is valid; otherwise the exception that describes the fault.</returns>
    public static InvalidFlowDefinitionSchemaException? Validate(IReadOnlyList<FlowOutputPath> paths)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in paths)
        {
            if (path.Names.Count == 0)
            {
                return new InvalidFlowDefinitionSchemaException("An output path must have at least one field.");
            }

            foreach (var name in path.Names.Select(key => key.Name))
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    return new InvalidFlowDefinitionSchemaException(
                        $"Output path '{path.Key}' has a blank field name.");
                }

                if (name.Contains('.'))
                {
                    return new InvalidFlowDefinitionSchemaException(
                        $"Output field name '{name}' must not contain a dot.");
                }
            }

            if (!keys.Add(path.Key))
            {
                return new InvalidFlowDefinitionSchemaException(
                    $"Output path '{path.Key}' is declared more than once.");
            }
        }

        return null;
    }
}
