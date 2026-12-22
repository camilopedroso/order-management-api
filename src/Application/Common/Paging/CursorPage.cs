namespace OrderManagement.Application.Common.Paging;

/// <summary>
///     One page of a list that is read by cursor: the items, and where the
///     next page starts.
/// </summary>
/// <remarks>
///     Why there is no total and no page number: counting the whole list is
///     part of the cost the cursor avoids, and a cursor only knows how to go
///     on from the last item.
/// </remarks>
/// <param name="Items">The items of this page, in the list's order.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="NextCursor">
///     What the client sends to get the next page;
///     <see langword="null"/> on the last one.
/// </param>
public sealed record CursorPage<T>(
    IReadOnlyList<T> Items,
    int PageSize,
    string? NextCursor);
