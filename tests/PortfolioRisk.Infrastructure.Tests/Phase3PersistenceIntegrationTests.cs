using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;
using Testcontainers.PostgreSql;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase3PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public string ConnectionString => _container?.GetConnectionString()
        ?? throw new InvalidOperationException("PostgreSQL test container has not started.");

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:15")
            .WithDatabase("portfolio_risk")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();
        await _container.StartAsync();

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null) await _container.DisposeAsync();
    }

    public PortfolioRiskDbContext CreateContext(ITenantContext? tenantContext = null)
    {
        var options = new DbContextOptionsBuilder<PortfolioRiskDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        return new PortfolioRiskDbContext(options, tenantContext ?? SystemTenant());
    }

    public PortfolioRiskDbContext CreateContextFor(string connectionString, ITenantContext? tenantContext = null)
    {
        var options = new DbContextOptionsBuilder<PortfolioRiskDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new PortfolioRiskDbContext(options, tenantContext ?? SystemTenant());
    }

    public static ITenantContext SystemTenant()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.IsSystemContext.Returns(true);
        tenant.OrganizationId.Returns((Guid?)null);
        return tenant;
    }

    public static (PortfolioRiskDbContext Context, TenantContext Tenant, ICurrentUser CurrentUser) CreateAuthenticationContext(Phase3PostgresFixture fixture)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        var tenant = new TenantContext(currentUser);
        return (fixture.CreateContext(tenant), tenant, currentUser);
    }

    public static EfCoreAuthenticationService CreateAuthenticationService(
        PortfolioRiskDbContext context,
        TenantContext tenant,
        ICurrentUser currentUser,
        RegistrationOptions? registration = null,
        RefreshTokenOptions? refresh = null,
        PasswordPolicy? passwordPolicy = null)
    {
        var jwt = new JwtOptions
        {
            Issuer = "phase3-tests",
            Audience = "phase3-tests",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            SigningKeyId = "test-key",
            AccessTokenMinutes = 15,
            ClockSkewSeconds = 30,
        };
        var tokenService = new JwtTokenService(Options.Create(jwt));
        var refreshTokenService = new RefreshTokenService();
        var hasher = new AspNetCorePasswordHasherService(new PasswordHasher<User>());

        return new EfCoreAuthenticationService(
            context,
            hasher,
            tokenService,
            refreshTokenService,
            refreshTokenService,
            new EfCorePermissionService(context),
            tenant,
            currentUser,
            Options.Create(jwt),
            Options.Create(refresh ?? new RefreshTokenOptions { ExpirationDays = 14 }),
            Options.Create(passwordPolicy ?? new PasswordPolicy()),
            Options.Create(registration ?? new RegistrationOptions { Mode = RegistrationMode.Open, MaxFailedAttempts = 3, LockoutMinutes = 15 }));
    }
}

public sealed class Phase3PersistenceIntegrationTests(Phase3PostgresFixture fixture) : IClassFixture<Phase3PostgresFixture>
{
    private static readonly string[] ExistingTables = ["portfolios", "holdings", "securities", "daily_prices"];
    private static readonly string[] EnterpriseTables =
    [
        "organizations", "users", "organization_members", "roles", "permissions",
        "role_permissions", "user_roles", "refresh_tokens", "audit_logs", "idempotency_records",
    ];

    [Fact]
    public async Task Baseline_and_additive_migrations_preserve_existing_columns_and_create_enterprise_tables()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        var tables = await ReadStringsAsync(connection,
            "select table_name from information_schema.tables where table_schema = 'public' order by table_name");
        tables.Should().Contain(ExistingTables).And.Contain(EnterpriseTables);

        (await ReadColumnsAsync(connection, "portfolios")).Should().Equal(
            ("id", "uuid", "NO", null),
            ("name", "character varying", "NO", null),
            ("value", "numeric", "NO", null),
            ("created_at", "timestamp with time zone", "NO", "now()"),
            ("updated_at", "timestamp with time zone", "NO", "now()"),
            ("description", "text", "YES", null),
            ("currency", "character varying", "NO", null),
            ("benchmark", "character varying", "YES", null),
            ("organization_id", "uuid", "NO", null)); // Phase 4A additive tenant ownership

