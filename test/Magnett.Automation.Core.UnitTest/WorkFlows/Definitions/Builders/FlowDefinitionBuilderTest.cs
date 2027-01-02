using System;
using System.Collections.Generic;
using System.Linq;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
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

    [Fact]
    public void BuildDefinition_WhenTwoOutputFieldsDeclared_ListsBothPaths()
    {
        var builder = FlowDefinitionBuilder.Create()
            .WithOutput(ContextField<string>.WithName("status"))
            .WithOutput(ContextField<int>.WithName("total"));

        var definition = Build(builder);

        Assert.Equal(["status", "total"], definition.OutputPaths.Select(x => x.Key));
    }

    [Fact]
    public void BuildDefinition_WhenNoOutputDeclared_ReturnsEmptyOutputPaths()
    {
        var definition = Build(FlowDefinitionBuilder.Create());

        Assert.NotNull(definition.OutputPaths);
        Assert.Empty(definition.OutputPaths);
    }

    [Fact]
    public void WithOutput_WhenFieldIsInsideSubcontext_StoresNamesWithDefaultScopeAndKeyOrderBuyer()
    {
        var builder = FlowDefinitionBuilder.Create()
            .WithOutput(
                ContextField<Context>.WithName("order"),
                ContextField<string>.WithName("buyer"));

        var path = Assert.Single(Build(builder).OutputPaths);

        Assert.Equal("order.buyer", path.Key);
        Assert.Equal(
            [CommonNamedKey.Create("order"), CommonNamedKey.Create("buyer")],
            path.Names);
        Assert.All(path.Names, name => Assert.IsType<CommonNamedKey>(name));
        Assert.All(path.Names, name => Assert.Equal("default", name.Scope));
    }

    [Theory]
    [MemberData(nameof(InvalidOutputDeclarations))]
    public void WithOutput_WhenPathIsInvalid_ThrowsInvalidFlowDefinitionSchemaException(
        CommonNamedKey[][] declarations)
    {
        var builder = FlowDefinitionBuilder.Create();

        Assert.Throws<InvalidFlowDefinitionSchemaException>(() =>
        {
            foreach (var declaration in declarations)
            {
                builder.WithOutput(declaration);
            }
        });
    }

    public static IEnumerable<object[]> InvalidOutputDeclarations()
    {
        var text = ContextField<string>.WithName("buyer");
        var subcontext = ContextField<Context>.WithName("order");

        // dot in a name
        yield return [new[] { new CommonNamedKey[] { ContextField<string>.WithName("a.b") } }];
        // blank name
        yield return [new[] { new CommonNamedKey[] { ContextField<string>.WithName(" ") } }];
        // same dotted key twice, scope ignored
        yield return [new[]
        {
            new CommonNamedKey[] { text },
            new CommonNamedKey[] { ContextField<string>.WithName("buyer") }
        }];
        // empty path
        yield return [new[] { Array.Empty<CommonNamedKey>() }];
        // middle field is not a subcontext
        yield return [new[] { new CommonNamedKey[] { ContextField<string>.WithName("order"), text } }];
        // last field is a Context
        yield return [new[] { new CommonNamedKey[] { subcontext } }];
        // key is not a ContextField<>
        yield return [new[] { new CommonNamedKey[] { CommonNamedKey.Create("buyer") } }];
    }

    private static Core.WorkFlows.Definitions.IFlowDefinition Build(FlowDefinitionBuilder builder)
    {
        return builder
            .WithInitialNode<NodeFake>("start")
            .Build()
            .BuildDefinition();
    }
}
