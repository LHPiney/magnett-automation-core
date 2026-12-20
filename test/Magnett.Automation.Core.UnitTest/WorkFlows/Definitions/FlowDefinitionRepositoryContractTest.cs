using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions;

/// <summary>
/// The behaviour every <see cref="IFlowDefinitionRepository"/> must have. A subclass supplies a
/// fresh, empty repository per test; this suite makes no assumption about where it stores.
/// </summary>
public abstract class FlowDefinitionRepositoryContractTest
{
    private const int ConcurrentCallers = 16;

    protected abstract IFlowDefinitionRepository CreateRepository();

    protected static IFlowDefinition Build(string key, int version, string initialNode = "start")
    {
        return FlowDefinitionBuilder
            .Create(key, version)
            .WithInitialNode<NodeFake>(initialNode)
            .Build()
            .BuildDefinition();
    }

    private static IFlowDefinition BuildWithVersion(string key, int version)
    {
        // The public builder rejects a version of zero or less, so go through the internal factory.
        var nodes = NodeDefinitionList.Create();
        nodes.Add("start", NodeDefinition.Create<NodeFake>("start"));

        return FlowDefinition.Create(key, version, "start", nodes, NodeLinkList.Create());
    }

    public static IEnumerable<object[]> UnsafeKeys()
    {
        foreach (var key in new[]
                 {
                     "../x", "a/b", "a\\b", ".x", "x.", "CON", "com1", "nul.txt",
                     "my flow", "ordén", new string('a', 101)
                 })
        {
            yield return new object[] { key };
        }
    }

    public static IEnumerable<object[]> SafeKeys()
    {
        foreach (var key in new[]
                 {
                     "a", "Order1", "a-b_c.d", "console", "com10", "nul-x", new string('a', 100),
                     Guid.NewGuid().ToString()
                 })
        {
            yield return new object[] { key };
        }
    }

    #region Add and immutability (AC-003, AC-004)

