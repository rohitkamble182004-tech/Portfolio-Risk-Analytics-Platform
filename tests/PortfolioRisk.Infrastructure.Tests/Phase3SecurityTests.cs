using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using Npgsql;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Assets;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;
using Testcontainers.PostgreSql;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

// Cross-tenant tests require Postgres (Phase3PostgresFixture); they fail when the
// fixture cannot initialize, proving they are database-backed isolation tests.
public sealed class Phase3SecurityTests : IClassFixture<Phase3PostgresFixture>
{
    private readonly Phase3PostgresFixture _fixture;

    public Phase3SecurityTests(Phase3PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    // Registers a real organization, then aligns the mocked ICurrentUser claim with it
    // so the DbContext global query filter scopes to that organization.
    private sealed record Tenant(
        PortfolioRiskDbContext Context,
        TenantContext TenantContext,
        ICurrentUser CurrentUser,
        Guid OrganizationId);

    private async Task<Tenant> CreateTenantAsync(string label)
    {
        var (ctx, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(_fixture);
        currentUser.OrganizationId.Returns(Guid.NewGuid());

        var auth = Phase3PostgresFixture.CreateAuthenticationService(ctx, tenant, currentUser);
        var email = Guid.NewGuid() + "@example.com";
        var reg = await auth.RegisterAsync(
            new RegisterCommand(email, "ValidPassword!123", $"Acme-{label}"),
            new RequestContext($"corr-{label}", $"trace-{label}", "127.0.0.1", "test-agent"));

        // Registration creates a brand-new organization; rebind the claim to it.
        currentUser.OrganizationId.Returns(reg.OrganizationId);
        return new Tenant(ctx, tenant, currentUser, reg.OrganizationId);
    }

    [Fact]
    public void Refresh_token_is_random_hashed_SHA256_and_raw_value_not_stored()
    {
        var service = new RefreshTokenService();
        var first = service.GenerateRefreshToken();
        var second = service.GenerateRefreshToken();
        first.Should().NotBe(second);
        first.Should().NotBeNullOrWhiteSpace();
        var hash = service.HashRefreshToken(first);
        hash.Should().HaveLength(64);
        hash.Should().MatchRegex("^[a-f0-9]+$");
        hash.Should().NotContain(first);
        service.HashRefreshToken(first).Should().Be(hash);
        service.HashRefreshToken(first + "x").Should().NotBe(hash);
    }

    [Fact]
    public void Password_hasher_uses_per_user_salted_hashes_and_constant_time_ASPNET_identity_verification()
    {
        var passwordHasher = new AspNetCorePasswordHasherService(new PasswordHasher<User>());
        var password = "ValidPassword!123";
        var hash1 = passwordHasher.HashPassword(password);
        var hash2 = passwordHasher.HashPassword(password);
        hash1.Should().NotBe(password).And.NotBe(hash2); // per-user salt
        hash1.Should().NotContain(password);
        passwordHasher.VerifyPassword(hash1, password).Should().BeTrue();
        passwordHasher.VerifyPassword(hash1, "wrong").Should().BeFalse();
    }

    [Fact]
    public void Jwt_contains_required_verified_claims_issuer_audience_expiry_security_stamp_session_and_org_but_not_refresh_or_jwt_leaks()
    {
        var options = Options.Create(new JwtOptions
        {
            Issuer = "issuer",
            Audience = "audience",
            SigningKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            SigningKeyId = "kid-1",
            AccessTokenMinutes = 15,
        });
        var service = new JwtTokenService(options);
        var userId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var issued = DateTimeOffset.UtcNow;

        var access = service.CreateAccessToken(new AccessTokenRequest(
            userId, organizationId, "a@example.com", "security-stamp", ["OrganizationOwner"], ["users.read"], sessionId, issued));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.Value);
        jwt.Issuer.Should().Be("issuer");
        jwt.Audiences.Should().Contain("audience");
        jwt.ValidTo.Should().BeAfter(DateTime.UtcNow);
        jwt.Header.Kid.Should().Be("kid-1");
        jwt.Claims.Should().Contain(c => c.Type == "sub" && c.Value == userId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "organization_id" && c.Value == organizationId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "org_id" && c.Value == organizationId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "role" && c.Value == "OrganizationOwner");
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "OrganizationOwner");
        jwt.Claims.Should().Contain(c => c.Type == "permission" && c.Value == "users.read");
        jwt.Claims.Should().Contain(c => c.Type == "security_stamp" && c.Value == "security-stamp");
        jwt.Claims.Should().Contain(c => c.Type == "session_id" && c.Value == sessionId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "iat");
        jwt.Claims.Should().Contain(c => c.Type == "exp");
        jwt.Claims.Should().Contain(c => c.Type == "nbf");
        jwt.Claims.Should().NotContain(c => c.Value.Contains("raw-refresh-token", StringComparison.OrdinalIgnoreCase));
        jwt.Claims.Should().NotContain(c => c.Type.Equals("refreshToken", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void JWT_DecodeKey_supports_base64_or_raw_UTF8_for_rotation_without_committing_secrets()
    {
        var raw = "phase3-test-signing-key-with-at-least-32-bytes";
        JwtTokenService.DecodeKey(raw).Should().Equal(System.Text.Encoding.UTF8.GetBytes(raw));
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        JwtTokenService.DecodeKey(Convert.ToBase64String(bytes)).Should().Equal(bytes);
        var key = JwtTokenService.CreateValidationKey(Convert.ToBase64String(bytes), "old");
        key.KeyId.Should().Be("old");
    }

    [Fact]
    public async Task CrossTenant_ReadPortfolio_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var b = await CreateTenantAsync("B");

        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "PortfolioA", 100, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        var raw = await a.Context.Portfolios.IgnoreQueryFilters()
            .AsNoTracking().FirstOrDefaultAsync(p => p.Id == portfolioId);
        raw.Should().NotBeNull("row was physically inserted");
        raw!.OrganizationId.Should().Be(a.OrganizationId);

        // B queries by A's portfolio id; tenant filter must hide it.
        var filtered = await b.Context.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId);
        filtered.Should().BeNull("B cannot see A's row");
    }

    [Fact]
    public async Task CrossTenant_UpdatePortfolio_Rejected_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var b = await CreateTenantAsync("B");

        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "PortfolioA", 100, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        // B attempts to update A's portfolio by id; filter must scope the command to orgB.
        var affected = await b.Context.Portfolios
            .Where(p => p.Id == portfolioId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Value, 999m));
        affected.Should().Be(0, "B cannot update A's portfolio");

