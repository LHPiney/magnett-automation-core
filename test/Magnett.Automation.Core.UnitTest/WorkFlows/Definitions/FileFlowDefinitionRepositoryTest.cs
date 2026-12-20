using System;
using System.IO;
using System.Threading.Tasks;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions;

public class FileFlowDefinitionRepositoryTest : FlowDefinitionRepositoryContractTest, IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "magnett-defs-" + Guid.NewGuid().ToString("N"));

    protected override IFlowDefinitionRepository CreateRepository()
    {
        return new FileFlowDefinitionRepository(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static string ValidJson(string key, int version)
    {
        var nodeType = typeof(NodeFake).AssemblyQualifiedName;

        return $$"""
                 {
                   "key": "{{key}}",
                   "version": {{version}},
                   "initialNode": "start",
                   "nodes": [ { "key": "start", "nodeType": "{{nodeType}}" } ],
                   "links": []
                 }
                 """;
    }

    private string WriteFile(string keyFolder, string fileName, string content)
    {
        var folder = Path.Combine(_directory, keyFolder);
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, fileName);
        File.WriteAllText(path, content);

        return path;
    }

    #region Constructor

    [Fact]
    public void Constructor_WhenDirectoryNull_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new FileFlowDefinitionRepository(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WhenDirectoryEmptyOrWhiteSpace_ThrowsArgumentException(string directory)
    {
        var exception = Assert.Throws<ArgumentException>(() => new FileFlowDefinitionRepository(directory));

        Assert.IsNotType<ArgumentNullException>(exception);
    }

    [Fact]
    public void Constructor_WhenDirectoryMissing_CreatesNothing()
    {
        _ = new FileFlowDefinitionRepository(_directory);

        Assert.False(Directory.Exists(_directory));
    }

    #endregion

    #region GetAsync

    [Fact]
    public async Task GetAsync_WhenDirectoryMissing_FailsWithDefinitionNotFound()
    {
        var repository = CreateRepository();

        var result = await repository.GetAsync("order");

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task GetAsync_WhenFileWrittenByHand_ReturnsDefinition()
    {
        WriteFile("order", "1.json", ValidJson("Order", 1));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.True(result.IsSuccess);
        var definition = Assert.IsAssignableFrom<IFlowDefinition>(result.Value);
        Assert.Equal(1, definition.Version);
        Assert.Equal("start", definition.InitialNode.Name);
        Assert.Equal(typeof(NodeFake), definition.GetNode("start").NodeType);
    }

    [Theory]
    [InlineData("not json at all {")]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"start\",\"nodes\":[{")]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"start\",\"nodes\":[],\"links\":[]}")]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"start\",\"nodes\":[{\"key\":\"start\",\"nodeType\":\"No.Such.Type, NoSuchAssembly\"}],\"links\":[]}")]
    public async Task GetAsync_WhenFileIsCorrupt_FailsWithInvalidSchemaWithInnerException(string content)
    {
        WriteFile("order", "1.json", content);
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.True(result.IsFailure);
        var exception = Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
        Assert.NotNull(exception.InnerException);
        Assert.Contains("order", result.ErrorMessage);
        Assert.Contains("1", result.ErrorMessage);
    }

    [Theory]
    [InlineData("other", 1)]
    [InlineData("order", 2)]
    public async Task GetAsync_WhenFileKeyOrVersionDiffersFromPath_FailsWithInvalidSchemaWithoutInner(string key, int version)
    {
        WriteFile("order", "1.json", ValidJson(key, version));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.True(result.IsFailure);
        var exception = Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
        Assert.Null(exception.InnerException);
        Assert.Contains("order", result.ErrorMessage);
    }

    [Fact]
    public async Task GetAsync_WhenLatestVersionIsCorrupt_FailsAndDoesNotFallBack()
    {
        WriteFile("order", "1.json", ValidJson("order", 1));
        WriteFile("order", "2.json", "not json at all {");
        var repository = CreateRepository();

        var latest = await repository.GetAsync("order");
        var first = await repository.GetAsync("order", 1);

        Assert.True(latest.IsFailure);
        Assert.IsType<InvalidFlowDefinitionSchemaException>(latest.Exception);
        Assert.True(first.IsSuccess);
    }

    [Fact]
    public async Task GetAsync_WhenFolderHasNonVersionFiles_IgnoresThem()
    {
        WriteFile("order", "1.json", ValidJson("order", 1));
        foreach (var name in new[]
                 {
                     "01.json", "+1.json", "0.json", "-1.json", "99999999999.json", " 1.json",
                     ".1.lock", $".{Guid.NewGuid():N}.tmp", "notes.txt"
                 })
        {
            WriteFile("order", name, "not json at all {");
        }

        var repository = CreateRepository();

        var result = await repository.GetAsync("order");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, Assert.IsAssignableFrom<IFlowDefinition>(result.Value).Version);
    }

    #endregion
}
