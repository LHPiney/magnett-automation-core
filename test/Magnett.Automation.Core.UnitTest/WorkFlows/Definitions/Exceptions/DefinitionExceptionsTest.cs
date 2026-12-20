using System;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Exceptions;

public class DefinitionExceptionsTest
{
    [Fact]
    public void Constructor_WhenKeyAndVersionGiven_ExposesThemAndNamesThemInMessage()
    {
        var notFound = new DefinitionNotFoundException("order", 3);
        var exists = new DefinitionAlreadyExistsException("order", 3);

        Assert.IsAssignableFrom<Exception>(notFound);
        Assert.Equal("order", notFound.Key);
        Assert.Equal(3, notFound.Version);
        Assert.Contains("order", notFound.Message);
        Assert.Contains("3", notFound.Message);

        Assert.IsAssignableFrom<Exception>(exists);
        Assert.Equal("order", exists.Key);
        Assert.Equal(3, exists.Version);
        Assert.Contains("order", exists.Message);
        Assert.Contains("3", exists.Message);
    }

    [Fact]
    public void Constructor_WhenNotFoundVersionIsNull_NamesLatestVersionInMessage()
    {
        var notFound = new DefinitionNotFoundException("order", null);

        Assert.Null(notFound.Version);
        Assert.Contains("order", notFound.Message);
        Assert.Contains("latest version", notFound.Message);
    }
}
