using System;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Builders;

public class FlowDefinitionBuilderTest
{
    [Fact]
    public void Create_WhenKeyNull_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            FlowDefinitionBuilder.Create(null!, 1));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Create_WhenKeyEmptyOrWhiteSpace_ThrowsArgumentException(string key)
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            FlowDefinitionBuilder.Create(key, 1));

        Assert.IsNotType<ArgumentNullException>(exception);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_WhenVersionZeroOrLess_ThrowsArgumentOutOfRangeException(int version)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FlowDefinitionBuilder.Create("order", version));
    }

    [Fact]
    public void Create_WhenKeyAndVersionGiven_BuildsDefinitionWithThem()
    {
        var definition = Build(FlowDefinitionBuilder.Create("order", 2));

        Assert.Equal("order", definition.Key.Name);
        Assert.Equal(2, definition.Version);
        Assert.Equal("start", definition.InitialNode.Name);
    }

    [Fact]
    public void Create_WithoutArguments_BuildsGuidKeyAndVersionOne()
    {
        var definition = Build(FlowDefinitionBuilder.Create());

        Assert.True(Guid.TryParse(definition.Key.Name, out _));
        Assert.Equal(1, definition.Version);
    }

    [Fact]
    public void Create_WhenKeyUnsafeForStorage_BuildsDefinition()
    {
        // The safe-key rule belongs to the repositories, not to the builder.
        var definition = Build(FlowDefinitionBuilder.Create("a/b", 1));

        Assert.Equal("a/b", definition.Key.Name);
    }

    private static Core.WorkFlows.Definitions.IFlowDefinition Build(FlowDefinitionBuilder builder)
    {
        return builder
            .WithInitialNode<NodeFake>("start")
            .Build()
            .BuildDefinition();
    }
}
