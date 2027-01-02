using System.Threading.Tasks;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Moq;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions;

public class InMemoryFlowDefinitionRepositoryTest : FlowDefinitionRepositoryContractTest
{
    protected override IFlowDefinitionRepository CreateRepository()
    {
        return new InMemoryFlowDefinitionRepository();
    }

    [Fact]
    public async Task AddAsync_WhenDefinitionIsMock_StoresIt()
    {
        var repository = CreateRepository();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.SetupGet(d => d.Key).Returns("mock-flow");
        definition.SetupGet(d => d.Version).Returns(1);

        var added = await repository.AddAsync(definition.Object);
        var result = await repository.GetAsync("mock-flow");

        Assert.True(added.IsSuccess);
        Assert.True(result.IsSuccess);
        Assert.Same(definition.Object, result.Value);
    }
}
