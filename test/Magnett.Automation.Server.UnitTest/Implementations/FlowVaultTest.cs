using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Implementations;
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
    private static readonly CommonNamedKey StartKey = CommonNamedKey.Create("Start");
    private static readonly CommonNamedKey SecondKey = CommonNamedKey.Create("Second");
    private static readonly Guid InstanceId = Guid.Parse("2f6c0000-0000-0000-0000-000000000001");

    private readonly Mock<IFlowDefinitionRegistry> _registry = new();
    private readonly IFlowRepository _repository = InMemoryFlowRepository.Create();
    private readonly IEventBus _eventBus;
    private readonly IFlowDefinition _definition;

    public FlowVaultTest()
    {
        _eventBus = EventBus.Create(NullLogger<EventBus>.Instance);
        _eventBus.Start();
        _definition = CreateDefinition();
        _registry
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(_definition));
    }

    private static IFlowDefinition CreateDefinition()
    {
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.Key).Returns(CommonNamedKey.Create("order-approval"));
        definition.SetupGet(x => x.Version).Returns(3);
        definition.SetupGet(x => x.InitialNode).Returns(StartKey);
        definition.Setup(x => x.HasNode(It.IsAny<CommonNamedKey>()))
            .Returns((CommonNamedKey key) => key == StartKey || key == SecondKey);
        definition.Setup(x => x.GetNode(StartKey)).Returns(NodeDefinition.Create<NodeFake>(StartKey));
        definition.Setup(x => x.GetNode(SecondKey)).Returns(NodeDefinition.Create<NodeFake>(SecondKey));
        return definition.Object;
    }

    private FlowVault CreateVault(ILogger<FlowVault>? logger = null)
    {
        return new FlowVault(_registry.Object, _repository, _eventBus, logger ?? NullLogger<FlowVault>.Instance);
    }

    private static FlowSnapshot CreateSnapshot(FlowState state, CommonNamedKey? currentNode)
    {
        return new FlowSnapshot(
            InstanceId,
            state,
            currentNode?.Name,
            "order-approval",
            3,
            Guid.Parse("7c200000-0000-0000-0000-000000000002"),
            new DateTime(2026, 11, 28, 9, 50, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc),
            new List<SnapshotNode>
            {
                new(null, "buyer", SnapshotType.ForValue(typeof(string)), null, null, null, "Ana"),
            });
    }

    private static IFlow MockFlow(Guid id)
    {
        var flow = new Mock<IFlow>();
        flow.SetupGet(x => x.Id).Returns(id);
        return flow.Object;
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenSnapshotValid_KeepsIdAndContextValues()
    {
        var vault = CreateVault();

        var result = await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(InstanceId, result.Value!.Id);
        Assert.Equal("Ana", result.Value.Context.Value(ContextField<string>.WithName("buyer")));
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenRun_ExecutesSnapshotCurrentNodeFirst()
    {
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.Key).Returns(CommonNamedKey.Create("order-approval"));
        definition.SetupGet(x => x.Version).Returns(3);
        definition.SetupGet(x => x.InitialNode).Returns(StartKey);
        definition.Setup(x => x.HasNode(It.IsAny<CommonNamedKey>())).Returns(true);
        definition.Setup(x => x.GetNode(StartKey)).Returns(NodeDefinition.Create<NodeFake>(StartKey));
        definition.Setup(x => x.GetNode(SecondKey)).Returns(NodeDefinition.Create<NodeFake>(SecondKey));
        _registry
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition.Object));
        var vault = CreateVault();

        var result = await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, SecondKey), CancellationToken.None);
        await result.Value!.Run();

        definition.Verify(x => x.GetNode(SecondKey), Times.AtLeastOnce);
        definition.Verify(x => x.GetNode(StartKey), Times.Never);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenNodeKeyMissingFromDefinition_ReturnsFailure()
    {
        var vault = CreateVault();
        var snapshot = CreateSnapshot(FlowState.Running, CommonNamedKey.Create("Missing"));

        var result = await vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    public static IEnumerable<object[]> EndStates()
    {
        yield return new object[] { FlowState.Completed };
        yield return new object[] { FlowState.Failed };
    }

    public static IEnumerable<object[]> NotAllowedTransitions()
    {
        yield return new object[] { FlowState.Paused, FlowState.Completed };
        yield return new object[] { FlowState.Paused, FlowState.Failed };
        yield return new object[] { FlowState.Completed, FlowState.Running };
        yield return new object[] { FlowState.Failed, FlowState.Paused };
    }

    [Theory]
    [MemberData(nameof(EndStates))]
    public async Task RestoreInstanceAsync_WhenStateCompletedOrFailed_ReturnsFailure(FlowState state)
    {
        var vault = CreateVault();

        var result = await vault.RestoreInstanceAsync(CreateSnapshot(state, StartKey), CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenStatePaused_StoresPausedAndRunsPendingNodeFirst()
    {
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.Key).Returns(CommonNamedKey.Create("order-approval"));
        definition.SetupGet(x => x.Version).Returns(3);
        definition.SetupGet(x => x.InitialNode).Returns(StartKey);
        definition.Setup(x => x.HasNode(It.IsAny<CommonNamedKey>())).Returns(true);
        definition.Setup(x => x.GetNode(StartKey)).Returns(NodeDefinition.Create<NodeFake>(StartKey));
        definition.Setup(x => x.GetNode(SecondKey)).Returns(NodeDefinition.Create<NodeFake>(SecondKey));
        _registry
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition.Object));
        var vault = CreateVault();

        var result = await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Paused, SecondKey), CancellationToken.None);
        var stored = await _repository.GetStateAsync(InstanceId, CancellationToken.None);
        await result.Value!.Run();

        Assert.Equal(FlowState.Paused, stored.Value);
        definition.Verify(x => x.GetNode(SecondKey), Times.AtLeastOnce);
        definition.Verify(x => x.GetNode(StartKey), Times.Never);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenPausedAfterRunningNode_StoresPaused()
    {
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(FlowState.Paused, (await _repository.GetStateAsync(InstanceId, CancellationToken.None)).Value);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStoredCompletedAndPaused_ReturnsFailureAndKeepsState()
    {
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await _repository.SaveAsync(flow, FlowState.Completed, CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(FlowState.Completed, (await _repository.GetStateAsync(InstanceId, CancellationToken.None)).Value);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenRunningAndFailed_StoresFailed()
    {
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, FlowState.Failed, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(FlowState.Failed, (await _repository.GetStateAsync(InstanceId, CancellationToken.None)).Value);
    }

    [Theory]
    [MemberData(nameof(NotAllowedTransitions))]
    public async Task SaveInstanceAsync_WhenTransitionNotAllowed_ReturnsFailure(FlowState stored, FlowState target)
    {
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await _repository.SaveAsync(flow, stored, CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, target, CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenOrchestratorReportsEnd_StoresCompletedOrFailed()
    {
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, FlowState.Completed, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(FlowState.Completed, (await _repository.GetStateAsync(InstanceId, CancellationToken.None)).Value);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStorageFails_ReturnsFailureAndEmitsFlowInstanceSaveFailedEvent()
    {
        var failingRepository = new Mock<IFlowRepository>();
        failingRepository
            .Setup(x => x.ExistsAsync(InstanceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        failingRepository
            .Setup(x => x.GetStateAsync(InstanceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<FlowState>.Success(FlowState.Running));
        failingRepository
            .Setup(x => x.SaveAsync(It.IsAny<IFlow>(), It.IsAny<FlowState>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("storage down"));
        var vault = new FlowVault(_registry.Object, failingRepository.Object, _eventBus, NullLogger<FlowVault>.Instance);
        var flow = MockFlow(InstanceId);

        var result = await vault.SaveInstanceAsync(flow, FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Contains(vault.LocalEvents, e => e is FlowInstanceSaveFailedEvent);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenBuiltWithLogger_RunnerLogsThroughThatLogger()
    {
        var logger = new Mock<ILogger<FlowVault>>();
        logger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var vault = CreateVault(logger.Object);
        var context = Context.Create(_eventBus);

        await vault.CreateInstanceAsync("order-approval", context, CancellationToken.None);

        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenCurrentNodeEmpty_ReturnsFailure()
    {
        var vault = CreateVault();
        var snapshot = CreateSnapshot(FlowState.Running, null) with { CurrentNode = string.Empty };

        var result = await vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenIdAlreadyStored_ReturnsFailureAndKeepsExistingState()
    {
        var vault = CreateVault();
        await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        var second = await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Paused, StartKey), CancellationToken.None);

        Assert.True(second.IsFailure);
        Assert.Equal(FlowState.Running, (await _repository.GetStateAsync(InstanceId, CancellationToken.None)).Value);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenStorageFails_ReturnsFailureAndEmitsFlowInstanceSaveFailedEvent()
    {
        var failingRepository = new Mock<IFlowRepository>();
        failingRepository
            .Setup(x => x.ExistsAsync(InstanceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));
        failingRepository
            .Setup(x => x.SaveAsync(It.IsAny<IFlow>(), It.IsAny<FlowState>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("storage down"));
        var vault = new FlowVault(_registry.Object, failingRepository.Object, _eventBus, NullLogger<FlowVault>.Instance);

        var result = await vault.RestoreInstanceAsync(CreateSnapshot(FlowState.Running, StartKey), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Contains(vault.LocalEvents, e => e is FlowInstanceSaveFailedEvent);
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
        var vault = CreateVault();
        var flow = MockFlow(InstanceId);
        await _repository.SaveAsync(flow, stored, CancellationToken.None);

        var result = await vault.SaveInstanceAsync(flow, target, CancellationToken.None);

        Assert.Equal(allowed, result.IsSuccess);
    }
}