    [Fact]
    public async Task AddAsync_WhenKeyAndVersionExist_FailsWithDefinitionAlreadyExistsAndKeepsFirst()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1, "first"));

        var result = await repository.AddAsync(Build("order", 1, "second"));

        Assert.True(result.IsFailure);
        var exception = Assert.IsType<DefinitionAlreadyExistsException>(result.Exception);
        Assert.Equal("order", exception.Key);
        Assert.Equal(1, exception.Version);
        Assert.Contains("order", result.ErrorMessage);
        Assert.Contains("1", result.ErrorMessage);

        var stored = await repository.GetAsync("order", 1);
        Assert.True(stored.IsSuccess);
        Assert.Equal("first", stored.Value?.InitialNode.Name);
    }

    [Fact]
    public async Task AddAsync_WhenConcurrentAddsOfSameVersion_ExactlyOneSucceedsOthersAlreadyExist()
    {
        var repository = CreateRepository();
        using var barrier = new Barrier(ConcurrentCallers);

        var callers = Enumerable.Range(0, ConcurrentCallers)
            .Select(i =>
            {
                var definition = Build("order", 1, $"start-{i}");

                // Dedicated threads: the barrier needs every caller running at the same time.
                return Task.Factory.StartNew(
                    () =>
                    {
                        barrier.SignalAndWait();
                        return repository.AddAsync(definition).GetAwaiter().GetResult();
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            })
            .ToArray();

        var results = await Task.WhenAll(callers);

        Assert.Single(results, r => r.IsSuccess);
        var failures = results.Where(r => r.IsFailure).ToArray();
        Assert.Equal(ConcurrentCallers - 1, failures.Length);
        Assert.All(failures, f => Assert.IsType<DefinitionAlreadyExistsException>(f.Exception));

        var stored = await repository.GetAsync("order", 1);
        Assert.True(stored.IsSuccess);
        Assert.StartsWith("start-", stored.Value?.InitialNode.Name);
    }

    #endregion

    #region Versions (AC-005, AC-018)

    [Fact]
    public async Task AddAsync_WhenNewVersionAdded_LatestIsNewAndOldStillReadable()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1));

        var added = await repository.AddAsync(Build("order", 2));

        Assert.True(added.IsSuccess);
        Assert.Equal(2, (await repository.GetAsync("order")).Value?.Version);
        Assert.Equal(1, (await repository.GetAsync("order", 1)).Value?.Version);
    }

    [Fact]
    public async Task GetAsync_WhenVersionIsNull_ReturnsLatestVersion()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1));
        await repository.AddAsync(Build("order", 2));

        var result = await repository.GetAsync("order", null);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value?.Version);
    }

    [Fact]
    public async Task GetAsync_WhenVersionGiven_ReturnsThatVersion()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1, "one"));
        await repository.AddAsync(Build("order", 2, "two"));

        var result = await repository.GetAsync("order", 1);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value?.Version);
        Assert.Equal("one", result.Value?.InitialNode.Name);
    }

    [Fact]
    public async Task AddAsync_WhenVersionsNotContiguous_LatestIsHighest()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1));

        var added = await repository.AddAsync(Build("order", 3));

        Assert.True(added.IsSuccess);
        Assert.Equal(3, (await repository.GetAsync("order")).Value?.Version);
    }

    [Fact]
    public async Task AddAsync_WhenLowerVersionAddedAfterHigher_LatestStaysHighest()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 2));

        var added = await repository.AddAsync(Build("order", 1));

        Assert.True(added.IsSuccess);
        Assert.Equal(2, (await repository.GetAsync("order")).Value?.Version);
    }

    #endregion

    #region Key and version rule (AC-010)

    [Theory]
    [MemberData(nameof(UnsafeKeys))]
    public async Task AddAsync_WhenKeyIsUnsafe_ReturnsArgumentExceptionFailure(string key)
    {
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build(key, 1));

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
    }

    [Theory]
    [MemberData(nameof(UnsafeKeys))]
    public async Task GetAsync_WhenKeyIsUnsafe_ReturnsArgumentExceptionFailure(string key)
    {
        var repository = CreateRepository();

        var result = await repository.GetAsync(key);

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
    }

    [Fact]
    public async Task GetAsync_WhenKeyIsEmpty_ReturnsArgumentExceptionFailure()
    {
        var repository = CreateRepository();

        var result = await repository.GetAsync(string.Empty);

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task AddAsync_WhenVersionIsZeroOrLess_ReturnsArgumentExceptionFailure(int version)
    {
        var repository = CreateRepository();

        var result = await repository.AddAsync(BuildWithVersion("order", version));

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
        Assert.IsNotType<DefinitionNotFoundException>(result.Exception);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetAsync_WhenVersionIsZeroOrLess_ReturnsArgumentExceptionFailure(int version)
    {
        var repository = CreateRepository();

        var result = await repository.GetAsync("order", version);

        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
    }

    [Fact]
    public async Task AddAsync_WhenKeyIsGuidString_Succeeds()
    {
        var repository = CreateRepository();
        var key = Guid.NewGuid().ToString();

        var result = await repository.AddAsync(Build(key, 1));

        Assert.True(result.IsSuccess);
        Assert.Equal(key, (await repository.GetAsync(key)).Value?.Key.Name);
    }

    [Theory]
    [MemberData(nameof(SafeKeys))]
    public async Task AddAsync_WhenKeyIsSafe_Succeeds(string key)
    {
        var repository = CreateRepository();

        var result = await repository.AddAsync(Build(key, 1));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task GetAsync_WhenKeyIsNull_ThrowsArgumentNullException()
    {
        var repository = CreateRepository();

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetAsync(null!));
    }

    [Fact]
    public async Task AddAsync_WhenDefinitionIsNull_ThrowsArgumentNullException()
    {
        var repository = CreateRepository();

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AddAsync(null!));
    }

    #endregion

    #region Not found (AC-012)

    [Fact]
    public async Task GetAsync_WhenKeyNeverAdded_FailsWithNotFoundNamingLatestVersion()
    {
        var repository = CreateRepository();

        var result = await repository.GetAsync("order");

        Assert.True(result.IsFailure);
        var exception = Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.Equal("order", exception.Key);
        Assert.Null(exception.Version);
        Assert.Contains("order", result.ErrorMessage);
        Assert.Contains("latest version", result.ErrorMessage);
    }

    [Fact]
    public async Task GetAsync_WhenVersionMissing_FailsWithNotFoundNamingVersion()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("order", 1));

        var result = await repository.GetAsync("order", 5);

        Assert.True(result.IsFailure);
        var exception = Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.Equal("order", exception.Key);
        Assert.Equal(5, exception.Version);
        Assert.Contains("5", result.ErrorMessage);
    }

    #endregion

    #region Case-insensitive keys (AC-013)

    [Fact]
    public async Task GetAsync_WhenKeyDiffersOnlyInCase_ReturnsDefinition()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("Order", 1));

        var result = await repository.GetAsync("order");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value?.Version);
    }

    [Fact]
    public async Task AddAsync_WhenKeyDiffersOnlyInCase_FailsWithAlreadyExists()
    {
        var repository = CreateRepository();
        await repository.AddAsync(Build("Order", 1));

        var result = await repository.AddAsync(Build("order", 1));

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionAlreadyExistsException>(result.Exception);
    }

    #endregion

    #region Cancellation (AC-016)

    [Fact]
    public async Task AddAsync_WhenTokenAlreadyCancelled_ThrowsOperationCanceledException()
    {
        var repository = CreateRepository();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.AddAsync(Build("order", 1), source.Token));
    }

    [Fact]
    public async Task GetAsync_WhenTokenAlreadyCancelled_ThrowsOperationCanceledException()
    {
        var repository = CreateRepository();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetAsync("order", null, source.Token));
    }

    #endregion

    #region Builder round trip (AC-022)

    [Fact]
    public async Task AddAsync_WhenBuiltWithKeyAndVersion_GetReturnsSameKeyVersionAndStructure()
    {
        var repository = CreateRepository();
        var definition = FlowDefinitionBuilder
            .Create("order", 2)
            .WithInitialNode<NodeFake>("start")
            .OnExitCode("ok").GoTo("end")
            .Build()
            .WithNode<NodeFake>("end")
            .Build()
            .BuildDefinition();

        var added = await repository.AddAsync(definition);
        var result = await repository.GetAsync("order", 2);

        Assert.True(added.IsSuccess);
        Assert.True(result.IsSuccess);
        var stored = Assert.IsAssignableFrom<IFlowDefinition>(result.Value);
        Assert.Equal("order", stored.Key.Name);
        Assert.Equal(2, stored.Version);
        Assert.Equal("start", stored.InitialNode.Name);
        Assert.True(stored.HasNode("start"));
        Assert.True(stored.HasNode("end"));
        Assert.Equal(typeof(NodeFake), stored.GetNode("start").NodeType);
        Assert.True(stored.HasLink("start", "ok"));
        Assert.Equal("end", stored.GetLink("start", "ok").ToNodeKey.Name);
    }

    #endregion
}
