using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;

namespace PortfolioRisk.Infrastructure.Identity;

public sealed class EfCoreAuthenticationService : IAuthenticationService
{
    private const int DefaultRefreshTokenDays = 14;

    private static readonly IReadOnlyDictionary<string, string[]> SystemRolePermissions =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [RoleNames.OrganizationOwner] = PermissionConstants.All.ToArray(),
            [RoleNames.OrganizationAdmin] = PermissionConstants.All.ToArray(),
            [RoleNames.Member] =
            [
                PermissionConstants.OrganizationRead,
                PermissionConstants.PortfolioRead,
                PermissionConstants.PortfolioWrite,
                PermissionConstants.RiskCalculate,
                PermissionConstants.SimulationRun,
                PermissionConstants.RiskLimitsRead,
                PermissionConstants.RecommendationsRead,
            ],
            [RoleNames.Auditor] =
            [
                PermissionConstants.OrganizationRead,
                PermissionConstants.UsersRead,
                PermissionConstants.RolesRead,
                PermissionConstants.PortfolioRead,
                PermissionConstants.RiskLimitsRead,
                PermissionConstants.AuditRead,
                PermissionConstants.RecommendationsRead,
            ],
        };

    private readonly PortfolioRiskDbContext _dbContext;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IRefreshTokenService _refreshTokenService1;
    private readonly IRefreshTokenService _refreshTokenService2;
    private readonly IInviteTokenService _inviteTokenService;
    private readonly IPermissionService _permissionService;
    private readonly ITenantContext _tenantContext;
    private readonly ICurrentUser _currentUser;
    private readonly JwtOptions _jwt;
    private readonly RefreshTokenOptions _refreshTokenOptions;
    private readonly PasswordPolicy _passwordPolicy;
    private readonly RegistrationOptions _registration;
    private readonly EmailVerificationOptions _emailVerification;

    public EfCoreAuthenticationService(
        PortfolioRiskDbContext dbContext,
        IPasswordHasherService passwordHasher,
        ITokenService tokenService,
        IRefreshTokenService refreshTokenService1,
        IRefreshTokenService refreshTokenService2,
        IPermissionService permissionService,
        ITenantContext tenantContext,
        ICurrentUser currentUser,
        IOptions<JwtOptions> jwtOptions,
        IOptions<RefreshTokenOptions> refreshTokenOptions,
        IOptions<PasswordPolicy> passwordPolicy,
        IOptions<RegistrationOptions> registrationOptions)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _refreshTokenService1 = refreshTokenService1;
        _refreshTokenService2 = refreshTokenService2;
        _inviteTokenService = new InviteTokenService();
        _permissionService = permissionService;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
        _jwt = jwtOptions.Value;
        _refreshTokenOptions = refreshTokenOptions.Value;
        _passwordPolicy = passwordPolicy.Value;
        _registration = registrationOptions.Value;
        _emailVerification = new EmailVerificationOptions();
    }

    public EfCoreAuthenticationService(
        PortfolioRiskDbContext dbContext,
        IPasswordHasherService passwordHasher,
        ITokenService tokenService,
        IRefreshTokenService refreshTokenService1,
        IRefreshTokenService refreshTokenService2,
        IInviteTokenService inviteTokenService,
        IPermissionService permissionService,
        ITenantContext tenantContext,
        ICurrentUser currentUser,
        IOptions<JwtOptions> jwtOptions,
        IOptions<RefreshTokenOptions> refreshTokenOptions,
        IOptions<PasswordPolicy> passwordPolicy,
        IOptions<RegistrationOptions> registrationOptions,
        IOptions<EmailVerificationOptions> emailVerification)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _refreshTokenService1 = refreshTokenService1;
        _refreshTokenService2 = refreshTokenService2;
        _inviteTokenService = inviteTokenService;
        _permissionService = permissionService;
        _tenantContext = tenantContext;
        _currentUser = currentUser;
        _jwt = jwtOptions.Value;
        _refreshTokenOptions = refreshTokenOptions.Value;
        _passwordPolicy = passwordPolicy.Value;
        _registration = registrationOptions.Value;
        _emailVerification = emailVerification.Value;
    }

    private int RefreshTokenLifetimeDays =>
        _refreshTokenOptions.ExpirationDays > 0 ? _refreshTokenOptions.ExpirationDays : DefaultRefreshTokenDays;

    public async Task<AuthenticationResult> RegisterAsync(
        RegisterCommand command,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var email = (command.Email ?? string.Empty).Trim();
        if (email.Length == 0 || email.Length > User.EmailMaxLength || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new DomainValidationException("A valid email is required.");
        }

        var passwordErrors = _passwordPolicy.Validate(command.Password);
        if (passwordErrors.Count > 0)
        {
            throw new RegistrationRejectedException("password_policy", string.Join("; ", passwordErrors));
        }

        if (_registration.Mode == RegistrationMode.Closed)
        {
            throw new RegistrationRejectedException("registration_closed", "Registration is closed.");
        }

        var normalizedEmail = email.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;
        using var systemScope = _tenantContext.BeginSystemContext("user registration");
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var alreadyExists = await _dbContext.Users
            .IgnoreQueryFilters()
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);
        if (alreadyExists)
        {
            // Deliberately generic and indistinguishable from other registration failures.
            throw new RegistrationRejectedException("registration_failed", "Registration is not available.");
        }

        Invite? invite = null;
        if (_registration.Mode == RegistrationMode.InviteOnly || !string.IsNullOrWhiteSpace(command.InviteToken))
        {
            if (string.IsNullOrWhiteSpace(command.InviteToken))
            {
                throw new RegistrationRejectedException("invite_required", "An invitation token is required.");
            }

            string inviteHash;
            try
            {
                inviteHash = _inviteTokenService.HashToken(command.InviteToken);
            }
            catch (ArgumentException)
            {
                throw new RegistrationRejectedException("invite_invalid", "The invite token is invalid.");
            }

            invite = await _dbContext.Invites
                .IgnoreQueryFilters()
                .SingleOrDefaultAsync(i => i.TokenHash == inviteHash, cancellationToken);
            if (invite is null ||
                invite.IsRevoked ||
                invite.IsUsed ||
                invite.IsExpired(now) ||
                !string.Equals(invite.NormalizedEmail, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            {
                throw new RegistrationRejectedException("invite_invalid", "The invite token is invalid.");
            }
        }

        var (rolesByName, _) = await EnsureIdentitySeedAsync(now, cancellationToken);

        Guid organizationId;
        string roleName;
        Organization? newOrganization = null;
        if (invite is not null)
        {
            var invitedOrganization = await _dbContext.Organizations
                .SingleOrDefaultAsync(o => o.Id == invite.OrganizationId && o.IsActive, cancellationToken);
            if (invitedOrganization is null || !rolesByName.ContainsKey(invite.Role))
            {
                throw new RegistrationRejectedException("invite_invalid", "The invite token is invalid.");
            }

            organizationId = invitedOrganization.Id;
            roleName = rolesByName.Keys.First(name => string.Equals(name, invite.Role, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            var organizationName = !string.IsNullOrWhiteSpace(command.OrganizationName)
                ? command.OrganizationName.Trim()
                : $"{email}'s Workspace";
            if (organizationName.Length > Organization.NameMaxLength)
            {
                organizationName = organizationName[..Organization.NameMaxLength];
            }

            var slug = BuildSlug(organizationName);
            newOrganization = new Organization(Guid.NewGuid(), organizationName, slug, true, now);
            _dbContext.Organizations.Add(newOrganization);
            organizationId = newOrganization.Id;
            roleName = RoleNames.OrganizationOwner;
        }

        var userId = Guid.NewGuid();
        var passwordHash = _passwordHasher.HashPassword(command.Password);
        var user = new User(
            userId,
            email,
            normalizedEmail,
            passwordHash,
            true,
            false,
            now,
            Guid.NewGuid().ToString("N"));
        _dbContext.Users.Add(user);

        var membership = new OrganizationMember(organizationId, userId, now, true);
        _dbContext.OrganizationMembers.Add(membership);
        var role = rolesByName[roleName];
        _dbContext.UserRoles.Add(new UserRole(userId, role.Id, organizationId));

        if (invite is not null)
        {
            invite.MarkUsed(now);
            AddAudit(organizationId, userId, AuditActions.InviteAccepted, nameof(Invite), invite.Id.ToString(), context, now);
        }

        if (newOrganization is not null)
        {
            AddAudit(organizationId, userId, AuditActions.OrganizationCreated, nameof(Organization), organizationId.ToString(), context, now);
        }

        AddAudit(organizationId, userId, AuditActions.OrganizationMemberAdded, nameof(OrganizationMember), membership.Id.ToString(), context, now);
        AddAudit(organizationId, userId, AuditActions.RoleAssigned, nameof(UserRole), role.Id.ToString(), context, now);
        AddAudit(organizationId, userId, AuditActions.UserRegistered, nameof(User), userId.ToString(), context, now);

        var sessionId = Guid.NewGuid();
        var rawRefreshToken = _refreshTokenService1.GenerateRefreshToken();
        var refreshToken = new RefreshToken(
            Guid.NewGuid(),
            userId,
            organizationId,
            _refreshTokenService1.HashRefreshToken(rawRefreshToken),
            sessionId,
            now.AddDays(RefreshTokenLifetimeDays),
            now,
            context.IpAddress,
            context.UserAgent);
        _dbContext.RefreshTokens.Add(refreshToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        var roles = await _permissionService.GetRolesAsync(userId, organizationId, cancellationToken);
        if (roles.Count == 0)
        {
            roles = [role.Name];
        }

        var permissions = await _permissionService.GetPermissionsAsync(userId, organizationId, cancellationToken);
        var accessToken = _tokenService.CreateAccessToken(new AccessTokenRequest(
            userId,
            organizationId,
            user.Email,
            user.SecurityStamp,
            roles,
            permissions,
            sessionId,
            now));
        var csrfToken = CreateCsrfToken(sessionId);

        await transaction.CommitAsync(cancellationToken);

        return new AuthenticationResult(
            userId,
            organizationId,
            user.Email,
            roles,
            permissions,
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            csrfToken,
            sessionId,
            rawRefreshToken);
    }

    public Task<RegistrationStatus> GetRegistrationStatusAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new RegistrationStatus(
            _registration.Mode == RegistrationMode.Open,
            _registration.Mode == RegistrationMode.InviteOnly,
            _registration.Mode.ToString()));
    }

    public async Task<AuthenticationResult> LoginAsync(
        LoginCommand command,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var email = (command.Email ?? string.Empty).Trim();
        var password = command.Password ?? string.Empty;
        var normalizedEmail = email.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;
        using var systemScope = _tenantContext.BeginSystemContext("user login");
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = normalizedEmail.Length == 0
            ? null
            : await _dbContext.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null || !user.IsActive)
        {
            AddAudit(null, null, AuditActions.UserLoginFailed, nameof(User), user?.Id.ToString(), context, now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw InvalidCredentials();
        }

        var existingOrganizationId = await FindActiveOrganizationIdAsync(user.Id, cancellationToken);

        if (user.IsLockedOut(now))
        {
            AddAudit(existingOrganizationId, user.Id, AuditActions.UserLoginFailed, nameof(User), user.Id.ToString(), context, now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw InvalidCredentials();
        }

        var passwordValid = password.Length > 0 && _passwordHasher.VerifyPassword(user.PasswordHash, password);
        if (!passwordValid)
        {
            var maxFailedAttempts = Math.Max(1, _registration.MaxFailedAttempts);
            var lockoutDuration = TimeSpan.FromMinutes(Math.Max(1, _registration.LockoutMinutes));
            user.RegisterFailedLogin(now, maxFailedAttempts, lockoutDuration);
            AddAudit(existingOrganizationId, user.Id, AuditActions.UserLoginFailed, nameof(User), user.Id.ToString(), context, now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw InvalidCredentials();
        }

        var organizationId = existingOrganizationId;
        if (organizationId is null || organizationId == Guid.Empty)
        {
            AddAudit(null, user.Id, AuditActions.UserLoginFailed, nameof(User), user.Id.ToString(), context, now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw InvalidCredentials();
        }

        user.ResetFailedLogin(now);

        var sessionId = Guid.NewGuid();
        var rawRefreshToken = _refreshTokenService1.GenerateRefreshToken();
        var refreshToken = new RefreshToken(
            Guid.NewGuid(),
            user.Id,
            organizationId.Value,
            _refreshTokenService1.HashRefreshToken(rawRefreshToken),
            sessionId,
            now.AddDays(RefreshTokenLifetimeDays),
            now,
            context.IpAddress,
            context.UserAgent);
        _dbContext.RefreshTokens.Add(refreshToken);
        AddAudit(organizationId.Value, user.Id, AuditActions.UserLoginSucceeded, nameof(User), user.Id.ToString(), context, now);

        await _dbContext.SaveChangesAsync(cancellationToken);

        var roles = await _permissionService.GetRolesAsync(user.Id, organizationId.Value, cancellationToken);
        var permissions = await _permissionService.GetPermissionsAsync(user.Id, organizationId.Value, cancellationToken);
        var accessToken = _tokenService.CreateAccessToken(new AccessTokenRequest(
            user.Id,
            organizationId.Value,
            user.Email,
            user.SecurityStamp,
            roles,
            permissions,
            sessionId,
            now));
        var csrfToken = CreateCsrfToken(sessionId);

        await transaction.CommitAsync(cancellationToken);

        return new AuthenticationResult(
            user.Id,
            organizationId.Value,
            user.Email,
            roles,
            permissions,
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            csrfToken,
            sessionId,
            rawRefreshToken);
    }

    public async Task<AuthenticationResult> RefreshAsync(
        string refreshToken,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new AuthenticationFailedException("invalid_refresh_token", "Invalid refresh token.");
        }

        var now = DateTimeOffset.UtcNow;
        var tokenHash = _refreshTokenService1.HashRefreshToken(refreshToken);
        using var systemScope = _tenantContext.BeginSystemContext("refresh token rotation");
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var tokenId = await LockRefreshTokenIdAsync(connection, tokenHash, cancellationToken);
        if (tokenId is null)
        {
            throw new AuthenticationFailedException("invalid_refresh_token", "Invalid refresh token.");
        }

        var token = await _dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(t => t.Id == tokenId.Value, cancellationToken);
        if (token is null)
        {
            throw new AuthenticationFailedException("invalid_refresh_token", "Invalid refresh token.");
        }

        if (token.WasRotatedOrRevoked)
        {
            await RevokeFamilyAsync(token.TokenFamilyId, token, now, cancellationToken);
            AddAudit(
                token.OrganizationId,
                token.UserId,
                AuditActions.UserRefreshReuseDetected,
                nameof(RefreshToken),
                token.Id.ToString(),
                context,
                now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new AuthenticationFailedException("refresh_token_reuse_detected", "Refresh token reuse detected.");
        }

        if (token.IsExpired(now))
        {
            token.Revoke(now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new AuthenticationFailedException("invalid_refresh_token", "Invalid refresh token.");
        }

        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        var organizationActive = await _dbContext.Organizations
            .AsNoTracking()
            .AnyAsync(o => o.Id == token.OrganizationId && o.IsActive, cancellationToken);
        var membershipActive = await _dbContext.OrganizationMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(m => m.UserId == token.UserId && m.OrganizationId == token.OrganizationId && m.IsActive, cancellationToken);

        if (user is null || !user.IsActive || !organizationActive || !membershipActive)
        {
            token.Revoke(now);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new AuthenticationFailedException("invalid_refresh_token", "Invalid refresh token.");
        }

        var replacementTokenId = Guid.NewGuid();
        var rawReplacementToken = _refreshTokenService1.GenerateRefreshToken();
        var replacementToken = new RefreshToken(
            replacementTokenId,
            token.UserId,
            token.OrganizationId,
            _refreshTokenService1.HashRefreshToken(rawReplacementToken),
            token.TokenFamilyId,
            now.AddDays(RefreshTokenLifetimeDays),
            now,
            context.IpAddress,
            context.UserAgent);
        token.MarkReplaced(replacementTokenId, now);
        _dbContext.RefreshTokens.Add(replacementToken);
        AddAudit(
            token.OrganizationId,
            token.UserId,
            AuditActions.UserRefreshSucceeded,
            nameof(RefreshToken),
            token.Id.ToString(),
            context,
            now);

        await _dbContext.SaveChangesAsync(cancellationToken);

        var roles = await _permissionService.GetRolesAsync(user.Id, token.OrganizationId, cancellationToken);
        var permissions = await _permissionService.GetPermissionsAsync(user.Id, token.OrganizationId, cancellationToken);
        var accessToken = _tokenService.CreateAccessToken(new AccessTokenRequest(
            user.Id,
            token.OrganizationId,
            user.Email,
            user.SecurityStamp,
            roles,
            permissions,
            token.TokenFamilyId,
            now));
        var csrfToken = CreateCsrfToken(token.TokenFamilyId);

        await transaction.CommitAsync(cancellationToken);

        return new AuthenticationResult(
            user.Id,
            token.OrganizationId,
            user.Email,
            roles,
            permissions,
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            csrfToken,
            token.TokenFamilyId,
            rawReplacementToken);
    }

    public async Task<UserProfile?> GetCurrentUserAsync(
        Guid userId,
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || organizationId == Guid.Empty)
        {
            return null;
        }

        // If the request carries verified claims, they must agree with the requested profile scope.
        if (_currentUser.UserId is { } claimedUserId && claimedUserId != userId)
        {
            return null;
        }

        if (_currentUser.OrganizationId is { } claimedOrganizationId && claimedOrganizationId != organizationId)
        {
            return null;
        }

        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return null;
        }

        var organization = await _dbContext.Organizations
            .AsNoTracking()
            .SingleOrDefaultAsync(o => o.Id == organizationId && o.IsActive, cancellationToken);
        if (organization is null)
        {
            return null;
        }

        var isActiveMember = await _dbContext.OrganizationMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.OrganizationId == organizationId && m.IsActive, cancellationToken);
        if (!isActiveMember)
        {
            return null;
        }

        var roles = await _permissionService.GetRolesAsync(userId, organizationId, cancellationToken);
        var permissions = await _permissionService.GetPermissionsAsync(userId, organizationId, cancellationToken);
        return new UserProfile(
            user.Id,
            organization.Id,
            organization.Name,
            user.Email,
            user.EmailConfirmed,
            user.IsActive,
            roles,
            permissions);
    }

    public async Task SignInAsync(string userId, CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
    }

    public async Task SetOrganizationContextAsync(Guid organizationId, CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
    }

    public async Task LogoutAsync(string? refreshToken, RequestContext context, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        using var systemScope = _tenantContext.BeginSystemContext("user logout");
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        RefreshToken? token = null;
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var tokenHash = _refreshTokenService1.HashRefreshToken(refreshToken);
            token = await _dbContext.RefreshTokens
                .IgnoreQueryFilters()
                .SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        }

        if (token is null)
        {
            if (_currentUser.UserId is { } currentUserId && _currentUser.UserId != Guid.Empty)
            {
                AddAudit(
                    _currentUser.OrganizationId,
                    currentUserId,
                    AuditActions.UserLogout,
                    "Session",
                    _currentUser.SessionId?.ToString(),
                    context,
                    now);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return;
        }

        var family = await _dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(t => t.TokenFamilyId == token.TokenFamilyId)
            .ToListAsync(cancellationToken);
        foreach (var familyToken in family)
        {
            familyToken.Revoke(now);
        }

        token.Revoke(now);
        AddAudit(
            token.OrganizationId,
            token.UserId,
            AuditActions.UserLogout,
            nameof(RefreshToken),
            token.TokenFamilyId.ToString(),
            context,
            now);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> VerifyEmailAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u => u.VerificationTokenHash == token && u.VerificationTokenExpiry > DateTimeOffset.UtcNow, cancellationToken);
        if (user is null || user.EmailConfirmed)
        {
            return false;
        }

        user.VerificationTokenHash = null;
        user.VerificationTokenExpiry = null;
        _dbContext.Users.Update(user);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ResetPasswordResult> InitiatePasswordResetAsync(string email, RequestContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return new ResetPasswordResult(false, "invalid_email", "Email is required.");
        }

        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u => u.Email == email.ToUpperInvariant(), cancellationToken);
        if (user is null)
        {
            return new ResetPasswordResult(false, "user_not_found", "User not found.");
        }

        if (!user.IsActive)
        {
            return new ResetPasswordResult(false, "user_inactive", "User account is inactive.");
        }

        // Generate a single-use reset token
        var token = Guid.NewGuid().ToString("N");
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_emailVerification.TokenExpirationMinutes);
        user.ResetTokenHash = token;
        user.ResetTokenExpiry = expiresAt;
        _dbContext.Users.Update(user);
        await _dbContext.SaveChangesAsync(cancellationToken);

        // TODO: Send actual email with reset link
        // _emailService.SendPasswordResetEmail(user.Email, token);

        return new ResetPasswordResult(true, null, "Password reset email sent.");
    }

    public async Task<ResetPasswordResult> ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(newPassword))
        {
            return new ResetPasswordResult(false, "invalid_input", "Token and new password are required.");
        }

        var hashedToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u => u.ResetTokenHash == hashedToken && u.ResetTokenExpiry > DateTimeOffset.UtcNow, cancellationToken);
        if (user is null)
        {
            return new ResetPasswordResult(false, "invalid_token", "Invalid or expired reset token.");
        }

        // Revoke all refresh tokens and rotate security stamp
        var userId = user.Id;
        var organizationId = _currentUser.OrganizationId ?? throw new InvalidOperationException("User organization context required");
        var tokens = await _dbContext.RefreshTokens
            .Where(t => t.UserId == userId)
            .ToListAsync(cancellationToken);
        foreach (var t in tokens)
        {
            t.Revoke(DateTimeOffset.UtcNow);
        }
        user.RotateSecurityStamp(DateTimeOffset.UtcNow);

        var passwordErrors = _passwordPolicy.Validate(newPassword);
        if (passwordErrors.Count > 0)
        {
            // Undo the token clearing on validation failure
            user.ResetTokenHash = hashedToken;
            user.ResetTokenExpiry = user.ResetTokenExpiry;
            _dbContext.Users.Update(user);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new ResetPasswordResult(false, "password_policy", string.Join("; ", passwordErrors));
        }

        user.ResetTokenHash = null;
        user.ResetTokenExpiry = null;
        user.SetPasswordHash(newPassword);
        _dbContext.Users.Update(user);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new ResetPasswordResult(true, null, "Password has been reset successfully.");
    }

    public async Task<ResendVerificationResult> ResendVerificationEmailAsync(Guid userId, RequestContext context, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return new ResendVerificationResult(false, "invalid_user_id", "User ID is required.");
        }

        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return new ResendVerificationResult(false, "user_not_found", "User not found.");
        }

        if (user.EmailConfirmed)
        {
            return new ResendVerificationResult(false, "already_verified", "Email is already confirmed.");
        }

        // Generate a new verification token
        var token = Guid.NewGuid().ToString("N");
        var verifiedAt = DateTimeOffset.UtcNow;
        user.VerificationTokenHash = token;
        user.VerificationTokenExpiry = verifiedAt.AddMinutes(_emailVerification.TokenExpirationMinutes);
        _dbContext.Users.Update(user);
        await _dbContext.SaveChangesAsync(cancellationToken);

        // TODO: Send actual email with verification link
        // _emailService.SendVerificationEmail(user.Email, token);

        return new ResendVerificationResult(true, null, "Verification email resent.");
    }

    public async Task LogoutAllAsync(string? refreshToken, RequestContext context, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        using var systemScope = _tenantContext.BeginSystemContext("user logout all");
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        RefreshToken? token = null;
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var tokenHash = _refreshTokenService1.HashRefreshToken(refreshToken);
            token = await _dbContext.RefreshTokens
                .IgnoreQueryFilters()
                .SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        }

        var userId = token?.UserId ?? _currentUser.UserId;
        if (userId is null || userId == Guid.Empty)
        {
            return;
        }

        var organizationId = token?.OrganizationId ?? _currentUser.OrganizationId;

        var tokens = await _dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(t => t.UserId == userId.Value)
            .ToListAsync(cancellationToken);
        foreach (var userToken in tokens)
        {
            userToken.Revoke(now);
        }

        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u => u.Id == userId.Value, cancellationToken);
        if (user is not null)
        {
            user.RotateSecurityStamp(now);
        }

        AddAudit(
            organizationId,
            userId.Value,
            AuditActions.UserLogoutAll,
            nameof(User),
            userId.Value.ToString(),
            context,
            now);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<(Dictionary<string, Role> Roles, Dictionary<string, Permission> Permissions)> EnsureIdentitySeedAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var roles = await _dbContext.Roles.ToListAsync(cancellationToken);
        var permissions = await _dbContext.Permissions.ToListAsync(cancellationToken);

        var rolesByName = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            rolesByName[role.Name] = role;
        }

        var permissionsByName = new Dictionary<string, Permission>(StringComparer.OrdinalIgnoreCase);
        foreach (var permission in permissions)
        {
            permissionsByName[permission.Name] = permission;
        }

        foreach (var permissionName in PermissionConstants.All)
        {
            if (permissionsByName.ContainsKey(permissionName))
            {
                continue;
            }

            var permission = new Permission(
                Guid.NewGuid(),
                permissionName,
                permissionName.ToUpperInvariant(),
                null,
                true);
            _dbContext.Permissions.Add(permission);
            permissionsByName[permissionName] = permission;
        }

        foreach (var roleName in SystemRolePermissions.Keys)
        {
            if (rolesByName.ContainsKey(roleName))
            {
                continue;
            }

            var role = new Role(
                Guid.NewGuid(),
                roleName,
                roleName.ToUpperInvariant(),
                $"{roleName} system role.",
                true,
                now);
            _dbContext.Roles.Add(role);
            rolesByName[roleName] = role;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var existingMappings = await _dbContext.RolePermissions
            .AsNoTracking()
            .Select(rp => new { rp.RoleId, rp.PermissionId })
            .ToListAsync(cancellationToken);
        var mappingSet = new HashSet<(Guid RoleId, Guid PermissionId)>();
        foreach (var mapping in existingMappings)
        {
            mappingSet.Add((mapping.RoleId, mapping.PermissionId));
        }

        var addedMappings = false;
        foreach (var (roleName, permissionNames) in SystemRolePermissions)
        {
            var role = rolesByName[roleName];
            foreach (var permissionName in permissionNames)
            {
                var permission = permissionsByName[permissionName];
                if (mappingSet.Add((role.Id, permission.Id)))
                {
                    _dbContext.RolePermissions.Add(new RolePermission(role.Id, permission.Id));
                    addedMappings = true;
                }
            }
        }

        if (addedMappings)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return (rolesByName, permissionsByName);
    }

    private async Task<Guid?> FindActiveOrganizationIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await _dbContext.OrganizationMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.IsActive)
            .Join(
                _dbContext.Organizations.AsNoTracking(),
                member => member.OrganizationId,
                organization => organization.Id,
                (member, organization) => new { member.JoinedAtUtc, OrganizationId = organization.Id, OrganizationIsActive = organization.IsActive })
            .Where(item => item.OrganizationIsActive)
            .OrderBy(item => item.JoinedAtUtc)
            .Select(item => (Guid?)item.OrganizationId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<Guid?> LockRefreshTokenIdAsync(
        DbConnection connection,
        string tokenHash,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "SELECT \"Id\" FROM refresh_tokens WHERE \"TokenHash\" = @tokenHash FOR UPDATE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@tokenHash";
        parameter.Value = tokenHash;
        command.Parameters.Add(parameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result switch
        {
            Guid id => id,
            string value when Guid.TryParse(value, out var parsed) => parsed,
            _ => null,
        };
    }

    private async Task RevokeFamilyAsync(
        Guid tokenFamilyId,
        RefreshToken? currentToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        currentToken?.Revoke(now);
        var family = await _dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(t => t.TokenFamilyId == tokenFamilyId)
            .ToListAsync(cancellationToken);
        foreach (var familyToken in family)
        {
            familyToken.Revoke(now);
        }
    }

    private string CreateCsrfToken(Guid sessionId)
    {
        return _refreshTokenService2 is ICsrfTokenService csrfTokenService
            ? csrfTokenService.CreateToken(sessionId)
            : _refreshTokenService2.GenerateRefreshToken();
    }

    private void AddAudit(
        Guid? organizationId,
        Guid? actorUserId,
        string action,
        string entityType,
        string? entityId,
        RequestContext context,
        DateTimeOffset occurredAtUtc)
    {
        var auditEvent = new AuditEvent(
            action,
            entityType,
            entityId,
            organizationId,
            actorUserId,
            ActorType: "user",
            CorrelationId: context.CorrelationId,
            TraceId: context.TraceId,
            IpAddress: context.IpAddress,
            UserAgent: context.UserAgent,
            PayloadJson: "{}",
            OccurredAtUtc: occurredAtUtc);
        _dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));
    }

    private static string BuildSlug(string organizationName)
    {
        var chars = organizationName
            .Trim()
            .ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var slugBase = new string(chars).Trim('-');
        while (slugBase.Contains("--", StringComparison.Ordinal))
        {
            slugBase = slugBase.Replace("--", "-", StringComparison.Ordinal);
        }

        if (slugBase.Length == 0)
        {
            slugBase = "workspace";
        }

        var suffix = Guid.NewGuid().ToString("N")[..12];
        var maxBaseLength = Organization.SlugMaxLength - suffix.Length - 1;
        if (slugBase.Length > maxBaseLength)
        {
            slugBase = slugBase[..maxBaseLength].TrimEnd('-');
        }

        return $"{slugBase}-{suffix}";
    }

    private static AuthenticationFailedException InvalidCredentials() =>
        new("invalid_credentials", "Invalid credentials.");
}
