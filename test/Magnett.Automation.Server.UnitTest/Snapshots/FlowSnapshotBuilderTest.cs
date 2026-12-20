using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Builders;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.UnitTest.Fakes;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Snapshots;

public class FlowSnapshotBuilderTest
{
    private sealed class NestedValue
    {
    }

    private static Context NewContext()
    {
        return Context.Create(new Mock<IEventBus>().Object);
    }

    private static Result<FlowSnapshot> Build(Context context, CommonNamedKey? currentNode = null)
    {
        return FlowSnapshotBuilder.Build(
            Guid.Parse("2f6c0000-0000-0000-0000-000000000001"),
            context,
            FlowState.Running,
            currentNode,
            "order-approval",
            3);
    }

    [Fact]
    public void Build_WhenTimeProviderGiven_UsesItForGeneratedAt()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        // Act
        var result = FlowSnapshotBuilder.Build(
            Guid.Parse("2f6c0000-0000-0000-0000-000000000001"),
            NewContext(),
            FlowState.Running,
            null,
            "order-approval",
            3,
            new FixedTimeProvider(now));

        // Assert
        Assert.True(result.IsSuccess);
        var snapshot = Assert.IsType<FlowSnapshot>(result.Value);
        Assert.Equal(now.UtcDateTime, snapshot.GeneratedAt);
    }

    [Fact]
    public async Task Build_WhenSubcontextRefersToAncestor_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var context = NewContext();
        await context.StoreAsync(ContextField<Context>.WithName("self"), context);

        // Act
        var result = Build(context);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public async Task Build_WhenSubcontextReachableFromTwoFields_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var context = NewContext();
        var shared = NewContext();
        await context.StoreAsync(ContextField<Context>.WithName("first"), shared);
        await context.StoreAsync(ContextField<Context>.WithName("second"), shared);

        // Act
        var result = Build(context);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public async Task Build_WhenFlowFinished_StoresCurrentNodeAsNull()
    {
        // Arrange
        var context = NewContext();
        await context.StoreAsync(ContextField<string>.WithName("buyer"), "Ana");

        // Act
        var result = Build(context, currentNode: null);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.CurrentNode);
        Assert.Equal(FlowState.Running, result.Value.State);
    }

    [Fact]
    public async Task Build_WhenSameNameDifferentTypes_KeepsBothFieldsOrderedByNameThenType()
    {
        // Arrange
        var context = NewContext();
        await context.StoreAsync(ContextField<string>.WithName("x"), "text");
        await context.StoreAsync(ContextField<int>.WithName("x"), 7);

        // Act
        var result = Build(context);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Nodes.Count);
        Assert.All(result.Value.Nodes, node => Assert.Equal("x", node.Name));
        Assert.Equal(SnapshotType.ForValue(typeof(int)), result.Value.Nodes[0].Type);
        Assert.Equal(SnapshotType.ForValue(typeof(string)), result.Value.Nodes[1].Type);
    }

    [Fact]
    public async Task Build_WhenFieldIsGenericComplexNestedOrHasScope_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var generic = NewContext();
        await generic.StoreAsync(ContextField<List<int>>.WithName("items"), new List<int> { 1 });
        var nested = NewContext();
        await nested.StoreAsync(ContextField<NestedValue>.WithName("inner"), new NestedValue());

        // Act
        var genericResult = Build(generic);
        var nestedResult = Build(nested);

        // Assert
        Assert.True(genericResult.IsFailure);
        Assert.IsType<FlowSnapshotException>(genericResult.Exception);
        Assert.True(nestedResult.IsFailure);
        Assert.IsType<FlowSnapshotException>(nestedResult.Exception);
    }
}
