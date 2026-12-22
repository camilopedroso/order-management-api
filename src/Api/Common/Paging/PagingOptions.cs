namespace OrderManagement.Api.Common.Paging;

/// <summary>
///     The <c>Paging</c> section of the configuration: how
///     <c>GET /api/orders</c> goes from one page to the next.
/// </summary>
/// <remarks>
///     Validated at startup (<c>ValidateOnStart</c>): an unknown mode stops
///     the API at once.
/// </remarks>
public sealed class PagingOptions
{
    public const string SectionName = "Paging";

    public PagingMode Mode { get; set; } = PagingMode.Offset;
}

/// <summary>The two ways to page the list of orders.</summary>
public enum PagingMode
{
    /// <summary>
    ///     <c>?page=2</c>, as the assessment asks: the default.
    /// </summary>
    /// <remarks>
    ///     What it offers: any page directly, and the total of pages.
    ///     What it costs: to reach page 5,000, the database reads and
    ///     discards the 4,999 before it, and it counts the whole list at
    ///     every request. An order placed while the client pages also pushes
    ///     the others down, so one of them shows up on two pages.
    /// </remarks>
    Offset,

    /// <summary>
    ///     <c>?cursor=...</c>: our suggestion for a large volume of data.
    /// </summary>
    /// <remarks>
    ///     What it offers: the index takes the database straight to the next
    ///     order, so page 5,000 costs the same as page 1, and no order is
    ///     repeated or skipped while others arrive.
    ///     What it costs: only "next page"; there is no jump to a page, and
    ///     no total.
    /// </remarks>
    Cursor
}
