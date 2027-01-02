using System;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Models;

public class FlowOutputPathTest
{
    [Fact]
    public void Equals_WhenNamesAndScopesAreEqual_ReturnsTrue()
    {
        // Arrange
        var path = PathOf(("order", "sales"), ("buyer", "default"));
        var other = PathOf(("order", "sales"), ("buyer", "default"));

        // Act
        var equal = path.Equals(other);

        // Assert
        Assert.True(equal);
    }

    [Fact]
    public void Equals_WhenNameIsDifferent_ReturnsFalse()
    {
        // Arrange
        var path = PathOf(("order", "default"), ("buyer", "default"));
        var other = PathOf(("order", "default"), ("total", "default"));

        // Act
        var equal = path.Equals(other);

        // Assert
        Assert.False(equal);
    }

    [Fact]
    public void Equals_WhenScopeIsDifferent_ReturnsFalse()
    {
        // Arrange
        var path = PathOf(("buyer", "default"));
        var other = PathOf(("buyer", "sales"));

        // Act
        var equal = path.Equals(other);

        // Assert
        Assert.False(equal);
    }

    [Fact]
    public void Equals_WhenOtherIsNull_ReturnsFalse()
    {
        // Arrange
        var path = PathOf(("buyer", "default"));

        // Act
        var equal = path.Equals(null);

        // Assert
        Assert.False(equal);
    }

    [Fact]
    public void GetHashCode_WhenPathsAreEqual_ReturnsSameValue()
    {
        // Arrange
        var path = PathOf(("order", "sales"), ("buyer", "default"));
        var other = PathOf(("order", "sales"), ("buyer", "default"));

        // Act
        var hash = path.GetHashCode();
        var otherHash = other.GetHashCode();

        // Assert
        Assert.Equal(hash, otherHash);
    }

    [Fact]
    public void Key_WhenPathHasSeveralNames_JoinsNamesWithDots()
    {
        // Arrange
        var path = PathOf(("order", "sales"), ("buyer", "default"), ("name", "default"));

        // Act
        var key = path.Key;

        // Assert
        Assert.Equal("order.buyer.name", key);
    }

    [Fact]
    public void Constructor_WhenNamesIsNull_ThrowsArgumentNullException()
    {
        // Act
        // The null breaks the contract on purpose: a caller without nullable checks can do it.
        var create = () => new FlowOutputPath(null!);

        // Assert
        Assert.Throws<ArgumentNullException>("names", create);
    }

    [Fact]
    public void Constructor_WhenOneNameIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        // The null breaks the contract on purpose: a caller without nullable checks can do it.
        CommonNamedKey[] names = [CommonNamedKey.Create("order"), null!];

        // Act
        var create = () => new FlowOutputPath(names);

        // Assert
        Assert.Throws<ArgumentNullException>("names", create);
    }

    [Fact]
    public void Constructor_WhenNameIsContextField_StoresPlainCommonNamedKey()
    {
        // Arrange
        var field = ContextField<string>.WithName("buyer");

        // Act
        var path = new FlowOutputPath([field]);

        // Assert: IsType checks the exact runtime type.
        var name = Assert.IsType<CommonNamedKey>(Assert.Single(path.Names));
        Assert.Equal(CommonNamedKey.Create("buyer"), name);
    }

    private static FlowOutputPath PathOf(params (string Name, string Scope)[] names) =>
        new(Array.ConvertAll(names, name => CommonNamedKey.Create(name.Name, name.Scope)));
}
