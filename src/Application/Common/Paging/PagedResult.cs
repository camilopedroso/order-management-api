namespace OrderManagement.Application.Common.Paging;

/// <summary>
///     One page of a list, and enough about the whole list to ask for the
///     next one.
/// </summary>
/// <remarks>
///     Lists are always paged: a request can never pull a whole table, however
///     large it grows. <see cref="TotalCount"/> lets a client show "page 2 of
///     7".
/// </remarks>
/// <param name="Items">
///     The items of this page, in the list's order; empty after the last
///     page.
/// </param>
/// <param name="Page">The page number, from 1.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="TotalCount">How many items the whole list has.</param>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    /// <summary>The page used when the client does not ask for one.</summary>
    public const int FirstPage = 1;

    /// <summary>
    ///     The page size used when the client does not ask for one.
    /// </summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest page a client can ask for.</summary>
    public const int MaxPageSize = 100;

    /// <summary>How many pages the list has (0 when it is empty).</summary>
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;

    /// <summary>
    ///     How many items come before <paramref name="page"/>: what the
    ///     database skips.
    /// </summary>
    /// <remarks>
    ///     Why it is limited: a huge page number would not fit in an int and
    ///     would become a negative offset, which SQL Server refuses. No list
    ///     is that long, so the page is empty either way.
    /// </remarks>
    public static int Offset(int page, int pageSize)
    {
        long offset = (page - 1L) * pageSize;
        int limited = (int)Math.Min(offset, int.MaxValue);
        return limited;
    }
}
