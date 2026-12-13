using System;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// One field or subcontext of a flow snapshot.
/// </summary>
/// <param name="ParentId">Position of the parent subcontext node, or null for a root field.</param>
/// <param name="Name">Name of the field.</param>
/// <param name="Type">Declared type of the field.</param>
/// <param name="ValueType">Runtime type of the value, when it differs from <paramref name="Type"/>; otherwise null.</param>
/// <param name="ContextId">Identifier of the subcontext, for a context node.</param>
/// <param name="CreatedAt">Creation time of the subcontext, for a context node.</param>
/// <param name="Value">Stored value, or null when the field has no value or is a context.</param>
public record SnapshotNode(
    int? ParentId,
    string Name,
    SnapshotType Type,
    SnapshotType? ValueType,
    Guid? ContextId,
    DateTime? CreatedAt,
    object? Value);
