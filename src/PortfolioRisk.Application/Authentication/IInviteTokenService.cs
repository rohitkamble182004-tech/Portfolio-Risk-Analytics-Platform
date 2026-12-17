namespace PortfolioRisk.Application.Authentication;

/// <summary>Generates high-entropy invite tokens and stores only their SHA-256 hash.</summary>
public interface IInviteTokenService
{
    string GenerateToken();
    string HashToken(string token);
}
