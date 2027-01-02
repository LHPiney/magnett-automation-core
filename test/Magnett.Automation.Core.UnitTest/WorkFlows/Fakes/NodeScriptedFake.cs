using System;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Runtimes;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;

/// <summary>
/// Node whose behaviour comes from fields of the context. With no field set it exits Completed.
/// </summary>
public class NodeScriptedFake(CommonNamedKey key, IEventBus eventBus) : NodeAsync(key, eventBus)
{
    public const string ExitCode = "done";

    /// <summary>State of the exit.</summary>
    public static ContextField<ExitState> Exit => ContextField<ExitState>.WithName("script.exit");

    /// <summary>Set by the node when it starts to run.</summary>
    public static ContextField<TaskCompletionSource> Started => ContextField<TaskCompletionSource>.WithName("script.started");

    /// <summary>The node waits for it before it exits.</summary>
    public static ContextField<TaskCompletionSource> Gate => ContextField<TaskCompletionSource>.WithName("script.gate");

    /// <summary>Thrown by the node instead of exiting.</summary>
    public static ContextField<Exception> Error => ContextField<Exception>.WithName("script.error");

    protected async override Task<NodeExit> HandleAsync(Context context, CancellationToken cancellationToken = default)
    {
        context.Value(Started)?.TrySetResult();

        if (context.Value(Gate) is { } gate) await gate.Task.WaitAsync(cancellationToken);
        if (context.Value(Error) is { } error) throw error;

        var exit = context.Value(Exit) ?? ExitState.Completed;

        if (exit == ExitState.Completed) return NodeExit.Completed(ExitCode);
        if (exit == ExitState.Failed) return NodeExit.Failed(ExitCode);
        if (exit == ExitState.Paused) return NodeExit.Paused(ExitCode);
        if (exit == ExitState.Cancelled) return NodeExit.Cancelled(ExitCode);

        throw new ArgumentOutOfRangeException(nameof(context), exit, "Unknown scripted exit state.");
    }
}
