using System.Collections.Generic;
using Magnett.Automation.Server.Models.Storage;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// One page of the transitions of a flow instance, in revision order.
/// </summary>
/// <param name="Transitions">Transitions of the page, in ascending revision order.</param>
/// <param name="NextCursor">Opaque cursor for the next page, or null when there are no more pages.</param>
public sealed record FlowInstanceTransitionPage(
    IReadOnlyList<FlowInstanceTransition> Transitions,
    string? NextCursor);
