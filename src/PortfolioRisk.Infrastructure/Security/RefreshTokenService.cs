using System.Security.Cryptography;
using System.Text;
using PortfolioRisk.Application.Authentication;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class RefreshTokenService : IRefreshTokenService, ICsrfTokenService
{
    public string GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes); // raw value returned only through HttpOnly cookie; never persisted raw
    }

    public string HashRefreshToken(string refreshToken)
    {
        if (string.IsNullOrEmpty(refreshToken)) return string.Empty;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
        return Convert.ToHexStringLower(hash); // PostgreSQL token_hash stores this SHA-256 digest only
    }

    public string CreateToken(Guid sessionId)
    {
        // CSRF uses an independently random value + double-submit checking in AuthController.
        // HMAC can be added by configuring a separate Csrf secret; no secret is committed.
        var nonce = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(nonce);
    }
}
