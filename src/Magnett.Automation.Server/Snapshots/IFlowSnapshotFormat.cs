using System;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// Format of a flow snapshot on disk or in a database. The library provides a JSON
/// implementation, and a consumer can supply another format.
/// </summary>
public interface IFlowSnapshotFormat
{
    /// <summary>
    /// Writes a snapshot in this format.
    /// </summary>
    /// <param name="snapshot">Snapshot to write.</param>
    /// <returns>The written bytes, or a failure carrying a <see cref="FlowSnapshotException"/>.</returns>
    Result<ReadOnlyMemory<byte>> Write(FlowSnapshot snapshot);

    /// <summary>
    /// Reads a snapshot written in this format.
    /// </summary>
    /// <param name="content">Bytes of the snapshot.</param>
    /// <returns>The snapshot, or a failure carrying a <see cref="FlowSnapshotException"/>.</returns>
    Result<FlowSnapshot> Read(ReadOnlyMemory<byte> content);
}
