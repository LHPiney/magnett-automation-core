using System;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Server.Models.Vault;
using Moq;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Models.Vault;

public class FlowInstanceTest
{
    [Fact]
    public void Constructor_WhenFlowNull_ThrowsArgumentNullException()
    {
        // Act
        void Act() => _ = new FlowInstance(null!, 1);

        // Assert
        Assert.Throws<ArgumentNullException>(Act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WhenRevisionBelowOne_ThrowsArgumentOutOfRangeException(long revision)
    {
        // Arrange
        var flow = new Mock<IFlow>().Object;

        // Act
        void Act() => _ = new FlowInstance(flow, revision);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(Act);
    }

    [Fact]
    public void With_WhenRevisionBelowOne_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var instance = new FlowInstance(new Mock<IFlow>().Object, 1);

        // Act
        void Act() => _ = instance with { Revision = 0 };

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(Act);
    }
}
