using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// Wraps a repository and lets a test see what the vault handed to it, change what
/// <see cref="GetAsync"/> returns, run code between a read and an update, or make a call fail.
/// </summary>
public sealed class ObservedFlowInstanceRepository(IFlowInstanceRepository inner) : IFlowInstanceRepository
{
    public List<string> Calls { get; } = new();

    /// <summary>Copies of every payload handed to <see cref="AddAsync"/> or <see cref="UpdateAsync"/>.</summary>
    public List<byte[]> Payloads { get; } = new();

    /// <summary>Every record handed to <see cref="AddAsync"/> or <see cref="UpdateAsync"/>.</summary>
    public List<FlowInstanceRecord> WrittenRecords { get; } = new();

    /// <summary>Changes the record that <see cref="GetAsync"/> returns.</summary>
    public Func<FlowInstanceRecord, FlowInstanceRecord>? AlterGetResult { get; set; }

    /// <summary>Runs at the start of <see cref="UpdateAsync"/>, after the vault has read the record.</summary>
    public Func<Task>? BeforeUpdate { get; set; }

    /// <summary>Runs at the end of <see cref="UpdateAsync"/>, once the write has completed.</summary>
    public Action? AfterUpdate { get; set; }

    public string? GetFailure { get; set; }

    public string? AddFailure { get; set; }

    public string? UpdateFailure { get; set; }

    public Task<Result> AddAsync(FlowInstanceRecord record, FlowInstanceTransition transition, CancellationToken ct)
    {
        Calls.Add(nameof(AddAsync));
        Observe(record);
        return AddFailure is null ? inner.AddAsync(record, transition, ct) : Task.FromResult(Result.Failure(AddFailure));
    }

    public async Task<Result<FlowInstanceRecord>> GetAsync(Guid id, CancellationToken ct)
    {
        Calls.Add(nameof(GetAsync));
        if (GetFailure is not null)
        {
            return Result<FlowInstanceRecord>.Failure(GetFailure);
        }

        var result = await inner.GetAsync(id, ct);
        if (result.IsFailure || AlterGetResult is null)
        {
            return result;
        }

        return Result<FlowInstanceRecord>.Success(AlterGetResult(result.Value));
    }

    public async Task<Result> UpdateAsync(
        FlowInstanceRecord record,
        long expectedRevision,
        FlowInstanceTransition? transition,
        CancellationToken ct)
    {
        Calls.Add(nameof(UpdateAsync));
        Observe(record);
        if (BeforeUpdate is not null)
        {
            await BeforeUpdate();
        }

        var result = UpdateFailure is null
            ? await inner.UpdateAsync(record, expectedRevision, transition, ct)
            : Result.Failure(UpdateFailure);
        AfterUpdate?.Invoke();
        return result;
    }

    public Task<Result> PurgeAsync(Guid id, long expectedRevision, DateTime purgedAt, CancellationToken ct)
    {
        Calls.Add(nameof(PurgeAsync));
        return inner.PurgeAsync(id, expectedRevision, purgedAt, ct);
    }

    public Task<Result<FlowInstancePage>> ListByStateAsync(FlowState state, FlowInstancePageRequest request, CancellationToken ct)
    {
        Calls.Add(nameof(ListByStateAsync));
        return inner.ListByStateAsync(state, request, ct);
    }

    public Task<Result<FlowInstanceTransitionPage>> GetTransitionsAsync(
        Guid id,
        FlowInstancePageRequest request,
        CancellationToken ct)
    {
        Calls.Add(nameof(GetTransitionsAsync));
        return inner.GetTransitionsAsync(id, request, ct);
    }

    private void Observe(FlowInstanceRecord record)
    {
        WrittenRecords.Add(record);
        if (record.Payload is not null)
        {
            Payloads.Add((byte[])record.Payload.Clone());
        }
    }
}
