using Xunit;

namespace Magnett.Automation.Core.UnitTest;

// Throwaway test for spec 002, AC-003. Must never be merged.
public class CiForcedFailureCheckTest
{
    [Fact]
    public void ForcedFailure_ShouldMakeWorkflowFail()
    {
        Assert.True(false, "Forced failure to verify that CI turns red. Do not merge.");
    }
}
