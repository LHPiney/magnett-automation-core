using System;
using System.Collections.Generic;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.UnitTest.Snapshots.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Snapshots;

public class FlowSnapshotFormatTest
{
    [Fact]
    public void Read_WhenWrittenByConsumerFormat_ReturnsSameSnapshot()
    {
        // Arrange
        IFlowSnapshotFormat format = new FakeFlowSnapshotFormat();
        var snapshot = new FlowSnapshot(
            Guid.Parse("2f6c0000-0000-0000-0000-000000000001"),
            Magnett.Automation.Server.Models.Vault.FlowState.Running,
            "wait-manager",
            "order-approval",
            3,
            Guid.Parse("7c200000-0000-0000-0000-000000000002"),
            new DateTime(2026, 11, 28, 9, 50, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc),
            new List<SnapshotNode>
            {
                new(null, "buyer", SnapshotType.ForValue(typeof(string)), null, null, null, "Ana"),
            });

        // Act
        var written = format.Write(snapshot);
        var read = format.Read(written.Value!);

        // Assert
        Assert.True(written.IsSuccess);
        Assert.True(read.IsSuccess);
        Assert.Equal(snapshot.InstanceId, read.Value!.InstanceId);
        Assert.Equal(snapshot.State, read.Value.State);
        Assert.Equal("Ana", read.Value.Nodes[0].Value);
    }
}
