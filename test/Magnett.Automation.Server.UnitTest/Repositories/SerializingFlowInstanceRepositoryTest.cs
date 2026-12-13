using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.UnitTest.Fakes;

namespace Magnett.Automation.Server.UnitTest.Repositories;

public class SerializingFlowInstanceRepositoryTest : FlowInstanceRepositoryContractTest
{
    protected override IFlowInstanceRepository CreateRepository() => new SerializingFlowInstanceRepository();
}
