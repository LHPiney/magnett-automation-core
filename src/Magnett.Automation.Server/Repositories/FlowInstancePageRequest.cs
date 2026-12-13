using System;

namespace Magnett.Automation.Server.Repositories;

/// <summary>
/// Request for one page of instance summaries.
/// </summary>
public sealed class FlowInstancePageRequest
{
    private const int MinPageSize = 1;
    private const int MaxPageSize = 500;

    /// <summary>
    /// Creates a page request.
    /// </summary>
    /// <param name="pageSize">Maximum number of summaries in the page, from 1 to 500.</param>
    /// <param name="cursor">Cursor returned by the previous page, or null for the first page.</param>
    /// <exception cref="ArgumentOutOfRangeException">The page size is outside 1 to 500.</exception>
    public FlowInstancePageRequest(int pageSize, string? cursor = null)
    {
        if (pageSize is < MinPageSize or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize), pageSize, $"The page size must be from {MinPageSize} to {MaxPageSize}.");
        }

        PageSize = pageSize;
        Cursor = cursor;
    }

    /// <summary>
    /// Maximum number of summaries in the page.
    /// </summary>
    public int PageSize { get; }

    /// <summary>
    /// Cursor returned by the previous page, or null for the first page.
    /// </summary>
    public string? Cursor { get; }
}
