using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PortfolioRisk.Application.Authentication;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class JwtTokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _options = options.Value;

    public AccessToken CreateAccessToken(AccessTokenRequest request)
    {
        if (_options.AccessTokenMinutes <= 0) throw new InvalidOperationException("Jwt AccessTokenMinutes must be positive.");
        if (string.IsNullOrWhiteSpace(_options.SigningKey)) throw new InvalidOperationException("Jwt SigningKey is required.");
        if (DecodeKey(_options.SigningKey).Length < 32) throw new InvalidOperationException("Jwt SigningKey must contain at least 32 bytes.");
        if (string.IsNullOrWhiteSpace(_options.Issuer)) throw new InvalidOperationException("Jwt Issuer is required.");
        if (string.IsNullOrWhiteSpace(_options.Audience)) throw new InvalidOperationException("Jwt Audience is required.");

        var issuedAt = request.IssuedAtUtc.ToUniversalTime();
        var expires = issuedAt.AddMinutes(_options.AccessTokenMinutes);
        var key = CreateValidationKey(_options.SigningKey, _options.SigningKeyId);
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, request.UserId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Email, request.Email),
            new(ClaimTypes.NameIdentifier, request.UserId.ToString()),
            new(ClaimTypes.Email, request.Email),
            new("organization_id", request.OrganizationId.ToString()),
            new("org_id", request.OrganizationId.ToString()), // additive alias; authorization reads organization_id
            new("security_stamp", request.SecurityStamp),
            new("session_id", request.SessionId.ToString()),
            new(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(issuedAt.UtcDateTime).ToString(), ClaimValueTypes.Integer),
        };
        claims.AddRange(request.Roles.Select(role => new Claim("role", role)));
        claims.AddRange(request.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(request.Permissions.Select(permission => new Claim("permission", permission)));

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issuedAt.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var encoded = new JwtSecurityTokenHandler().WriteToken(token);
        return new AccessToken(encoded, expires);
    }

    public static SymmetricSecurityKey CreateValidationKey(string key, string keyId)
    {
        var bytes = DecodeKey(key);
        return new SymmetricSecurityKey(bytes) { KeyId = keyId };
    }

    public static byte[] DecodeKey(string key)
    {
        // Environment can provide base64 or raw key; raw UTF-8 is accepted when base64 parsing fails.
        try
        {
            var base64Bytes = Convert.FromBase64String(key);
            if (base64Bytes.Length >= 32) return base64Bytes;
        }
        catch (FormatException)
        {
            // Raw UTF-8 key fallback.
        }
        return Encoding.UTF8.GetBytes(key);
    }

    // no-op helper retained for readability; actual audience passed below in constructor injection checks
    public string Audience => _options.Audience;
}
