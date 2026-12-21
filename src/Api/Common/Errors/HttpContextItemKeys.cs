namespace OrderManagement.Api.Common.Errors;

/// <summary>
///     The keys of what the API keeps in <c>HttpContext.Items</c> during a
///     request.
/// </summary>
internal static class HttpContextItemKeys
{
    /// <summary>
    ///     The errors of the request.
    /// </summary>
    /// <remarks>
    ///     Why: the one who knows the errors (the controller) is not the one
    ///     who writes the body of the response (the ProblemDetails factory).
    ///     Where it is used: in <c>ApiProblemDetailsFactory</c>, which adds
    ///     their codes as "errorCodes" to every problem response.
    /// </remarks>
    public const string Errors = "OrderManagement.Errors";
}
