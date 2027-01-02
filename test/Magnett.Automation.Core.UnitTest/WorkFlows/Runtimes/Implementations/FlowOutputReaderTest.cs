using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;
using Moq;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Runtimes.Implementations;

public class FlowOutputReaderTest
{
    private static readonly ContextField<int> Total = ContextField<int>.WithName("total");
    private static readonly ContextField<string?> Note = ContextField<string?>.WithName("note");
    private static readonly ContextField<Context> Order = ContextField<Context>.WithName("order");
    private static readonly ContextField<string> Buyer = ContextField<string>.WithName("buyer");

    #region Values

    // AC-005
    [Fact]
    public async Task Read_WhenContextHoldsDeclaredFields_ReturnsDottedKeysAndKeepsNull()
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(context, [Path("total"), Path("order", "buyer"), Path("note")]);

        Assert.Equal(3, output.Values.Count);
        Assert.Equal(42, output.Values["total"]);
        Assert.Equal("Ada", output.Values["order.buyer"]);
        Assert.Null(output.Values["note"]);
        Assert.Empty(output.Omitted);
    }

    [Fact]
    public async Task Read_WhenSeveralPathsDeclared_KeepsDeclarationOrder()
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(
            context,
            [Path("order", "buyer"), Path("missing2"), Path("note"), Path("missing1"), Path("total")]);

        Assert.Equal(["order.buyer", "note", "total"], output.Values.Keys);
        Assert.Equal(["missing2", "missing1"], output.Omitted);
    }

    [Fact]
    public async Task Read_WhenValueIsReferenceType_ReturnsSameInstanceAsContext()
    {
        var items = new List<string> { "book" };
        var context = Context.Create();
        await context.StoreAsync(ContextField<List<string>>.WithName("items"), items);

        var output = FlowOutputReader.Read(context, [Path("items")]);

        Assert.Same(items, output.Values["items"]);
    }

    [Fact]
    public async Task Read_WhenDeclarationIsEmpty_ReturnsEmptyOutput()
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(context, []);

        Assert.Empty(output.Values);
        Assert.Empty(output.Omitted);
    }

    #endregion

    #region Omitted

    // AC-006
    [Theory]
    [InlineData("missing")]
    [InlineData("order", "missing")]
    [InlineData("missing", "buyer")]
    public async Task Read_WhenNameIsNotFound_OmitsPathAndKeepsOthers(params string[] names)
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(context, [Path(names), Path("total")]);

        AssertOnlyTotalIsKept(output.Values);
        Assert.Equal([string.Join('.', names)], output.Omitted);
    }

    // AC-006
    [Fact]
    public async Task Read_WhenTwoFieldsShareNameWithDifferentTypes_OmitsPathAndKeepsOthers()
    {
        var context = await CreateOrderContextAsync();
        await context.StoreAsync(ContextField<string>.WithName("x"), "one");
        await context.StoreAsync(ContextField<int>.WithName("x"), 1);

        var output = FlowOutputReader.Read(context, [Path("x"), Path("total")]);

        AssertOnlyTotalIsKept(output.Values);
        Assert.Equal(["x"], output.Omitted);
    }

    // AC-006
    [Theory]
    [InlineData("total", "buyer")]
    [InlineData("note", "buyer")]
    public async Task Read_WhenMiddleValueIsNotContext_OmitsPathAndKeepsOthers(params string[] names)
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(context, [Path(names), Path("total")]);

        AssertOnlyTotalIsKept(output.Values);
        Assert.Equal([string.Join('.', names)], output.Omitted);
    }

    // AC-006
    [Fact]
    public async Task Read_WhenFinalValueIsContext_OmitsPathAndKeepsOthers()
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(context, [Path("order"), Path("total")]);

        AssertOnlyTotalIsKept(output.Values);
        Assert.Equal(["order"], output.Omitted);
    }

    [Fact]
    public async Task Read_WhenContextIsCyclic_OmitsPathThroughCycleAndKeepsOthers()
    {
        var context = await CreateOrderContextAsync();
        await context.StoreAsync(ContextField<Context>.WithName("self"), context);

        var output = FlowOutputReader.Read(context, [Path("self", "total"), Path("total")]);

        AssertOnlyTotalIsKept(output.Values);
        Assert.Equal(["self.total"], output.Omitted);
    }

    #endregion

    #region Scope

    [Fact]
    public async Task Read_WhenScopeDoesNotMatch_OmitsPath()
    {
        var context = await CreateOrderContextAsync();

        var output = FlowOutputReader.Read(
            context,
            [new FlowOutputPath([CommonNamedKey.Create("total", "other")])]);

        Assert.Empty(output.Values);
        Assert.Equal(["total"], output.Omitted);
    }

    [Fact]
    public void Read_WhenSameNameExistsInTwoScopes_ReturnsValueOfDeclaredScope()
    {
        // ContextField always uses the default scope, so the second scope comes from the vault.
        var defaultKey = CommonNamedKey.Create("x");
        var otherKey = CommonNamedKey.Create("x", "other");
        var vault = new Mock<IContextVault>();
        vault.Setup(v => v.GetKeys()).Returns([defaultKey, otherKey]);
        vault.Setup(v => v.Get(defaultKey)).Returns("from default");
        vault.Setup(v => v.Get(otherKey)).Returns("from other");

        var output = FlowOutputReader.Read(Context.Create(vault.Object), [new FlowOutputPath([otherKey])]);

        Assert.Equal("from other", output.Values["x"]);
        Assert.Empty(output.Omitted);
    }

    #endregion

    #region Arguments

    [Fact]
    public void Read_WhenContextIsNull_ThrowsArgumentNullException()
    {
        // The null is the case under test.
        Assert.Throws<ArgumentNullException>("context", () => FlowOutputReader.Read(null!, [Path("total")]));
    }

    [Fact]
    public void Read_WhenDeclarationIsNull_ThrowsArgumentNullException()
    {
        // The null is the case under test.
        Assert.Throws<ArgumentNullException>("paths", () => FlowOutputReader.Read(Context.Create(), null!));
    }

    #endregion

    private static async Task<Context> CreateOrderContextAsync()
    {
        var order = Context.Create();
        await order.StoreAsync(Buyer, "Ada");

        var context = Context.Create();
        await context.StoreAsync(Total, 42);
        await context.StoreAsync(Note, null);
        await context.StoreAsync(Order, order);

        return context;
    }

    private static FlowOutputPath Path(params string[] names)
    {
        return new FlowOutputPath(names.Select(name => CommonNamedKey.Create(name)));
    }

    private static void AssertOnlyTotalIsKept(IReadOnlyDictionary<string, object?> values)
    {
        var entry = Assert.Single(values);
        Assert.Equal("total", entry.Key);
        Assert.Equal(42, entry.Value);
    }
}
