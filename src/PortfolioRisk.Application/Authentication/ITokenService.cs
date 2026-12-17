namespace PortfolioRisk.Application.Authentication;

public interface ITokenService
{
    AccessToken CreateAccessToken(AccessTokenRequest request);
}

public sealed record AccessTokenRequest(
    Guid UserId,
    Guid OrganizationId,
    string Email,
    string SecurityStamp,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permissions,
    Guid SessionId,
    DateTimeOffset IssuedAtUtc);

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc);

public interface IPasswordHasherService
{
    string HashPassword(string password);
    bool VerifyPassword(string passwordHash, string password);
}

public interface IRefreshTokenService
{
    string GenerateRefreshToken();
    string HashRefreshToken(string refreshToken);
}

public interface ICsrfTokenService
{
    string CreateToken(Guid sessionId);
}
