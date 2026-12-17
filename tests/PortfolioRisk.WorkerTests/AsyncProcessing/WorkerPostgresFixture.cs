using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Worker.AsyncProcessing;
using Testcontainers.PostgreSql;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class WorkerPostgresFixture : IAsyncLifetime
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

    public PortfolioRiskDbContext CreateContext(Guid organizationId = default)
    {
        var options = new DbContextOptionsBuilder<PortfolioRiskDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        return new PortfolioRiskDbContext(options, new FixedTenantContext(organizationId));
    }
}
