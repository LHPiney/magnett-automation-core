using System;
using System.Threading.Tasks;
using Xunit;
using System.Text;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;

namespace Magnett.Automation.Server.UnitTest.Repositories;

public class InMemoryFlowRepositoryTest : FlowInstanceRepositoryContractTest
{
    protected override IFlowInstanceRepository CreateRepository() => InMemoryFlowRepository.Create();

    [Fact]
    public async Task GetTransitionsAsync_WhenCursorRevisionIsChangedKeepingSignature_FailsWithArgumentException()
    {
        // AC-013
        await AddedWithTransitionsAsync(5);
        var cursor = (await PageOfAsync(2)).NextCursor;
        Assert.NotNull(cursor);
        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
        parts[2] = "1";
        var tampered = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join('|', parts)));

        var result = await ReadWithCursorAsync(InstanceId, tampered);

        Assert.True(result.IsFailure);
        Assert.IsType<ArgumentException>(result.Exception);
    }
}
