namespace OrderManagement.Contracts.Common;

/// <summary>A page of a list, with what the client needs to page on.</summary>
/// <param name="Items">The items of this page.</param>
/// <param name="Page">The page number, from 1.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="TotalCount">How many items the whole list has.</param>
/// <param name="TotalPages">How many pages the list has.</param>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
