using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.UnitTest.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Repositories;

/// <summary>
/// The behaviour every <see cref="IFlowInstanceRepository"/> must have. A new implementation derives
/// from this class and returns an empty repository from <see cref="CreateRepository"/>.
/// </summary>
public abstract class FlowInstanceRepositoryContractTest
{
    private static readonly DateTime BaseTime = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
    protected static readonly Guid InstanceId = Guid.Parse("2f6c0000-0000-0000-0000-000000000001");

    private readonly IFlowInstanceRepository _repository;

    protected FlowInstanceRepositoryContractTest()
    {
        _repository = CreateRepository();
    }

    protected abstract IFlowInstanceRepository CreateRepository();

    private static Guid IdOf(int number) => Guid.Parse($"2f6c0000-0000-0000-0000-{number:D12}");

    private static DateTime At(int minutes) => BaseTime.AddMinutes(minutes);

    private static FlowInstanceRecord NewRecord(
        Guid? id = null,
        FlowState? state = null,
        int createdMinutes = 0,
        int updatedMinutes = 0,
        byte[]? payload = null,
        long revision = 1,
        byte[]? outputPayload = null)
    {
        return new FlowInstanceRecord(
            id ?? InstanceId,
            state ?? FlowState.Running,
            "order-approval",
            3,
            revision,
            At(createdMinutes),
            At(updatedMinutes),
            null,
            "A",
            payload ?? new byte[] { 1, 2, 3, 4 },
            outputPayload);
    }

    private static FlowInstanceTransition CreationOf(FlowInstanceRecord record)
    {
        return new FlowInstanceTransition(record.InstanceId, null, record.State, 1, record.CreatedAt);
    }

    private async Task<FlowInstanceRecord> AddedAsync(FlowInstanceRecord? record = null)
    {
        record ??= NewRecord();
        var result = await _repository.AddAsync(record, CreationOf(record), CancellationToken.None);
        Assert.True(result.IsSuccess);
        return record;
    }

    private static void AssertFailure<TException>(Result result) where TException : Exception
    {
        Assert.True(result.IsFailure);
        Assert.IsType<TException>(result.Exception);
    }

    private static void AssertFailure<TException, TValue>(Result<TValue> result) where TException : Exception
    {
        Assert.True(result.IsFailure);
        Assert.IsType<TException>(result.Exception);
    }

    private async Task<IReadOnlyList<FlowInstanceTransition>> TransitionsOfAsync(Guid id)
    {
        return await VaultHarness.DrainTransitionsAsync(_repository, id);
    }

    // AddAsync

    [Fact]
    public async Task AddAsync_WhenRecordRevisionIsNotOne_StoresRevisionOne()
    {
        var record = NewRecord(revision: 7);

        await AddedAsync(record);

        var stored = await _repository.GetAsync(InstanceId, CancellationToken.None);
        Assert.Equal(1, stored.Value!.Revision);
    }

    [Fact]
    public async Task AddAsync_WhenRecordAdded_GetAsyncReturnsItsHeaderAndPayload()
    {
        var record = NewRecord(state: FlowState.Paused, createdMinutes: 2, updatedMinutes: 3);

        await AddedAsync(record);

        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal(record.State, stored.State);
        Assert.Equal(record.DefinitionKey, stored.DefinitionKey);
        Assert.Equal(record.DefinitionVersion, stored.DefinitionVersion);
        Assert.Equal(record.CreatedAt, stored.CreatedAt);
        Assert.Equal(record.UpdatedAt, stored.UpdatedAt);
        Assert.Equal(record.KeyId, stored.KeyId);
        Assert.Null(stored.PurgedAt);
        Assert.Equal(record.Payload, stored.Payload);
    }

    [Fact]
    public async Task AddAsync_WhenIdAlreadyStored_FailsWithConflictAndAppendsNoTransition()
    {
        await AddedAsync();
        var other = NewRecord(payload: new byte[] { 9, 9 });

        var result = await _repository.AddAsync(other, CreationOf(other), CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
        Assert.Single(await TransitionsOfAsync(InstanceId));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!.Payload);
    }

