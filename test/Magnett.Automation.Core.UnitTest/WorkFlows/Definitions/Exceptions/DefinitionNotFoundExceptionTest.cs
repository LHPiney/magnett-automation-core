using System;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Exceptions;

public class DefinitionNotFoundExceptionTest
{
    [Fact]
    public void Constructor_WhenKeyAndVersionGiven_ExposesThemAndNamesThemInMessage()
    {
        var notFound = new DefinitionNotFoundException("order", 3);

        Assert.IsAssignableFrom<Exception>(notFound);
        Assert.Equal("order", notFound.Key);
        Assert.Equal(3, notFound.Version);
        Assert.Contains("order", notFound.Message);
        Assert.Contains("3", notFound.Message);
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
