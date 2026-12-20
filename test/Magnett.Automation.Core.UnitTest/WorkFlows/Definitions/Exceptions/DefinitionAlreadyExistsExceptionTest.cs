using System;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Exceptions;

public class DefinitionAlreadyExistsExceptionTest
{
    [Fact]
    public void Constructor_WhenKeyAndVersionGiven_ExposesThemAndNamesThemInMessage()
    {
        var exists = new DefinitionAlreadyExistsException("order", 3);

        Assert.IsAssignableFrom<Exception>(exists);
        Assert.Equal("order", exists.Key);
        Assert.Equal(3, exists.Version);
        Assert.Contains("order", exists.Message);
        Assert.Contains("3", exists.Message);
    }
}
