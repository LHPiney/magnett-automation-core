using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server;

/// <summary>
/// Vault interface for managing workflow definitions and instances.
/// This is the core interface for server-side workflow orchestration,
/// enabling persistence, recovery, and multi-instance management.
/// Designed as the foundation for SaaS workflow platforms.
/// </summary>
public interface IFlowVault
{
    /// <summary>
    /// Gets a workflow definition by key and optional version (null = latest). Fails with a
    /// <see cref="DefinitionNotFoundException"/> when the key or version is not stored.
    /// </summary>
    Task<Result<IFlowDefinition>> GetDefinitionAsync(string key, int? version, CancellationToken ct);
    
    /// <summary>
    /// Publishes a workflow definition under its own key and version and returns that version.
    /// It never replaces a stored definition: it fails with a <see cref="DefinitionAlreadyExistsException"/>
    /// when the key and version are already stored, and the vault then sends only a
    /// <c>FlowDefinitionPublishFailedEvent</c>.
    /// </summary>
    Task<Result<int>> PublishDefinitionAsync(IFlowDefinition definition, CancellationToken ct);
    
    /// <summary>
    /// Creates a new workflow instance from the latest published version of a definition.
    /// The instance is stored encrypted, at revision 1 and in the <c>Running</c> state, and can be
    /// read back later. The vault events are sent only after the write succeeds. Fails with a
    /// <see cref="DefinitionNotFoundException"/> when the key has no definition, and then sends a
    /// <c>FlowInstanceCreationFailedEvent</c>.
    /// </summary>
    /// <param name="definitionKey">Key of the definition.</param>
    /// <param name="initialContext">Context of the new instance. Its fields must be storable in a snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The instance and its revision, or a failure.</returns>
    Task<Result<FlowInstance>> CreateInstanceAsync(string definitionKey, Context initialContext, CancellationToken ct);

    /// <summary>
    /// Rebuilds a <c>Running</c> or <c>Paused</c> instance from its stored snapshot, with the stored id, context
    /// and current node. Each call returns a new flow. Fails, without an exception, when the instance is not
    /// stored, is purged, or is <c>Completed</c> or <c>Failed</c> (read its data with
    /// <see cref="GetSnapshotAsync"/>), fails with a <see cref="DefinitionNotFoundException"/> when the
    /// definition version the instance was created from is not in the repository (no fallback to another
    /// version, no event), and fails with a <see cref="FlowSnapshotException"/> when the stored
    /// snapshot cannot be decrypted or does not match its record.
    /// </summary>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The flow and the revision it was read at, or a failure.</returns>
    Task<Result<FlowInstance>> GetInstanceAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Gets the decrypted snapshot of an instance in any state. Fails when the instance is not stored or is
    /// purged, and fails with a <see cref="FlowSnapshotException"/> when the stored snapshot cannot be
    /// decrypted or does not match its record. It sends no event.
    /// </summary>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The snapshot, or a failure.</returns>
    Task<Result<FlowSnapshot>> GetSnapshotAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Lists the instances in a state, page by page, ordered by creation time and then by id. A purged
    /// instance is still listed, with its purge time. To work with an instance, ask for it by id. It sends
    /// no event.
    /// </summary>
    /// <remarks>
    /// Replaces <c>GetRunningInstancesAsync</c>. Migration: list <see cref="FlowState.Running"/> and follow
    /// <see cref="FlowInstancePage.NextCursor"/> until it is null.
    /// </remarks>
    /// <param name="state">State to list.</param>
    /// <param name="request">Page size and cursor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One page of summaries, or a failure.</returns>
    Task<Result<FlowInstancePage>> ListInstancesAsync(FlowState state, FlowInstancePageRequest request, CancellationToken ct);

    /// <summary>
    /// Gets the state history of an instance, page by page, in revision order. It works for an instance in
    /// any state, purged or not, and never opens its snapshot, so a purged or unreadable snapshot does not
    /// affect it. Nothing is thrown: when the instance is not stored the result fails and carries a
    /// <see cref="FlowInstanceNotFoundException"/>, which takes precedence over the cursor, and when the cursor
    /// was not produced for this instance it fails and carries an <see cref="ArgumentException"/>. It sends no
    /// event.
    /// </summary>
    /// <remarks>
    /// Breaking change for implementers of <see cref="IFlowVault"/>. Migration: implement the member.
    /// </remarks>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="request">Page size and cursor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One page of history entries, or a failure.</returns>
    Task<Result<FlowInstanceHistoryPage>> GetInstanceHistoryAsync(Guid id, FlowInstancePageRequest request, CancellationToken ct);

