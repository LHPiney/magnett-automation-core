using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;
using Moq;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Runtimes.Implementations;

public class FlowTest
{
    #region Completed
    [Fact]
    public void Create_WhenInvoke_WhenFlowRunnerIsNull_ThrowsException()
    {
        Assert.Throws<ArgumentNullException>(() => 
            Flow.Create(null!));
    }
        
    [Fact]
    public void Create_WhenInvoke_WhenFlowRunnerIsValid_ReturnInstance()
    {
        var flowRunner = new Mock<IFlowRunner>();
        var instance = Flow.Create(flowRunner.Object);
            
        Assert.NotNull(instance);
        Assert.IsAssignableFrom<IFlow>(instance);
    }

    [Fact]
    public void Create_WhenInvoke_NewIdIsAssigned()
    {
        var flowRunner = new Mock<IFlowRunner>();
        var instance = Flow.Create(flowRunner.Object);

        Assert.NotEqual(Guid.Empty, instance.Id);
    }
    #endregion
       
    [Fact]
    public void Run_WhenGetContext_FlowRunnerGetContextIsCalled()
    {
        var eventBus = new Mock<IEventBus>();   
        var context = Context.Create(eventBus.Object);
        var flowRunner = new Mock<IFlowRunner>();

        flowRunner.SetupGet(mock => mock.Context)
            .Returns(context);

        _ = Flow.Create(flowRunner.Object).Context;
            
        flowRunner.VerifyGet(mock => mock.Context, Times.Once);
    }
        
    [Fact]
    public async Task Run_WhenInvoke_FlowRunnerStartIsCalled()
    {
        var flowRunner = new Mock<IFlowRunner>();

        flowRunner.Setup(mock => mock.Start(It.IsAny<CancellationToken>()))
            .ReturnsAsync(NodeExit.Completed("Ok"));

        var flow = Flow.Create(flowRunner.Object);
            
        _ = await flow.Run();
            
        flowRunner.Verify(mock => mock.Start(It.IsAny<CancellationToken>()), Times.Once);
    }
        
    [Fact]
    public async Task Run_WhenInvoke_ReturnsFlowRunnerStart()
    {
        const string code = "ok";
        var flowRunner = new Mock<IFlowRunner>();

        flowRunner.Setup(mock => mock.Start(It.IsAny<CancellationToken>()))
            .ReturnsAsync(NodeExit.Completed(code));

        var flow =  Flow.Create(flowRunner.Object);
        var response = await flow.Run();

        Assert.NotNull(response);
        Assert.Equal(code, response.Code);
    }       

    [Fact]
    public void Create_WhenIdGiven_KeepsId()
    {
        var id = Guid.NewGuid();
        var flowRunner = new Mock<IFlowRunner>();

        var instance = Flow.Create(id, flowRunner.Object);

        Assert.Equal(id, instance.Id);
    }

    [Fact]
    public void Resume_WhenNoMarkSet_ReturnsFailure()
    {
        // AC-010: Resume fails when no pause request is set.
        var eventBus = new Mock<IEventBus>();
        var initialNodeKey = CommonNamedKey.Create("InitialNode");
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.Setup(mock => mock.InitialNode).Returns(initialNodeKey);
        definition.Setup(mock => mock.GetNode(initialNodeKey))
            .Returns(NodeDefinition.Create<NodeFake>(initialNodeKey));
        var flow = Flow.Create(FlowRunner.Create(definition.Object, Context.Create(eventBus.Object)));

        var result = flow.Resume();

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Pause_WhenCalled_RequestsPauseOnRunner()
    {
        var flowRunner = new Mock<IFlowRunner>();
        flowRunner.Setup(mock => mock.RequestPause()).Returns(Result.Success());
        var flow = Flow.Create(flowRunner.Object);

        var result = flow.Pause();

        Assert.True(result.IsSuccess);
        flowRunner.Verify(mock => mock.RequestPause(), Times.Once);
    }

    [Fact]
    public void CurrentNodeKey_WhenRunnerAtNode_ReturnsRunnerKey()
    {
        var nodeKey = CommonNamedKey.Create("CurrentNode");
        var flowRunner = new Mock<IFlowRunner>();
        flowRunner.SetupGet(mock => mock.CurrentNodeKey).Returns(nodeKey);
        var flow = Flow.Create(flowRunner.Object);

        var currentNodeKey = flow.CurrentNodeKey;

        Assert.Equal(nodeKey, currentNodeKey);
    }
}
