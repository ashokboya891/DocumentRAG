using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.FlowPilot;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DocumentRAG.Services.Auth;

/// <summary>Makes the tokens. Access token = signed JWT (who + roles). Refresh token = random string.</summary>
public class TokenService
{
    private readonly JwtOptions _options;

    public TokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public DateTimeOffset AccessTokenExpiry()
    {
        return DateTimeOffset.UtcNow.AddMinutes(_options.AccessTokenMinutes);
    }

    public string CreateAccessToken(AppUser user, DateTimeOffset expiresAt)
    {
        return Create(user.Id, user.DisplayName, user.RoleList(), expiresAt);
    }

    /// <summary>
    /// A token for FlowPilot ITSELF (no person), e.g. shadow mode with the read-only "auditor" role.
    /// Very short-lived: made just before each use.
    /// </summary>
    public string CreateServiceToken(string serviceName, List<string> roles)
    {
        return Create(serviceName, serviceName, roles, DateTimeOffset.UtcNow.AddMinutes(5));
    }

    /// <summary>64 random bytes. Only its hash goes into the database.</summary>
    public static string NewRefreshToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }

    public static string Hash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private string Create(string subject, string name, List<string> roles, DateTimeOffset expiresAt)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim("sub", subject));
        identity.AddClaim(new Claim("name", name));
        identity.AddClaim(new Claim("jti", Guid.NewGuid().ToString("N")));

        foreach (var role in roles)
        {
            identity.AddClaim(new Claim("role", role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = identity,
            NotBefore = DateTime.UtcNow,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