    [Fact]
    public async Task AddAsync_WhenIdPurged_FailsWithConflict()
    {
        await AddedAsync();
        await _repository.PurgeAsync(InstanceId, 1, At(5), CancellationToken.None);
        var again = NewRecord();

        var result = await _repository.AddAsync(again, CreationOf(again), CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
    }

    [Fact]
    public async Task AddAsync_WhenRecordNull_ThrowsArgumentNullException()
    {
        var transition = CreationOf(NewRecord());

        async Task Act() => await _repository.AddAsync(null!, transition, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentNullException>(Act);
    }

    [Fact]
    public async Task AddAsync_WhenTransitionNull_ThrowsArgumentNullException()
    {
        async Task Act() => await _repository.AddAsync(NewRecord(), null!, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentNullException>(Act);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AddAsync_WhenRecordPurgedOrPayloadNull_ThrowsArgumentException(bool purged, bool noPayload)
    {
        var record = NewRecord() with
        {
            PurgedAt = purged ? At(1) : null,
            Payload = noPayload ? null : new byte[] { 1 },
        };

        async Task Act() => await _repository.AddAsync(record, CreationOf(record), CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(Act);
    }

    [Theory]
    [InlineData("instance")]
    [InlineData("revision")]
    public async Task AddAsync_WhenTransitionDoesNotMatchRecord_ThrowsArgumentExceptionAndWritesNothing(string mismatch)
    {
        // AC-025
        var record = NewRecord();
        var transition = mismatch == "instance"
            ? CreationOf(record) with { InstanceId = IdOf(99) }
            : CreationOf(record) with { Revision = 2 };

        async Task Act() => await _repository.AddAsync(record, transition, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(Act);
        AssertFailure<FlowInstanceNotFoundException, FlowInstanceRecord>(await _repository.GetAsync(InstanceId, CancellationToken.None));
    }

    // GetAsync and not found

    [Fact]
    public async Task GetAsync_WhenIdNotStored_FailsWithNotFound()
    {
        var result = await _repository.GetAsync(InstanceId, CancellationToken.None);

        AssertFailure<FlowInstanceNotFoundException, FlowInstanceRecord>(result);
        Assert.Equal(InstanceId, ((FlowInstanceNotFoundException)result.Exception!).InstanceId);
    }

    [Fact]
    public async Task UpdateAsync_WhenIdNotStored_FailsWithNotFound()
    {
        var record = NewRecord();

        var result = await _repository.UpdateAsync(record, 1, null, CancellationToken.None);

        AssertFailure<FlowInstanceNotFoundException>(result);
    }

    [Fact]
    public async Task PurgeAsync_WhenIdNotStored_FailsWithNotFound()
    {
        var result = await _repository.PurgeAsync(InstanceId, 1, At(1), CancellationToken.None);

        AssertFailure<FlowInstanceNotFoundException>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenIdNotStored_FailsWithNotFound()
    {
        var result = await _repository.GetTransitionsAsync(InstanceId, new FlowInstancePageRequest(500), CancellationToken.None);

        AssertFailure<FlowInstanceNotFoundException, FlowInstanceTransitionPage>(result);
    }

    // Payload copies

    [Fact]
    public async Task GetAsync_WhenCallerChangesAddedPayload_ReturnsOriginalBytes()
    {
        // AC-023
        var payload = new byte[] { 1, 2, 3, 4 };
        await AddedAsync(NewRecord(payload: payload));

        payload[0] = 99;

        var stored = await _repository.GetAsync(InstanceId, CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, stored.Value!.Payload);
    }

    [Fact]
    public async Task GetAsync_WhenCallerChangesReturnedPayload_ReturnsOriginalBytes()
    {
        // AC-023
        await AddedAsync();
        var first = await _repository.GetAsync(InstanceId, CancellationToken.None);

        first.Value!.Payload![0] = 99;

        var second = await _repository.GetAsync(InstanceId, CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, second.Value!.Payload);
    }

    [Fact]
    public async Task UpdateAsync_WhenCallerChangesUpdatedPayload_ReturnsOriginalBytes()
    {
        // AC-023
        await AddedAsync();
        var payload = new byte[] { 5, 6 };
        await _repository.UpdateAsync(NewRecord(payload: payload), 1, null, CancellationToken.None);

        payload[0] = 99;

        var stored = await _repository.GetAsync(InstanceId, CancellationToken.None);
        Assert.Equal(new byte[] { 5, 6 }, stored.Value!.Payload);
    }

    [Fact]
    public async Task AddAsync_ThenGetAsync_ReturnsOutputPayloadCopy()
    {
        // AC-020
        var output = new byte[] { 7, 8, 9 };
        await AddedAsync(NewRecord(outputPayload: output));
        output[0] = 99;

        var first = await _repository.GetAsync(InstanceId, CancellationToken.None);
        first.Value!.OutputPayload![0] = 98;
        var second = await _repository.GetAsync(InstanceId, CancellationToken.None);

        Assert.Equal(new byte[] { 7, 8, 9 }, second.Value!.OutputPayload);
    }

    [Fact]
    public async Task UpdateAsync_WhenOutputPayloadGiven_StoresItAsGiven()
    {
        // AC-020
        await AddedAsync(NewRecord(outputPayload: new byte[] { 7 }));

        await _repository.UpdateAsync(NewRecord(outputPayload: new byte[] { 5, 6 }), 1, null, CancellationToken.None);
        var written = await _repository.GetAsync(InstanceId, CancellationToken.None);
        await _repository.UpdateAsync(NewRecord(), 2, null, CancellationToken.None);
        var cleared = await _repository.GetAsync(InstanceId, CancellationToken.None);

        Assert.Equal(new byte[] { 5, 6 }, written.Value!.OutputPayload);
        Assert.Null(cleared.Value!.OutputPayload);
    }

    // UpdateAsync

    [Fact]
    public async Task UpdateAsync_WhenRecordRevisionDiffers_StoresExpectedRevisionPlusOne()
    {
        await AddedAsync();

        var result = await _repository.UpdateAsync(NewRecord(revision: 40), 1, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!.Revision);
    }

    [Fact]
    public async Task UpdateAsync_WhenCalledTwiceWithSameExpectedRevision_SecondFailsWithConflictAndChangesNothing()
    {
        // AC-001a
        await AddedAsync();
        var first = NewRecord(state: FlowState.Paused, payload: new byte[] { 7 });
        var second = NewRecord(state: FlowState.Completed, payload: new byte[] { 8 });

        var firstResult = await _repository.UpdateAsync(first, 1, null, CancellationToken.None);
        var secondResult = await _repository.UpdateAsync(second, 1, null, CancellationToken.None);

        Assert.True(firstResult.IsSuccess);
        AssertFailure<FlowInstanceConflictException>(secondResult);
        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal(2, stored.Revision);
        Assert.Equal(FlowState.Paused, stored.State);
        Assert.Equal(new byte[] { 7 }, stored.Payload);
    }

    [Fact]
    public async Task UpdateAsync_WhenRecordCarriesOtherDefinitionOrCreatedAt_KeepsStoredValues()
    {
        // AC-015
        await AddedAsync(NewRecord(createdMinutes: 1));
        var changed = NewRecord(createdMinutes: 50, updatedMinutes: 60) with { DefinitionKey = "other", DefinitionVersion = 9 };

        await _repository.UpdateAsync(changed, 1, null, CancellationToken.None);

        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal("order-approval", stored.DefinitionKey);
        Assert.Equal(3, stored.DefinitionVersion);
        Assert.Equal(At(1), stored.CreatedAt);
        Assert.Equal(At(60), stored.UpdatedAt);
    }

    [Fact]
    public async Task UpdateAsync_WhenTransitionGiven_AppendsItInRevisionOrder()
    {
        await AddedAsync();
        var paused = NewRecord(state: FlowState.Paused, updatedMinutes: 1);
        var running = NewRecord(state: FlowState.Running, updatedMinutes: 2);

        await _repository.UpdateAsync(paused, 1, new FlowInstanceTransition(InstanceId, FlowState.Running, FlowState.Paused, 2, At(1)), CancellationToken.None);
        await _repository.UpdateAsync(running, 2, new FlowInstanceTransition(InstanceId, FlowState.Paused, FlowState.Running, 3, At(2)), CancellationToken.None);

        var transitions = await TransitionsOfAsync(InstanceId);
        Assert.Equal(new long[] { 1, 2, 3 }, transitions.Select(t => t.Revision).ToArray());
        Assert.Equal(new FlowState?[] { null, FlowState.Running, FlowState.Paused }, transitions.Select(t => t.PreviousState).ToArray());
    }

    [Fact]
    public async Task UpdateAsync_WhenConflict_AppendsNoTransition()
    {
        // AC-020
        await AddedAsync();
        var stale = new FlowInstanceTransition(InstanceId, FlowState.Running, FlowState.Paused, 6, At(1));

        var result = await _repository.UpdateAsync(NewRecord(state: FlowState.Paused), 5, stale, CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
        Assert.Single(await TransitionsOfAsync(InstanceId));
    }

    [Fact]
    public async Task UpdateAsync_WhenRecordPurged_FailsWithConflictAndChangesNothing()
    {
        // AC-022
        await AddedAsync();
        await _repository.PurgeAsync(InstanceId, 1, At(5), CancellationToken.None);

        var result = await _repository.UpdateAsync(NewRecord(payload: new byte[] { 5 }), 2, null, CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal(2, stored.Revision);
        Assert.Null(stored.Payload);
        Assert.Equal(At(5), stored.PurgedAt);
    }

    [Fact]
    public async Task UpdateAsync_WhenRecordNull_ThrowsArgumentNullException()
    {
        async Task Act() => await _repository.UpdateAsync(null!, 1, null, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentNullException>(Act);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task UpdateAsync_WhenRecordPurgedOrPayloadNull_ThrowsArgumentException(bool purged, bool noPayload)
    {
        await AddedAsync();
        var record = NewRecord() with
        {
            PurgedAt = purged ? At(1) : null,
            Payload = noPayload ? null : new byte[] { 1 },
        };

        async Task Act() => await _repository.UpdateAsync(record, 1, null, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(Act);
    }

    [Theory]
    [InlineData("instance", 2)]
    [InlineData("revision", 1)]
    [InlineData("revision", 3)]
    public async Task UpdateAsync_WhenTransitionDoesNotMatchRecord_ThrowsArgumentExceptionAndWritesNothing(string mismatch, long transitionRevision)
    {
        // AC-025
        await AddedAsync();
        var record = NewRecord(state: FlowState.Paused, payload: new byte[] { 7 });
        var transition = new FlowInstanceTransition(
            mismatch == "instance" ? IdOf(99) : InstanceId, FlowState.Running, FlowState.Paused, transitionRevision, At(1));

        async Task Act() => await _repository.UpdateAsync(record, 1, transition, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(Act);
        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal(1, stored.Revision);
        Assert.Equal(FlowState.Running, stored.State);
        Assert.Single(await TransitionsOfAsync(InstanceId));
    }

    // PurgeAsync

    [Fact]
    public async Task PurgeAsync_WhenRevisionMatches_RemovesPayloadSetsPurgedAtAndStoresNextRevision()
    {
        await AddedAsync(NewRecord(state: FlowState.Completed));

        var result = await _repository.PurgeAsync(InstanceId, 1, At(9), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Null(stored.Payload);
        Assert.Equal(At(9), stored.PurgedAt);
        Assert.Equal(At(9), stored.UpdatedAt);
        Assert.Equal(2, stored.Revision);
        Assert.Equal(FlowState.Completed, stored.State);
        Assert.Equal("A", stored.KeyId);
    }

    [Fact]
    public async Task PurgeAsync_WhenSucceeds_AppendsNoTransition()
    {
        // AC-020
        await AddedAsync();

        await _repository.PurgeAsync(InstanceId, 1, At(9), CancellationToken.None);

        Assert.Single(await TransitionsOfAsync(InstanceId));
    }

    [Fact]
    public async Task PurgeAsync_WhenRevisionStale_FailsWithConflictAndChangesNothing()
    {
        // AC-022
        await AddedAsync();

        var result = await _repository.PurgeAsync(InstanceId, 5, At(9), CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
        var stored = (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!;
        Assert.Equal(1, stored.Revision);
        Assert.NotNull(stored.Payload);
        Assert.Null(stored.PurgedAt);
    }

    [Fact]
    public async Task PurgeAsync_WhenAlreadyPurged_FailsWithConflict()
    {
        // PD-4
        await AddedAsync();
        await _repository.PurgeAsync(InstanceId, 1, At(9), CancellationToken.None);

        var result = await _repository.PurgeAsync(InstanceId, 2, At(10), CancellationToken.None);

        AssertFailure<FlowInstanceConflictException>(result);
        Assert.Equal(At(9), (await _repository.GetAsync(InstanceId, CancellationToken.None)).Value!.PurgedAt);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenPurged_KeepsTransitions()
    {
        await AddedAsync();
        await _repository.PurgeAsync(InstanceId, 1, At(9), CancellationToken.None);

        var transitions = await TransitionsOfAsync(InstanceId);

        Assert.Single(transitions);
        Assert.Equal(FlowState.Running, transitions[0].NewState);
    }

    // GetTransitionsAsync paging

    // Stores an instance and appends transitions until it holds the given count. The state alternates
    // between Paused and Running, so every update is a real transition.
    protected async Task AddedWithTransitionsAsync(int count)
    {
        await AddedAsync();
        for (var revision = 1; revision < count; revision++)
        {
            await AppendTransitionAsync(revision);
        }
    }

    private async Task AppendTransitionAsync(long expectedRevision)
    {
        var next = expectedRevision % 2 == 1 ? FlowState.Paused : FlowState.Running;
        var previous = expectedRevision % 2 == 1 ? FlowState.Running : FlowState.Paused;
        var transition = new FlowInstanceTransition(
            InstanceId, previous, next, expectedRevision + 1, At((int)expectedRevision + 1));
        var result = await _repository.UpdateAsync(
            NewRecord(state: next, updatedMinutes: (int)expectedRevision + 1), expectedRevision, transition, CancellationToken.None);
        Assert.True(result.IsSuccess);
    }

    protected async Task<FlowInstanceTransitionPage> PageOfAsync(int pageSize, string? cursor = null)
    {
        var result = await _repository.GetTransitionsAsync(
            InstanceId, new FlowInstancePageRequest(pageSize, cursor), CancellationToken.None);
        return VaultHarness.Success(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenFiveTransitionsPageSizeTwo_ReturnsTwoTwoOneThenNullCursor()
    {
        // AC-007
        await AddedWithTransitionsAsync(5);

        var first = await PageOfAsync(2);
        var second = await PageOfAsync(2, first.NextCursor);
        var third = await PageOfAsync(2, second.NextCursor);

        Assert.Equal(new long[] { 1, 2 }, first.Transitions.Select(t => t.Revision));
        Assert.NotNull(first.NextCursor);
        Assert.Equal(new long[] { 3, 4 }, second.Transitions.Select(t => t.Revision));
        Assert.NotNull(second.NextCursor);
        Assert.Equal(new long[] { 5 }, third.Transitions.Select(t => t.Revision));
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenPageSizeEqualsCount_ReturnsOnePageWithNullCursor()
    {
        // AC-011
        await AddedWithTransitionsAsync(5);

        var page = await PageOfAsync(5);

        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, page.Transitions.Select(t => t.Revision));
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenTransitionAppendedAfterFirstPage_NextPageIncludesItWithoutRepeating()
    {
        // AC-009
        await AddedWithTransitionsAsync(3);
        var first = await PageOfAsync(2);
        Assert.NotNull(first.NextCursor);

        await AppendTransitionAsync(3);
        var second = await PageOfAsync(2, first.NextCursor);

        Assert.Equal(new long[] { 1, 2 }, first.Transitions.Select(t => t.Revision));
        Assert.Equal(new long[] { 3, 4 }, second.Transitions.Select(t => t.Revision));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenRevisionsHaveGaps_PagesByRevisionNotOffset()
    {
        // AC-009: a same-state save raises the revision without a transition, so revisions are 1, 2, 4.
        await AddedWithTransitionsAsync(2);
        var sameState = await _repository.UpdateAsync(
            NewRecord(state: FlowState.Paused, updatedMinutes: 5), 2, null, CancellationToken.None);
        Assert.True(sameState.IsSuccess);
        var gapped = new FlowInstanceTransition(InstanceId, FlowState.Paused, FlowState.Running, 4, At(6));
        var appended = await _repository.UpdateAsync(
            NewRecord(state: FlowState.Running, updatedMinutes: 6), 3, gapped, CancellationToken.None);
        Assert.True(appended.IsSuccess);

        var first = await PageOfAsync(2);
        var second = await PageOfAsync(2, first.NextCursor);

        Assert.Equal(new long[] { 1, 2 }, first.Transitions.Select(t => t.Revision));
        Assert.NotNull(first.NextCursor);
        Assert.Equal(new long[] { 4 }, second.Transitions.Select(t => t.Revision));
        Assert.Null(second.NextCursor);
    }

    // GetTransitionsAsync cursor validation

    private static string Base64Of(string text) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));

    protected Task<Result<FlowInstanceTransitionPage>> ReadWithCursorAsync(Guid id, string? cursor) =>
        _repository.GetTransitionsAsync(id, new FlowInstancePageRequest(2, cursor), CancellationToken.None);

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("")]
    [InlineData("AAAA")]
    [InlineData("//79")] // base64 of bytes FF FE FD: not valid UTF-8
    public async Task GetTransitionsAsync_WhenCursorMalformed_FailsWithArgumentException(string cursor)
    {
        // AC-013
        await AddedWithTransitionsAsync(3);

        var result = await ReadWithCursorAsync(InstanceId, cursor);

        AssertFailure<ArgumentException, FlowInstanceTransitionPage>(result);
    }

    [Theory]
    [InlineData("h|2f6c0000000000000000000000000001|1|abc")] // odd-length hex signature
    [InlineData("h|2f6c0000000000000000000000000001|1|zzzz")] // non-hex signature
    [InlineData("h|2f6c0000000000000000000000000001|1|")] // empty signature
    [InlineData("h|2f6c0000000000000000000000000001|0|00")] // revision below 1
    [InlineData("h|2f6c0000000000000000000000000001|x|00")] // non-numeric revision
    [InlineData("h|2f6c0000000000000000000000000001|1")] // missing signature part
    [InlineData("x|2f6c0000000000000000000000000001|1|00")] // wrong tag
    [InlineData("ser:h:2f6c0000000000000000000000000001/1")] // the other repository's own format
    public async Task GetTransitionsAsync_WhenCursorHasValidBase64ButBadContent_FailsWithArgumentException(string content)
    {
        // AC-013
        await AddedWithTransitionsAsync(3);

        var result = await ReadWithCursorAsync(InstanceId, Base64Of(content));

        AssertFailure<ArgumentException, FlowInstanceTransitionPage>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenCursorIssuedForAnotherInstance_FailsWithArgumentException()
    {
        // AC-013
        await AddedWithTransitionsAsync(3);
        var other = NewRecord(IdOf(2));
        await _repository.AddAsync(other, CreationOf(other), CancellationToken.None);
        var cursor = (await PageOfAsync(2)).NextCursor;

        var result = await ReadWithCursorAsync(IdOf(2), cursor);

        AssertFailure<ArgumentException, FlowInstanceTransitionPage>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenCursorComesFromAnotherRepository_FailsWithArgumentException()
    {
        // AC-013
        await AddedWithTransitionsAsync(3);
        var foreign = CreateRepository();
        var record = NewRecord();
        await foreign.AddAsync(record, CreationOf(record), CancellationToken.None);
        for (var revision = 1; revision < 3; revision++)
        {
            var next = revision % 2 == 1 ? FlowState.Paused : FlowState.Running;
            var previous = revision % 2 == 1 ? FlowState.Running : FlowState.Paused;
            await foreign.UpdateAsync(
                NewRecord(state: next, updatedMinutes: revision + 1),
                revision,
                new FlowInstanceTransition(InstanceId, previous, next, revision + 1, At(revision + 1)),
                CancellationToken.None);
        }

        // Both repositories issue the same page, so the cursors differ only by their origin.
        var ownCursor = (await PageOfAsync(2)).NextCursor;
        var foreignCursor = VaultHarness.Success(
            await foreign.GetTransitionsAsync(InstanceId, new FlowInstancePageRequest(2), CancellationToken.None)).NextCursor;

        var result = await ReadWithCursorAsync(InstanceId, foreignCursor);

        Assert.NotNull(ownCursor);
        Assert.NotNull(foreignCursor);
        AssertFailure<ArgumentException, FlowInstanceTransitionPage>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenCursorIsListingCursor_FailsWithArgumentException()
    {
        // AC-013
        await AddManyAsync(running: 3, paused: 0);
        var listingCursor = (await _repository.ListByStateAsync(
            FlowState.Running, new FlowInstancePageRequest(1), CancellationToken.None)).Value!.NextCursor;

        var result = await ReadWithCursorAsync(InstanceId, listingCursor);

        Assert.NotNull(listingCursor);
        AssertFailure<ArgumentException, FlowInstanceTransitionPage>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenIdNotStoredAndCursorInvalid_FailsWithNotFound()
    {
        // AC-004, AC-012: the missing instance wins over the invalid cursor.
        var result = await ReadWithCursorAsync(InstanceId, "not-a-cursor");

        AssertFailure<FlowInstanceNotFoundException, FlowInstanceTransitionPage>(result);
    }

    [Fact]
    public async Task GetTransitionsAsync_WhenRequestNull_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => _repository.GetTransitionsAsync(InstanceId, null!, CancellationToken.None));
    }

    // ListByStateAsync

    private async Task AddManyAsync(int running, int paused)
    {
        for (var index = 1; index <= running; index++)
        {
            await AddedAsync(NewRecord(IdOf(index), FlowState.Running, createdMinutes: index));
        }

        for (var index = 1; index <= paused; index++)
        {
            await AddedAsync(NewRecord(IdOf(100 + index), FlowState.Paused, createdMinutes: index));
        }
    }

    [Fact]
    public async Task ListByStateAsync_WhenFiveRunningAndThreePaused_ReturnsPagesOfTwoTwoOneInCreationOrder()
    {
        // AC-006. Instances are added out of creation order, so the order is the creation time.
        foreach (var index in new[] { 4, 1, 5, 3, 2 })
        {
            await AddedAsync(NewRecord(IdOf(index), FlowState.Running, createdMinutes: index));
        }

        for (var index = 1; index <= 3; index++)
        {
            await AddedAsync(NewRecord(IdOf(100 + index), FlowState.Paused, createdMinutes: index));
        }

        var first = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2), CancellationToken.None)).Value!;
        var second = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, first.NextCursor), CancellationToken.None)).Value!;
        var third = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, second.NextCursor), CancellationToken.None)).Value!;

        Assert.Equal(new[] { IdOf(1), IdOf(2) }, first.Summaries.Select(s => s.InstanceId).ToArray());
        Assert.Equal(new[] { IdOf(3), IdOf(4) }, second.Summaries.Select(s => s.InstanceId).ToArray());
        Assert.Equal(new[] { IdOf(5) }, third.Summaries.Select(s => s.InstanceId).ToArray());
        Assert.NotNull(first.NextCursor);
        Assert.NotNull(second.NextCursor);
        Assert.Null(third.NextCursor);
        Assert.All(first.Summaries.Concat(second.Summaries).Concat(third.Summaries), s => Assert.Equal(FlowState.Running, s.State));
    }

    [Fact]
    public async Task ListByStateAsync_WhenFirstPageInstanceUpdatedWithoutStateChange_NextPageNeitherRepeatsNorSkips()
    {
        // AC-007
        await AddManyAsync(running: 5, paused: 0);
        var first = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2), CancellationToken.None)).Value!;

        await _repository.UpdateAsync(
            NewRecord(IdOf(1), FlowState.Running, createdMinutes: 1, updatedMinutes: 30, payload: new byte[] { 8 }), 1, null, CancellationToken.None);
        var second = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, first.NextCursor), CancellationToken.None)).Value!;
        var third = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, second.NextCursor), CancellationToken.None)).Value!;

        var seen = first.Summaries.Concat(second.Summaries).Concat(third.Summaries).Select(s => s.InstanceId).ToArray();
        Assert.Equal(Enumerable.Range(1, 5).Select(IdOf).ToArray(), seen);
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("")]
    [InlineData("AAAA")]
    public async Task ListByStateAsync_WhenCursorNotProduced_FailsWithArgumentException(string cursor)
    {
        // AC-008
        await AddManyAsync(running: 3, paused: 0);

        var result = await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, cursor), CancellationToken.None);

        AssertFailure<ArgumentException, FlowInstancePage>(result);
    }

