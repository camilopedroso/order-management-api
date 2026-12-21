using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Paging;

/// <summary>
///     The errors of a page outside the limits of
///     <see cref="PagedResult{T}"/>.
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
}
