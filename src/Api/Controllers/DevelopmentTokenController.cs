using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.Common.Authentication;
using OrderManagement.Contracts.Auth;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Api.Controllers;

/// <summary>
///     <c>POST /api/dev/token</c>: an access token for any customer, to try
///     the API. Development only.
/// </summary>
/// <remarks>
///     Why it exists: the assessment has no users, and every orders
///     endpoint demands a token. It stands in for the identity provider a
///     real system would have (see <see cref="DevelopmentTokenIssuer"/>).
///     Outside Development it answers 404, as if it did not exist.
/// </remarks>
[Route("api/dev/token")]
[AllowAnonymous]
public sealed class DevelopmentTokenController(IHostEnvironment environment)
    : ApiControllerBase
{
    private const string TokenType = "Bearer";

    /// <summary>
    ///     Signs a token for the customer, valid for one hour by default.
    /// </summary>
    /// <remarks>
    ///     Paste it into Swagger's "Authorize" button, or send it in the
    ///     header <c>Authorization: Bearer {accessToken}</c>.
    /// </remarks>
    /// <param name="issuer">Signs the token (not part of the request).</param>
    /// <param name="request">The customer to sign in as.</param>
    // "request" comes last: the OpenAPI generator describes the body with
    // the last <param> that is not an HTTP parameter.
    [HttpPost]
    [ProducesResponseType<TokenResponse>(
        StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound, "application/problem+json")]
    public IActionResult IssueToken(
        TokenRequest request,
        [FromServices] DevelopmentTokenIssuer issuer)
    {
        if (!environment.IsDevelopment())
        {
            NotFoundResult notFound = NotFound();
            return notFound;
        }

        // The same rule as an order's customer id, so every token works.
        string customerId = request.CustomerId?.Trim() ?? string.Empty;
        bool isValid = customerId.Length > 0
            && customerId.Length <= Order.CustomerIdMaxLength;
        if (!isValid)
        {
            IActionResult invalid =
                Problem([Errors.Orders.InvalidCustomerId]);
            return invalid;
        }

        IssuedToken issued = issuer.Issue(customerId);
        int expiresIn = (int)issued.Lifetime.TotalSeconds;
        TokenResponse response = new(issued.Token, TokenType, expiresIn);

        OkObjectResult ok = Ok(response);
        return ok;
    }
}
