using System;
using Magnett.Automation.Server.Snapshots;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Snapshots;

public class SnapshotKeyTest
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WhenKeyIdEmpty_ThrowsArgumentException(string? keyId)
    {
        // Act
        void Act() => _ = new SnapshotKey(keyId!, new byte[32]);

        // Assert
        Assert.ThrowsAny<ArgumentException>(Act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void Constructor_WhenMaterialNot32Bytes_ThrowsArgumentException(int length)
    {
        // Act
        void Act() => _ = new SnapshotKey("key-a", new byte[length]);

        // Assert
        Assert.Throws<ArgumentException>(Act);
    }

    [Fact]
    public void Constructor_WhenMaterialNull_ThrowsArgumentNullException()
    {
        // Act
        void Act() => _ = new SnapshotKey("key-a", null!);

        // Assert
        Assert.Throws<ArgumentNullException>(Act);
    }

    [Fact]
    public void ToString_WhenCalled_ShowsOnlyKeyId()
    {
        // Arrange
        var material = new byte[32];
        Array.Fill(material, (byte)0xAB);
        var key = new SnapshotKey("key-a", material);

        // Act
        var text = key.ToString();

        // Assert
        Assert.Equal("key-a", text);
    }
}
