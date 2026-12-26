using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.UnitTest.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultPurgeTest
{
    private readonly VaultHarness _harness = new();

    [Fact]
    public async Task PurgeInstanceAsync_WhenCompleted_KeepsSummaryWithPurgeTimeAndTransitions()
    {
        // AC-018
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        var transitionsBefore = await _harness.TransitionsAsync(completed.Flow.Id);
        _harness.Time.Advance(TimeSpan.FromHours(1));

        // Act
        var result = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var list = await _harness.Vault.ListInstancesAsync(FlowState.Completed, new FlowInstancePageRequest(10), CancellationToken.None);
        var summary = Assert.Single(VaultHarness.Success(list).Summaries);
        Assert.Equal(_harness.Time.Now.UtcDateTime, summary.PurgedAt);
        Assert.Equal(completed.Revision + 1, summary.Revision);
        Assert.Equal(transitionsBefore, await _harness.TransitionsAsync(completed.Flow.Id));
        Assert.Null((await _harness.StoredAsync(completed.Flow.Id)).Payload);
    }

    [Theory]
    [InlineData("GetSnapshot")]
    [InlineData("GetInstance")]
    [InlineData("Save")]
    public async Task Operation_WhenPurged_FailsWithoutExceptionNamingPurge(string operation)
    {
        // AC-018, FR-016
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);
        _harness.Keys.Fails = true; // A purged instance must fail before any key is asked for.
        _harness.Repository.Calls.Clear();

        // Act
        var (isFailure, exception, message) = operation switch
        {
            "GetSnapshot" => Outcome(await _harness.Vault.GetSnapshotAsync(completed.Flow.Id, CancellationToken.None)),
            "GetInstance" => Outcome(await _harness.Vault.GetInstanceAsync(completed.Flow.Id, CancellationToken.None)),
            _ => Outcome(await _harness.Vault.SaveInstanceAsync(completed, FlowState.Completed, CancellationToken.None)),
        };

        // Assert
        Assert.True(isFailure);
        Assert.Null(exception);
        Assert.Contains("purge", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.UpdateAsync), _harness.Repository.Calls);
    }

    private static (bool IsFailure, Exception? Exception, string? Message) Outcome<T>(Result<T> result) =>
        (result.IsFailure, result.Exception, result.ErrorMessage);

    [Theory]
    [InlineData("Running")]
    [InlineData("Paused")]
    public async Task PurgeInstanceAsync_WhenRunningOrPaused_FailsAndKeepsInstance(string stateName)
    {
        // AC-018
        // Arrange
        var state = stateName == "Running" ? FlowState.Running : FlowState.Paused;
        var instance = await _harness.CreateInStateAsync(state);
        var before = await _harness.StoredAsync(instance.Flow.Id);

        // Act
        var result = await _harness.Vault.PurgeInstanceAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        var after = await _harness.StoredAsync(instance.Flow.Id);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.State, after.State);
        Assert.Null(after.PurgedAt);
        Assert.Equal(before.Payload, after.Payload);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.PurgeAsync), _harness.Repository.Calls);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenAlreadyPurged_SucceedsWithoutCallingPurgeAsyncOrChangingRecord()
    {
        // AC-021
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);
        var purged = await _harness.StoredAsync(completed.Flow.Id);
        _harness.Time.Advance(TimeSpan.FromHours(1));
        _harness.Repository.Calls.Clear();

        // Act
        var again = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(again.IsSuccess);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.PurgeAsync), _harness.Repository.Calls);
        Assert.Equal(purged, await _harness.StoredAsync(completed.Flow.Id));
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenStoredStateTamperedToCompleted_FailsWithFlowSnapshotExceptionAndKeepsPayload()
    {
        // AC-026
        // Arrange
        var created = await _harness.CreateAsync("Ana");
        _harness.Repository.AlterGetResult = record => record with { State = FlowState.Completed };

        // Act
        var result = await _harness.Vault.PurgeInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.PurgeAsync), _harness.Repository.Calls);
        Assert.NotNull((await _harness.StoredAsync(created.Flow.Id)).Payload);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenKeyProviderFails_FailsWithFlowSnapshotExceptionAndKeepsPayload()
    {
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
        Assert.NotNull((await _harness.StoredAsync(completed.Flow.Id)).Payload);
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenRecordChangedAfterRead_FailsWithConflictAndKeepsPayload()
    {
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        _harness.Repository.AlterGetResult = record => record with { Revision = record.Revision - 1 };

        // Act
        var result = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(result.Exception);
        Assert.NotNull((await _harness.StoredAsync(completed.Flow.Id)).Payload);
    }

    private bool PurgedEventWasSent() =>
        _harness.Vault.LocalEvents.OfType<FlowInstancePurgedEvent>().Any()
        || _harness.PublishedEvents().OfType<FlowInstancePurgedEvent>().Any();

    [Fact]
    public async Task PurgeInstanceAsync_WhenNotFound_EmitsNoPurgedEvent()
    {
        // AC-004
        _harness.Repository.GetFailure = "not found";

        var result = await _harness.Vault.PurgeInstanceAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(PurgedEventWasSent());
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Paused")]
    public async Task PurgeInstanceAsync_WhenRunningOrPaused_EmitsNoPurgedEvent(string stateName)
    {
        // AC-004
        var instance = await _harness.CreateInStateAsync(stateName == "Running" ? FlowState.Running : FlowState.Paused);

        var result = await _harness.Vault.PurgeInstanceAsync(instance.Flow.Id, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(PurgedEventWasSent());
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenStoredStateTampered_EmitsNoPurgedEvent()
    {
        // AC-004
        var created = await _harness.CreateAsync("Ana");
        _harness.Repository.AlterGetResult = record => record with { State = FlowState.Completed };

        var result = await _harness.Vault.PurgeInstanceAsync(created.Flow.Id, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(PurgedEventWasSent());
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenKeyProviderFails_EmitsNoPurgedEvent()
    {
        // AC-004
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        _harness.Keys.Fails = true;

        var result = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(PurgedEventWasSent());
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenRecordChangedAfterRead_EmitsNoPurgedEvent()
    {
        // AC-004
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        _harness.Repository.AlterGetResult = record => record with { Revision = record.Revision - 1 };

        var result = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(PurgedEventWasSent());
    }

    [Fact]
    public async Task PurgeInstanceAsync_WhenAlreadyPurged_SucceedsAndEmitsNoSecondEvent()
    {
        // AC-005
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        var again = await _harness.Vault.PurgeInstanceAsync(completed.Flow.Id, CancellationToken.None);

        Assert.True(again.IsSuccess);
        Assert.Single(_harness.Vault.LocalEvents.OfType<FlowInstancePurgedEvent>());
        Assert.Single(_harness.PublishedEvents().OfType<FlowInstancePurgedEvent>());
    }
}
