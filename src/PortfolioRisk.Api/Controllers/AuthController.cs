using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Infrastructure.Security;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(
    IAuthenticationService authenticationService,
    ICurrentUser currentUser,
    IOptions<RefreshTokenOptions> refreshTokenOptions) : ControllerBase
{
    private readonly RefreshTokenOptions _refreshTokenOptions = refreshTokenOptions.Value;

    [HttpGet("registration-status")]
    public async Task<IActionResult> RegistrationStatus(CancellationToken cancellationToken)
    {
        var status = await authenticationService.GetRegistrationStatusAsync(cancellationToken);
        return Ok(new RegistrationStatusResponse(status.RegistrationOpen, status.InviteRequired));
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request, CancellationToken cancellationToken)
    {
        var result = await authenticationService.VerifyEmailAsync(request.Token, cancellationToken);
        if (!result)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Verification failed",
                Detail = "Invalid or expired verification token.",
                Status = StatusCodes.Status400BadRequest,
                Instance = Request.Path
            });
        }

        return Ok(new { success = true });
    }

    [HttpPost("resend-verification-email")]
    public async Task<IActionResult> ResendVerificationEmail([FromBody] ResendVerificationEmailRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || currentUser.OrganizationId is not { } organizationId)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Authentication required",
                Detail = "A valid user and organization context are required.",
                Status = StatusCodes.Status401Unauthorized,
                Instance = Request.Path
            });
        }

        var result = await authenticationService.ResendVerificationEmailAsync(userId, RequestContext(), cancellationToken);
        if (result.Success)
        {
            return Ok(new { success = true, message = "Verification email resent." });
        }

        return BadRequest(new ProblemDetails
        {
            Title = "Resend failed",
            Detail = result.Message ?? "Unknown error.",
            Status = StatusCodes.Status400BadRequest,
            Instance = Request.Path
        });
    }

    [HttpPost("register")]
    [EnableRateLimiting("registration")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        if (!ValidateCsrf()) return CsrfFailure();
        try
        {
            var result = await authenticationService.RegisterAsync(
                new RegisterCommand(request.Email, request.Password, request.OrganizationName, request.InviteToken),
                RequestContext(),
                cancellationToken);
            SetSessionCookies(result);
            return Ok(ToResponse(result)); // RawRefreshToken is deliberately NOT serialized.
        }
        catch (RegistrationRejectedException exception)
        {
            var message = exception.ErrorCode switch
            {
                "password_policy" => "Password does not meet the password policy.",
                "invite_required" => "An invite token is required.",
                "invite_invalid" => "The invite token is invalid.",
                "registration_closed" => "Registration is closed.",
                "admin_approval_required" => "Registration requires administrator approval.",
                "invite_only" => "Registration is invite-only.",
                _ => "Registration is not available.",
            };
            return Failure(StatusCodes.Status403Forbidden, exception.ErrorCode, message, message);
        }
        catch (ArgumentException)
        {
            return Failure(StatusCodes.Status400BadRequest, "invalid_request", "Invalid registration request.", "Request validation failed.");
        }
        catch (PortfolioRisk.Domain.Identity.DomainValidationException)
        {
            return Failure(StatusCodes.Status400BadRequest, "invalid_request", "Invalid registration request.", "Request validation failed.");
        }
    }

    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        if (!ValidateCsrf()) return CsrfFailure();
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Failure(StatusCodes.Status400BadRequest, "invalid_request", "Invalid login request.", "Email and password are required.");
        }

        try
        {
            var result = await authenticationService.LoginAsync(new LoginCommand(request.Email, request.Password), RequestContext(), cancellationToken);
            SetSessionCookies(result);
            return Ok(ToResponse(result));
        }
        catch (AuthenticationFailedException)
        {
            return Failure(StatusCodes.Status401Unauthorized, "invalid_credentials", "Invalid credentials.", "Invalid credentials.");
        }
    }

    [HttpPost("refresh")]
    [EnableRateLimiting("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!ValidateCsrf()) return CsrfFailure();
        var rawRefreshToken = Request.Cookies[_refreshTokenOptions.CookieName];
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return Failure(StatusCodes.Status401Unauthorized, "invalid_refresh_token", "Invalid refresh token.", "Invalid refresh token.");
        }

        try
        {
            var result = await authenticationService.RefreshAsync(rawRefreshToken, RequestContext(), cancellationToken);
            SetSessionCookies(result);
            return Ok(ToResponse(result));
        }
        catch (AuthenticationFailedException exception)
        {
            ClearSessionCookies();
            return Failure(StatusCodes.Status401Unauthorized, exception.ErrorCode, "Invalid refresh token.", "Invalid refresh token.");
        }
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!ValidateCsrf()) return CsrfFailure();
        var rawRefreshToken = Request.Cookies[_refreshTokenOptions.CookieName];
        await authenticationService.LogoutAsync(rawRefreshToken, RequestContext(), cancellationToken);
        ClearSessionCookies();
        return NoContent();
    }

    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        if (!ValidateCsrf()) return CsrfFailure();
        var rawRefreshToken = Request.Cookies[_refreshTokenOptions.CookieName];
        await authenticationService.LogoutAllAsync(rawRefreshToken, RequestContext(), cancellationToken);
        ClearSessionCookies();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || currentUser.OrganizationId is not { } organizationId)
        {
            return Failure(StatusCodes.Status401Unauthorized, "missing_tenant", "Valid organization context is required.", "A valid user and organization are required.");
        }

        var profile = await authenticationService.GetCurrentUserAsync(userId, organizationId, cancellationToken);
        if (profile is null)
        {
            return Failure(StatusCodes.Status401Unauthorized, "invalid_session", "Invalid session.", "Invalid session.");
        }

        return Ok(new MeResponse(
            profile.UserId.ToString(),
            profile.OrganizationId.ToString(), // output convenience only; inputs cannot select tenant
            profile.Email,
            profile.EmailConfirmed,
            profile.IsActive,
            profile.Roles,
            profile.Permissions));
    }

    private RequestContext RequestContext()
    {
        var correlationId = CorrelationIdMiddleware.GetCorrelationId(HttpContext);
        var traceId = Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier;
        return new RequestContext(
            correlationId,
            traceId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString() is { Length: > 0 } userAgent ? userAgent[..Math.Min(512, userAgent.Length)] : null);
    }

    private bool ValidateCsrf()
    {
        var headerName = _refreshTokenOptions.CsrfHeaderName;
        var headerValue = Request.Headers[headerName].ToString();
        var cookieValue = Request.Cookies[_refreshTokenOptions.CsrfCookieName] ?? string.Empty;
        return FixedTimeEquals(headerValue, cookieValue);
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private IActionResult CsrfFailure() => Failure(
        StatusCodes.Status403Forbidden,
        "csrf_failed",
        "CSRF validation failed.",
        "CSRF validation failed.");

    private IActionResult Failure(int statusCode, string errorCode, string title, string safeDetail) =>
        ProblemResults.Problem(HttpContext, statusCode, errorCode, title, safeDetail);

    private void SetSessionCookies(AuthenticationResult result)
    {
        var secure = _refreshTokenOptions.SecureCookies;
        var refreshOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Path = _refreshTokenOptions.CookiePath,
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow.AddDays(_refreshTokenOptions.ExpirationDays),
        };
        Response.Cookies.Append(_refreshTokenOptions.CookieName, result.RawRefreshToken, refreshOptions); // raw token never goes in JSON/logs

        var csrfOptions = new CookieOptions
        {
            HttpOnly = false,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
        };
        Response.Cookies.Append(_refreshTokenOptions.CsrfCookieName, result.CsrfToken, csrfOptions);
    }

    private void ClearSessionCookies()
    {
        Response.Cookies.Delete(_refreshTokenOptions.CookieName, new CookieOptions { Path = _refreshTokenOptions.CookiePath });
        Response.Cookies.Delete(_refreshTokenOptions.CsrfCookieName, new CookieOptions { Path = "/" });
    }

    private static AuthenticationResponse ToResponse(AuthenticationResult result) => new(
        result.UserId.ToString(),
        result.OrganizationId.ToString(),
        result.Email,
        result.Roles,
        result.Permissions,
        result.AccessToken,
        result.AccessTokenExpiresAtUtc,
        result.CsrfToken,
        result.SessionId.ToString());
}

public sealed record RegisterRequest(string Email, string Password, string? OrganizationName = null, string? InviteToken = null); // no OrganizationId/UserId/Role/Tenant
public sealed record RegistrationStatusResponse(bool RegistrationOpen, bool InviteRequired);
public sealed record LoginRequest(string Email, string Password); // no organization/user selection from body
public sealed record AuthenticationResponse(
    string UserId,
    string OrganizationId,
    string Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string CsrfToken,
    string SessionId); // no RefreshToken field

public sealed record VerifyEmailRequest(string Token);
public sealed record ResendVerificationEmailRequest(Guid UserId);

public sealed record MeResponse(
    string UserId,
    string OrganizationId,
    string Email,
    bool EmailConfirmed,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);
