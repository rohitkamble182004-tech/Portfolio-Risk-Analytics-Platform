namespace PortfolioRisk.Application.Authentication;

public interface IAuthenticationService
{
    Task<AuthenticationResult> RegisterAsync(RegisterCommand command, RequestContext context, CancellationToken cancellationToken = default);
    Task<AuthenticationResult> LoginAsync(LoginCommand command, RequestContext context, CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RefreshAsync(string refreshToken, RequestContext context, CancellationToken cancellationToken = default);
    Task LogoutAsync(string? refreshToken, RequestContext context, CancellationToken cancellationToken = default);
    Task LogoutAllAsync(string? refreshToken, RequestContext context, CancellationToken cancellationToken = default);
    Task<UserProfile?> GetCurrentUserAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default);
    Task<RegistrationStatus> GetRegistrationStatusAsync(CancellationToken cancellationToken = default);
    Task<bool> VerifyEmailAsync(string token, CancellationToken cancellationToken = default);
    Task<ResendVerificationResult> ResendVerificationEmailAsync(Guid userId, RequestContext context, CancellationToken cancellationToken = default);
    Task<ResetPasswordResult> ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken = default);
    Task<ResetPasswordResult> InitiatePasswordResetAsync(string email, RequestContext context, CancellationToken cancellationToken = default);
}

public sealed record RegisterCommand(
    string Email,
    string Password,
    string? OrganizationName = null,
    string? InviteToken = null,
    string? DisplayName = null);

public sealed record RegistrationStatus(bool RegistrationOpen, bool InviteRequired, string Mode);

public sealed record LoginCommand(string Email, string Password);

public sealed record RequestContext(
    string? CorrelationId = null,
    string? TraceId = null,
    string? IpAddress = null,
    string? UserAgent = null);

public sealed record AuthenticationResult(
    Guid UserId,
    Guid OrganizationId,
    string Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string CsrfToken,
    Guid SessionId,
    string RawRefreshToken)
{
    public static AuthenticationResult Failure(RegistrationRejectedException exception)
    {
        return new AuthenticationResult(
            Guid.Empty,
            Guid.Empty,
            string.Empty,
            Array.Empty<string>(),
            Array.Empty<string>(),
            string.Empty,
            DateTimeOffset.MinValue,
            string.Empty,
            Guid.Empty,
            string.Empty);
    }
}

public sealed record ResendVerificationResult(
    bool Success,
    string? ErrorCode,
    string? Message);

public sealed record ResetPasswordResult(
    bool Success,
    string? ErrorCode,
    string? Message);

public sealed record UserProfile(
    Guid UserId,
    Guid OrganizationId,
    string OrganizationName,
    string Email,
    bool EmailConfirmed,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public enum RegistrationMode
{
    Open,
    InviteOnly,
    Closed,
}

public sealed class AuthenticationFailedException(string errorCode = "invalid_credentials", string message = "Invalid credentials.") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class RegistrationRejectedException(string errorCode = "registration_failed", string message = "Registration is not available.") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}