namespace OrderManagement.Contracts.Common;

/// <summary>
///     A page of a list read by cursor (<c>Paging:Mode</c> is
///     <c>Cursor</c>).
/// </summary>
/// <param name="Items">The items of this page.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="NextCursor">
///     Send it as <c>cursor</c> to get the next page; null on the last one.
/// </param>
public sealed record CursorPagedResponse<T>(
    IReadOnlyList<T> Items,
    int PageSize,
    string? NextCursor);
