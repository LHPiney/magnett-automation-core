using System.Threading;
using Magnett.Automation.Core.Commons;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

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

    public Guid Id { get; }
        
    public Context  Context => _flowRunner.Context;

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