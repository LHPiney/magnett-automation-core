using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Builders;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.Snapshots.Implementations;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Snapshots;

public class FlowSnapshotRestorerTest
{
    private static readonly Guid ContextId = Guid.Parse("7c200000-0000-0000-0000-000000000002");
    private static readonly DateTime ContextCreatedAt = new(2026, 11, 28, 9, 50, 0, DateTimeKind.Utc);

    private static FlowSnapshot Snapshot(IReadOnlyList<SnapshotNode> nodes)
    {
        return new FlowSnapshot(
            Guid.Parse("2f6c0000-0000-0000-0000-000000000001"),
            FlowState.Running,
            "wait-manager",
            "order-approval",
            3,
            ContextId,
            ContextCreatedAt,
            new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc),
            nodes);
    }

    [Fact]
    public void Restore_WhenChainIs1000Levels_RestoresSameDepth()
    {
        // Arrange
        var nodes = new List<SnapshotNode>();
        for (var level = 1; level <= 1000; level++)
        {
            nodes.Add(new SnapshotNode(
                level == 1 ? null : level - 1,
                $"level{level}",
                SnapshotType.Context(),
                null,
                Guid.NewGuid(),
                ContextCreatedAt,
                null));
        }
        nodes.Add(new SnapshotNode(1000, "leaf", SnapshotType.ForValue(typeof(string)), null, null, null, "end"));

        // Act
        var result = new FlowSnapshotRestorer().Restore(Snapshot(nodes));

        // Assert
        Assert.True(result.IsSuccess);
        var depth = 0;
        var current = result.Value!.Root;
        while (current.Fields.Count > 0 && current.Fields[0].Value is ContextView child)
        {
            depth++;
            current = child;
        }
        Assert.Equal(1000, depth);
    }

    [Fact]
    public void Restore_WhenSnapshotGiven_ReturnsContextWithStoredIdCreatedAtAndFields()
    {
        // Arrange
        var nodes = new List<SnapshotNode>
        {
            new(null, "buyer", SnapshotType.ForValue(typeof(string)), null, null, null, "Ana"),
        };

        // Act
        var result = new FlowSnapshotRestorer().Restore(Snapshot(nodes));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(ContextId, result.Value!.Id);
        Assert.Equal(ContextCreatedAt, result.Value.CreatedAt);
        Assert.Equal("Ana", result.Value.Value(ContextField<string>.WithName("buyer")));
    }

    [Fact]
    public void Restore_WhenComplexTypeAssemblyNotLoaded_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var missing = new SnapshotType("complex", "Missing.Type", "MissingAssembly");
        var nodes = new List<SnapshotNode> { new(null, "shipping", missing, null, null, null, null) };

        // Act
        var result = new FlowSnapshotRestorer().Restore(Snapshot(nodes));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public async Task Restore_WhenBuiltByBuilderWithoutVault_ReturnsOriginalValues()
    {
        // Arrange
        var original = Context.Create(new Mock<IEventBus>().Object);
        await original.StoreAsync(ContextField<string>.WithName("buyer"), "Ana");
        var built = FlowSnapshotBuilder.Build(
            Guid.NewGuid(), original, FlowState.Running, null, "order-approval", 3);

        // Act
        var restored = new FlowSnapshotRestorer().Restore(built.Value!);

        // Assert
        Assert.True(restored.IsSuccess);
        Assert.Equal(original.Id, restored.Value!.Id);
        Assert.Equal(original.CreatedAt, restored.Value.CreatedAt);
        Assert.Equal("Ana", restored.Value.Value(ContextField<string>.WithName("buyer")));
    }

    public static IEnumerable<object[]> BrokenParentReferences()
    {
        var contextType = SnapshotType.Context();
        var stringType = SnapshotType.ForValue(typeof(string));
        var createdAt = new DateTime(2026, 11, 28, 9, 55, 0, DateTimeKind.Utc);

        // parentId points past the end of the node list.
        yield return new object[] { new List<SnapshotNode> { new(5, "buyer", stringType, null, null, null, "Ana") } };
        // parentId points to a field, not to a subcontext.
        yield return new object[] { new List<SnapshotNode>
        {
            new(null, "order", stringType, null, null, null, "A-1"),
            new(1, "buyer", stringType, null, null, null, "Ana"),
        } };
        // Two subcontexts point to each other, so neither is reachable from the root.
        yield return new object[] { new List<SnapshotNode>
        {
            new(2, "first", contextType, null, Guid.NewGuid(), createdAt, null),
            new(1, "second", contextType, null, Guid.NewGuid(), createdAt, null),
        } };
    }

    [Theory]
    [MemberData(nameof(BrokenParentReferences))]
    public void Restore_WhenParentReferenceIsBroken_ReturnsFlowSnapshotExceptionFailure(List<SnapshotNode> nodes)
    {
        // Act
        var result = new FlowSnapshotRestorer().Restore(Snapshot(nodes));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }
}
