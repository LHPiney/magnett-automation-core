using System;
using System.Threading.Tasks;
using Moq;
using Xunit;

using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Runtimes.Implementations;

public class FlowRunnerTest
{
    private static readonly CommonNamedKey InitialNodeKey = CommonNamedKey.Create("InitialNode");
    private static readonly CommonNamedKey SecondNodeKey  = CommonNamedKey.Create("SecondNode");

    [Fact]
    public void Create_WhenDefinitionIsNull_ThrowException()
    {
        var eventBus = new Mock<IEventBus>();   
        
        Assert.Throws<ArgumentNullException>(() =>
            FlowRunner.Create(null!, Context.Create(eventBus.Object)));
    }
        
    [Fact]
    public void Create_WhenContextIsNull_ThrowException()
    {
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
            
        Assert.Throws<ArgumentNullException>(() =>
            FlowRunner.Create(definition.Object, null!));
    }
        
    [Fact]
    public void Create_WhenDefinitionIsValid_ReturnInstance()
    {
        var eventBus = new Mock<IEventBus>();   
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode)
            .Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
            
        var instance = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object));
            
        Assert.NotNull(instance);
        Assert.IsAssignableFrom<IFlowRunner>(instance);
    }

    [Fact]
    public async Task Start_WhenStartNodeKeyGiven_ExecutesThatNodeFirst()
    {
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
        definition.Setup(mock => mock.GetNode(SecondNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(SecondNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object), SecondNodeKey);

        await runner.Start();

        definition.Verify(mock => mock.GetNode(InitialNodeKey), Times.Never);
        definition.Verify(mock => mock.GetNode(SecondNodeKey), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Start_WhenRestoredWithPendingNode_RunsItFirst()
    {
        // AC-009 (Core side): a runner restored at the pending node of a paused instance has no
        // pause request, so Start runs that node and returns its exit.
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.GetNode(SecondNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(SecondNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object), SecondNodeKey);

        var exit = await runner.Start();

        Assert.Equal(ExitState.Completed, exit.State);
        definition.Verify(mock => mock.GetNode(SecondNodeKey, It.IsAny<string>()), Times.Once);
        definition.Verify(mock => mock.GetNode(InitialNodeKey, It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Start_WhenPauseRequestedDuringNode_FinishesNodeAndExitsPaused()
    {
        // AC-003: the running node finishes, and the next node does not start.
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object));

        // The lookup of the next node runs after the first node has finished.
        definition.Setup(mock => mock.GetNode(InitialNodeKey, It.IsAny<string>()))
            .Callback(() => runner.RequestPause())
            .Returns(NodeDefinition.Create<NodeFake>(SecondNodeKey));

        var exit = await runner.Start();

        Assert.Equal(ExitState.Paused, exit.State);
        Assert.Equal(SecondNodeKey.Name, exit.Code);
    }

    [Fact]
    public async Task Resume_WhenPaused_RunsPendingNodeFirstWithoutRepeatingNode()
    {
        // AC-004: the pending node runs first after resume, and the finished node does not run again.
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object));
        definition.Setup(mock => mock.GetNode(InitialNodeKey, It.IsAny<string>()))
            .Callback(() => runner.RequestPause())
            .Returns(NodeDefinition.Create<NodeFake>(SecondNodeKey));
        var paused = await runner.Start();

        var resumed = runner.Resume();
        var exit = await runner.Start();

        Assert.Equal(ExitState.Paused, paused.State);
        Assert.True(resumed.IsSuccess);
        Assert.Equal(ExitState.Completed, exit.State);
        definition.Verify(mock => mock.GetNode(InitialNodeKey, It.IsAny<string>()), Times.Once);
        definition.Verify(mock => mock.GetNode(SecondNodeKey, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Start_WhenPauseRequestedBeforeRun_ReturnsPausedWithoutRunningNode()
    {
        // AC-015: no node runs. The lookup for the next node is only reached after a node runs,
        // so its absence proves the initial node did not execute.
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object));
        runner.RequestPause();

        var exit = await runner.Start();

        Assert.Equal(ExitState.Paused, exit.State);
        Assert.Equal(InitialNodeKey.Name, exit.Code);
        definition.Verify(mock => mock.GetNode(InitialNodeKey, It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void Resume_WhenCalledTwice_SecondCallReturnsFailure()
    {
        // AC-010: the pause request is cleared by the first Resume.
        var eventBus = new Mock<IEventBus>();
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(InitialNodeKey);
        definition.Setup(mock => mock.GetNode(InitialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(InitialNodeKey));
        var runner = FlowRunner.Create(definition.Object, Context.Create(eventBus.Object));
        runner.RequestPause();

        var first = runner.Resume();
        var second = runner.Resume();

        Assert.True(first.IsSuccess);
        Assert.True(second.IsFailure);
    }
}
