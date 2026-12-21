using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Common.Errors;

/// <summary>The errors of the API's security checks.</summary>
internal static class AuthErrors
{
    /// <summary>
    ///     Forbidden (403): the request names a customer other than the one
    ///     in the access token (in the body or in the query string).
    /// </summary>
    /// <remarks>
    ///     Why a 403 here, while another customer's order is a 404: the
    ///     client wrote this customer id itself, so the answer reveals
    ///     nothing it did not already know.
    /// </remarks>
    public static Error CustomerMismatch => Error.Forbidden(
        "Auth.CustomerMismatch",
        "The customer id does not match the authenticated customer.");
}
