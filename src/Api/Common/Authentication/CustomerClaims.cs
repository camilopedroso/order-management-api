using System.Security.Claims;

namespace OrderManagement.Api.Common.Authentication;

/// <summary>
///     Where the access token carries the customer, and how a controller
///     reads it.
/// </summary>
/// <remarks>
///     Why the customer is the token's subject (<c>sub</c>): in this API,
///     the one who signs in is the customer. A store with staff accounts
///     would carry the customer in a claim of its own.
/// </remarks>
internal static class CustomerClaims
{
    /// <summary>The JWT claim with the customer id.</summary>
    public const string CustomerId = "sub";

    /// <summary>
    ///     The authenticated customer. Only called by actions that require
    ///     authentication, so the claim is always there.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The token has no customer: it was issued outside this API's
    ///     rules, since every token the API issues has the claim.
    /// </exception>
    public static string GetCustomerId(this ClaimsPrincipal user)
    {
        string? customerId = user.FindFirstValue(CustomerId);
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new InvalidOperationException(
                "The access token has no customer id.");
        }

        return customerId;
    }
}
