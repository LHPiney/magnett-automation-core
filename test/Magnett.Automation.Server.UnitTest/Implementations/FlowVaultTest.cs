using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Implementations;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.UnitTest.Fakes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultTest
{
    private static readonly Guid InstanceId = Guid.Parse("2f6c0000-0000-0000-0000-000000000001");

    private readonly VaultHarness _harness = new();

    private FlowVault Vault => _harness.Vault;

    private static FlowSnapshot CreateSnapshot(FlowState state, CommonNamedKey? currentNode)
    {
        return new FlowSnapshot(
            InstanceId,
            state,
            currentNode?.Name,
            VaultHarness.DefinitionKey,
            VaultHarness.DefinitionVersion,
            Guid.Parse("7c200000-0000-0000-0000-000000000002"),
            new DateTime(2026, 11, 28, 9, 50, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc),
            new List<SnapshotNode>
            {
                new(null, "buyer", SnapshotType.ForValue(typeof(string)), null, null, null, "Ana"),
            });
    }

    private static FlowInstance InstanceWithoutNode(Guid id, Context context, long revision)
    {
        var flow = new Mock<IFlow>();
        flow.SetupGet(x => x.Id).Returns(id);
        flow.SetupGet(x => x.Context).Returns(context);
        flow.SetupGet(x => x.CurrentNodeKey).Returns((CommonNamedKey?)null);
        return new FlowInstance(flow.Object, revision);
    }

    // Construction

    [Fact]
    public void Constructor_WhenKeyProviderNull_ThrowsArgumentNullException()
    {
        // Act
        void Act() => _ = new FlowVault(
            _harness.DefinitionRepository.Object, InMemoryFlowRepository.Create(), null!, _harness.Bus.Object, NullLogger<FlowVault>.Instance);

        // Assert
        Assert.Throws<ArgumentNullException>(Act);
    }

    [Fact]
    public void Constructor_WhenRepositoryNull_ThrowsArgumentNullException()
    {
        // Act
        void Act() => _ = new FlowVault(
            _harness.DefinitionRepository.Object, null!, _harness.Keys, _harness.Bus.Object, NullLogger<FlowVault>.Instance);

        // Assert
        Assert.Throws<ArgumentNullException>(Act);
    }

    // Create

    [Fact]
    public async Task CreateInstanceAsync_WhenSuccessful_StoresRunningRecordAtRevisionOneWithCreationTransition()
    {
        // Act
        var instance = await _harness.CreateAsync("Ana");

        // Assert
        var stored = await _harness.StoredAsync(instance.Flow.Id);
        Assert.Equal(1, instance.Revision);
        Assert.Equal(FlowState.Running, stored.State);
        Assert.Equal(VaultHarness.DefinitionKey, stored.DefinitionKey);
        Assert.Equal(VaultHarness.DefinitionVersion, stored.DefinitionVersion);
        Assert.Equal(1, stored.Revision);
        var transition = Assert.Single(await _harness.TransitionsAsync(instance.Flow.Id));
        Assert.Null(transition.PreviousState);
        Assert.Equal(FlowState.Running, transition.NewState);
        Assert.Equal(1, transition.Revision);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenContextHoldsGenericField_FailsWritesNothingAndEmitsCreationFailedEvent()
    {
        // Arrange
        var context = _harness.NewContext();
        await context.StoreAsync(ContextField<List<string>>.WithName("items"), new List<string> { "a" });

        // Act
        var result = await Vault.CreateInstanceAsync(VaultHarness.DefinitionKey, context, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.AddAsync), _harness.Repository.Calls);
        Assert.IsType<FlowInstanceCreationFailedEvent>(Assert.Single(Vault.LocalEvents));
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenBuiltWithLogger_RunnerLogsThroughThatLogger()
    {
        // Arrange
        var logger = new Mock<ILogger<FlowVault>>();
        logger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var vault = new FlowVault(
            _harness.DefinitionRepository.Object, _harness.Repository, _harness.Keys, _harness.Bus.Object, logger.Object, _harness.Time);

        // Act
        await vault.CreateInstanceAsync(VaultHarness.DefinitionKey, _harness.NewContext(), CancellationToken.None);

        // Assert
        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    // Restore

    [Fact]
    public async Task RestoreInstanceAsync_WhenSnapshotValid_KeepsIdAndContextValues()
    {
        // Act
        var result = await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, VaultHarness.StartKey), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(InstanceId, VaultHarness.Success(result).Flow.Id);
        Assert.Equal(1, VaultHarness.Success(result).Revision);
        Assert.Equal("Ana", VaultHarness.Success(result).Flow.Context.Value(VaultHarness.Buyer));
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenSuccessful_SendsNoVaultEventAndStoresSnapshotAsGiven()
    {
        // Arrange
        var snapshot = CreateSnapshot(FlowState.Paused, VaultHarness.SecondKey);

        // Act
        await Vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        // Assert
        Assert.Empty(Vault.LocalEvents);
        var stored = await Vault.GetSnapshotAsync(InstanceId, CancellationToken.None);
        Assert.Equal(snapshot.GeneratedAt, VaultHarness.Success(stored).GeneratedAt);
        var transition = Assert.Single(await _harness.TransitionsAsync(InstanceId));
        Assert.Null(transition.PreviousState);
        Assert.Equal(FlowState.Paused, transition.NewState);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenRun_ExecutesSnapshotCurrentNodeFirst()
    {
        // Arrange
        var definition = VaultHarness.NewDefinition();
        _harness.Definition = definition;

        // Act
        var result = await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, VaultHarness.SecondKey), CancellationToken.None);
        await VaultHarness.Success(result).Flow.Run();

        // Assert
        definition.Verify(x => x.GetNode(VaultHarness.SecondKey), Times.AtLeastOnce);
        definition.Verify(x => x.GetNode(VaultHarness.StartKey), Times.Never);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenNodeKeyMissingFromDefinition_ReturnsFailure()
    {
        // Arrange
        var snapshot = CreateSnapshot(FlowState.Running, CommonNamedKey.Create("Missing"));

        // Act
        var result = await Vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
    }

    public static IEnumerable<object[]> EndStates()
    {
        yield return new object[] { FlowState.Completed };
        yield return new object[] { FlowState.Failed };
    }

    [Theory]
    [MemberData(nameof(EndStates))]
    public async Task RestoreInstanceAsync_WhenStateCompletedOrFailed_ReturnsFailure(FlowState state)
    {
        // Act
        var result = await Vault.RestoreInstanceAsync(CreateSnapshot(state, VaultHarness.StartKey), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenStatePaused_StoresPausedAndRunsPendingNodeFirst()
    {
        // Arrange
        var definition = VaultHarness.NewDefinition();
        _harness.Definition = definition;

        // Act
        var result = await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Paused, VaultHarness.SecondKey), CancellationToken.None);
        var stored = await _harness.StoredAsync(InstanceId);
        await VaultHarness.Success(result).Flow.Run();

        // Assert
        Assert.Equal(FlowState.Paused, stored.State);
        definition.Verify(x => x.GetNode(VaultHarness.SecondKey), Times.AtLeastOnce);
        definition.Verify(x => x.GetNode(VaultHarness.StartKey), Times.Never);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenCurrentNodeEmpty_ReturnsFailure()
    {
        // Arrange
        var snapshot = CreateSnapshot(FlowState.Running, null) with { CurrentNode = string.Empty };

        // Act
        var result = await Vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenIdAlreadyStored_FailsWithConflictAndKeepsStoredRecord()
    {
        // AC-004
        // Arrange
        await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, VaultHarness.StartKey), CancellationToken.None);
        var before = await _harness.StoredAsync(InstanceId);

        // Act
        var second = await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Paused, VaultHarness.StartKey), CancellationToken.None);

        // Assert
        Assert.True(second.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(second.Exception);
        var after = await _harness.StoredAsync(InstanceId);
        Assert.Equal(FlowState.Running, after.State);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.Payload, after.Payload);
        Assert.Single(await _harness.TransitionsAsync(InstanceId));
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenStorageFails_ReturnsFailureAndEmitsFlowInstanceSaveFailedEvent()
    {
        // Arrange
        _harness.Repository.AddFailure = "storage down";

        // Act
        var result = await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, VaultHarness.StartKey), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Contains(Vault.LocalEvents, e => e is FlowInstanceSaveFailedEvent);
    }

    // Get and snapshot

    [Fact]
    public async Task GetInstanceAsync_WhenCalledTwice_ReturnsNewFlowEachTime()
    {
        // Arrange
        var created = await _harness.CreateAsync("Ana");

        // Act
        var first = await Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);
        var second = await Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.NotSame(VaultHarness.Success(first).Flow, VaultHarness.Success(second).Flow);
        Assert.Equal(created.Flow.Id, VaultHarness.Success(first).Flow.Id);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenStoredPausedAtNode_RunsThatNodeFirst()
    {
        // AC-012
        // Arrange
        await Vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Paused, VaultHarness.SecondKey), CancellationToken.None);
        var definition = VaultHarness.NewDefinition();
        _harness.Definition = definition;

        // Act
        var result = await Vault.GetInstanceAsync(InstanceId, CancellationToken.None);
        var pendingNode = VaultHarness.Success(result).Flow.CurrentNodeKey;
        await VaultHarness.Success(result).Flow.Run();

        // Assert
        Assert.Equal(VaultHarness.SecondKey, pendingNode);
        definition.Verify(x => x.GetNode(VaultHarness.SecondKey), Times.AtLeastOnce);
        definition.Verify(x => x.GetNode(VaultHarness.StartKey), Times.Never);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenCompleted_FailsWithoutExceptionNamingState()
    {
        // AC-013
        // Arrange
        var instance = await _harness.CreateInStateAsync(FlowState.Completed);

        // Act
        var result = await Vault.GetInstanceAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Null(result.Exception);
        Assert.Contains("Completed", result.ErrorMessage);
    }

    [Fact]
    public async Task GetSnapshotAsync_WhenCompleted_ReturnsContextValuesAndNullCurrentNode()
    {
        // AC-013
        // Arrange
        var instance = await _harness.SavedAsync(await _harness.CreateAsync("Ana"), FlowState.Completed);

        // Act
        var result = await Vault.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Null(VaultHarness.Success(result).CurrentNode);
        Assert.Equal(FlowState.Completed, VaultHarness.Success(result).State);
        Assert.Contains(VaultHarness.Success(result).Nodes, node => node.Name == "buyer" && Equals(node.Value, "Ana"));
    }

    [Fact]
    public async Task GetSnapshotAsync_WhenSuccessful_SendsNoEvent()
    {
        // Arrange
        var instance = await _harness.CreateAsync();
        var eventsBefore = Vault.LocalEvents.Count;

        // Act
        await Vault.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.Equal(eventsBefore, Vault.LocalEvents.Count);
    }

    [Theory]
    [InlineData("GetInstance")]
    [InlineData("GetSnapshot")]
    [InlineData("Save")]
    [InlineData("Purge")]
    public async Task Operation_WhenIdNotStored_FailsWithFlowInstanceNotFoundException(string operation)
    {
        // AC-005
        // Arrange
        var flow = InstanceWithoutNode(InstanceId, _harness.NewContext(), 1);

        // Act
        var result = operation switch
        {
            "GetInstance" => Outcome(await Vault.GetInstanceAsync(InstanceId, CancellationToken.None)),
            "GetSnapshot" => Outcome(await Vault.GetSnapshotAsync(InstanceId, CancellationToken.None)),
            "Save" => Outcome(await Vault.SaveInstanceAsync(flow, FlowState.Paused, CancellationToken.None)),
            _ => Outcome(await Vault.PurgeInstanceAsync(InstanceId, CancellationToken.None)),
        };

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceNotFoundException>(result.Exception);
    }

    private static (bool IsFailure, Exception? Exception) Outcome<T>(Result<T> result) => (result.IsFailure, result.Exception);

    private static (bool IsFailure, Exception? Exception) Outcome(Result result) => (result.IsFailure, result.Exception);

    // List and clock

    [Fact]
    public async Task ListInstancesAsync_WithFixedClock_ShowsClockCreationUpdateAndPurgeTimes()
    {
        // AC-014
        // Arrange
        var created = _harness.Time.Now.UtcDateTime;
        var instance = await _harness.CreateAsync();
        _harness.Time.Advance(TimeSpan.FromMinutes(5));
        var updated = _harness.Time.Now.UtcDateTime;
        await _harness.SavedAsync(instance, FlowState.Completed);
        var savedSummary = Assert.Single(VaultHarness.Success(
            await Vault.ListInstancesAsync(FlowState.Completed, new FlowInstancePageRequest(10), CancellationToken.None)).Summaries);
        _harness.Time.Advance(TimeSpan.FromMinutes(5));
        var purged = _harness.Time.Now.UtcDateTime;

        // Act
        var purgeResult = await Vault.PurgeInstanceAsync(instance.Flow.Id, CancellationToken.None);
        var list = await Vault.ListInstancesAsync(FlowState.Completed, new FlowInstancePageRequest(10), CancellationToken.None);

        // Assert
        Assert.True(purgeResult.IsSuccess);
        var summary = Assert.Single(VaultHarness.Success(list).Summaries);
        Assert.Equal(created, summary.CreatedAt);
        Assert.Equal(purged, summary.UpdatedAt);
        Assert.Equal(purged, summary.PurgedAt);
        Assert.Equal(updated, savedSummary.UpdatedAt);
        Assert.NotEqual(updated, summary.UpdatedAt);
    }

    [Fact]
    public async Task ListInstancesAsync_WhenClockHasSubMicrosecondTicks_StoresWholeMicroseconds()
    {
        // Arrange
        _harness.Time.Advance(TimeSpan.FromTicks(7));

        // Act
        var instance = await _harness.CreateAsync();

        // Assert
        var stored = await _harness.StoredAsync(instance.Flow.Id);
        Assert.Equal(0, stored.CreatedAt.Ticks % 10);
        Assert.Equal(0, stored.UpdatedAt.Ticks % 10);
    }

    [Fact]
    public async Task GetSnapshotAsync_WithFixedClock_GeneratedAtAndTransitionsUseClock()
    {
        // AC-014
        // Arrange
        var first = _harness.Time.Now.UtcDateTime;
        var instance = await _harness.CreateAsync();
        _harness.Time.Advance(TimeSpan.FromMinutes(3));
        var second = _harness.Time.Now.UtcDateTime;
        await _harness.SavedAsync(instance, FlowState.Paused);

        // Act
        var snapshot = await Vault.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.Equal(second, VaultHarness.Success(snapshot).GeneratedAt);
        var transitions = await _harness.TransitionsAsync(instance.Flow.Id);
        Assert.Equal(new[] { first, second }, transitions.Select(t => t.ChangedAt).ToArray());
    }

    [Fact]
    public async Task GetInstanceAsync_WhenRepositoryIsSerializingFake_ReturnsSavedIdContextAndNode()
    {
        // AC-003
        // Arrange
        var harness = new VaultHarness(new SerializingFlowInstanceRepository());
        var created = await harness.CreateAsync("Ana");
        await harness.SavedAsync(created, FlowState.Paused);

        // Act
        var result = await harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(created.Flow.Id, VaultHarness.Success(result).Flow.Id);
        Assert.Equal("Ana", VaultHarness.Success(result).Flow.Context.Value(VaultHarness.Buyer));
        Assert.Equal(VaultHarness.StartKey, VaultHarness.Success(result).Flow.CurrentNodeKey);
    }

    [Fact]
    public async Task ListInstancesAsync_WhenSavedPausedOnSerializingFake_ReturnsSummaryAtRevisionTwo()
    {
        // AC-003
        // Arrange
        var harness = new VaultHarness(new SerializingFlowInstanceRepository());
        var created = await harness.CreateAsync();
        await harness.SavedAsync(created, FlowState.Paused);

        // Act
        var result = await harness.Vault.ListInstancesAsync(FlowState.Paused, new FlowInstancePageRequest(10), CancellationToken.None);

        // Assert
        var summary = Assert.Single(VaultHarness.Success(result).Summaries);
        Assert.Equal(created.Flow.Id, summary.InstanceId);
        Assert.Equal(2, summary.Revision);
    }

    // Save

    [Fact]
    public async Task SaveInstanceAsync_WhenInstanceNull_ReturnsFailure()
    {
        // Act
        var result = await Vault.SaveInstanceAsync(null!, FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenPausedAfterRunningNode_StoresPausedAndReturnsNextRevision()
    {
        // Arrange
        var created = await _harness.CreateAsync();

        // Act
        var result = await Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Same(created.Flow, VaultHarness.Success(result).Flow);
        Assert.Equal(2, VaultHarness.Success(result).Revision);
        Assert.Equal(FlowState.Paused, (await _harness.StoredAsync(created.Flow.Id)).State);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStoredCompletedAndPaused_ReturnsFailureAndKeepsState()
    {
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);

        // Act
        var result = await Vault.SaveInstanceAsync(completed, FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        var stored = await _harness.StoredAsync(completed.Flow.Id);
        Assert.Equal(FlowState.Completed, stored.State);
        Assert.Equal(completed.Revision, stored.Revision);
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Failed")]
    public async Task SaveInstanceAsync_WhenOrchestratorReportsEnd_StoresFinishedStateWithoutNode(string stateName)
    {
        // Arrange
        var state = stateName == "Completed" ? FlowState.Completed : FlowState.Failed;
        var created = await _harness.CreateAsync();

        // Act
        var result = await Vault.SaveInstanceAsync(created, state, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(state, (await _harness.StoredAsync(created.Flow.Id)).State);
        var snapshot = await Vault.GetSnapshotAsync(created.Flow.Id, CancellationToken.None);
        Assert.Null(VaultHarness.Success(snapshot).CurrentNode);
    }

    public static IEnumerable<object[]> NotAllowedTransitions()
    {
        yield return new object[] { FlowState.Paused, FlowState.Completed };
        yield return new object[] { FlowState.Paused, FlowState.Failed };
        yield return new object[] { FlowState.Completed, FlowState.Running };
        yield return new object[] { FlowState.Failed, FlowState.Paused };
    }

    [Theory]
    [MemberData(nameof(NotAllowedTransitions))]
    public async Task SaveInstanceAsync_WhenTransitionNotAllowed_ReturnsFailure(FlowState stored, FlowState target)
    {
        // Arrange
        var instance = await _harness.CreateInStateAsync(stored);

        // Act
        var result = await Vault.SaveInstanceAsync(instance, target, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
    }

    public static IEnumerable<object[]> AllStatePairs()
    {
        var states = new[] { FlowState.Running, FlowState.Paused, FlowState.Completed, FlowState.Failed };
        var allowed = new HashSet<(string From, string To)>
        {
            (FlowState.Running.Name, FlowState.Running.Name),
            (FlowState.Paused.Name, FlowState.Paused.Name),
            (FlowState.Completed.Name, FlowState.Completed.Name),
            (FlowState.Failed.Name, FlowState.Failed.Name),
            (FlowState.Running.Name, FlowState.Paused.Name),
            (FlowState.Paused.Name, FlowState.Running.Name),
            (FlowState.Running.Name, FlowState.Completed.Name),
            (FlowState.Running.Name, FlowState.Failed.Name),
        };

        foreach (var stored in states)
        {
            foreach (var target in states)
            {
                yield return new object[] { stored, target, allowed.Contains((stored.Name, target.Name)) };
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllStatePairs))]
    public async Task SaveInstanceAsync_WhenAnyStatePair_SucceedsOnlyForAllowedMoves(
        FlowState stored, FlowState target, bool allowed)
    {
        // Arrange
        var instance = await _harness.CreateInStateAsync(stored);

        // Act
        var result = await Vault.SaveInstanceAsync(instance, target, CancellationToken.None);

        // Assert
        Assert.Equal(allowed, result.IsSuccess);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenPausedPausedRunning_StoresThreeTransitionsInRevisionOrder()
    {
        // AC-019
        // Arrange
        var created = await _harness.CreateAsync();

        // Act
        var paused = await _harness.SavedAsync(created, FlowState.Paused);
        var pausedAgain = await _harness.SavedAsync(paused, FlowState.Paused);
        var running = await _harness.SavedAsync(pausedAgain, FlowState.Running);

        // Assert
        Assert.Equal(4, running.Revision);
        var transitions = await _harness.TransitionsAsync(created.Flow.Id);
        Assert.Equal(
            new (FlowState?, FlowState, long)[]
            {
                (null, FlowState.Running, 1),
                (FlowState.Running, FlowState.Paused, 2),
                (FlowState.Paused, FlowState.Running, 4),
            },
            transitions.Select(t => (t.PreviousState, t.NewState, t.Revision)).ToArray());
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Paused")]
    public async Task SaveInstanceAsync_WhenRunningOrPausedWithNullCurrentNode_FailsAndKeepsRecord(string stateName)
    {
        // AC-016
        // Arrange
        var state = stateName == "Running" ? FlowState.Running : FlowState.Paused;
        var created = await _harness.CreateAsync();
        var before = await _harness.StoredAsync(created.Flow.Id);
        var withoutNode = InstanceWithoutNode(created.Flow.Id, created.Flow.Context, created.Revision);

        // Act
        var result = await Vault.SaveInstanceAsync(withoutNode, state, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        var after = await _harness.StoredAsync(created.Flow.Id);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.Payload, after.Payload);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.UpdateAsync), _harness.Repository.Calls);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenInstanceReadBeforeAnotherSave_FailsWithConflictAndKeepsFirstSave()
    {
        // AC-001b
        // Arrange
        var created = await _harness.CreateAsync();
        var firstCopy = VaultHarness.Success(await Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None));
        var secondCopy = VaultHarness.Success(await Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None));

        // Act
        var first = await Vault.SaveInstanceAsync(firstCopy, FlowState.Paused, CancellationToken.None);
        var second = await Vault.SaveInstanceAsync(secondCopy, FlowState.Completed, CancellationToken.None);

        // Assert
        Assert.True(first.IsSuccess);
        Assert.Equal(2, VaultHarness.Success(first).Revision);
        Assert.True(second.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(second.Exception);
        var stored = await _harness.StoredAsync(created.Flow.Id);
        Assert.Equal(FlowState.Paused, stored.State);
        Assert.Equal(2, stored.Revision);
        Assert.Equal(2, (await _harness.TransitionsAsync(created.Flow.Id)).Count);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStorageFails_ReturnsFailureAndEmitsFlowInstanceSaveFailedEvent()
    {
        // Arrange
        var created = await _harness.CreateAsync();
        _harness.Repository.UpdateFailure = "storage down";

        // Act
        var result = await Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Contains(Vault.LocalEvents, e => e is FlowInstanceSaveFailedEvent);
    }
}
