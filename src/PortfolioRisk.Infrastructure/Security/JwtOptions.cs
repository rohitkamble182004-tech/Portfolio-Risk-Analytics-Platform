namespace PortfolioRisk.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "PortfolioRisk";
    public string Audience { get; set; } = "PortfolioRisk.Api";
    public string SigningKey { get; set; } = string.Empty;
    public string SigningKeyId { get; set; } = "phase3-key-1";
    public int AccessTokenMinutes { get; set; } = 15;
    public int ClockSkewSeconds { get; set; } = 30;
    public Dictionary<string, string> ValidationKeys { get; set; } = []; // key id -> base64 or raw key; for rotation readiness
}

public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshTokens";
    public int ExpirationDays { get; set; } = 14;
    public bool SecureCookies { get; set; } = true;
    public string CookieName { get; set; } = "portfolio_risk_refresh";
    public string CsrfCookieName { get; set; } = "portfolio_risk_csrf";
    public string CsrfHeaderName { get; set; } = "X-CSRF-Token";
    public string CookiePath { get; set; } = "/api/v1/auth";
}
