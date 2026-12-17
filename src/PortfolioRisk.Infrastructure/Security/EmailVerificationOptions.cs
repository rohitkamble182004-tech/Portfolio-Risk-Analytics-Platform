namespace PortfolioRisk.Infrastructure.Security;

/// <summary>
/// Configuration options for email verification, read from the "EmailVerification" section of appsettings.json.
/// </summary>
public sealed class EmailVerificationOptions
{
    /// <summary>
    /// Token lifetime in minutes before expiry.
    /// </summary>
    public int TokenExpirationMinutes { get; set; } = 1440; // 24 hours

    /// <summary>
    /// Maximum number of resend attempts before the account is locked.
    /// </summary>
    public int MaxResendAttempts { get; set; } = 5;

    /// <summary>
    /// Lockout duration in minutes after max resend attempts.
    /// </summary>
    public int ResendLockoutMinutes { get; set; } = 30;
}
