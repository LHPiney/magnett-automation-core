using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;

namespace Magnett.Automation.Server.UnitTest.Repositories;

public class InMemoryFlowRepositoryTest : FlowInstanceRepositoryContractTest
{
    protected override IFlowInstanceRepository CreateRepository() => InMemoryFlowRepository.Create();
}
