using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Common.Errors;

/// <summary>
///     Errors of the HTTP request itself, raised before any use case runs:
///     a route that does not exist, a missing token, unreadable JSON.
/// </summary>
/// <remarks>
///     Why codes for them too: every problem response carries
///     "errorCodes", so a client handles all errors in one way.
/// </remarks>
internal static class RequestErrors
{
    public static Error Invalid => Error.Validation(
        "Request.Invalid", "The request could not be read.");

    public static Error NotFound => Error.NotFound(
        "Request.NotFound", "No endpoint matches the request's path.");

    public static Error Unauthorized => Error.Unauthorized(
        "Request.Unauthorized", "A valid access token is required.");

    public static Error Forbidden => Error.Forbidden(
        "Request.Forbidden", "The access token does not allow this request.");

    public static Error MethodNotAllowed => Error.Failure(
        "Request.MethodNotAllowed",
        "This endpoint does not accept this HTTP method.");

    public static Error UnsupportedMediaType => Error.Failure(
        "Request.UnsupportedMediaType",
        "The request's content type is not supported.");

    public static Error TooLarge => Error.Failure(
        "Request.TooLarge", "The request's body is too large.");

    /// <summary>
    ///     The answer to an exception nobody expected: the same text always,
    ///     so no internal detail reaches the client.
    /// </summary>
    public static Error Unexpected => Error.Unexpected(
        "Request.Unexpected", "An unexpected error occurred.");

    /// <summary>
    ///     The error of a status code the framework answered on its own
    ///     (a 404 for an unknown route, a 401 for a missing token), if any.
    /// </summary>
    public static Error? ForStatusCode(int statusCode)
    {
        Error? error = statusCode switch
        {
            StatusCodes.Status401Unauthorized => Unauthorized,
            StatusCodes.Status403Forbidden => Forbidden,
            StatusCodes.Status404NotFound => NotFound,
            StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
            StatusCodes.Status413PayloadTooLarge => TooLarge,
            StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType,
            _ => null
        };

        return error;
    }
}
