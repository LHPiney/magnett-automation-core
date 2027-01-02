using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;
using Xunit;

namespace Magnett.Automation.Core.IntegrationTest.WorkFlows;

/// <summary>
/// Shows two ways to declare the output of a flow. Both give the same values.
/// </summary>
public class FlowOutputIntegrationTest : IDisposable
{
    private static readonly ContextField<Context> Order = ContextField<Context>.WithName("order");
    private static readonly ContextField<string> Buyer = ContextField<string>.WithName("buyer");
    private static readonly ContextField<string> Status = ContextField<string>.WithName("status");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "magnett-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    // AC-003: typed fields in code and plain names in a file declare the same output.
    [Fact]
    public async Task GetOutput_WhenDeclaredWithTypedFieldsOrLoadedFromFile_GivesSameOutput()
    {
        var declaredInCode = FlowDefinitionBuilder.Create()
            .WithInitialNode<FillOrderNode>("FillOrder").Build()
            .WithOutput(Order, Buyer)
            .WithOutput(Status)
            .BuildDefinition();
        var loadedFromFile = await LoadDefinitionFromFileAsync();

        var fromCode = await RunAsync(declaredInCode);
        var fromFile = await RunAsync(loadedFromFile);

        Assert.Equal("Ada", fromCode.Values["order.buyer"]);
        Assert.Equal("paid", fromCode.Values["status"]);
        Assert.Empty(fromCode.Omitted);
        Assert.Equal(fromCode.Values, fromFile.Values);
        Assert.Equal(fromCode.Omitted, fromFile.Omitted);
    }

    private async Task<IFlowDefinition> LoadDefinitionFromFileAsync()
    {
        var keyFolder = Path.Combine(_directory, "flow-output");
        Directory.CreateDirectory(keyFolder);
        var source = Path.Combine(
            Path.GetDirectoryName(typeof(FlowOutputIntegrationTest).Assembly.Location) ?? string.Empty,
            "WorkFlows", "Definitions", "flow-output.json");
        File.Copy(source, Path.Combine(keyFolder, "1.json"));

        var result = await new FileFlowDefinitionRepository(_directory).GetAsync("flow-output", 1);

        Assert.True(result.IsSuccess, $"Error loading definition: {result.ErrorMessage}");
        return result.Value!;
    }

    private static async Task<Core.WorkFlows.Runtimes.Models.FlowOutput> RunAsync(IFlowDefinition definition)
    {
        var flow = Flow.Create(FlowRunner.Create(definition, Context.Create()));

        await flow.Run();
        var output = flow.GetOutput();

        Assert.True(output.IsSuccess, output.ErrorMessage);
        return output.Value!;
    }

    /// <summary>Fills the fields that the definitions declare as output.</summary>
    public class FillOrderNode(CommonNamedKey key, IEventBus eventBus) : NodeAsync(key, eventBus)
    {
        protected async override Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken = default)
        {
            var order = Context.Create();
            await order.StoreAsync(Buyer, "Ada", cancellationToken);
            await context.StoreAsync(Order, order, cancellationToken);
            await context.StoreAsync(Status, "paid", cancellationToken);

            return NodeExit.Completed("done");
        }
    }
}
