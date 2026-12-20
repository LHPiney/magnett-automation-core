using System;
using System.Collections.Generic;
using System.Linq;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server.Builders;

/// <summary>
/// Builds a <see cref="FlowSnapshot"/> from a flow instance. The builder reads the context
/// through its read-only view and rejects a context that appears more than once, a field
/// whose type is generic or nested, and a field whose key has a non-default scope.
/// </summary>
public static class FlowSnapshotBuilder
{
    private const string DefaultScope = "default";

    /// <summary>
    /// Builds the snapshot of a flow instance.
    /// </summary>
    /// <param name="instanceId">Identifier of the flow instance.</param>
    /// <param name="context">Root context of the instance.</param>
    /// <param name="state">State of the instance.</param>
    /// <param name="currentNode">Key of the node that runs next, or null when the flow has finished.</param>
    /// <param name="definitionKey">Key of the flow definition.</param>
    /// <param name="definitionVersion">Version of the flow definition.</param>
    /// <param name="timeProvider">Clock for the generation time, or null to use <see cref="TimeProvider.System"/>.</param>
    /// <returns>The snapshot, or a failure carrying a <see cref="FlowSnapshotException"/>.</returns>
    public static Result<FlowSnapshot> Build(
        Guid instanceId,
        Context context,
        FlowState state,
        CommonNamedKey? currentNode,
        string definitionKey,
        int definitionVersion,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        var root = context.Root;
        var nodes = new List<SnapshotNode>();
        var visited = new HashSet<Guid> { root.Id };

        try
        {
            AddFields(root, null, nodes, visited);
        }
        catch (FlowSnapshotException exception)
        {
            return Result<FlowSnapshot>.Failure(exception.Message, exception);
        }

        return Result<FlowSnapshot>.Success(new FlowSnapshot(
            instanceId,
            state,
            currentNode?.Name,
            definitionKey,
            definitionVersion,
            root.Id,
            root.CreatedAt,
            (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime,
            nodes));
    }

    private static void AddFields(
        ContextView view,
        int? parentId,
        List<SnapshotNode> nodes,
        HashSet<Guid> visited)
    {
        var fields = view.Fields
            .OrderBy(field => field.Name, StringComparer.Ordinal)
            .ThenBy(field => field.ValueType.FullName, StringComparer.Ordinal);

        foreach (var field in fields)
        {
            if (field.Scope != DefaultScope)
            {
                throw new FlowSnapshotException(
                    $"The field '{field.Name}' has a non-default scope, which cannot be stored.");
            }

            if (field.Value is ContextView child)
            {
                nodes.Add(new SnapshotNode(parentId, field.Name, SnapshotType.Context(), null, child.Id, child.CreatedAt, null));

                if (!visited.Add(child.Id))
                {
                    throw new FlowSnapshotException(
                        $"The context '{child.Id}' appears more than once in the tree.");
                }

                AddFields(child, nodes.Count, nodes, visited);
                continue;
            }

            EnsureSupported(field);

            var valueType = field.Value is not null && field.Value.GetType() != field.ValueType
                ? SnapshotType.ForValue(field.Value.GetType())
                : null;

            nodes.Add(new SnapshotNode(
                parentId,
                field.Name,
                SnapshotType.ForValue(field.ValueType),
                valueType,
                null,
                null,
                field.Value));
        }
    }

    private static void EnsureSupported(ContextFieldView field)
    {
        var type = field.ValueType;

        if (Nullable.GetUnderlyingType(type) is not null)
        {
            return;
        }

        if (type.IsGenericType)
        {
            throw new FlowSnapshotException(
                $"The field '{field.Name}' has a generic type, which is not supported in version 1.");
        }

        if (type.IsNested && !type.IsEnum)
        {
            throw new FlowSnapshotException(
                $"The field '{field.Name}' has a nested type, which is not supported in version 1.");
        }
    }
}