        (await ReadColumnsAsync(connection, "holdings")).Should().Equal(
            ("id", "uuid", "NO", null),
            ("portfolio_id", "uuid", "NO", null),
            ("ticker", "character varying", "NO", null),
            ("weight", "numeric", "NO", "0.0"),
            ("quantity", "numeric", "NO", null),
            ("avg_cost", "numeric", "NO", null),
            ("asset_class", "character varying", "NO", "'equity'::character varying"),
            ("organization_id", "uuid", "NO", null)); // Phase 4A additive tenant ownership

        (await ReadColumnsAsync(connection, "securities")).Should().Equal(
            ("ticker", "character varying", "NO", null),
            ("name", "character varying", "YES", null),
            ("exchange", "character varying", "YES", null),
            ("currency", "character varying", "NO", null),
            ("last_synced_at", "timestamp with time zone", "YES", null));

        (await ReadColumnsAsync(connection, "daily_prices")).Should().Equal(
            ("id", "integer", "NO", null),
            ("ticker", "character varying", "NO", null),
            ("date", "date", "NO", null),
            ("open", "double precision", "YES", null),
            ("high", "double precision", "YES", null),
            ("low", "double precision", "YES", null),
            ("close", "double precision", "NO", null),
            ("volume", "double precision", "YES", null),
            ("adj_close", "double precision", "YES", null));

