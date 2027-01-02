using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);
        var instance = Flow.Create(flowRunner.Object);
            
        Assert.NotNull(instance);
        Assert.IsAssignableFrom<IFlow>(instance);
    }

    [Fact]
    public void Create_WhenInvoke_NewIdIsAssigned()
    {
        var flowRunner = new Mock<IFlowRunner>();
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);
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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);

        flowRunner.SetupGet(mock => mock.Context)
            .Returns(context);

        _ = Flow.Create(flowRunner.Object).Context;
            
        flowRunner.VerifyGet(mock => mock.Context, Times.Once);
    }
        
    [Fact]
    public async Task Run_WhenInvoke_FlowRunnerStartIsCalled()
    {
        var flowRunner = new Mock<IFlowRunner>();
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);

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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);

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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);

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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);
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
        flowRunner.SetupGet(mock => mock.OutputPaths).Returns([]);
        flowRunner.SetupGet(mock => mock.CurrentNodeKey).Returns(nodeKey);
        var flow = Flow.Create(flowRunner.Object);

        var currentNodeKey = flow.CurrentNodeKey;

        Assert.Equal(nodeKey, currentNodeKey);
    }

    #region GetOutput

    private static readonly CommonNamedKey FirstNodeKey = CommonNamedKey.Create("FirstNode");
    private static readonly CommonNamedKey LastNodeKey = CommonNamedKey.Create("LastNode");
    private static readonly ContextField<int> Total = ContextField<int>.WithName("total");
    private static readonly ContextField<string> Internal = ContextField<string>.WithName("internal");

    // AC-007
    [Fact]
    public async Task GetOutput_WhenFlowFinished_ReturnsDeclaredValuesOfContext()
    {
        var context = await CreateContextAsync();
        var flow = CreateFlow<NodeScriptedFake>(context);
        await flow.Run();

        var output = flow.GetOutput();

        Assert.True(output.IsSuccess);
        Assert.Equal(new Dictionary<string, object?> { ["total"] = 42 }, output.Value?.Values);
    }

    // AC-008
    [Theory]
    [InlineData(UnfinishedCase.NotStarted)]
    [InlineData(UnfinishedCase.Running)]
    [InlineData(UnfinishedCase.PauseRequested)]
    [InlineData(UnfinishedCase.ExceptionEscapedRun)]
    public async Task GetOutput_WhenFlowNotFinished_ReturnsFailure(UnfinishedCase unfinishedCase)
    {
        var flow = await CreateUnfinishedFlowAsync(unfinishedCase);

        var output = flow.GetOutput();

        Assert.True(output.IsFailure);
        Assert.Contains("has not finished", output.ErrorMessage);
    }

    // AC-009
    [Theory]
    [InlineData("Completed")]
    [InlineData("Failed")]
    [InlineData("Paused")]
    [InlineData("Cancelled")]
    public async Task GetOutput_WhenLastNodeExitsWithoutLink_ReturnsOutput(string exitState)
    {
        var context = await CreateContextAsync();
        await context.StoreAsync(NodeScriptedFake.Exit, ExitStateNamed(exitState));
        var flow = CreateFlow<NodeScriptedFake>(context);
        var exit = await flow.Run();

        var output = flow.GetOutput();

        Assert.Equal(exitState, exit.State.Name);
        Assert.True(output.IsSuccess);
        Assert.Equal(42, output.Value?.Values["total"]);
    }

    // AC-008: NodeAsync turns the exception into a Failed exit, so the flow is finished.
    [Fact]
    public async Task GetOutput_WhenNodeAsyncThrowsWithoutLink_FlowIsFinishedAndReturnsOutput()
    {
        var context = await CreateContextAsync();
        await context.StoreAsync(NodeScriptedFake.Error, new InvalidOperationException("Simulated exception"));
        var flow = CreateFlow<NodeScriptedFake>(context);
        var exit = await flow.Run();

        var output = flow.GetOutput();

        Assert.Equal(ExitState.Failed, exit.State);
        Assert.Null(flow.CurrentNodeKey);
        Assert.True(output.IsSuccess);
        Assert.Equal(42, output.Value?.Values["total"]);
    }

    public enum UnfinishedCase
    {
        NotStarted,
        Running,
        PauseRequested,
        ExceptionEscapedRun
    }

    private static async Task<IFlow> CreateUnfinishedFlowAsync(UnfinishedCase unfinishedCase)
    {
        var context = await CreateContextAsync();

        switch (unfinishedCase)
        {
            case UnfinishedCase.NotStarted:
                return CreateFlow<NodeScriptedFake>(context);

            case UnfinishedCase.Running:
            {
                // The gate is never opened, so the node is still running when the output is read.
                var flow = CreateFlow<NodeScriptedFake>(context);
                await StartBehindGateAsync(flow);
                return flow;
            }

            case UnfinishedCase.PauseRequested:
            {
                var flow = Flow.Create(FlowRunner.Create(CreateTwoNodeDefinition(), context));
                var (run, gate) = await StartBehindGateAsync(flow);
                flow.Pause();
                gate.SetResult();
                var exit = await run;
                Assert.Equal(ExitState.Paused, exit.State);
                Assert.Equal(LastNodeKey, flow.CurrentNodeKey);
                return flow;
            }

            case UnfinishedCase.ExceptionEscapedRun:
            {
                var flow = CreateFlow<NodeThrowingFake>(context);
                await Assert.ThrowsAsync<InvalidOperationException>(() => flow.Run());
                return flow;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(unfinishedCase), unfinishedCase, null);
        }
    }

    private static async Task<(Task<NodeExit> Run, TaskCompletionSource Gate)> StartBehindGateAsync(IFlow flow)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await flow.Context.StoreAsync(NodeScriptedFake.Started, started);
        await flow.Context.StoreAsync(NodeScriptedFake.Gate, gate);

        var run = flow.Run();
        await started.Task;

        return (run, gate);
    }

    private static async Task<Context> CreateContextAsync()
    {
        var context = Context.Create();
        await context.StoreAsync(Total, 42);
        await context.StoreAsync(Internal, "not declared");

        return context;
    }

    private static IFlow CreateFlow<TNode>(Context context)
    {
        var definition = FlowDefinitionBuilder.Create()
            .WithInitialNode<TNode>(FirstNodeKey).Build()
            .WithOutput(Total)
            .BuildDefinition();

        return Flow.Create(FlowRunner.Create(definition, context));
    }

    private static IFlowDefinition CreateTwoNodeDefinition()
    {
        return FlowDefinitionBuilder.Create()
            .WithInitialNode<NodeScriptedFake>(FirstNodeKey)
                .OnExitCode(NodeScriptedFake.ExitCode).GoTo(LastNodeKey)
                .Build()
            .WithNode<NodeScriptedFake>(LastNodeKey).Build()
            .WithOutput(Total)
            .BuildDefinition();
    }

    private static ExitState ExitStateNamed(string name)
    {
        return new[] { ExitState.Completed, ExitState.Failed, ExitState.Paused, ExitState.Cancelled }
            .Single(state => state.Name == name);
    }

    #endregion
}
