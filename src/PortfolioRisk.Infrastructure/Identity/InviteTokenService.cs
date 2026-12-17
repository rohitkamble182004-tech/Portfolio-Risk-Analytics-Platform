using System.Security.Cryptography;
using System.Text;
using PortfolioRisk.Application.Authentication;

namespace PortfolioRisk.Infrastructure.Identity;

public sealed class InviteTokenService : IInviteTokenService
{
    public string GenerateToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public string HashToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Invite token is required.", nameof(token));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()))).ToLowerInvariant();
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
