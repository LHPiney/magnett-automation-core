using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Magnett.Automation.Core.WorkFlows.Definitions.Loaders.Implementations;
using Xunit;

namespace Magnett.Automation.Core.IntegrationTest.WorkFlows.Definitions;

public class JsonFlowDefinitionLoaderIntegrationTest : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "magnett-" + Guid.NewGuid().ToString("N"));

    public JsonFlowDefinitionLoaderIntegrationTest()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task LoadDocumentAsync_WhenFileDoesNotExist_ReturnsFailure()
    {
        var loader = new JsonFlowDefinitionLoader();

        var result = await loader.LoadDocumentAsync(Path.Combine(_directory, "non-existent-file.json"));

        Assert.True(result.IsFailure);
        Assert.Null(result.Value);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task LoadDocumentAsync_WhenJsonIsInvalid_ReturnsFailureWithJsonException()
    {
        var loader = new JsonFlowDefinitionLoader();
        var file = Path.Combine(_directory, "invalid.json");
        await File.WriteAllTextAsync(file, "{ invalid json }");

        var result = await loader.LoadDocumentAsync(file);

        Assert.True(result.IsFailure);
        Assert.Null(result.Value);
        Assert.IsAssignableFrom<JsonException>(result.Exception);
    }
}
