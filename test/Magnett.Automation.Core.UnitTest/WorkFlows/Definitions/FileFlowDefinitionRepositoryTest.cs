using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Validation;
using Moq;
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

    public class NestedNode
    {
    }

    private string KeyFolder(string key)
    {
        return Path.Combine(_directory, key);
    }

    private static string[] FileNames(string folder)
    {
        return Directory.GetFileSystemEntries(folder)
            .Select(Path.GetFileName)
            .OfType<string>()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
    }

    private static IFlowDefinition BuildMixed()
    {
        // Added out of order on purpose: the file must come out sorted.
        var nodes = NodeDefinitionList.Create();
        nodes.Add("zeta", NodeDefinition.Create<NodeFake>("zeta"));
        nodes.Add("alpha", NodeDefinition.Create<NestedNode>("alpha"));
        nodes.Add("Mid", NodeDefinition.Create<NodeFake>("Mid"));

        var links = NodeLinkList.Create();
        var zetaLink = NodeLink.Create("zeta", "alpha", "ok");
        var alphaLink = NodeLink.Create("alpha", "Mid", "ok");
        links.Add(zetaLink.Key, zetaLink);
        links.Add(alphaLink.Key, alphaLink);

        return FlowDefinition.Create("order", 3, "alpha", nodes, links);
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
        Assert.Contains("'order'", result.ErrorMessage);
        Assert.Contains("version 1 ", result.ErrorMessage);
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
        Assert.Contains("'order'", result.ErrorMessage);
        Assert.Contains("version 1 ", result.ErrorMessage);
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

    #region AddAsync

    [Fact]
    public async Task AddAsync_ThenGetAsync_RoundTripsNodesLinksAndNestedTypes()
    {
        var repository = CreateRepository();

        var added = await repository.AddAsync(BuildMixed());
        var result = await repository.GetAsync("order", 3);

        Assert.True(added.IsSuccess);
        var stored = Assert.IsAssignableFrom<IFlowDefinition>(result.Value);
        Assert.Equal("order", stored.Key.Name);
        Assert.Equal(3, stored.Version);
        Assert.Equal("alpha", stored.InitialNode.Name);
        Assert.Equal(typeof(NodeFake), stored.GetNode("zeta").NodeType);
        Assert.Equal(typeof(NestedNode), stored.GetNode("alpha").NodeType);
        Assert.Equal(typeof(NodeFake), stored.GetNode("Mid").NodeType);
        Assert.True(stored.HasNode("Mid"));
        Assert.True(stored.HasLink("zeta", "ok"));
        Assert.True(stored.HasLink("alpha", "ok"));
    }

    [Fact]
    public async Task AddAsync_ThenGetAsync_WhenDefinitionHasOutput_ReturnsSameOutputPaths()
    {
        var nodes = NodeDefinitionList.Create();
        nodes.Add("start", NodeDefinition.Create<NodeFake>("start"));
        FlowOutputPath[] output =
        [
            new([CommonNamedKey.Create("order")]),
            new([CommonNamedKey.Create("order"), CommonNamedKey.Create("buyer", "sub")])
        ];
        var repository = CreateRepository();

        await repository.AddAsync(FlowDefinition.Create("order", 1, "start", nodes, NodeLinkList.Create(), output));
        var result = await repository.GetAsync("order", 1);

        var stored = Assert.IsAssignableFrom<IFlowDefinition>(result.Value);
        Assert.Equal(output, stored.OutputPaths);
    }

    [Fact]
    public async Task GetAsync_WhenFileHasNoOutput_ReturnsEmptyOutputPaths()
    {
        WriteFile("order", "1.json", ValidJson("order", 1));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.Empty(Assert.IsAssignableFrom<IFlowDefinition>(result.Value).OutputPaths);
    }

    [Fact]
    public async Task GetAsync_WhenFileHasOutputWrittenByHand_ReturnsItWithDefaultScope()
    {
        WriteFile("order", "1.json", ValidJson("order", 1).Replace(
            "\"links\": []",
            "\"links\": [], \"output\": [ { \"fields\": [ { \"name\": \"order\", \"scope\": \"default\" }, { \"name\": \"buyer\" } ] } ]"));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        var path = Assert.Single(Assert.IsAssignableFrom<IFlowDefinition>(result.Value).OutputPaths);
        Assert.Equal("order.buyer", path.Key);
    }

    [Theory]
    [InlineData("[ { \"fields\": [ { \"name\": \"a.b\" } ] } ]")]
    [InlineData("[ { \"fields\": [ { \"name\": \"\" } ] } ]")]
    [InlineData("[ { \"fields\": [ { \"name\": \"a\" } ] }, { \"fields\": [ { \"name\": \"a\" } ] } ]")]
    [InlineData("[ { \"fields\": [] } ]")]
    public async Task GetAsync_WhenFileHasInvalidOutput_ReturnsFailureWithInvalidFlowDefinitionSchemaException(string output)
    {
        WriteFile("order", "1.json", ValidJson("order", 1).Replace("\"links\": []", "\"links\": [], \"output\": " + output));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.True(result.IsFailure);
        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
    }

    [Fact]
    public async Task AddAsync_WritesModelWithNodesAndLinksSortedByKey()
    {
        var repository = CreateRepository();

        await repository.AddAsync(BuildMixed());

        var json = await File.ReadAllTextAsync(Path.Combine(KeyFolder("order"), "3.json"));
        var model = JsonSerializer.Deserialize<FlowDefinitionModel>(
            json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        model = Assert.IsType<FlowDefinitionModel>(model);
        Assert.Equal(new[] { "Mid", "alpha", "zeta" }, model.Nodes.Select(n => n.Key));
        Assert.Equal(new[] { "alpha", "zeta" }, model.Links.Select(l => l.FromNodeKey));
    }

    [Fact]
    public async Task AddAsync_WhenVersionExists_KeyFolderHoldsOnlyFirstFileAndNoTemp()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1, "first"));
        var firstContent = await File.ReadAllTextAsync(Path.Combine(KeyFolder("order"), "1.json"));

        var result = await repository.AddAsync(Build("order", 1, "second"));

        Assert.IsType<DefinitionAlreadyExistsException>(result.Exception);
        Assert.Equal(new[] { "1.json" }, FileNames(KeyFolder("order")));
        Assert.Equal(firstContent, await File.ReadAllTextAsync(Path.Combine(KeyFolder("order"), "1.json")));
    }

    [Fact]
    public async Task AddAsync_WhenConcurrentAdds_FolderHoldsOnlyWinnerFileAndNoTemp()
    {
        const int callers = 16;
        var repository = CreateRepository();
        using var barrier = new Barrier(callers);

        var tasks = Enumerable.Range(0, callers)
            .Select(i =>
            {
                var definition = Build("order", 1, $"start-{i}");

                // Dedicated threads: the barrier needs every caller running at the same time.
                return Task.Factory.StartNew(
                    () =>
                    {
                        barrier.SignalAndWait();
                        return (Index: i, Result: repository.AddAsync(definition).GetAwaiter().GetResult());
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            })
            .ToArray();

        var results = await Task.WhenAll(tasks);

        var winner = Assert.Single(results, r => r.Result.IsSuccess);
        Assert.Equal(new[] { "1.json" }, FileNames(KeyFolder("order")));
        var stored = await repository.GetAsync("order", 1);
        var storedDefinition = Assert.IsAssignableFrom<IFlowDefinition>(stored.Value);
        Assert.Equal($"start-{winner.Index}", storedDefinition.InitialNode.Name);
    }

    [Theory]
    [MemberData(nameof(UnsafeKeys))]
    public async Task AddAsync_WhenKeyIsUnsafe_CreatesNoFolderOrFile(string key)
    {
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build(key, 1));

        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenKeyEscapesTheDirectory_CreatesNothingOutsideIt()
    {
        var root = Path.Combine(_directory, "root");
        var escaped = Path.GetFullPath(Path.Combine(root, "..", "x"));
        var repository = new FileFlowDefinitionRepository(root);

        var result = await repository.AddAsync(Build("../x", 1));

        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
        Assert.False(Directory.Exists(root));
        Assert.False(Directory.Exists(escaped));
        Assert.False(File.Exists(escaped));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task AddAsync_WhenVersionIsZeroOrLess_CreatesNoFolderOrFile(int version)
    {
        var repository = CreateRepository();
        var nodes = NodeDefinitionList.Create();
        nodes.Add("start", NodeDefinition.Create<NodeFake>("start"));
        var definition = FlowDefinition.Create("order", version, "start", nodes, NodeLinkList.Create());

        var result = await repository.AddAsync(definition);

        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenDirectoryMissing_CreatesItAndStores()
    {
        var repository = CreateRepository();
        Assert.False(Directory.Exists(_directory));

        var result = await repository.AddAsync(Build("Order", 1));

        Assert.True(result.IsSuccess);
        Assert.True(File.Exists(Path.Combine(KeyFolder("order"), "1.json")));
    }

    [Fact]
    public async Task AddAsync_WhenDefinitionFailsValidation_FailsWithInvalidSchemaAndCreatesNoFolder()
    {
        var inner = new InvalidOperationException("rejected");
        var validator = new Mock<IFlowDefinitionValidator>();
        validator.Setup(v => v.Validate(It.IsAny<FlowDefinitionModel>())).Returns(Result.Failure("rejected", inner));
        var repository = new FileFlowDefinitionRepository(_directory, validator.Object);

        var result = await repository.AddAsync(Build("order", 1));

        var exception = Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
        Assert.Same(inner, exception.InnerException);
        Assert.Contains("order", result.ErrorMessage);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenNodesShareANameInDifferentScopes_StoresThemAndTheyReadBack()
    {
        var nodes = NodeDefinitionList.Create();
        var first = CommonNamedKey.Create("start", "a");
        var second = CommonNamedKey.Create("start", "b");
        nodes.Add(first, NodeDefinition.Create<NodeFake>(first));
        nodes.Add(second, NodeDefinition.Create<NodeFake>(second));
        var repository = CreateRepository();

        var added = await repository.AddAsync(FlowDefinition.Create("order", 1, first, nodes, NodeLinkList.Create()));
        var read = await repository.GetAsync("order", 1);

        Assert.True(added.IsSuccess);
        Assert.True(read.IsSuccess);
        var definition = Assert.IsAssignableFrom<IFlowDefinition>(read.Value);
        Assert.Equal("a.start", definition.InitialNode.Name);
        Assert.Equal(typeof(NodeFake), definition.GetNode("b.start").NodeType);
    }

    [Theory]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"Start\",\"nodes\":[{\"key\":\"start\",\"nodeType\":\"NODE\"}],\"links\":[]}")]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"start\",\"nodes\":[{\"key\":\"start\",\"nodeType\":\"NODE\"}],\"links\":[{\"fromNodeKey\":\"Start\",\"toNodeKey\":\"start\",\"code\":\"ok\"}]}")]
    [InlineData("{\"key\":\"order\",\"version\":1,\"initialNode\":\"start\",\"nodes\":[{\"key\":\"start\",\"nodeType\":\"NODE\"}],\"links\":[{\"fromNodeKey\":\"start\",\"toNodeKey\":\"START\",\"code\":\"ok\"}]}")]
    public async Task GetAsync_WhenReferenceDiffersFromNodeKeyOnlyByCase_FailsWithInvalidSchema(string template)
    {
        WriteFile("order", "1.json", template.Replace("NODE", typeof(NodeFake).AssemblyQualifiedName));
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", 1);

        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
    }

    [Fact]
    public async Task AddAsync_WhenScopedKeyCollidesWithDottedName_FailsWithInvalidSchemaAndCreatesNoFolder()
    {
        var nodes = NodeDefinitionList.Create();
        var scoped = CommonNamedKey.Create("start", "a");
        var dotted = CommonNamedKey.Create("a.start");
        nodes.Add(scoped, NodeDefinition.Create<NodeFake>(scoped));
        nodes.Add(dotted, NodeDefinition.Create<NodeFake>(dotted));
        var repository = CreateRepository();

        var result = await repository.AddAsync(FlowDefinition.Create("order", 1, scoped, nodes, NodeLinkList.Create()));

        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
        Assert.Contains("a.start", result.ErrorMessage);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenScopedLinkCollidesWithDottedLink_FailsWithInvalidSchemaAndCreatesNoFolder()
    {
        var scoped = CommonNamedKey.Create("start", "a");
        var dotted = CommonNamedKey.Create("a");
        var end = CommonNamedKey.Create("end");
        var nodes = NodeDefinitionList.Create();
        foreach (var node in new[] { scoped, dotted, end })
        {
            nodes.Add(node, NodeDefinition.Create<NodeFake>(node));
        }

        var links = NodeLinkList.Create();
        var first = NodeLink.Create(scoped, end, "ok");
        var second = NodeLink.Create(dotted, end, "start.ok");
        links.Add(first.Key, first);
        links.Add(second.Key, second);
        var repository = CreateRepository();

        var result = await repository.AddAsync(FlowDefinition.Create("order", 1, scoped, nodes, links));

        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
        Assert.Contains("a.start.ok", result.ErrorMessage);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenDefinitionIsNotCore_FailsWithNotSupportedException()
    {
        var repository = CreateRepository();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.SetupGet(d => d.Key).Returns("mock-flow");
        definition.SetupGet(d => d.Version).Returns(1);

        var result = await repository.AddAsync(definition.Object);

        Assert.IsType<NotSupportedException>(result.Exception);
        Assert.Contains("Core", result.ErrorMessage);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenTokenAlreadyCancelled_CreatesNoFolderOrFile()
    {
        var repository = CreateRepository();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repository.AddAsync(Build("order", 1), cts.Token));

        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task AddAsync_WhenKeyFolderIsAFile_FailsWithIOException()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "order"), "not a folder");
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build("order", 1));

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<IOException>(result.Exception);
        Assert.IsNotType<DefinitionAlreadyExistsException>(result.Exception);
    }

    [Fact]
    public async Task AddAsync_WhenVersionPathIsADirectory_FailsWithIOFailureAndLeavesNoTemp()
    {
        Directory.CreateDirectory(Path.Combine(KeyFolder("order"), "1.json"));
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build("order", 1));

        Assert.True(result.IsFailure);
        Assert.True(result.Exception is IOException or UnauthorizedAccessException);
        Assert.IsNotType<DefinitionAlreadyExistsException>(result.Exception);
        Assert.Equal(new[] { "1.json" }, FileNames(KeyFolder("order")));
    }

    [Fact]
    public async Task AddAsync_WhenLockFileExists_FailsWithIOExceptionAndLeavesNoVersionFileOrTemp()
    {
        // AC-025: a stale lock left by a crash.
        var lockPath = WriteFile("order", ".1.lock", string.Empty);
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build("order", 1));

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<IOException>(result.Exception);
        Assert.Contains(lockPath, result.ErrorMessage ?? string.Empty);
        Assert.Contains("order", result.ErrorMessage ?? string.Empty);
        Assert.Equal(new[] { ".1.lock" }, FileNames(KeyFolder("order")));
    }

    #endregion
}
