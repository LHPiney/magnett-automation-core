using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Xunit;
using System.Text;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;

namespace Magnett.Automation.Server.UnitTest.Repositories;

public class InMemoryFlowRepositoryTest : FlowInstanceRepositoryContractTest
{
    protected override IFlowInstanceRepository CreateRepository() => InMemoryFlowRepository.Create();

    [Fact]
    public async Task GetTransitionsAsync_WhenCursorRevisionIsChangedKeepingSignature_FailsWithArgumentException()
    {
        // AC-013
        await AddedWithTransitionsAsync(5);
        var cursor = (await PageOfAsync(2)).NextCursor;
        Assert.NotNull(cursor);
        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
        parts[2] = "1";
        var tampered = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join('|', parts)));

        var result = await ReadWithCursorAsync(InstanceId, tampered);

        Assert.True(result.IsFailure);
        Assert.IsType<ArgumentException>(result.Exception);
    }

    private static FlowInstanceRecord RecordWithOutput() => new(
        InstanceId, FlowState.Completed, "order-approval", 3, 1,
        new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc),
        null, "A", new byte[] { 1, 2, 3 }, new byte[] { 7, 8, 9 });

    private static async Task<IFlowInstanceRepository> PurgedRepositoryAsync()
    {
        var repository = InMemoryFlowRepository.Create();
        var record = RecordWithOutput();
        await repository.AddAsync(
            record, new FlowInstanceTransition(InstanceId, null, record.State, 1, record.CreatedAt), CancellationToken.None);
        await repository.PurgeAsync(InstanceId, 1, record.CreatedAt.AddMinutes(9), CancellationToken.None);
        return repository;
    }

    [Fact]
    public async Task PurgeAsync_WhenRecordHasOutput_KeepsOutputAndClearsPayload()
    {
        // AC-020
        var repository = await PurgedRepositoryAsync();

        var stored = await repository.GetAsync(InstanceId, CancellationToken.None);

        Assert.Null(stored.Value!.Payload);
        Assert.NotNull(stored.Value.PurgedAt);
        Assert.Equal(new byte[] { 7, 8, 9 }, stored.Value.OutputPayload);
    }

    [Fact]
    public async Task UpdateAsync_WhenRecordIsPurged_StillRejectsWrite()
    {
        // AC-020: the purge rule is unchanged by the output field.
        var repository = await PurgedRepositoryAsync();

        var result = await repository.UpdateAsync(RecordWithOutput(), 2, null, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceConflictException>(result.Exception);
    }
}
