using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// Stores flow instances as records that hold an encrypted snapshot, so a repository never
/// sees flow data in clear. Each write is atomic: a reader sees a record, and the transition
/// written with it, before or after the call, never a mix.
/// </summary>
/// <remarks>
/// Not-found and conflict outcomes are failures that carry a <see cref="FlowInstanceNotFoundException"/>
/// or a <see cref="FlowInstanceConflictException"/>; they are not thrown. Invalid arguments throw.
/// Implementations copy payload bytes on write and on read. A record also carries
/// <see cref="FlowInstanceRecord.OutputPayload"/>, clear bytes that a repository does not read: it
/// stores them on add and on update as given (null included), returns them on read, and keeps them
/// when a purge clears the payload. Run the contract test suite against
/// every implementation.
/// </remarks>
public interface IFlowInstanceRepository
{
    /// <summary>
    /// Stores a new instance at revision 1, together with its first transition. The revision of
    /// <paramref name="record"/> is ignored.
    /// </summary>
    /// <param name="record">The record to store. It must not be purged and must have a payload.</param>
    /// <param name="transition">The creation transition. Its instance id must equal the record's and its revision must be 1.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A success, or a failure carrying a <see cref="FlowInstanceConflictException"/> when the id is already stored, purged or not.</returns>
    /// <exception cref="ArgumentNullException">The record or the transition is null.</exception>
    /// <exception cref="ArgumentException">The record is purged, has no payload, or the transition does not match it.</exception>
    Task<Result> AddAsync(FlowInstanceRecord record, FlowInstanceTransition transition, CancellationToken ct);

    /// <summary>
    /// Reads a record.
    /// </summary>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The record, or a failure carrying a <see cref="FlowInstanceNotFoundException"/>.</returns>
    Task<Result<FlowInstanceRecord>> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Replaces the stored record when the stored revision equals <paramref name="expectedRevision"/>,
    /// and stores revision <paramref name="expectedRevision"/> + 1. The definition key, the definition
    /// version and the creation time of the stored record are kept, whatever <paramref name="record"/> says.
    /// </summary>
    /// <param name="record">The new content. It must not be purged and must have a payload.</param>
    /// <param name="expectedRevision">Revision the caller read.</param>
    /// <param name="transition">
    /// The state change written in the same call, or null when the state does not change. Its instance id
    /// must equal the record's and its revision must be <paramref name="expectedRevision"/> + 1.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A success, or a failure carrying a <see cref="FlowInstanceNotFoundException"/>, or a
    /// <see cref="FlowInstanceConflictException"/> when the revision is stale or the stored record is purged.
    /// Nothing changes on a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">The record is null.</exception>
    /// <exception cref="ArgumentException">The record is purged, has no payload, or the transition does not match it.</exception>
    Task<Result> UpdateAsync(FlowInstanceRecord record, long expectedRevision, FlowInstanceTransition? transition, CancellationToken ct);

    /// <summary>
    /// Removes the payload of a record when the stored revision equals <paramref name="expectedRevision"/>,
    /// sets its purge time and its update time to <paramref name="purgedAt"/>, and stores revision
    /// <paramref name="expectedRevision"/> + 1. It checks no state and appends no transition; the caller decides
    /// whether the instance may be purged.
    /// </summary>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="expectedRevision">Revision the caller read.</param>
    /// <param name="purgedAt">Purge time, in UTC.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A success, or a failure carrying a <see cref="FlowInstanceNotFoundException"/>, or a
    /// <see cref="FlowInstanceConflictException"/> when the revision is stale or the record is already purged.
    /// </returns>
    Task<Result> PurgeAsync(Guid id, long expectedRevision, DateTime purgedAt, CancellationToken ct);

    /// <summary>
    /// Lists the summaries of the instances in a state, ordered by creation time and then by instance id.
    /// A purged instance is listed with its purge time.
    /// </summary>
    /// <param name="state">State to list.</param>
    /// <param name="request">Page size and cursor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The page, whose cursor is null on the last page, or a failure carrying an
    /// <see cref="ArgumentException"/> when the cursor was not produced by this repository.
    /// </returns>
    Task<Result<FlowInstancePage>> ListByStateAsync(FlowState state, FlowInstancePageRequest request, CancellationToken ct);

    /// <summary>
    /// Reads one page of the transitions of an instance, in revision order. A purged instance keeps its
    /// transitions. Read the next page with the cursor of the previous one, until the cursor is null.
    /// </summary>
    /// <remarks>
    /// Breaking change in Server 1.0.0: the method was <c>GetTransitionsAsync(Guid, CancellationToken)</c>, which
    /// returned the whole list. Migration: pass <c>new FlowInstancePageRequest(500)</c> and follow
    /// <see cref="FlowInstanceTransitionPage.NextCursor"/> until it is null.
    /// </remarks>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="request">Page size and cursor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The page, whose cursor is null on the last page. A failure carries a
    /// <see cref="FlowInstanceNotFoundException"/> when the id is not stored, which takes precedence over
    /// the cursor, or an <see cref="ArgumentException"/> when the cursor was not produced by this
    /// repository for this instance.
    /// </returns>
    /// <exception cref="ArgumentNullException">The request is null.</exception>
    Task<Result<FlowInstanceTransitionPage>> GetTransitionsAsync(Guid id, FlowInstancePageRequest request, CancellationToken ct);
}
