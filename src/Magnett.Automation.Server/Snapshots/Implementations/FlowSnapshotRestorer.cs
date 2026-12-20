using System;
using System.Collections.Generic;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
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
    /// <returns>
    /// The restored context, or a failure carrying a <see cref="FlowSnapshotException"/>. It fails when a
    /// <see cref="SnapshotNode.ParentId"/> does not refer to a subcontext node or when a node is not
    /// reachable from the root context, so no field is dropped or attached to the wrong context.
    /// </returns>
    public Result<Context> Restore(FlowSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        try
        {
            var childrenByParent = new Dictionary<int, List<(SnapshotNode Node, int Id)>>();
            for (var index = 0; index < snapshot.Nodes.Count; index++)
            {
                var node = snapshot.Nodes[index];
                EnsureParentIsSubcontext(snapshot.Nodes, node);
                if (!childrenByParent.TryGetValue(node.ParentId ?? RootParent, out var children))
                {
                    children = new List<(SnapshotNode, int)>();
                    childrenByParent[node.ParentId ?? RootParent] = children;
                }

                children.Add((node, index + 1));
            }

            var restoredNodes = 0;
            var fields = BuildFields(childrenByParent, null, ref restoredNodes);
            if (restoredNodes != snapshot.Nodes.Count)
            {
                throw new FlowSnapshotException("Some nodes are not reachable from the root context.");
            }

            return Result<Context>.Success(Context.Restore(snapshot.ContextId, snapshot.ContextCreatedAt, fields));
        }
        catch (FlowSnapshotException exception)
        {
            return Result<Context>.Failure(exception.Message, exception);
        }
    }

    private static List<ContextFieldView> BuildFields(
        Dictionary<int, List<(SnapshotNode Node, int Id)>> childrenByParent,
        int? parentId,
        ref int restoredNodes)
    {
        var fields = new List<ContextFieldView>();
        if (!childrenByParent.TryGetValue(parentId ?? RootParent, out var children))
        {
            return fields;
        }

        foreach (var (node, id) in children)
        {
            restoredNodes++;
            if (node.Type.Kind == "context")
            {
                if (node.ContextId is not { } contextId || node.CreatedAt is not { } createdAt)
                {
                    throw new FlowSnapshotException($"The subcontext '{node.Name}' has no id or creation time.");
                }

                var nested = new ContextView(contextId, createdAt, BuildFields(childrenByParent, id, ref restoredNodes));
                fields.Add(new ContextFieldView(node.Name, typeof(Context), nested));
                continue;
            }

            fields.Add(new ContextFieldView(node.Name, ResolveType(node), node.Value));
        }

        return fields;
    }

    private static void EnsureParentIsSubcontext(IReadOnlyList<SnapshotNode> nodes, SnapshotNode node)
    {
        if (node.ParentId is not { } parentId)
        {
            return;
        }

        if (parentId < 1 || parentId > nodes.Count || nodes[parentId - 1].Type.Kind != "context")
        {
            throw new FlowSnapshotException($"The field '{node.Name}' refers to parent {parentId}, which is not a subcontext.");
        }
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
