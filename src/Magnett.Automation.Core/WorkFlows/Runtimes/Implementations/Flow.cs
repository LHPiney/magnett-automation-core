using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

/// <summary>
/// Runs a flow instance through its <see cref="IFlowRunner"/> and exposes its id, context and pause control.
/// </summary>
public class Flow : IFlow
{ 
    private readonly IFlowRunner _flowRunner;

    private Flow(Guid id, IFlowRunner flowRunner)
    {
        Id = id;
        _flowRunner = flowRunner 
                      ?? throw new ArgumentNullException(nameof(flowRunner));
    }

    #region IFlow

    /// <inheritdoc cref="IFlow.Id"/>
    public Guid Id { get; }

    /// <inheritdoc cref="IFlow.Context"/>
    public Context Context => _flowRunner.Context;

    /// <inheritdoc cref="IFlow.Run"/>
    public async Task<NodeExit> Run(CancellationToken cancellationToken = default)
    {
        return await _flowRunner.Start(cancellationToken);
    }

    /// <inheritdoc cref="IFlow.Pause"/>
    public Result Pause()
    {
        return _flowRunner.RequestPause();
    }

    /// <inheritdoc cref="IFlow.Resume"/>
    public Result Resume()
    {
        return _flowRunner.Resume();
    }

    /// <inheritdoc cref="IFlow.CurrentNodeKey"/>
    public CommonNamedKey? CurrentNodeKey => _flowRunner.CurrentNodeKey;

    /// <inheritdoc cref="IFlow.GetOutput"/>
    public Result<FlowOutput> GetOutput()
    {
        return CurrentNodeKey is null
            ? FlowOutputReader.Read(Context, _flowRunner.OutputPaths)
            : Result<FlowOutput>.Failure($"The flow [{Id}] has not finished, so it has no output yet.");
    }

    #endregion

    /// <summary>
    /// Creates a new Flow instance with the specified flow runner and a newly generated id.
    /// </summary>
    /// <param name="flowRunner">The flow runner to execute the flow.</param>
    /// <returns>A new Flow instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="flowRunner"/> is null.</exception>
    public static IFlow Create(IFlowRunner flowRunner)
    {
        return new Flow(Guid.NewGuid(), flowRunner);
    }

    /// <summary>
    /// Creates a Flow instance with the specified id and flow runner. Use it to restore a
    /// flow whose id was already assigned, so the id stays stable across reloads.
    /// </summary>
    /// <param name="id">The id to assign to the flow. It is kept as given.</param>
    /// <param name="flowRunner">The flow runner to execute the flow.</param>
    /// <returns>A new Flow instance with the given id.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="flowRunner"/> is null.</exception>
    public static IFlow Create(Guid id, IFlowRunner flowRunner)
    {
        return new Flow(id, flowRunner);
    }
}