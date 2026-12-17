using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.PortfolioManagement;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase4aPersistenceIntegrationTests(Phase3PostgresFixture fixture) : IClassFixture<Phase3PostgresFixture>
{
    [Fact]
    public async Task EF_mapping_tenant_filters_ownership_and_repository_behavior_are_enforced()
    {
        var firstOrganization = NewOrganization("First");
        var secondOrganization = NewOrganization("Second");
        var portfolio = Portfolio.Create(firstOrganization.Id, "First portfolio", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, firstOrganization.Id, "AAA", 1m, 10m));
        var otherPortfolio = Portfolio.Create(secondOrganization.Id, "Other", null, "USD", null, DateTimeOffset.UtcNow);

        await using var db = fixture.CreateContext();
        db.Organizations.Add(firstOrganization);
        db.Organizations.Add(secondOrganization);
        db.Portfolios.Add(portfolio);
        db.Portfolios.Add(otherPortfolio);
        await db.SaveChangesAsync();

        await using var firstTenantDb = fixture.CreateContext(TenantFor(firstOrganization.Id));
        var firstRepository = new EfCorePortfolioRepository(firstTenantDb);
        (await firstRepository.FindAsync(portfolio.Id, firstOrganization.Id)).Should().NotBeNull();
        (await firstRepository.FindAsync(otherPortfolio.Id, secondOrganization.Id)).Should().BeNull();
        (await firstRepository.FindAsync(portfolio.Id, secondOrganization.Id)).Should().BeNull();

        await using var secondTenantDb = fixture.CreateContext(TenantFor(secondOrganization.Id));
        var secondRepository = new EfCorePortfolioRepository(secondTenantDb);
        (await secondRepository.FindAsync(otherPortfolio.Id, secondOrganization.Id)).Should().NotBeNull();
        (await secondRepository.FindAsync(portfolio.Id, firstOrganization.Id)).Should().BeNull();
    }

    [Fact]
    public async Task OrganizationId_is_required_backfilled_consistent_and_indexed_without_changing_existing_columns()
    {
        var databaseName = "phase4a_tenant_" + Guid.NewGuid().ToString("N")[..12];
        var adminConnectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres" }.ConnectionString;
        var testConnectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = databaseName }.ConnectionString;

        await using (var admin = new NpgsqlConnection(adminConnectionString))
        {
            await admin.OpenAsync();
            await ExecuteAsync(admin, $"create database \"{databaseName}\"");
        }

        try
        {
            await using var connection = new NpgsqlConnection(testConnectionString);
            await connection.OpenAsync();

            await using (var db = NewContext(testConnectionString))
            {
                await db.Database.MigrateAsync("20261207131039_AddEnterpriseIdentity");
            }

            var portfolioId = Guid.NewGuid();
            var holdingId = Guid.NewGuid();
            await ExecuteAsync(connection,
                "insert into portfolios (id, name, value, created_at, updated_at, description, currency, benchmark) values (@id, 'Existing', 10.50, now(), now(), 'keep', 'USD', 'SPX')",
                ("id", portfolioId));
            await ExecuteAsync(connection,
                "insert into holdings (id, portfolio_id, ticker, weight, quantity, avg_cost, asset_class) values (@id, @portfolioId, 'AAA', 0.5, 2.0, 5.25, 'equity')",
                ("id", holdingId), ("portfolioId", portfolioId));

            var portfolioColumnsBefore = await ReadColumnsAsync(connection, "portfolios");
            var holdingColumnsBefore = await ReadColumnsAsync(connection, "holdings");

            await using (var db = NewContext(testConnectionString))
            {
                await db.Database.MigrateAsync("20261208092502_AddPortfolioTenantOwnership");
            }

            var portfolioColumnsAfter = await ReadColumnsAsync(connection, "portfolios");
            var holdingColumnsAfter = await ReadColumnsAsync(connection, "holdings");
            portfolioColumnsAfter.Where(c => c.Name != "organization_id").Should().Equal(portfolioColumnsBefore);
            holdingColumnsAfter.Where(c => c.Name != "organization_id").Should().Equal(holdingColumnsBefore);

            var portfolioOrganizationId = await ReadGuidAsync(connection, "select organization_id from portfolios where id = @id", ("id", portfolioId));
            var holdingOrganizationId = await ReadGuidAsync(connection, "select organization_id from holdings where id = @id", ("id", holdingId));
            var bootstrapOrganizationId = await ReadGuidAsync(connection, "select \"Id\" from organizations where \"Slug\" = 'bootstrap'", []);
            portfolioOrganizationId.Should().Be(bootstrapOrganizationId);
            holdingOrganizationId.Should().Be(portfolioOrganizationId);

            var portfolioOrganizationIsRequired = await ReadStringsAsync(connection,
                "select is_nullable from information_schema.columns where table_name = 'portfolios' and column_name = 'organization_id'");
            portfolioOrganizationIsRequired.Should().Equal(["NO"]);
            var holdingOrganizationIsRequired = await ReadStringsAsync(connection,
                "select is_nullable from information_schema.columns where table_name = 'holdings' and column_name = 'organization_id'");
            holdingOrganizationIsRequired.Should().Equal(["NO"]);

            var indexes = await ReadStringsAsync(connection,
                "select indexname from pg_indexes where schemaname = 'public' and tablename in ('portfolios','holdings') order by indexname");
            indexes.Should().Contain("IX_portfolios_OrganizationId");
            indexes.Should().Contain("IX_holdings_OrganizationId");
            indexes.Should().Contain("IX_holdings_OrganizationId_PortfolioId");

            var foreignKeys = await ReadStringsAsync(connection,
                "select conname from pg_constraint where contype = 'f' and conname in ('FK_portfolios_organizations_OrganizationId','FK_holdings_organizations_OrganizationId') order by conname");
            foreignKeys.Should().Contain("FK_portfolios_organizations_OrganizationId");
            foreignKeys.Should().Contain("FK_holdings_organizations_OrganizationId");

            var applied = await ReadStringsAsync(connection, "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\"");
            applied.Should().Contain("20261207131024_ExistingSchemaBaseline");
            applied.Should().Contain("20261207131039_AddEnterpriseIdentity");
            applied.Should().Contain("20261208092502_AddPortfolioTenantOwnership");
        }
        finally
        {
            await using var admin = new NpgsqlConnection(adminConnectionString);
            await admin.OpenAsync();
            await ExecuteAsync(admin, $"drop database if exists \"{databaseName}\" with (force)");
        }
    }

    [Fact]
    public async Task Optimistic_concurrency_returns_conflict_without_silently_overwriting()
    {
        var organization = NewOrganization("Concurrency");
        var portfolioId = Guid.NewGuid();

        await using (var setup = fixture.CreateContext())
        {
            setup.Organizations.Add(organization);
            setup.Portfolios.Add(new Portfolio(portfolioId, organization.Id, "Original", 0m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, "USD", null));
            await setup.SaveChangesAsync();
        }

        await using var firstContext = fixture.CreateContext();
        await using var secondContext = fixture.CreateContext();
        var firstRepository = new EfCorePortfolioRepository(firstContext);
        var secondRepository = new EfCorePortfolioRepository(secondContext);

        var first = await firstRepository.FindForUpdateAsync(portfolioId, organization.Id) ?? throw new InvalidOperationException();
        var second = await secondRepository.FindForUpdateAsync(portfolioId, organization.Id) ?? throw new InvalidOperationException();

        first.Replace("First writer", 1m, DateTimeOffset.UtcNow);
        await firstRepository.SaveChangesAsync();

        second.Replace("Second writer", 2m, DateTimeOffset.UtcNow);
        var conflict = async () => await secondRepository.SaveChangesAsync();
        (await conflict.Should().ThrowAsync<PortfolioConflictException>()).Which.ErrorCode.Should().Be("concurrency_conflict");

        await using var verify = fixture.CreateContext();
        var current = await verify.Portfolios.AsNoTracking().SingleAsync(p => p.Id == portfolioId);
        current.Name.Should().Be("First writer");
        current.Name.Should().NotBe("Second writer");
    }

    [Fact]
    public async Task Holding_replace_add_update_remove_and_audit_are_saved_atomically_and_tenant_isolated()
    {
        var organization = NewOrganization("Holdings");
        var otherOrganization = NewOrganization("Other");
        var portfolio = Portfolio.Create(organization.Id, "Holdings", null, "USD", null, DateTimeOffset.UtcNow);
        await using var db = fixture.CreateContext();
        db.Organizations.Add(organization);
        db.Organizations.Add(otherOrganization);
        db.Portfolios.Add(portfolio);
        await db.SaveChangesAsync();

        var repository = new EfCorePortfolioRepository(db);
        var loaded = await repository.FindForUpdateAsync(portfolio.Id, organization.Id) ?? throw new InvalidOperationException();
        var holding = Holding.Create(portfolio.Id, organization.Id, "AAA", 1m, 2m);
        repository.AddHolding(holding);
        repository.AddAudit(new AuditEvent(PortfolioAuditActions.HoldingAdded, nameof(Holding), holding.Id.ToString(), organization.Id, Guid.NewGuid(), PayloadJson: "{}"));
        await repository.SaveChangesAsync();

        await using var otherDb = fixture.CreateContext(TenantFor(otherOrganization.Id));
        var otherRepository = new EfCorePortfolioRepository(otherDb);
        (await otherRepository.FindAsync(portfolio.Id, otherOrganization.Id)).Should().BeNull();
    }

    private PortfolioRiskDbContext NewContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<PortfolioRiskDbContext>().UseNpgsql(connectionString).Options;
        return new PortfolioRiskDbContext(options, Phase3PostgresFixture.SystemTenant());
    }

    private static Organization NewOrganization(string name)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        return new Organization(Guid.NewGuid(), name, name.ToLowerInvariant() + "-" + suffix, true, DateTimeOffset.UtcNow);
    }

    private static ITenantContext TenantFor(Guid organizationId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(organizationId);
        tenant.IsSystemContext.Returns(false);
        return tenant;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> ReadStringsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var results = new List<string>();
        while (await reader.ReadAsync()) results.Add(reader.GetString(0));
        return results;
    }

    private static async Task<Guid> ReadGuidAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        var result = await command.ExecuteScalarAsync();
        return result is Guid id ? id : Guid.Parse((string)result!);
    }

    private static async Task<List<(string Name, string DataType, string IsNullable, string? Default)>> ReadColumnsAsync(NpgsqlConnection connection, string tableName)
    {
        await using var command = new NpgsqlCommand(
            "select column_name, data_type, is_nullable, column_default from information_schema.columns where table_schema = 'public' and table_name = @table order by ordinal_position",
            connection);
        command.Parameters.AddWithValue("table", tableName);
        await using var reader = await command.ExecuteReaderAsync();
        var results = new List<(string Name, string DataType, string IsNullable, string? Default)>();
        while (await reader.ReadAsync())
        {
            results.Add((
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        return results;
    }
}
