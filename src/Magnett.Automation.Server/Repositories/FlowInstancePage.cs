using System.Collections.Generic;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// One page of instance summaries, in creation order.
/// </summary>
/// <param name="Summaries">Summaries of the page.</param>
/// <param name="NextCursor">Opaque cursor for the next page, or null when there are no more pages.</param>
public sealed record FlowInstancePage(
    IReadOnlyList<FlowInstanceSummary> Summaries,
    string? NextCursor);
