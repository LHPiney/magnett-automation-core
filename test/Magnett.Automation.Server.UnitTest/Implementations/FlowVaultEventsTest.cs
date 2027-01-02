using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Magnett.Automation.Core.StateMachines.Events;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Implementations;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;
using Magnett.Automation.Server.UnitTest.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultEventsTest
{
    private readonly IFlowDefinitionRepository _definitionRepository;
    private readonly IFlowInstanceRepository _repository;
    private readonly IEventBus _eventBus;

    public FlowVaultEventsTest()
    {
        var mockDefinitions = new Mock<IFlowDefinitionRepository>();
        _definitionRepository = mockDefinitions.Object;
        
        _repository = InMemoryFlowRepository.Create();
        _eventBus = EventBus.Create(NullLogger<EventBus>.Instance);
        _eventBus.Start();
    }

    private IFlowDefinition CreateTestDefinition(string key, int version)
    {
        var definition = FlowDefinitionBuilder.Create()
            .WithInitialNode<NodeFake>(CommonNamedKey.Create("Start"))
            .Build()
            .BuildDefinition();
        
        var mockDefinition = new Mock<IFlowDefinition>();
        mockDefinition.SetupGet(x => x.OutputPaths).Returns([]);
        var definitionKey = CommonNamedKey.Create(key);
        mockDefinition.SetupGet(x => x.Key).Returns(definitionKey);
        mockDefinition.SetupGet(x => x.Version).Returns(version);
        mockDefinition.SetupGet(x => x.InitialNode).Returns(definition.InitialNode);
        mockDefinition.Setup(x => x.HasNode(It.IsAny<CommonNamedKey>())).Returns(definition.HasNode);
        mockDefinition.Setup(x => x.GetNode(It.IsAny<CommonNamedKey>())).Returns((CommonNamedKey k) => definition.GetNode(k));
        mockDefinition.Setup(x => x.HasLink(It.IsAny<CommonNamedKey>(), It.IsAny<string>())).Returns(definition.HasLink);
        mockDefinition.Setup(x => x.GetLink(It.IsAny<CommonNamedKey>(), It.IsAny<string>())).Returns((CommonNamedKey k, string c) => definition.GetLink(k, c));
        return mockDefinition.Object;
    }

    private FlowVault CreateVault()
    {
        return new FlowVault(_definitionRepository, _repository, new FixedKeyProvider(), _eventBus, NullLogger<FlowVault>.Instance);
    }

    [Fact]
    public async Task PublishDefinitionAsync_WhenSuccessful_EmitsFlowDefinitionPublishedEvent()
    {
        var vault = CreateVault();
        var definition = CreateTestDefinition("test-flow", 1);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.AddAsync(definition, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var result = await vault.PublishDefinitionAsync(definition, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowDefinitionPublishedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal("test-flow", emittedEvent!.DefinitionKey);
        Assert.Equal(1, emittedEvent.Version);
    }

    [Fact]
    public async Task PublishDefinitionAsync_WhenFails_EmitsFlowDefinitionPublishFailedEvent()
    {
        var vault = CreateVault();
        var definition = CreateTestDefinition("test-flow", 1);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.AddAsync(definition, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("Registration failed"));

        var result = await vault.PublishDefinitionAsync(definition, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowDefinitionPublishFailedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal("test-flow", emittedEvent!.DefinitionKey);
        Assert.Equal(1, emittedEvent.Version);
        Assert.Equal("Registration failed", emittedEvent.ErrorMessage);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenSuccessful_EmitsFlowInstanceCreatedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var result = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowInstanceCreatedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(result.Value!.Flow.Id, emittedEvent!.FlowId);
        Assert.Equal(definitionKey, emittedEvent.DefinitionKey);
        Assert.Equal(1, emittedEvent.DefinitionVersion);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenFails_EmitsFlowInstanceCreationFailedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "non-existent";
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Failure("Definition not found"));

        var initialContext = Context.Create(_eventBus);
        var result = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowInstanceCreationFailedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(definitionKey, emittedEvent!.DefinitionKey);
        Assert.Equal("Definition not found", emittedEvent.ErrorMessage);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenSaveFails_EmitsFlowInstanceCreationFailedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var mockRepository = new Mock<IFlowInstanceRepository>();
        mockRepository.Setup(x => x.AddAsync(It.IsAny<FlowInstanceRecord>(), It.IsAny<FlowInstanceTransition>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("Save failed"));

        var vaultWithMockRepo = new FlowVault(_definitionRepository, mockRepository.Object, new FixedKeyProvider(), _eventBus, NullLogger<FlowVault>.Instance);

        var result = await vaultWithMockRepo.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Single(vaultWithMockRepo.LocalEvents);
        var emittedEvent = vaultWithMockRepo.LocalEvents.First() as FlowInstanceCreationFailedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(definitionKey, emittedEvent!.DefinitionKey);
        Assert.Equal("Save failed", emittedEvent.ErrorMessage);
    }

    [Fact]
    public async Task GetDefinitionAsync_WhenSuccessful_EmitsFlowDefinitionRetrievedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var result = await vault.GetDefinitionAsync(definitionKey, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowDefinitionRetrievedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(definitionKey, emittedEvent!.DefinitionKey);
        Assert.Null(emittedEvent.Version);
    }

    [Fact]
    public async Task GetDefinitionAsync_WhenSuccessfulWithVersion_EmitsFlowDefinitionRetrievedEventWithVersion()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var version = 2;
        var definition = CreateTestDefinition(definitionKey, version);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var result = await vault.GetDefinitionAsync(definitionKey, version, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(vault.LocalEvents);
        var emittedEvent = vault.LocalEvents.First() as FlowDefinitionRetrievedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(definitionKey, emittedEvent!.DefinitionKey);
        Assert.Equal(version, emittedEvent.Version);
    }

    [Fact]
    public async Task GetDefinitionAsync_WhenFails_DoesNotEmitFlowDefinitionRetrievedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "non-existent";
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Failure("Definition not found"));

        var result = await vault.GetDefinitionAsync(definitionKey, null, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Empty(vault.LocalEvents);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenSuccessful_EmitsFlowInstanceRetrievedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var createResult = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);
        Assert.True(createResult.IsSuccess);
        
        var initialEventCount = vault.LocalEvents.Count;

        var getResult = await vault.GetInstanceAsync(createResult.Value!.Flow.Id, CancellationToken.None);

        Assert.True(getResult.IsSuccess);
        Assert.Equal(initialEventCount + 1, vault.LocalEvents.Count);
        var emittedEvent = vault.LocalEvents.Skip(initialEventCount).First() as FlowInstanceRetrievedEvent;
        Assert.NotNull(emittedEvent);
        Assert.Equal(createResult.Value.Flow.Id, emittedEvent!.FlowId);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenFails_DoesNotEmitFlowInstanceRetrievedEvent()
    {
        var vault = CreateVault();
        var nonExistentId = Guid.NewGuid();
        
        var result = await vault.GetInstanceAsync(nonExistentId, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Empty(vault.LocalEvents);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenSuccessful_EmitsFlowInstanceSavedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var createResult = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);
        Assert.True(createResult.IsSuccess);
        
        var initialEventCount = vault.LocalEvents.Count;

        var saveResult = await vault.SaveInstanceAsync(createResult.Value!, FlowState.Running, CancellationToken.None);

        Assert.True(saveResult.IsSuccess);
        Assert.Equal(initialEventCount + 1, vault.LocalEvents.Count);
        
        var savedEvent = vault.LocalEvents.Skip(initialEventCount).First() as FlowInstanceSavedEvent;
        Assert.NotNull(savedEvent);
        Assert.Equal(createResult.Value!.Flow.Id, savedEvent!.FlowId);
        Assert.Equal("Running", savedEvent.State);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenSaveFails_EmitsFlowInstanceSaveFailedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var createResult = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);
        Assert.True(createResult.IsSuccess);
        
        var storedRecord = await _repository.GetAsync(createResult.Value!.Flow.Id, CancellationToken.None);
        var mockRepository = new Mock<IFlowInstanceRepository>();
        mockRepository.Setup(x => x.GetAsync(createResult.Value!.Flow.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedRecord);
        mockRepository.Setup(x => x.UpdateAsync(It.IsAny<FlowInstanceRecord>(), It.IsAny<long>(), It.IsAny<FlowInstanceTransition?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("Save failed"));

        var vaultWithMockRepo = new FlowVault(_definitionRepository, mockRepository.Object, new FixedKeyProvider(), _eventBus, NullLogger<FlowVault>.Instance);
        
        var initialEventCount = vaultWithMockRepo.LocalEvents.Count;

        var saveResult = await vaultWithMockRepo.SaveInstanceAsync(createResult.Value!, FlowState.Running, CancellationToken.None);

        Assert.True(saveResult.IsFailure);
        Assert.Equal(initialEventCount + 1, vaultWithMockRepo.LocalEvents.Count);
        
        var failedEvent = vaultWithMockRepo.LocalEvents.Skip(initialEventCount).First() as FlowInstanceSaveFailedEvent;
        Assert.NotNull(failedEvent);
        Assert.Equal(createResult.Value!.Flow.Id, failedEvent!.FlowId);
        Assert.Equal("Save failed", failedEvent.ErrorMessage);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenGetFails_EmitsFlowInstanceSaveFailedEvent()
    {
        var vault = CreateVault();
        var definitionKey = "test-flow";
        var definition = CreateTestDefinition(definitionKey, 1);
        var initialContext = Context.Create(_eventBus);
        
        var mockDefinitions = Mock.Get(_definitionRepository);
        mockDefinitions.Setup(x => x.GetAsync(definitionKey, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IFlowDefinition>.Success(definition));

        var createResult = await vault.CreateInstanceAsync(definitionKey, initialContext, CancellationToken.None);
        Assert.True(createResult.IsSuccess);
        
        var mockRepository = new Mock<IFlowInstanceRepository>();
        mockRepository.Setup(x => x.GetAsync(createResult.Value!.Flow.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<FlowInstanceRecord>.Failure("Get state failed"));

        var vaultWithMockRepo = new FlowVault(_definitionRepository, mockRepository.Object, new FixedKeyProvider(), _eventBus, NullLogger<FlowVault>.Instance);
        
        var initialEventCount = vaultWithMockRepo.LocalEvents.Count;

        var saveResult = await vaultWithMockRepo.SaveInstanceAsync(createResult.Value!, FlowState.Running, CancellationToken.None);

        Assert.True(saveResult.IsFailure);
        Assert.Equal(initialEventCount + 1, vaultWithMockRepo.LocalEvents.Count);
        
        var failedEvent = vaultWithMockRepo.LocalEvents.Skip(initialEventCount).First() as FlowInstanceSaveFailedEvent;
        Assert.NotNull(failedEvent);
        Assert.Equal(createResult.Value!.Flow.Id, failedEvent!.FlowId);
        Assert.Equal("Get state failed", failedEvent.ErrorMessage);
    }

    private static bool IsMachineEvent(object published) => published is OnMachineInit or OnMachineChangeState;

    private static void AssertOnlySaveFailedEvent(VaultHarness harness, Guid flowId, int eventsBefore, int publishedBefore = 0)
    {
        // No success or state-change vault event, and no state machine event, was sent.
        var vaultEvents = harness.Vault.LocalEvents.Skip(eventsBefore).ToList();
        var failed = Assert.IsType<FlowInstanceSaveFailedEvent>(Assert.Single(vaultEvents));
        Assert.Equal(flowId, failed.FlowId);
        Assert.DoesNotContain(harness.PublishedEvents().Skip(publishedBefore), IsMachineEvent);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenRevisionIsStale_EmitsOnlyFlowInstanceSaveFailedEventAndNoMachineEvent()
    {
        // AC-001b
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        var first = await harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);
        var second = await harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);
        await harness.Vault.SaveInstanceAsync(VaultHarness.Success(first), FlowState.Running, CancellationToken.None);
        var eventsBefore = harness.Vault.LocalEvents.Count;

        var result = await harness.Vault.SaveInstanceAsync(VaultHarness.Success(second), FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(result.Exception);
        AssertOnlySaveFailedEvent(harness, created.Flow.Id, eventsBefore);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenRecordChangesBetweenGetAndUpdate_FailsWithConflictAndEmitsOnlyFlowInstanceSaveFailedEvent()
    {
        // AC-001c
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        var other = VaultHarness.Success(await harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None));
        harness.Repository.BeforeUpdate = async () =>
        {
            harness.Repository.BeforeUpdate = null;
            await harness.Vault.SaveInstanceAsync(other, FlowState.Running, CancellationToken.None);
        };
        var eventsBefore = harness.Vault.LocalEvents.Count;

        var result = await harness.Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(result.Exception);
        // The hook saved the same instance, so one FlowInstanceSavedEvent from it comes before the failure.
        var failed = harness.Vault.LocalEvents.OfType<FlowInstanceSaveFailedEvent>().Single();
        Assert.Equal(created.Flow.Id, failed.FlowId);
        Assert.DoesNotContain(harness.Vault.LocalEvents.Skip(eventsBefore), e => e is FlowInstancePausedEvent or FlowInstanceStateChangedEvent);
        // Only the hook's own save sent a success event; the failing save sent none.
        Assert.Single(harness.Vault.LocalEvents.Skip(eventsBefore), e => e is FlowInstanceSavedEvent);
        Assert.DoesNotContain(harness.PublishedEvents(), IsMachineEvent);
        Assert.Equal(FlowState.Running, (await harness.StoredAsync(created.Flow.Id)).State);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenTransitionRejected_EmitsOnlyFlowInstanceSaveFailedEventAndNoMachineEvent()
    {
        // AC-017
        var harness = new VaultHarness();
        var paused = await harness.CreateInStateAsync(FlowState.Paused);
        var eventsBefore = harness.Vault.LocalEvents.Count;
        var publishedBefore = harness.PublishedEvents().Count;

        var result = await harness.Vault.SaveInstanceAsync(paused, FlowState.Completed, CancellationToken.None);

        Assert.True(result.IsFailure);
        AssertOnlySaveFailedEvent(harness, paused.Flow.Id, eventsBefore, publishedBefore);
        Assert.Equal(paused.Revision, (await harness.StoredAsync(paused.Flow.Id)).Revision);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStorageFails_SendsNoMachineEvent()
    {
        // AC-017
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        harness.Repository.UpdateFailure = "storage down";
        var eventsBefore = harness.Vault.LocalEvents.Count;

        var result = await harness.Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        Assert.True(result.IsFailure);
        AssertOnlySaveFailedEvent(harness, created.Flow.Id, eventsBefore);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStateChangeSucceeds_DispatchesMachineAfterTheWrite()
    {
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        var machineEventsAtWrite = -1;
        var stateEventsAtWrite = -1;
        harness.Repository.AfterUpdate = () =>
        {
            machineEventsAtWrite = harness.PublishedEvents().Count(IsMachineEvent);
            stateEventsAtWrite = harness.Vault.LocalEvents.Count(e => e is FlowInstanceStateChangedEvent);
        };
        var machineEventsBefore = harness.PublishedEvents().Count(IsMachineEvent);

        await harness.Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        Assert.Equal(machineEventsBefore, machineEventsAtWrite);
        Assert.Equal(0, stateEventsAtWrite);
        Assert.Contains(harness.PublishedEvents(), e => e is OnMachineChangeState);
        Assert.Contains(harness.Vault.LocalEvents, e => e is FlowInstancePausedEvent);
        Assert.Contains(harness.Vault.LocalEvents, e => e is FlowInstanceStateChangedEvent);
    }

    // FR-004: every event of the Server has a test that proves its producer.
    // Definition: FlowDefinitionRetrievedEvent, FlowDefinitionPublishedEvent, FlowDefinitionPublishFailedEvent.
    // Create: FlowInstanceCreatedEvent, FlowInstanceCreationFailedEvent. Read: FlowInstanceRetrievedEvent.
    // Save: FlowInstanceSavedEvent, FlowInstanceSaveFailedEvent, FlowInstanceStateChangedEvent,
    // FlowInstancePausedEvent, and the three tests below for Completed, Failed and Resumed.

    [Fact]
    public async Task SaveInstanceAsync_WhenStateChangesToCompleted_EmitsFlowInstanceCompletedEvent()
    {
        // AC-006
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        var eventsBefore = harness.Vault.LocalEvents.Count;

        await harness.Vault.SaveInstanceAsync(created, FlowState.Completed, CancellationToken.None);

        var completed = Assert.Single(harness.Vault.LocalEvents.Skip(eventsBefore).OfType<FlowInstanceCompletedEvent>());
        Assert.Equal(created.Flow.Id, completed.FlowId);
        Assert.True(completed.Success);
        Assert.Contains(harness.Vault.LocalEvents.Skip(eventsBefore), e => e is FlowInstanceStateChangedEvent);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenStateChangesToFailed_EmitsFlowInstanceFailedEvent()
    {
        // AC-006
        var harness = new VaultHarness();
        var created = await harness.CreateAsync();
        var eventsBefore = harness.Vault.LocalEvents.Count;

        await harness.Vault.SaveInstanceAsync(created, FlowState.Failed, CancellationToken.None);

        var failed = Assert.Single(harness.Vault.LocalEvents.Skip(eventsBefore).OfType<FlowInstanceFailedEvent>());
        Assert.Equal(created.Flow.Id, failed.FlowId);
        Assert.Equal("Flow instance reported as failed by the orchestrator", failed.ErrorMessage);
        Assert.Contains(harness.Vault.LocalEvents.Skip(eventsBefore), e => e is FlowInstanceStateChangedEvent);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenResumed_EmitsFlowInstanceResumedEvent()
    {
        // AC-006
        var harness = new VaultHarness();
        var paused = await harness.CreateInStateAsync(FlowState.Paused);
        var eventsBefore = harness.Vault.LocalEvents.Count;

        await harness.Vault.SaveInstanceAsync(paused, FlowState.Running, CancellationToken.None);

        var resumed = Assert.Single(harness.Vault.LocalEvents.Skip(eventsBefore).OfType<FlowInstanceResumedEvent>());
        Assert.Equal(paused.Flow.Id, resumed.FlowId);
        Assert.DoesNotContain(harness.Vault.LocalEvents.Skip(eventsBefore), e => e is FlowInstancePausedEvent);
    }

    [Theory]
    [InlineData("Paused", "Completed")]
    [InlineData("Completed", "Running")]
    public async Task SaveInstanceAsync_WhenTransitionRejected_EmitsNoCompletedFailedOrResumedEvent(string from, string to)
    {
        // AC-006
        var harness = new VaultHarness();
        var stored = await harness.CreateInStateAsync(StateNamed(from));
        var eventsBefore = harness.Vault.LocalEvents.Count;

        var result = await harness.Vault.SaveInstanceAsync(stored, StateNamed(to), CancellationToken.None);

        Assert.True(result.IsFailure);
        var emitted = harness.Vault.LocalEvents.Skip(eventsBefore).ToList();
        Assert.DoesNotContain(emitted, e => e is FlowInstanceCompletedEvent or FlowInstanceFailedEvent or FlowInstanceResumedEvent);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenPurgeSucceeds_EmitsSingleFlowInstancePurgedEventWithVaultClock()
    {
        // AC-003
        var harness = new VaultHarness();
        var completed = await harness.CreateInStateAsync(FlowState.Completed);
        harness.Time.Advance(TimeSpan.FromHours(1));

        var result = await harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var purged = Assert.Single(harness.Vault.LocalEvents.OfType<FlowInstancePurgedEvent>());
        Assert.Equal(completed.Flow.Id, purged.FlowId);
        Assert.Equal(harness.Time.Now.UtcDateTime, purged.PurgedAt);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenPurgeSucceeds_EventCarriesThePurgeTimeOfTheStoredRecord()
    {
        // AC-003
        var harness = new VaultHarness();
        var completed = await harness.CreateInStateAsync(FlowState.Completed);
        harness.Time.Advance(TimeSpan.FromHours(1));

        await harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        var purged = Assert.Single(harness.Vault.LocalEvents.OfType<FlowInstancePurgedEvent>());
        Assert.Equal((await harness.StoredAsync(completed.Flow.Id)).PurgedAt, purged.PurgedAt);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenPurgeSucceeds_PublishesTheEventOnTheBus()
    {
        // AC-003
        var harness = new VaultHarness();
        var completed = await harness.CreateInStateAsync(FlowState.Completed);

        await harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        var published = Assert.Single(harness.PublishedEvents().OfType<FlowInstancePurgedEvent>());
        Assert.Equal(completed.Flow.Id, published.FlowId);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenEventBusThrows_StillReturnsSuccessAndKeepsPurge()
    {
        // AC-003: the purge is irreversible, so a failure to publish does not fail it.
        var harness = new VaultHarness();
        var completed = await harness.CreateInStateAsync(FlowState.Completed);
        harness.Bus
            .Setup(bus => bus.PublishAsync(It.IsAny<FlowInstancePurgedEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bus down"));

        var result = await harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var stored = await harness.StoredAsync(completed.Flow.Id);
        Assert.NotNull(stored.PurgedAt);
        Assert.Null(stored.Payload);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenCalled_PublishesNoEvent()
    {
        // AC-024
        var harness = new VaultHarness();
        harness.DeclareOutput([VaultHarness.Buyer]);
        var completed = await harness.SavedAsync(await harness.CreateAsync("Ana"), FlowState.Completed);
        var publishedBefore = harness.PublishedEvents().Count;
        var localBefore = harness.Vault.LocalEvents.Count;

        var result = await harness.Vault.GetInstanceOutputAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(publishedBefore, harness.PublishedEvents().Count);
        Assert.Equal(localBefore, harness.Vault.LocalEvents.Count);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenFinishedWithOutput_PublishesSameEventsAsBefore()
    {
        // AC-024
        var withoutOutput = new VaultHarness();
        await withoutOutput.SavedAsync(await withoutOutput.CreateAsync("Ana"), FlowState.Completed);

        var withOutput = new VaultHarness();
        withOutput.DeclareOutput([VaultHarness.Buyer]);
        await withOutput.SavedAsync(await withOutput.CreateAsync("Ana"), FlowState.Completed);

        var expected = withoutOutput.PublishedEvents().Select(e => e.GetType()).ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected, withOutput.PublishedEvents().Select(e => e.GetType()).ToList());
        Assert.Equal(
            withoutOutput.Vault.LocalEvents.Select(e => e.GetType()).ToList(),
            withOutput.Vault.LocalEvents.Select(e => e.GetType()).ToList());
    }

    private static FlowState StateNamed(string name) => name switch
    {
        nameof(FlowState.Running) => FlowState.Running,
        nameof(FlowState.Paused) => FlowState.Paused,
        nameof(FlowState.Completed) => FlowState.Completed,
        nameof(FlowState.Failed) => FlowState.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };
}
