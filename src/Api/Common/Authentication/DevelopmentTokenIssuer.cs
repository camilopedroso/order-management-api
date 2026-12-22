using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OrderManagement.Api.Common.Authentication;

/// <summary>
///     Issues access tokens for any customer, so the API can be tried
///     without an identity provider. Development only.
/// </summary>
/// <remarks>
///     Why: the assessment has neither users nor passwords, and the API
///     demands a token. In production, an identity provider (Entra ID, Auth0,
///     Keycloak) would sign the tokens, and this class would not exist; the
///     API would only validate them.
///     Where it is used: in <c>DevelopmentTokenController</c>, which answers
///     404 outside the Development environment.
/// </remarks>
public sealed class DevelopmentTokenIssuer(
    IOptions<JwtOptions> options,
    TimeProvider timeProvider)
{
    // Thread-safe and without state: one for the whole application.
    private static readonly JsonWebTokenHandler TokenHandler = new();

    public IssuedToken Issue(string customerId)
    {
        JwtOptions jwt = options.Value;
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        DateTime expiresAt = utcNow + jwt.AccessTokenLifetime;

        SymmetricSecurityKey signingKey = jwt.CreateSigningKey();
        SigningCredentials credentials =
            new(signingKey, SecurityAlgorithms.HmacSha256);
        Dictionary<string, object> claims = new()
        {
            [CustomerClaims.CustomerId] = customerId
        };
        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Claims = claims,
            IssuedAt = utcNow,
            NotBefore = utcNow,
            Expires = expiresAt,
            SigningCredentials = credentials
        };

        string token = TokenHandler.CreateToken(descriptor);
        IssuedToken issued = new(token, jwt.AccessTokenLifetime);
        return issued;
    }
}

/// <summary>A signed token and how long it lasts.</summary>
public sealed record IssuedToken(string Token, TimeSpan Lifetime);
