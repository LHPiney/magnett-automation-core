using System.Collections.ObjectModel;

namespace Magnett.Automation.Core.WorkFlows.Runtimes.Models;

/// <summary>
/// Output of a flow: the values of the fields that its definition declares as output.
/// </summary>
/// <remarks>
/// The output is stored in clear text when an instance finishes, and it survives a purge. Do not
/// declare a field that holds a secret, a credential or personal data that must stay encrypted.
/// </remarks>
/// <param name="Values">
/// Values keyed by the dotted path, for example <c>order.buyer</c>. A field whose value is null is
/// kept as null. An output read from a context shares its value objects with that context: they are
/// not copied, so a later change to a mutable value is visible here.
/// </param>
/// <param name="Omitted">Dotted paths that were declared but could not be read.</param>
public sealed record FlowOutput(
    IReadOnlyDictionary<string, object?> Values,
    IReadOnlyList<string> Omitted)
{
    /// <summary>
    /// An output with no values and no omitted paths.
    /// </summary>
    public static FlowOutput Empty { get; } =
        new(ReadOnlyDictionary<string, object?>.Empty, Array.Empty<string>());
}
