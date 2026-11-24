using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ClaimsModule.Application.Features.Users;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ClaimsModule.API.Auth;

public static class JwtClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Role = "role";
    public const string Organisation = "org";
    public const string UserName = "preferred_username";
}

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; init; } = "claims-module";
    public string Audience { get; init; } = "claims-module-ui";

    /// <summary>HMAC key, at least 32 characters. Comes from configuration / Key Vault, never from code.</summary>
    public string SigningKey { get; init; } = "";

    public int LifetimeMinutes { get; init; } = 480;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(SigningKey));
}

/// <summary>
/// Mock authentication (spec 3 / 11.4): issues a real signed JWT for one of the seeded users, so the API
/// validates Bearer tokens exactly as it would with a real identity provider.
/// </summary>
public sealed class MockTokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    public (string Token, DateTimeOffset ExpiresAt) Issue(UserDto user)
    {
        var jwt = options.Value;
        var expires = clock.GetUtcNow().AddMinutes(jwt.LifetimeMinutes);

        // Short JWT claim names, read back unmapped (MapInboundClaims = false).
        var claims = new[]
        {
            new Claim(JwtClaims.Subject, user.Id.ToString()),
            new Claim(JwtClaims.Name, user.DisplayName),
            new Claim(JwtClaims.Role, user.Role.ToString()),
            new Claim(JwtClaims.Organisation, user.OrganisationId.ToString()),
            new Claim(JwtClaims.UserName, user.UserName)
        };

        var token = new JwtSecurityToken(
            jwt.Issuer, jwt.Audience, claims,
            notBefore: clock.GetUtcNow().UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(jwt.Key(), SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
