using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace OrderManagement.Api.Common.Authentication;

/// <summary>
///     The <c>Jwt</c> section of the configuration: who issues the tokens,
///     for whom, and the key that signs them.
/// </summary>
/// <remarks>
///     Validated at startup (<c>ValidateOnStart</c>): a missing or short
///     key stops the API at once, instead of failing at the first request.
/// </remarks>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>
    ///     HMAC-SHA256 needs a key of at least 256 bits (32 bytes).
    /// </summary>
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    /// <summary>
    ///     The secret that signs and checks the tokens. Development has one
    ///     in appsettings.Development.json; any other environment must set
    ///     it outside the repository (<c>Jwt__SigningKey</c>).
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromHours(1);

    public SymmetricSecurityKey CreateSigningKey()
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(SigningKey);
        SymmetricSecurityKey key = new(keyBytes);
        return key;
    }

    public bool HasValidSigningKey()
    {
        int keyBytes = Encoding.UTF8.GetByteCount(SigningKey);
        bool valid = keyBytes >= MinimumSigningKeyBytes;
        return valid;
    }
}