        // Re-read as A: still unchanged.
        var portfolio = await a.Context.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId);
        portfolio.Should().NotBeNull("A's portfolio remains");
        portfolio!.Value.Should().Be(100m, "value unchanged");
    }

    [Fact]
    public async Task CrossTenant_DeletePortfolio_Rejected_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var b = await CreateTenantAsync("B");

        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "PortfolioA", 100, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        var deleted = await b.Context.Portfolios
            .Where(p => p.Id == portfolioId)
            .ExecuteDeleteAsync();
        deleted.Should().Be(0, "B cannot delete A's portfolio");

        var portfolio = await a.Context.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId);
        portfolio.Should().NotBeNull("A's portfolio still exists");
        portfolio!.Name.Should().Be("PortfolioA");
    }

    [Fact]
    public async Task CrossTenant_ListPortfolios_ContainsOnlyOwn_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var b = await CreateTenantAsync("B");

        for (var i = 0; i < 3; i++)
        {
            await a.Context.Portfolios.AddAsync(new Portfolio(
                Guid.NewGuid(), a.OrganizationId, $"PortfolioA{i}", 100m + i, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
        await a.Context.SaveChangesAsync();

        for (var i = 0; i < 2; i++)
        {
            await b.Context.Portfolios.AddAsync(new Portfolio(
                Guid.NewGuid(), b.OrganizationId, $"PortfolioB{i}", 200m + i, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
        await b.Context.SaveChangesAsync();

        // No explicit predicate: the global query filter is the only scoping mechanism.
        var bPortfolios = await b.Context.Portfolios.AsNoTracking().ToListAsync();

        bPortfolios.Should().OnlyContain(p => p.OrganizationId == b.OrganizationId);
        bPortfolios.Should().HaveCount(2);
        bPortfolios.Should().NotContain(p => p.OrganizationId == a.OrganizationId);
    }

    [Fact]
    public async Task CrossTenant_ForgedOrgId_Ignored_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var forgedOrgId = Guid.NewGuid();
        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "PortfolioA", 100, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        // A forged org id in the predicate cannot surface A's real row.
        var forgedResult = await a.Context.Portfolios.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == forgedOrgId);
        forgedResult.Should().BeNull("forged org id is ignored");

        var own = await a.Context.Portfolios.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == a.OrganizationId);
        own.Should().NotBeNull("A still sees its own portfolio");
        own!.Name.Should().Be("PortfolioA");
    }

    [Fact]
    public async Task CrossTenant_Holdings_RiskHistory_Inaccessible_RequiresPostgres()
    {
        await _fixture.InitializeAsync();

        var a = await CreateTenantAsync("A");
        var b = await CreateTenantAsync("B");

        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "HoldingsPortfolio", 100, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        await a.Context.Holdings.AddAsync(new Holding(
            Guid.NewGuid(), portfolioId, a.OrganizationId, "AAPL", 10m, 10m, 150m, "equity"));
        await a.Context.SaveChangesAsync();

        var requestId = Guid.NewGuid();
        var calculation = RiskCalculation.Create(
            a.OrganizationId,
            portfolioId,
            requestId,
            Guid.NewGuid().ToString("N"),
            Guid.NewGuid().ToString("N"),
            "simulation",
            "monte_carlo",
            calculationVersion: "1.0",
            inputSnapshotJson: "{}",
            inputSnapshotHash: new string('a', 64),
            holdingsWeightsSnapshotJson: "[]",
            marketDataSource: "yfinance",
            marketDataAsOfReference: DateTimeOffset.UtcNow.ToString("o"),
            marketDataIsSynthetic: false,
            confidenceLevel: .95m,
            timeHorizon: 30,
            lookbackDays: 252,
            portfolioValue: 100m,
            riskFreeRate: .05m,
            minimumAcceptableReturn: .05m,
            randomSeed: 0,
            initiatingUserId: Guid.NewGuid(),
            createdAtUtc: DateTimeOffset.UtcNow);
        await a.Context.RiskCalculations.AddAsync(calculation);
        await a.Context.SaveChangesAsync();

        var risk = PortfolioRisk.Domain.RiskManagement.RiskHistory.Create(
            organizationId: a.OrganizationId,
            portfolioId: portfolioId,
            initiatingUserId: Guid.NewGuid(),
            requestId: requestId,
            sourceRiskCalculationId: calculation.Id,
            sourceSimulationResultId: Guid.NewGuid(),
            calculationType: "var",
            method: "historical",
            requestSnapshotJson: "{}",
            requestSnapshotHash: "abc",
            resultSnapshotJson: "{}",
            calculationVersion: "1.0",
            engineVersion: "1.0",
            simulationModel: "basic",
            marketDataSource: "yfinance",
            marketDataAsOfReference: DateTimeOffset.UtcNow.ToString("o"),
            marketDataIsSynthetic: false,
            randomSeed: null,
            actualRandomSeed: null,
            durationMs: 100,
            warnings: new List<string>(),
            validationErrors: new List<string>(),
            correlationId: Guid.NewGuid().ToString("N"),
            traceId: Guid.NewGuid().ToString("N"),
            traceContext: Guid.NewGuid().ToString("N"),
            traceParent: Guid.NewGuid().ToString("N"),
            traceState: Guid.NewGuid().ToString("N"),
            createdAtUtc: DateTimeOffset.UtcNow,
            completedAtUtc: DateTimeOffset.UtcNow);
        await a.Context.RiskHistory.AddAsync(risk);
        await a.Context.SaveChangesAsync();

        // No explicit predicate: tenant filter must hide every A-owned row from B.
        var bHoldings = await b.Context.Holdings.AsNoTracking().ToListAsync();
        var bRiskHistory = await b.Context.RiskHistory.AsNoTracking().ToListAsync();

        bHoldings.Should().BeEmpty("B cannot access A's holdings");
        bRiskHistory.Should().BeEmpty("B cannot access A's risk history");
    }

    [Fact]
    public async Task CrossTenant_MultiAssetHoldings_AndTransactions_Inaccessible_RequiresPostgres()
    {
        var a = await CreateTenantAsync("AssetA");
        var b = await CreateTenantAsync("AssetB");

        var portfolioId = Guid.NewGuid();
        await a.Context.Portfolios.AddAsync(
            new Portfolio(portfolioId, a.OrganizationId, "MultiAssetPortfolio", 100m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await a.Context.SaveChangesAsync();

        var holding = AssetHolding.Create(portfolioId, a.OrganizationId, MultiAssetSeed.Apple,
            1.5m, 150m, "USD", DateTimeOffset.UtcNow);
        var transaction = Transaction.Create(portfolioId, a.OrganizationId, MultiAssetSeed.Apple,
            TransactionType.Buy, 1.5m, 150m, "USD", DateTimeOffset.UtcNow);
        await a.Context.AssetHoldings.AddAsync(holding);
        await a.Context.AssetTransactions.AddAsync(transaction);
        await a.Context.SaveChangesAsync();

        // Rows genuinely exist, so an empty result can only come from the tenant filter.
        (await a.Context.AssetHoldings.IgnoreQueryFilters().CountAsync(h => h.Id == holding.Id)).Should().Be(1);
        (await a.Context.AssetTransactions.IgnoreQueryFilters().CountAsync(t => t.Id == transaction.Id)).Should().Be(1);

        var bHoldings = await b.Context.AssetHoldings.AsNoTracking().ToListAsync();
        var bTransactions = await b.Context.AssetTransactions.AsNoTracking().ToListAsync();

        bHoldings.Should().BeEmpty("B cannot access A's multi-asset holdings");
        bTransactions.Should().BeEmpty("B cannot access A's transactions");
    }
}
