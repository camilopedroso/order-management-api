using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Paging;

/// <summary>
///     The errors of a request for a page that cannot be read.
/// </summary>
/// <remarks>
///     Why here and not in the domain: paging is a reading rule of the
///     Application, not an invariant of an aggregate.
/// </remarks>
public static class PagingErrors
{
    public static Error InvalidPage
    {
        get
        {
            Error error = Error.Validation(
                "Paging.InvalidPage",
                "The page must be 1 or greater.",
                "Page");

            return error;
        }
    }

    public static Error InvalidPageSize(int maxPageSize)
    {
        string description =
            $"The page size must be between 1 and {maxPageSize}.";
        Error error = Error.Validation(
            "Paging.InvalidPageSize", description, "PageSize");

        return error;
    }

    /// <summary>The cursor is not one this API gave.</summary>
    public static Error InvalidCursor
    {
        get
        {
            Error error = Error.Validation(
                "Paging.InvalidCursor",
                "The cursor is not valid. Send the nextCursor of the "
                + "previous page as it came.",
                "Cursor");

            return error;
        }
    }

    /// <summary>
    ///     A <c>page</c> was sent, but the API is paging by cursor.
    /// </summary>
    public static Error PageNotSupported
    {
        get
        {
            Error error = Error.Validation(
                "Paging.PageNotSupported",
                "This list is paged by cursor: send the nextCursor of the "
                + "previous page as 'cursor', instead of a page number.",
                "Page");

            return error;
        }
    }

    /// <summary>
    ///     A <c>cursor</c> was sent, but the API is paging by number.
    /// </summary>
    public static Error CursorNotSupported
    {
        get
        {
            Error error = Error.Validation(
                "Paging.CursorNotSupported",
                "This list is paged by number: send 'page' instead of "
                + "'cursor'.",
                "Cursor");

            return error;
        }
    }
}