    /// <summary>
    /// Gets the output that a <c>Completed</c> or <c>Failed</c> instance stored when it finished: the values of
    /// the fields that its definition declares as output. It reads only the record, never the snapshot, so it
    /// needs no key. A finished instance with no stored output gives an empty output. Fails, without an
    /// exception, when the instance is <c>Running</c> or <c>Paused</c>, and the message names the state. Fails
    /// with a <see cref="FlowInstanceNotFoundException"/> when the instance is not stored, and with a
    /// <see cref="FlowSnapshotException"/> when the stored output cannot be read. It sends no event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The output is stored in clear text and is not authenticated. Do not declare a field that holds a secret,
    /// a credential or personal data that must stay encrypted.
    /// </para>
    /// <para>
    /// Only simple values are stored: text, booleans, numbers, <see cref="Guid"/>, dates and times, durations and
    /// enumerations. A <see cref="DateTime"/> is stored in UTC. A declared field with a value of any other type is
    /// left out when the instance finishes, and <see cref="FlowOutput.Omitted"/> does not list it here.
    /// An enumeration is readable only when its assembly is already loaded in the process, because the read never
    /// loads one. Otherwise that value is left out, its path is listed in <see cref="FlowOutput.Omitted"/>, and the
    /// other values are returned.
    /// </para>
    /// <para>
    /// Breaking change for implementers of <see cref="IFlowVault"/>. Migration: implement the member.
    /// </para>
    /// </remarks>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The stored output, or a failure.</returns>
    Task<Result<FlowOutput>> GetInstanceOutputAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Stores the flow and moves its stored state to <paramref name="state"/> in one write. The instance must
    /// be the one last returned by the vault, because the write succeeds only when the stored revision equals
    /// <see cref="FlowInstance.Revision"/>. The transition from the stored state is validated by the state
    /// machine; saving the stored state again stores the flow and succeeds. Fails, with an event
    /// <c>FlowInstanceSaveFailedEvent</c>, when the instance is not stored, is purged, is stale (a
    /// <see cref="FlowInstanceConflictException"/>), when the transition is not allowed, when a <c>Running</c>
    /// or <c>Paused</c> flow has no current node, or when the write fails. Nothing is written on a failure.
    /// </summary>
    /// <remarks>
    /// Breaking change in Server 1.0.0. Migration: pass the instance returned by the last create, get,
    /// restore or save, and keep the instance that this call returns.
    /// </remarks>
    /// <param name="instance">The flow and the revision it was read at.</param>
    /// <param name="state">The state to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The same flow with the new revision, or a failure.</returns>
    Task<Result<FlowInstance>> SaveInstanceAsync(FlowInstance instance, FlowState state, CancellationToken ct);

    /// <summary>
    /// Rebuilds a workflow instance from a snapshot and stores it, so that later
    /// <see cref="SaveInstanceAsync"/> calls validate from the snapshot state. The restored flow keeps
    /// the snapshot id and context, and starts at the snapshot's current node. The snapshot is encrypted as
    /// given. Fails when the snapshot state is <c>Completed</c> or <c>Failed</c>, when the snapshot
    /// has no current node, with a <see cref="DefinitionNotFoundException"/> when the definition version it
    /// refers to is not in the repository (nothing is written and no event is sent), when that node is not
    /// in that version, or with a
    /// <see cref="FlowInstanceConflictException"/> when the id is already stored, purged or not.
    /// </summary>
    /// <param name="snapshot">Snapshot to restore.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The restored flow at revision 1, or a failure.</returns>
    Task<Result<FlowInstance>> RestoreInstanceAsync(FlowSnapshot snapshot, CancellationToken ct);

    /// <summary>
    /// Removes the stored snapshot of a <c>Completed</c> or <c>Failed</c> instance. Its summary and its
    /// transitions stay as the record of how it ended. Fails, and changes nothing, for any other state, and
    /// with a <see cref="FlowSnapshotException"/> when the stored snapshot cannot be decrypted or does not
    /// match its record. Purging an instance that is already purged succeeds and changes nothing. A purge
    /// fails with a <see cref="FlowInstanceConflictException"/> when a save wins the race. After the repository
    /// confirms a purge the vault sends one <see cref="Events.FlowInstancePurgedEvent"/>. A failed purge and a purge of an
    /// instance that is already purged send none. A failure to publish the event does not fail the purge.
    /// </summary>
    /// <param name="id">Identifier of the instance.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A success, or a failure.</returns>
    Task<Result> PurgeInstanceAsync(Guid id, CancellationToken ct);
}
