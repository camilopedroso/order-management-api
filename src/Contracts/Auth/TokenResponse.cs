namespace OrderManagement.Contracts.Auth;

/// <summary>
///     An access token, for the <c>Authorization: Bearer</c> header.
/// </summary>
/// <param name="AccessToken">The JWT itself.</param>
/// <param name="TokenType">Always "Bearer".</param>
/// <param name="ExpiresIn">Seconds until the token expires.</param>
public sealed record TokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn);
