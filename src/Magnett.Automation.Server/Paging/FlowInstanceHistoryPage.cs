using System.Collections.Generic;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Paging;

/// <summary>
/// One page of the state history of a flow instance, in revision order.
/// </summary>
/// <param name="Entries">Entries of the page, in ascending revision order.</param>
/// <param name="NextCursor">Opaque cursor for the next page, or null when there are no more pages.</param>
public sealed record FlowInstanceHistoryPage(
    IReadOnlyList<FlowInstanceHistoryEntry> Entries,
    string? NextCursor);
