using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Implementations;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;
using Magnett.Automation.Server.UnitTest.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

/// <summary>
/// How the vault uses the definition repository: versions are immutable, an instance keeps the
/// version it was created on, and a missing version is a failure, not a fallback.
/// </summary>
public class FlowVaultDefinitionsTest
{
    private const string Key = "order";

    private readonly RecordingFlowDefinitionRepository _definitions = new();
    private readonly IFlowInstanceRepository _store = InMemoryFlowRepository.Create();
    private readonly FixedKeyProvider _keys = new();
    private readonly Mock<IEventBus> _bus = new();
    private readonly FlowVault _vault;

    public FlowVaultDefinitionsTest()
    {
        _vault = NewVault(_definitions);
    }

    private FlowVault NewVault(IFlowDefinitionRepository definitions)
    {
        return new FlowVault(
            definitions, _store, _keys, _bus.Object, NullLogger<FlowVault>.Instance, FixedTimeProvider.Default());
    }

    private static IFlowDefinition BuildDefinition(int version, string initialNode)
    {
        return FlowDefinitionBuilder
            .Create(Key, version)
            .WithInitialNode<NodeFake>(initialNode)
            .Build()
            .BuildDefinition();
    }

    private async Task<FlowInstance> CreateInstanceOnVersionOneAsync()
    {
        await _definitions.AddAsync(BuildDefinition(1, "start-v1"));
        var context = Context.Create(_bus.Object);

        return VaultHarness.Success(await _vault.CreateInstanceAsync(Key, context, CancellationToken.None));
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenDefinitionAddedAsVersionOne_ListAndSnapshotReportKeyAndVersionOne()
    {
        // AC-001
        var instance = await CreateInstanceOnVersionOneAsync();

        var list = await _vault.ListInstancesAsync(
            FlowState.Running, new FlowInstancePageRequest(10), CancellationToken.None);
        var snapshot = await _vault.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None);

        var summary = Assert.Single(VaultHarness.Success(list).Summaries);
        Assert.Equal(Key, summary.DefinitionKey);
        Assert.Equal(1, summary.DefinitionVersion);
        Assert.Equal(Key, VaultHarness.Success(snapshot).DefinitionKey);
        Assert.Equal(1, VaultHarness.Success(snapshot).DefinitionVersion);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenNewerVersionAddedAfterCreate_RunsVersionOneNodesAndSummaryReportsVersionOne()
    {
        // AC-002
        var instance = await CreateInstanceOnVersionOneAsync();
        await _definitions.AddAsync(BuildDefinition(2, "start-v2"));

        var loaded = await _vault.GetInstanceAsync(instance.Flow.Id, CancellationToken.None);
        var list = await _vault.ListInstancesAsync(
            FlowState.Running, new FlowInstancePageRequest(10), CancellationToken.None);

        Assert.Equal("start-v1", VaultHarness.Success(loaded).Flow.CurrentNodeKey?.Name);
        Assert.Contains("Get(order,1)", _definitions.Calls);
        Assert.Equal(1, Assert.Single(VaultHarness.Success(list).Summaries).DefinitionVersion);
    }

    [Fact]
    public async Task PublishDefinitionAsync_WhenKeyAndVersionExist_FailsWithAlreadyExistsAndSendsOnlyPublishFailedEvent()
    {
        // AC-006
        await _definitions.AddAsync(BuildDefinition(1, "start-v1"));

        var result = await _vault.PublishDefinitionAsync(BuildDefinition(1, "other"), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionAlreadyExistsException>(result.Exception);
        Assert.IsType<FlowDefinitionPublishFailedEvent>(Assert.Single(_vault.LocalEvents));
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenVersionNotInRepository_FailsWithNotFoundWritesNothingAndSendsNoEvent()
    {
        // AC-007
        var instance = await CreateInstanceOnVersionOneAsync();
        var snapshot = VaultHarness.Success(await _vault.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None))
            with { InstanceId = Guid.NewGuid(), DefinitionVersion = 7 };
        var vault = NewVault(_definitions);

        var result = await vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.Equal(result.Exception?.Message, result.ErrorMessage);
        Assert.Empty(vault.LocalEvents);
        Assert.True((await _store.GetAsync(snapshot.InstanceId, CancellationToken.None)).IsFailure);
    }

    [Fact]
    public async Task GetSnapshotAsync_WhenVersionNotInRepository_Succeeds()
    {
        // AC-008
        var instance = await CreateInstanceOnVersionOneAsync();
        var vaultWithoutDefinitions = NewVault(new RecordingFlowDefinitionRepository());

        var snapshot = await vaultWithoutDefinitions.GetSnapshotAsync(instance.Flow.Id, CancellationToken.None);

        Assert.Equal(1, VaultHarness.Success(snapshot).DefinitionVersion);
    }

    [Fact]
    public async Task Vault_WhenGivenCustomRepository_PublishCreateAndRestoreWorkThroughIt()
    {
        // AC-017
        var published = await _vault.PublishDefinitionAsync(BuildDefinition(1, "start-v1"), CancellationToken.None);
        var context = Context.Create(_bus.Object);
        var created = await _vault.CreateInstanceAsync(Key, context, CancellationToken.None);
        var snapshot = VaultHarness.Success(await _vault.GetSnapshotAsync(
                VaultHarness.Success(created).Flow.Id, CancellationToken.None))
            with { InstanceId = Guid.NewGuid() };

        var restored = await _vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        Assert.True(published.IsSuccess);
        Assert.True(restored.IsSuccess);
        Assert.Equal(snapshot.InstanceId, VaultHarness.Success(restored).Flow.Id);
        Assert.Contains("Add(order,1)", _definitions.Calls);
        Assert.Contains("Get(order,latest)", _definitions.Calls);
        Assert.Contains("Get(order,1)", _definitions.Calls);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenVersionNotInRepository_FailsWithNotFoundSendsNoEventAndKeepsRevision()
    {
        // AC-019
        var instance = await CreateInstanceOnVersionOneAsync();
        var vault = NewVault(new RecordingFlowDefinitionRepository());

        var result = await vault.GetInstanceAsync(instance.Flow.Id, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.Equal(result.Exception?.Message, result.ErrorMessage);
        Assert.Empty(vault.LocalEvents);
        var stored = VaultHarness.Success(await _store.GetAsync(instance.Flow.Id, CancellationToken.None));
        Assert.Equal(instance.Revision, stored.Revision);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenKeyHasNoDefinition_FailsWithNotFoundAndSendsCreationFailedEvent()
    {
        // AC-020
        var context = Context.Create(_bus.Object);

        var result = await _vault.CreateInstanceAsync("unknown", context, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<DefinitionNotFoundException>(result.Exception);
        Assert.IsType<FlowInstanceCreationFailedEvent>(Assert.Single(_vault.LocalEvents));
    }
}