        var uniquePairs = await ReadStringsAsync(connection,
            "select indexname from pg_indexes where schemaname = 'public' and tablename in ('holdings','daily_prices') order by indexname");
        uniquePairs.Should().Contain("daily_prices_ticker_date_key").And.Contain("IX_holdings_portfolio_id");
    }

    [Fact]
    public async Task Existing_data_can_be_inserted_and_read_through_the_EF_mapping_without_schema_changes()
    {
        var portfolioId = Guid.NewGuid();
        var ticker = "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await ExecuteAsync(connection,
            "insert into securities (ticker, name, exchange, currency, last_synced_at) values (@ticker, 'Test security', 'TEST', 'USD', now())",
            ("ticker", ticker));
        await ExecuteAsync(connection,
            "insert into portfolios (id, name, value, created_at, updated_at, description, currency, benchmark, organization_id) values (@id, 'Existing portfolio', 123.45, now(), now(), 'existing', 'USD', 'SPX', (select \"Id\" from organizations where \"Slug\" = 'bootstrap' limit 1))",
            ("id", portfolioId));
        await ExecuteAsync(connection,
            "insert into holdings (id, portfolio_id, ticker, weight, quantity, avg_cost, asset_class, organization_id) values (@id, @portfolio, @ticker, 1.0, 10.0, 12.345, 'equity', (select organization_id from portfolios where id = @portfolio))",
            ("id", Guid.NewGuid()), ("portfolio", portfolioId), ("ticker", ticker));
        await ExecuteAsync(connection,
            "insert into daily_prices (ticker, date, open, high, low, close, volume, adj_close) values (@ticker, current_date, 1.0, 2.0, 0.5, 1.5, 1000, 1.5)",
            ("ticker", ticker));

        await using var db = fixture.CreateContext();
        var portfolio = await db.Portfolios.AsNoTracking().SingleAsync(p => p.Id == portfolioId);
        portfolio.Name.Should().Be("Existing portfolio");
        portfolio.Value.Should().Be(123.45m);
        portfolio.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        portfolio.Currency.Should().Be("USD");

        var holding = await db.Holdings.AsNoTracking().SingleAsync(h => h.PortfolioId == portfolioId);
        holding.Ticker.Should().Be(ticker);
        holding.Weight.Should().Be(1.0m);
        holding.Quantity.Should().Be(10.0m);

        var price = await db.DailyPrices.AsNoTracking().SingleAsync(p => p.Ticker == ticker);
        price.Close.Should().Be(1.5m);
        price.Date.Should().Be(DateOnly.FromDateTime(DateTime.UtcNow));

        await ExecuteAsync(connection, "delete from daily_prices where ticker = @ticker", ("ticker", ticker));
        await ExecuteAsync(connection, "delete from holdings where portfolio_id = @id", ("id", portfolioId));
        await ExecuteAsync(connection, "delete from portfolios where id = @id", ("id", portfolioId));
        await ExecuteAsync(connection, "delete from securities where ticker = @ticker", ("ticker", ticker));
    }

    [Fact]
    public async Task Additive_enterprise_migration_leaves_an_existing_alembic_created_schema_and_data_intact()
    {
        var databaseName = "phase3_existing_" + Guid.NewGuid().ToString("N")[..12];
        var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString);
        var adminConnectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres" }.ConnectionString;
        var existingConnectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = databaseName }.ConnectionString;

        await using (var admin = new NpgsqlConnection(adminConnectionString))
        {
            await admin.OpenAsync();
            await ExecuteAsync(admin, $"create database \"{databaseName}\"");
        }

        try
        {
            await using var existing = new NpgsqlConnection(existingConnectionString);
            await existing.OpenAsync();
            foreach (var statement in ExistingSchemaStatements()) await ExecuteAsync(existing, statement);
            await ExecuteAsync(existing,
                "insert into portfolios (id, name, value, created_at, updated_at, description, currency, benchmark) values ('11111111-1111-1111-1111-111111111111', 'Alembic portfolio', 10.5, now(), now(), null, 'USD', null)");
            await ExecuteAsync(existing, "create table \"__EFMigrationsHistory\" (\"MigrationId\" character varying(150) not null primary key, \"ProductVersion\" character varying(32) not null)");
            await ExecuteAsync(existing,
                "insert into \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") values ('20261207131024_ExistingSchemaBaseline', '10.0.15')");

            var tablesBefore = await ReadStringsAsync(existing,
                "select table_name from information_schema.tables where table_schema = 'public' and table_type = 'BASE TABLE' order by table_name");

            await using (var db = fixture.CreateContextFor(existingConnectionString))
            {
                await db.Database.MigrateAsync("20261207131039_AddEnterpriseIdentity");
            }

            var tablesAfter = await ReadStringsAsync(existing,
                "select table_name from information_schema.tables where table_schema = 'public' and table_type = 'BASE TABLE' order by table_name");
            tablesAfter.Should().Contain(tablesBefore);
            tablesAfter.Should().Contain(EnterpriseTables);
            (await ReadColumnsAsync(existing, "portfolios")).Should().Equal(
                ("id", "uuid", "NO", null),
                ("name", "character varying", "NO", null),
                ("value", "numeric", "NO", null),
                ("created_at", "timestamp with time zone", "NO", "now()"),
                ("updated_at", "timestamp with time zone", "NO", "now()"),
                ("description", "text", "YES", null),
                ("currency", "character varying", "NO", null),
                ("benchmark", "character varying", "YES", null));

            await using var command = new NpgsqlCommand("select name, value from portfolios where id = '11111111-1111-1111-1111-111111111111'", existing);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            reader.GetString(0).Should().Be("Alembic portfolio");
            reader.GetDecimal(1).Should().Be(10.5m);
            await reader.DisposeAsync();

            var applied = await ReadStringsAsync(existing,
                "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\"");
            applied.Should().Contain(["20261207131024_ExistingSchemaBaseline", "20261207131039_AddEnterpriseIdentity"]);
        }
        finally
        {
            await using var admin = new NpgsqlConnection(adminConnectionString);
            await admin.OpenAsync();
            await ExecuteAsync(admin, $"drop database if exists \"{databaseName}\" with (force)");
        }
    }

    [Fact]
    public async Task Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family()
    {
        var (context, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        await using (context)
        {
            var auth = Phase3PostgresFixture.CreateAuthenticationService(context, tenant, currentUser);
            var email = NewEmail();

            var registered = await auth.RegisterAsync(new RegisterCommand(email, "ValidPassword!123", "Acme"), new RequestContext("corr-register", "trace-register", "127.0.0.1", "test-agent"));
            registered.RawRefreshToken.Should().NotBeNullOrWhiteSpace();
            registered.RawRefreshToken.Should().NotBe(registered.AccessToken);
            registered.Permissions.Should().Contain(PermissionConstants.All);
            registered.Roles.Should().Contain(RoleNames.OrganizationOwner);

            var stored = await context.RefreshTokens.IgnoreQueryFilters().SingleAsync(t => t.UserId == registered.UserId);
            stored.TokenHash.Should().HaveLength(64);
            stored.TokenHash.Should().MatchRegex("^[a-f0-9]+$");
            stored.TokenHash.Should().NotBe(registered.RawRefreshToken);
            stored.TokenHash.Should().NotContain(registered.RawRefreshToken);
            stored.TokenFamilyId.Should().Be(registered.SessionId);
            stored.IsActive(DateTimeOffset.UtcNow).Should().BeTrue();

            var refreshed = await auth.RefreshAsync(registered.RawRefreshToken, new RequestContext("corr-refresh", "trace-refresh", "127.0.0.1", "test-agent"));
            refreshed.RawRefreshToken.Should().NotBe(registered.RawRefreshToken);
            refreshed.SessionId.Should().Be(registered.SessionId);

            var oldTokenHash = new RefreshTokenService().HashRefreshToken(registered.RawRefreshToken);
            var oldToken = await context.RefreshTokens.IgnoreQueryFilters().SingleAsync(t => t.TokenHash == oldTokenHash);
            oldToken.WasRotatedOrRevoked.Should().BeTrue();
            oldToken.ReplacedByTokenId.Should().NotBeNull();

            Func<Task> reused = async () => await auth.RefreshAsync(registered.RawRefreshToken, new RequestContext("corr-reuse", "trace-reuse", "127.0.0.1", "test-agent"));
            (await reused.Should().ThrowAsync<AuthenticationFailedException>()).Which.ErrorCode.Should().Be("refresh_token_reuse_detected");

            var family = await context.RefreshTokens.IgnoreQueryFilters().Where(t => t.TokenFamilyId == registered.SessionId).ToListAsync();
            family.Should().NotBeEmpty();
            family.Should().OnlyContain(t => t.RevokedAtUtc != null);

            Func<Task> rotated = async () => await auth.RefreshAsync(refreshed.RawRefreshToken, new RequestContext("corr-after-reuse", "trace-after-reuse"));
            (await rotated.Should().ThrowAsync<AuthenticationFailedException>()).Which.ErrorCode.Should().Be("refresh_token_reuse_detected");

            var actions = await context.AuditLogs.IgnoreQueryFilters()
                .Where(a => a.OrganizationId == registered.OrganizationId)
                .Select(a => a.Action)
                .ToListAsync();
            actions.Should().Contain(AuditActions.UserRegistered);
            actions.Should().Contain(AuditActions.UserRefreshSucceeded);
            actions.Should().Contain(AuditActions.UserRefreshReuseDetected);
        }
    }

    [Fact]
    public async Task Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse()
    {
        var (firstContext, firstTenant, firstCurrentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        var (secondContext, secondTenant, secondCurrentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);

        await using (firstContext)
        await using (secondContext)
        {
            var firstAuth = Phase3PostgresFixture.CreateAuthenticationService(firstContext, firstTenant, firstCurrentUser);
            var secondAuth = Phase3PostgresFixture.CreateAuthenticationService(secondContext, secondTenant, secondCurrentUser);
            var registered = await firstAuth.RegisterAsync(new RegisterCommand(NewEmail(), "ValidPassword!123"), new RequestContext());

            var attempts = await Task.WhenAll(
                AttemptRefresh(firstAuth, registered.RawRefreshToken, "corr-concurrent-1"),
                AttemptRefresh(secondAuth, registered.RawRefreshToken, "corr-concurrent-2"));

            attempts.Count(a => a.Success).Should().Be(1);
            attempts.Count(a => !a.Success && a.ErrorCode == "refresh_token_reuse_detected").Should().Be(1);
            attempts.Where(a => !a.Success).Select(a => a.ErrorCode)
                .Should().NotContain(code => code != "refresh_token_reuse_detected");
        }

        static async Task<(bool Success, string? ErrorCode)> AttemptRefresh(
            EfCoreAuthenticationService auth,
            string refreshToken,
            string correlationId)
        {
            try
            {
                await auth.RefreshAsync(refreshToken, new RequestContext(correlationId));
                return (true, null);
            }
            catch (AuthenticationFailedException exception)
            {
                return (false, exception.ErrorCode);
            }
        }
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected_and_revoked()
    {
        var (context, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        await using (context)
        {
            var auth = Phase3PostgresFixture.CreateAuthenticationService(context, tenant, currentUser);
            var registered = await auth.RegisterAsync(new RegisterCommand(NewEmail(), "ValidPassword!123"), new RequestContext());

            var rawExpired = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var hash = new RefreshTokenService().HashRefreshToken(rawExpired);
            context.RefreshTokens.Add(new RefreshToken(
                Guid.NewGuid(), registered.UserId, registered.OrganizationId, hash, Guid.NewGuid(),
                DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(-2)));
            await context.SaveChangesAsync();

            Func<Task> expired = async () => await auth.RefreshAsync(rawExpired, new RequestContext());
            (await expired.Should().ThrowAsync<AuthenticationFailedException>()).Which.ErrorCode.Should().Be("invalid_refresh_token");

            var rejected = await context.RefreshTokens.IgnoreQueryFilters().SingleAsync(t => t.TokenHash == hash);
            rejected.RevokedAtUtc.Should().NotBeNull();
        }
    }

    [Fact]
    public async Task Login_failures_are_indistinguishable_and_lockout_still_hides_existence()
    {
        var (context, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        await using (context)
        {
            var registration = new RegistrationOptions { Mode = RegistrationMode.Open, MaxFailedAttempts = 2, LockoutMinutes = 15 };
            var auth = Phase3PostgresFixture.CreateAuthenticationService(context, tenant, currentUser, registration);
            var email = NewEmail();
            await auth.RegisterAsync(new RegisterCommand(email, "ValidPassword!123"), new RequestContext());

            Func<Task> wrongForExisting = async () => await auth.LoginAsync(new LoginCommand(email, "WrongPassword!123"), new RequestContext());
            Func<Task> wrongForUnknown = async () => await auth.LoginAsync(new LoginCommand(NewEmail(), "WrongPassword!123"), new RequestContext());
            var existingFailure = await wrongForExisting.Should().ThrowAsync<AuthenticationFailedException>();
            var unknownFailure = await wrongForUnknown.Should().ThrowAsync<AuthenticationFailedException>();
            existingFailure.Which.Message.Should().Be(unknownFailure.Which.Message);
            existingFailure.Which.ErrorCode.Should().Be(unknownFailure.Which.ErrorCode);

            await wrongForExisting.Should().ThrowAsync<AuthenticationFailedException>(); // reaches lockout

            Func<Task> correctAfterLockout = async () => await auth.LoginAsync(new LoginCommand(email, "ValidPassword!123"), new RequestContext());
            (await correctAfterLockout.Should().ThrowAsync<AuthenticationFailedException>()).Which.ErrorCode.Should().Be("invalid_credentials");

            var failedActions = await context.AuditLogs.IgnoreQueryFilters()
                .CountAsync(a => a.Action == AuditActions.UserLoginFailed);
            failedActions.Should().BeGreaterThanOrEqualTo(3);
        }
    }

    [Fact]
    public async Task Logout_and_logout_all_revoke_sessions_and_logout_all_rotates_security_stamp()
    {
        var (context, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        await using (context)
        {
            var auth = Phase3PostgresFixture.CreateAuthenticationService(context, tenant, currentUser);
            var registered = await auth.RegisterAsync(new RegisterCommand(NewEmail(), "ValidPassword!123"), new RequestContext());
            var secondSession = await auth.LoginAsync(new LoginCommand(registered.Email, "ValidPassword!123"), new RequestContext());

            var userBefore = await context.Users.SingleAsync(u => u.Id == registered.UserId);
            var stampBefore = userBefore.SecurityStamp;

            await auth.LogoutAsync(registered.RawRefreshToken, new RequestContext());
            var firstFamily = await context.RefreshTokens.IgnoreQueryFilters().Where(t => t.TokenFamilyId == registered.SessionId).ToListAsync();
            firstFamily.Should().OnlyContain(t => t.RevokedAtUtc != null);

            await auth.LogoutAllAsync(secondSession.RawRefreshToken, new RequestContext());
            var allTokens = await context.RefreshTokens.IgnoreQueryFilters().Where(t => t.UserId == registered.UserId).ToListAsync();
            allTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);

            var userAfter = await context.Users.SingleAsync(u => u.Id == registered.UserId);
            userAfter.SecurityStamp.Should().NotBe(stampBefore);

            var actions = await context.AuditLogs.IgnoreQueryFilters()
                .Where(a => a.OrganizationId == registered.OrganizationId)
                .Select(a => a.Action).ToListAsync();
            actions.Should().Contain(AuditActions.UserLogout).And.Contain(AuditActions.UserLogoutAll);
        }
    }

    [Fact]
    public async Task Session_validator_denies_cross_tenant_claim_and_permission_service_enforces_membership()
    {
        var (context, tenant, currentUser) = Phase3PostgresFixture.CreateAuthenticationContext(fixture);
        await using (context)
        {
            var auth = Phase3PostgresFixture.CreateAuthenticationService(context, tenant, currentUser);
            var first = await auth.RegisterAsync(new RegisterCommand(NewEmail(), "ValidPassword!123"), new RequestContext());
            var second = await auth.RegisterAsync(new RegisterCommand(NewEmail(), "ValidPassword!123"), new RequestContext());

            var user = await context.Users.SingleAsync(u => u.Id == first.UserId);
            var validator = new EfCoreSessionValidator(context);
            (await validator.ValidateAsync(first.UserId, first.OrganizationId, user.SecurityStamp, first.SessionId)).Should().BeTrue();
            (await validator.ValidateAsync(first.UserId, second.OrganizationId, user.SecurityStamp, first.SessionId)).Should().BeFalse();
            (await validator.ValidateAsync(first.UserId, first.OrganizationId, "wrong-stamp", first.SessionId)).Should().BeFalse();
            (await validator.ValidateAsync(first.UserId, first.OrganizationId, user.SecurityStamp, Guid.NewGuid())).Should().BeFalse();

            var permissions = new EfCorePermissionService(context);
            (await permissions.HasPermissionAsync(first.UserId, first.OrganizationId, PermissionConstants.UsersManage)).Should().BeTrue();
            (await permissions.HasPermissionAsync(first.UserId, second.OrganizationId, PermissionConstants.UsersManage)).Should().BeFalse();
            (await permissions.HasPermissionAsync(first.UserId, first.OrganizationId, "not.a.permission")).Should().BeFalse();
        }
    }

    private static string NewEmail() => $"phase3-{Guid.NewGuid():N}@example.com";

    private static async Task<List<string>> ReadStringsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var results = new List<string>();
        while (await reader.ReadAsync()) results.Add(reader.GetString(0));
        return results;
    }

    private static async Task<List<(string Name, string DataType, string IsNullable, string? Default)>> ReadColumnsAsync(NpgsqlConnection connection, string tableName)
    {
        await using var command = new NpgsqlCommand(
            "select column_name, data_type, is_nullable, column_default from information_schema.columns where table_schema = 'public' and table_name = @table order by ordinal_position",
            connection);
        command.Parameters.AddWithValue("table", tableName);
        await using var reader = await command.ExecuteReaderAsync();
        var results = new List<(string, string, string, string?)>();
        while (await reader.ReadAsync())
        {
            results.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        return results;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private static IEnumerable<string> ExistingSchemaStatements()
    {
        yield return "create table portfolios (id uuid not null primary key, name character varying(128) not null, value numeric(18,4) not null, created_at timestamp with time zone not null default now(), updated_at timestamp with time zone not null default now(), description text, currency character varying(10) not null, benchmark character varying(100))";
        yield return "create table securities (ticker character varying(10) not null primary key, name character varying(256), exchange character varying(32), currency character varying(8) not null, last_synced_at timestamp with time zone)";
        yield return "create table holdings (id uuid not null primary key, portfolio_id uuid not null references portfolios(id) on delete cascade, ticker character varying(10) not null, weight numeric(10,6) not null default 0, quantity numeric(18,6) not null, avg_cost numeric(18,6) not null, asset_class character varying(50) not null default 'equity')";
        yield return "create index ix_holdings_portfolio_id on holdings (portfolio_id)";
        yield return "create table daily_prices (id integer generated by default as identity primary key, ticker character varying(10) not null references securities(ticker) on delete cascade, date date not null, open double precision, high double precision, low double precision, close double precision not null, volume double precision, adj_close double precision)";
        yield return "create unique index daily_prices_ticker_date_key on daily_prices (ticker, date)";
    }
}
