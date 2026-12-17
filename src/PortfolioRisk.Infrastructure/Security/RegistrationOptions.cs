using PortfolioRisk.Application.Authentication;

namespace PortfolioRisk.Infrastructure.Security;

/// <summary>
/// Configuration options for registration behavior, read from the "Registration" section of appsettings.json.
/// </summary>
public sealed class RegistrationOptions
{
    /// <summary>
    /// Current registration mode. Controls whether open signup, invite-only,
    /// or closed registration is active.
    /// </summary>
    public RegistrationMode Mode { get; set; } = RegistrationMode.Open;

    /// <summary>
    /// Maximum number of failed registration attempts before the account is locked out.
    /// </summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>
    /// Lockout duration in minutes after max failed attempts.
    /// </summary>
    public int LockoutMinutes { get; set; } = 15;
}