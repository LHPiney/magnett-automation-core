using System;
using Magnett.Automation.Server.Repositories;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Repositories;

public class FlowInstancePageRequestTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public void Constructor_WhenPageSizeOutOfRange_ThrowsArgumentOutOfRangeException(int pageSize)
    {
        // Act
        void Act() => _ = new FlowInstancePageRequest(pageSize);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(Act);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void Constructor_WhenPageSizeAtBounds_Succeeds(int pageSize)
    {
        // Act
        var request = new FlowInstancePageRequest(pageSize, "cursor");

        // Assert
        Assert.Equal(pageSize, request.PageSize);
        Assert.Equal("cursor", request.Cursor);
    }
}
