using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Exceptions;

/// <summary>
///     The error a client gets when a
///     <see cref="ConcurrencyConflictException"/> stops its request.
/// </summary>
public static class ConcurrencyErrors
{
    /// <summary>
    ///     Conflict (409): the data changed while the request was being
    ///     processed, nothing was saved, and the same request may succeed if
    ///     it is sent again.
    /// </summary>
    public static Error Conflict
    {
        get
        {
            Error error = Error.Conflict(
                "Concurrency.Conflict",
                "The data changed while the request was being processed. "
                + "Nothing was saved; please try again.");

            return error;
        }
    }
}
