using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;

namespace PortfolioRisk.Infrastructure.Identity;

public sealed class EfCoreAuthenticationService :
    IAuthenticationService
{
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
        IOptions<RegistrationOptions> registrationOptions)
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
    }

    public async Task<AuthenticationResult> RegisterAsync(
        RegisterCommand command,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Task<RegistrationStatus> GetRegistrationStatusAsync(
        CancellationToken cancellationToken = default)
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
        throw new NotImplementedException();
    }

    public async Task<UserProfile?> GetCurrentUserAsync(
        Guid userId,
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public async Task<AuthenticationResult> RefreshAsync(
        string refreshToken,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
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
        await Task.CompletedTask;
    }

    public async Task LogoutAllAsync(string? refreshToken, RequestContext context, CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
    }
}