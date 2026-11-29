using System;
using System.Collections.Generic;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server.Snapshots.Implementations;

/// <summary>
/// Restores a <see cref="Context"/> from a <see cref="FlowSnapshot"/>. It uses only the
/// public Core factory <see cref="Context.Restore"/>. The instance id, state, current node
/// and definition reference stay in the snapshot itself.
/// </summary>
public sealed class FlowSnapshotRestorer
{
    private const int RootParent = 0;

    /// <summary>
    /// Restores the context tree of a snapshot.
    /// </summary>
    /// <param name="snapshot">Snapshot to restore.</param>
    /// <returns>The restored context, or a failure carrying a <see cref="FlowSnapshotException"/>.</returns>
    public Result<Context> Restore(FlowSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        try
        {
            var childrenByParent = new Dictionary<int, List<(SnapshotNode Node, int Id)>>();
            for (var index = 0; index < snapshot.Nodes.Count; index++)
            {
                var node = snapshot.Nodes[index];
                if (!childrenByParent.TryGetValue(node.ParentId ?? RootParent, out var children))
                {
                    children = new List<(SnapshotNode, int)>();
                    childrenByParent[node.ParentId ?? RootParent] = children;
                }

                children.Add((node, index + 1));
            }

            var fields = BuildFields(childrenByParent, null);
            return Result<Context>.Success(Context.Restore(snapshot.ContextId, snapshot.ContextCreatedAt, fields));
        }
        catch (FlowSnapshotException exception)
        {
            return Result<Context>.Failure(exception.Message, exception);
        }
    }

    private static List<ContextFieldView> BuildFields(
        Dictionary<int, List<(SnapshotNode Node, int Id)>> childrenByParent,
        int? parentId)
    {
        var fields = new List<ContextFieldView>();
        if (!childrenByParent.TryGetValue(parentId ?? RootParent, out var children))
        {
            return fields;
        }

        foreach (var (node, id) in children)
        {
            if (node.Type.Kind == "context")
            {
                if (node.ContextId is not { } contextId || node.CreatedAt is not { } createdAt)
                {
                    throw new FlowSnapshotException($"The subcontext '{node.Name}' has no id or creation time.");
                }

                var nested = new ContextView(contextId, createdAt, BuildFields(childrenByParent, id));
                fields.Add(new ContextFieldView(node.Name, typeof(Context), nested));
                continue;
            }

            fields.Add(new ContextFieldView(node.Name, ResolveType(node), node.Value));
        }

        return fields;
    }

    private static Type ResolveType(SnapshotNode node)
    {
        if (!node.Type.TryGetClrType(out var type) || type is null)
        {
            throw new FlowSnapshotException($"The type of the field '{node.Name}' cannot be loaded.");
        }

        return type;
    }
}
