using System;
using System.Collections.Concurrent;
using System.Text;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server.UnitTest.Snapshots.Fakes;

/// <summary>
/// A consumer-supplied format. It writes a short marker and keeps the snapshot in memory,
/// so the test proves that a format other than JSON can be used through the interface.
/// </summary>
public sealed class FakeFlowSnapshotFormat : IFlowSnapshotFormat
{
    private static readonly ConcurrentDictionary<string, FlowSnapshot> Stored = new();

    public Result<ReadOnlyMemory<byte>> Write(FlowSnapshot snapshot)
    {
        var key = Guid.NewGuid().ToString("N");
        Stored[key] = snapshot;
        return Result<ReadOnlyMemory<byte>>.Success(Encoding.UTF8.GetBytes("fake:" + key));
    }

    public Result<FlowSnapshot> Read(ReadOnlyMemory<byte> content)
    {
        var key = Encoding.UTF8.GetString(content.Span).Replace("fake:", string.Empty);
        return Stored.TryGetValue(key, out var snapshot)
            ? Result<FlowSnapshot>.Success(snapshot)
            : Result<FlowSnapshot>.Failure("Unknown fake snapshot.");
    }
}
