using System;

namespace Magnett.Automation.Server.Exceptions;

/// <summary>
/// Failure of a flow snapshot: a value that cannot be written, an unsupported format
/// version, an unknown state or type, a context that repeats, or a type that cannot be
/// loaded when the snapshot is restored.
/// </summary>
public class FlowSnapshotException : Exception
{
    /// <summary>
    /// Creates the exception with a message that explains the failure.
    /// </summary>
    /// <param name="message">Explanation of the failure.</param>
    public FlowSnapshotException(string message) : base(message)
    {
    }

    /// <summary>
    /// Creates the exception with a message and the original failure.
    /// </summary>
    /// <param name="message">Explanation of the failure.</param>
    /// <param name="innerException">Original failure, such as a serializer error.</param>
    public FlowSnapshotException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
