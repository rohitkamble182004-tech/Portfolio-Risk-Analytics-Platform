using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;

namespace PortfolioRisk.Api.Extensions;

public static class SecurityServiceExtensions
{
    public static IServiceCollection AddPortfolioRiskPersistence(this IServiceCollection services, IConfiguration configuration) =>
        PortfolioRisk.Infrastructure.Persistence.PortfolioRiskPersistenceServiceCollectionExtensions.AddPortfolioRiskPersistence(services, configuration);

    public static IServiceCollection AddPortfolioRiskSecurity(this IServiceCollection services, IConfiguration configuration, bool isProduction)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<RefreshTokenOptions>(configuration.GetSection(RefreshTokenOptions.SectionName));
        services.Configure<PasswordPolicy>(configuration.GetSection("PasswordPolicy"));
        services.Configure<RegistrationOptions>(configuration.GetSection("Registration"));
        services.Configure<RateLimitingOptions>(configuration.GetSection("RateLimiting"));
        services.Configure<EmailVerificationOptions>(configuration.GetSection("EmailVerification"));

        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey))
        {
            if (isProduction)
            {
                throw new InvalidOperationException(
                    "JWT signing key is missing. Set the Jwt__SigningKey environment variable before starting the API in Production.");
            }

            // Development-only ephemeral key: tokens are valid for this process only and never persisted in source.
            var ephemeral = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            configuration[$"{JwtOptions.SectionName}:SigningKey"] = ephemeral;
            jwtOptions.SigningKey = ephemeral;
        }
        services.Configure<JwtOptions>(options =>
        {
            if (string.IsNullOrWhiteSpace(options.SigningKey)) options.SigningKey = jwtOptions.SigningKey;
        });

        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<IPasswordHasherService, AspNetCorePasswordHasherService>();
        services.AddSingleton<IRefreshTokenService, RefreshTokenService>();
        services.AddSingleton<ICsrfTokenService, RefreshTokenService>();
        services.AddSingleton<IInviteTokenService, InviteTokenService>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<IAuditStore, EfCoreAuditStore>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ICurrentTenant, TenantContext>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddHttpContextAccessor();
        services.AddScoped<IPermissionService, EfCorePermissionService>();
        services.AddScoped<ISessionValidator, EfCoreSessionValidator>();
        services.AddScoped<PortfolioRisk.Application.Authentication.IAuthenticationService, EfCoreAuthenticationService>();
    services.AddScoped<IFaultInjector, NoOpFaultInjector>();
    services.AddScoped<IFaultInjector, NoOpFaultInjector>();
        services.AddScoped<IOrganizationManagementService, EfCoreOrganizationManagementService>();
        services.AddScoped<IInviteService, EfCoreInviteService>();
        services.AddScoped<IClaimsTransformation, PermissionClaimsTransformation>();
        services.AddScoped<IAuthorizationHandler, PermissionRequirementHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationMiddlewareResultHandler>();

        var issuer = jwtOptions.Issuer;
        var audience = jwtOptions.Audience;
        var clockSkew = TimeSpan.FromSeconds(Math.Max(0, jwtOptions.ClockSkewSeconds));
        var currentKey = JwtTokenService.CreateValidationKey(jwtOptions.SigningKey, jwtOptions.SigningKeyId);
        var validationKeys = new List<SymmetricSecurityKey> { currentKey };
        foreach (var (keyId, key) in jwtOptions.ValidationKeys)
        {
            if (!string.IsNullOrWhiteSpace(key)) validationKeys.Add(JwtTokenService.CreateValidationKey(key, keyId));
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = isProduction;
                options.SaveToken = false; // no JWT forwarding/storage for Python; raw JWT isn't logged
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKeys = validationKeys,
                    ValidateLifetime = true,
                    ClockSkew = clockSkew,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    RequireAudience = true,
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = ValidateSecurityStampMembershipAndSessionAsync,
                };
            });

        var policies = PermissionConstants.All;
        services.AddAuthorization(authorization =>
        {
            foreach (var permission in policies)
            {
                authorization.AddPolicy(permission, policy => policy.Requirements.Add(new PermissionRequirement(permission)));
            }
            authorization.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            authorization.FallbackPolicy = null; // health + public auth remain reachable; protected endpoints use [Authorize]/policy explicitly
        });

        services.AddRateLimiter(options =>
        {
            var rateLimits = configuration.GetSection("RateLimiting").Get<RateLimitingOptions>() ?? new RateLimitingOptions();
            AddFixedWindowPolicy(options, "login", rateLimits.LoginPermitLimit, rateLimits.WindowMinutes);
            AddFixedWindowPolicy(options, "registration", rateLimits.RegistrationPermitLimit, rateLimits.WindowMinutes);
            AddFixedWindowPolicy(options, "refresh", rateLimits.RefreshPermitLimit, rateLimits.WindowMinutes);
            AddFixedWindowPolicy(options, "password_reset", rateLimits.PasswordResetPermitLimit, rateLimits.WindowMinutes);
            AddFixedWindowPolicy(options, "auth", rateLimits.LoginPermitLimit, rateLimits.WindowMinutes);

            options.OnRejected = async (context, cancellationToken) =>
            {
                var httpContext = context.HttpContext;
                var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
                var traceId = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
                httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                httpContext.Response.ContentType = "application/problem+json";
                var problem = new ProblemDetails
                {
                    Type = "https://httpstatuses.com/429",
                    Title = "Rate limit exceeded.",
                    Status = StatusCodes.Status429TooManyRequests,
                    Detail = "Too many requests. Please retry later.",
                    Instance = httpContext.Request.Path,
                };
                problem.Extensions["errorCode"] = "rate_limited";
                problem.Extensions["correlationId"] = correlationId;
                problem.Extensions["traceId"] = traceId;
                await httpContext.Response.WriteAsync(JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken);
            };
        });

        return services;
    }

    private static void AddFixedWindowPolicy(RateLimiterOptions options, string policyName, int permitLimit, int windowMinutes)
    {
        options.AddPolicy(policyName, context =>
        {
            var partitionKey = (context.Connection.RemoteIpAddress?.ToString() ?? "unknown") + "|" + context.Request.Path.Value;
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, permitLimit),
                    Window = TimeSpan.FromMinutes(Math.Max(1, windowMinutes)),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true,
                });
        });
    }

    private static async Task ValidateSecurityStampMembershipAndSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            context.Fail("invalid_token");
            return;
        }

        var userIdValue = principal.FindFirst("sub")?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var organizationIdValue = principal.FindFirst("organization_id")?.Value ?? principal.FindFirst("org_id")?.Value;
        var securityStamp = principal.FindFirst("security_stamp")?.Value;
        var sessionIdValue = principal.FindFirst("session_id")?.Value ?? principal.FindFirst("sid")?.Value;
        if (!Guid.TryParse(userIdValue, out var userId) ||
            !Guid.TryParse(organizationIdValue, out var organizationId) ||
            !Guid.TryParse(sessionIdValue, out var sessionId) ||
            string.IsNullOrWhiteSpace(securityStamp))
        {
            context.Fail("missing_required_claims");
            return;
        }

        var sessionValidator = context.HttpContext.RequestServices.GetRequiredService<ISessionValidator>();
        if (!await sessionValidator.ValidateAsync(userId, organizationId, securityStamp, sessionId, context.HttpContext.RequestAborted))
        {
            context.Fail("invalid_session_or_membership");
            return;
        }
    }

    public static string? ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("PortfolioRisk") ?? configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;

        var pythonStyleDatabaseUrl = configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(pythonStyleDatabaseUrl)) return null;
        return ConvertPythonPostgresUrl(pythonStyleDatabaseUrl);
    }

    public static string? ConvertPythonPostgresUrl(string value)
    {
        if (value.StartsWith("postgresql+asyncpg://", StringComparison.OrdinalIgnoreCase)) value = "postgresql://" + value["postgresql+asyncpg://".Length..];
        if (value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)) value = "postgresql://" + value["postgres://".Length..];
        if (!value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)) return value; // already Npgsql key-value or other Npgsql-compatible string

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var sslMode = query["sslmode"];

        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = database,
            Username = username,
            Password = password,
        };
        if (!string.IsNullOrWhiteSpace(sslMode))
        {
            if (Enum.TryParse<Npgsql.SslMode>(sslMode, ignoreCase: true, out var parsed)) builder.SslMode = parsed;
        }
        return builder.ConnectionString;
    }
}

public sealed class RateLimitingOptions
{
    public int LoginPermitLimit { get; set; } = 10;
    public int RegistrationPermitLimit { get; set; } = 5;
    public int RefreshPermitLimit { get; set; } = 20;
    public int PasswordResetPermitLimit { get; set; } = 5;
    public int WindowMinutes { get; set; } = 1;
}