    [Fact]
    public async Task ListByStateAsync_WhenCursorIsWellFormedButFabricated_FailsWithArgumentException()
    {
        // AC-008: a cursor that has the shape of a real one but was not issued by this repository.
        await AddManyAsync(running: 3, paused: 0);
        var fabricated = Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes($"{DateTime.UnixEpoch.Ticks}|{Guid.Empty:N}"));

        var result = await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, fabricated), CancellationToken.None);

        AssertFailure<ArgumentException, FlowInstancePage>(result);
    }

    [Fact]
    public async Task ListByStateAsync_WhenCursorComesFromAnotherRepository_FailsWithArgumentException()
    {
        // AC-008
        await AddManyAsync(running: 3, paused: 0);
        var other = CreateRepository();
        foreach (var record in new[] { NewRecord(IdOf(1), FlowState.Running, createdMinutes: 1), NewRecord(IdOf(2), FlowState.Running, createdMinutes: 2) })
        {
            await other.AddAsync(record, CreationOf(record), CancellationToken.None);
        }

        var foreignCursor = (await other.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(1), CancellationToken.None)).Value!.NextCursor;

        var result = await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2, foreignCursor), CancellationToken.None);

        AssertFailure<ArgumentException, FlowInstancePage>(result);
    }

    [Fact]
    public async Task ListByStateAsync_WhenNoInstancesInState_ReturnsEmptyPageWithNullCursor()
    {
        await AddManyAsync(running: 2, paused: 0);

        var result = await _repository.ListByStateAsync(FlowState.Failed, new FlowInstancePageRequest(10), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(VaultHarness.Success(result).Summaries);
        Assert.Null(VaultHarness.Success(result).NextCursor);
    }

    [Fact]
    public async Task ListByStateAsync_WhenPageHoldsExactlyAllInstances_ReturnsNullCursor()
    {
        await AddManyAsync(running: 2, paused: 0);

        var result = await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(2), CancellationToken.None);

        Assert.Equal(2, result.Value!.Summaries.Count);
        Assert.Null(result.Value.NextCursor);
    }

    [Fact]
    public async Task ListByStateAsync_WhenSameCreationTime_BreaksTieById()
    {
        // Each repository defines its own id order; it must be stable and complete.
        for (var index = 1; index <= 4; index++)
        {
            await AddedAsync(NewRecord(IdOf(index * 37), FlowState.Running, createdMinutes: 0));
        }

        var all = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(10), CancellationToken.None)).Value!;
        var byOne = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = (await _repository.ListByStateAsync(FlowState.Running, new FlowInstancePageRequest(1, cursor), CancellationToken.None)).Value!;
            byOne.AddRange(page.Summaries.Select(s => s.InstanceId));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(4, byOne.Distinct().Count());
        Assert.Equal(all.Summaries.Select(s => s.InstanceId).ToArray(), byOne.ToArray());
    }

    [Fact]
    public async Task ListByStateAsync_WhenPurged_ReturnsSummaryWithPurgedAt()
    {
        await AddedAsync(NewRecord(state: FlowState.Completed));
        await _repository.PurgeAsync(InstanceId, 1, At(9), CancellationToken.None);

        var result = await _repository.ListByStateAsync(FlowState.Completed, new FlowInstancePageRequest(10), CancellationToken.None);

        var summary = Assert.Single(result.Value!.Summaries);
        Assert.Equal(InstanceId, summary.InstanceId);
        Assert.Equal(At(9), summary.PurgedAt);
        Assert.Equal(2, summary.Revision);
    }
}
