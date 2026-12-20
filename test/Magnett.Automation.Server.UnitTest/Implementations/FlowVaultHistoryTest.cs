using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.UnitTest.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultHistoryTest
{
    private readonly VaultHarness _harness = new();

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenCreatedPausedResumed_ReturnsThreeEntriesWithRevisionsAndClockTimes()
    {
        // AC-001
        // Arrange
        var createdAt = _harness.Time.Now.UtcDateTime;
        var created = await _harness.CreateAsync();
        _harness.Time.Advance(TimeSpan.FromMinutes(5));
        var pausedAt = _harness.Time.Now.UtcDateTime;
        var paused = await _harness.SavedAsync(created, FlowState.Paused);
        _harness.Time.Advance(TimeSpan.FromMinutes(5));
        var resumedAt = _harness.Time.Now.UtcDateTime;
        await _harness.SavedAsync(paused, FlowState.Running);
        var id = created.Flow.Id;

        // Act
        var page = await HistoryAsync(id, 10);

        // Assert
        Assert.Null(page.NextCursor);
        Assert.Equal(
            new[]
            {
                new FlowInstanceHistoryEntry(id, null, FlowState.Running, 1, createdAt),
                new FlowInstanceHistoryEntry(id, FlowState.Running, FlowState.Paused, 2, pausedAt),
                new FlowInstanceHistoryEntry(id, FlowState.Paused, FlowState.Running, 3, resumedAt),
            },
            page.Entries);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenTransitionsStored_ReturnsReadModelMatchingStoredTransitions()
    {
        // AC-010
        // Arrange
        var id = await InstanceWithTransitionsAsync(4);
        var stored = await _harness.TransitionsAsync(id);

        // Act
        var page = await HistoryAsync(id, 10);

        // Assert
        Assert.All(page.Entries, entry => Assert.IsType<FlowInstanceHistoryEntry>(entry));
        Assert.Equal(
            stored.Select(t => new FlowInstanceHistoryEntry(t.InstanceId, t.PreviousState, t.NewState, t.Revision, t.ChangedAt)),
            page.Entries);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenFiveTransitionsPageSizeTwo_ReturnsPagesOfTwoTwoOneThenNullCursor()
    {
        // AC-007
        // Arrange
        var id = await InstanceWithTransitionsAsync(5);

        // Act
        var first = await HistoryAsync(id, 2);
        var second = await HistoryAsync(id, 2, first.NextCursor);
        var third = await HistoryAsync(id, 2, second.NextCursor);

        // Assert
        Assert.Equal(new long[] { 1, 2 }, first.Entries.Select(e => e.Revision));
        Assert.Equal(new long[] { 3, 4 }, second.Entries.Select(e => e.Revision));
        Assert.Equal(new long[] { 5 }, third.Entries.Select(e => e.Revision));
        Assert.NotNull(first.NextCursor);
        Assert.NotNull(second.NextCursor);
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenPageSizeEqualsCount_ReturnsOnePageWithNullCursor()
    {
        // AC-011
        // Arrange
        var id = await InstanceWithTransitionsAsync(3);

        // Act
        var page = await HistoryAsync(id, 3);

        // Assert
        Assert.Equal(3, page.Entries.Count);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenCompletedInstancePurged_ReturnsSameEntriesAsBeforePurge()
    {
        // AC-002
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        var id = completed.Flow.Id;
        var before = await HistoryAsync(id, 10);
        _harness.Time.Advance(TimeSpan.FromHours(1));
        await _harness.Vault.PurgeInstanceAsync(id, CancellationToken.None);

        // Act
        var after = await HistoryAsync(id, 10);

        // Assert
        Assert.Equal(2, before.Entries.Count);
        Assert.Equal(before.Entries, after.Entries);
        Assert.Null(after.NextCursor);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenInstanceRestored_ReturnsOneEntryWithNoPreviousState()
    {
        // AC-003
        // Arrange
        var source = new VaultHarness();
        var paused = await source.CreateInStateAsync(FlowState.Paused);
        var snapshot = VaultHarness.Success(await source.Vault.GetSnapshotAsync(paused.Flow.Id, CancellationToken.None));
        VaultHarness.Success(await _harness.Vault.RestoreInstanceAsync(snapshot, CancellationToken.None));

        // Act
        var page = await HistoryAsync(snapshot.InstanceId, 10);

        // Assert
        var entry = Assert.Single(page.Entries);
        Assert.Null(entry.PreviousState);
        Assert.Equal(FlowState.Paused, entry.NewState);
        Assert.Equal(1, entry.Revision);
    }

    [Theory]
    [InlineData("Purged")]
    [InlineData("SnapshotCorrupt")]
    public async Task GetInstanceHistoryAsync_WhenPurgedOrSnapshotCorrupt_SucceedsWithoutFlowSnapshotException(string situation)
    {
        // AC-014
        // Arrange
        var completed = await _harness.CreateInStateAsync(FlowState.Completed);
        var id = completed.Flow.Id;
        if (situation == "Purged")
        {
            await _harness.Vault.PurgeInstanceAsync(id, CancellationToken.None);
        }
        else
        {
            _harness.Repository.AlterGetResult = record => record with { Payload = new byte[] { 1, 2, 3 } };
            _harness.Keys.Fails = true;
        }

        _harness.Repository.Calls.Clear();

        // Act
        var result = await _harness.Vault.GetInstanceHistoryAsync(id, new FlowInstancePageRequest(10), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(2, VaultHarness.Success(result).Entries.Count);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.GetAsync), _harness.Repository.Calls);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenIdNotStored_FailsAndSendsNoEvent()
    {
        // AC-004
        // Act
        var result = await _harness.Vault.GetInstanceHistoryAsync(Guid.NewGuid(), new FlowInstancePageRequest(10), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceNotFoundException>(result.Exception);
        Assert.Empty(_harness.PublishedEvents());
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenIdNotStoredAndCursorInvalid_FailsWithNotFound()
    {
        // AC-012
        // Act
        var result = await _harness.Vault.GetInstanceHistoryAsync(
            Guid.NewGuid(), new FlowInstancePageRequest(10, "not-a-cursor"), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceNotFoundException>(result.Exception);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenCursorInvalid_FailsWithArgumentExceptionAndSendsNoEvent()
    {
        // AC-013
        // Arrange
        var id = await InstanceWithTransitionsAsync(3);
        var before = await _harness.StoredAsync(id);
        _harness.Repository.Calls.Clear();
        _harness.Repository.WrittenRecords.Clear();
        _harness.Bus.Invocations.Clear();

        // Act
        var result = await _harness.Vault.GetInstanceHistoryAsync(
            id, new FlowInstancePageRequest(2, "not-a-cursor"), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsAssignableFrom<ArgumentException>(result.Exception);
        Assert.Empty(_harness.PublishedEvents());
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.AddAsync), _harness.Repository.Calls);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.UpdateAsync), _harness.Repository.Calls);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.PurgeAsync), _harness.Repository.Calls);
        Assert.Empty(_harness.Repository.WrittenRecords);
        var after = await _harness.StoredAsync(id);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.State, after.State);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
        Assert.Equal(before.Payload, after.Payload);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenRequestNull_FailsWithoutThrowing()
    {
        // Act
        var result = await _harness.Vault.GetInstanceHistoryAsync(Guid.NewGuid(), null!, CancellationToken.None); // Null on purpose: the vault must fail, not throw.

        // Assert
        Assert.True(result.IsFailure);
        Assert.Empty(_harness.PublishedEvents());
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenSavedTwiceWithSameState_HasNoEntryForSecondSave()
    {
        // AC-005
        // Arrange
        var created = await _harness.CreateAsync();
        var saved = await _harness.SavedAsync(created, FlowState.Running);
        await _harness.SavedAsync(saved, FlowState.Running);

        // Act
        var page = await HistoryAsync(created.Flow.Id, 10);

        // Assert
        var entry = Assert.Single(page.Entries);
        Assert.Equal(1, entry.Revision);
    }

    [Fact]
    public async Task GetInstanceHistoryAsync_WhenSaveFails_HasNoEntryForThatSave()
    {
        // AC-006
        // Arrange
        var created = await _harness.CreateAsync();
        var completed = await _harness.SavedAsync(created, FlowState.Completed);
        var notAllowed = await _harness.Vault.SaveInstanceAsync(completed, FlowState.Running, CancellationToken.None);
        var stale = await _harness.Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        // Act
        var page = await HistoryAsync(created.Flow.Id, 10);

        // Assert
        Assert.True(notAllowed.IsFailure);
        Assert.True(stale.IsFailure);
        Assert.Equal(new long[] { 1, 2 }, page.Entries.Select(e => e.Revision));
        Assert.Equal(
            new FlowState?[] { null, FlowState.Running },
            page.Entries.Select(e => e.PreviousState));
    }

    private async Task<FlowInstanceHistoryPage> HistoryAsync(Guid id, int pageSize, string? cursor = null)
    {
        var result = await _harness.Vault.GetInstanceHistoryAsync(id, new FlowInstancePageRequest(pageSize, cursor), CancellationToken.None);
        return VaultHarness.Success(result);
    }

    /// <summary>
    /// Creates an instance and alternates pause and resume saves until it has the given number of transitions.
    /// </summary>
    private async Task<Guid> InstanceWithTransitionsAsync(int count)
    {
        var instance = await _harness.CreateAsync();
        for (var transition = 2; transition <= count; transition++)
        {
            _harness.Time.Advance(TimeSpan.FromSeconds(1));
            instance = await _harness.SavedAsync(instance, transition % 2 == 0 ? FlowState.Paused : FlowState.Running);
        }

        return instance.Flow.Id;
    }
}
