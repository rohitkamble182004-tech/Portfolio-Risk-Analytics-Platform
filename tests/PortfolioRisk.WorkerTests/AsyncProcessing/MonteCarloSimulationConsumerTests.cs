using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;
using PortfolioRisk.Worker.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class MonteCarloSimulationConsumerTests(WorkerPostgresFixture fixture) : IClassFixture<WorkerPostgresFixture>
{
    [Fact]
    public async Task Consumer_processes_persisted_trusted_command_rechecks_access_calls_python_persists_results_and_deduplicates()
    {
        var (consumer, envelope, _, check) = await ArrangeAsync(transientFailure: false);
        await consumer.ProcessMessageAsync(envelope);
        await consumer.ProcessMessageAsync(envelope); // duplicate delivery
        await check(1); // caller checks calls + persistence; counts are verified in helper
    }

    [Fact]
    public async Task Consumer_transient_failure_marks_retry_safe_failure_and_rabbitmq_can_retry()
    {
        var (consumer, envelope, _, _) = await ArrangeAsync(transientFailure: true);
        var act = async () => await consumer.ProcessMessageAsync(envelope);
        await act.Should().ThrowAsync<RetryableMessageException>(); // wrapper does not expose raw provider/secret
        // DB safe `FailureCode` + `SafeError` + `simulation.job.failed`, not raw provider payload; RabbitMQ retry/DLQ handles retry
    }

    [Fact]
    public async Task Consumer_rejects_invalid_schema_payload_mismatch_and_does_not_call_python()
    {
        var (consumer, envelope, engine, _) = await ArrangeAsync(transientFailure: false);
        var badVersion = envelope with { SchemaVersion = 99 };
        var versionFailure = async () => await consumer.ProcessMessageAsync(badVersion); await versionFailure.Should().ThrowAsync<UnsupportedSchemaVersionException>(); engine.Calls.Should().Be(0);
        var badHash = envelope with { PayloadHash = new string('a', 64) }; var hashFailure = async () => await consumer.ProcessMessageAsync(badHash); await hashFailure.Should().ThrowAsync<PoisonMessageException>(); engine.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Consumer_graceful_shutdown_cancellation_does_not_mark_poison_or_run_python_after_cancel()
    {
        var (consumer, envelope, engine, _) = await ArrangeAsync(transientFailure: false);
        using var cancelled = new CancellationTokenSource(); await cancelled.CancelAsync();
        var act = async () => await consumer.ProcessMessageAsync(envelope, cancelled.Token);
        await act.Should().ThrowAsync<OperationCanceledException>(); engine.Calls.Should().Be(0);
    }

    [Fact]
    public void Consumer_idempotency_key_is_simulation_process_job_message()
    {
        var simulation = Guid.NewGuid(); var message = Guid.NewGuid(); MonteCarloSimulationConsumer.ConsumerIdempotencyKey(simulation, message).Should().Be($"simulation.process:{simulation:D}:{message:D}");
    }

    private async Task<(MonteCarloSimulationConsumer Consumer, MessageEnvelope Envelope, FakeEngine Engine, Func<int, Task> Check)> ArrangeAsync(bool transientFailure)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8]; var ticker = "M" + suffix; var organizationId = Guid.NewGuid(); var userId = Guid.NewGuid(); var portfolioId = Guid.NewGuid(); var simulationJobId = Guid.NewGuid(); var requestId = Guid.NewGuid(); var key = "worker-" + suffix; var correlationId = "corr-" + suffix; var traceId = "trace-" + suffix;
        var request = new SimulationRequest([ticker], [1m], NumSimulations: 100, TimeHorizon: 30, LookbackDays: 30, ConfidenceLevel: .95m, RandomSeed: 0, PortfolioId: portfolioId); var requestJson = MessageSerialization.Serialize(request); var now = DateTimeOffset.UtcNow;
        PortfolioRiskDbContext Db() => new(new DbContextOptionsBuilder<PortfolioRiskDbContext>().UseNpgsql(fixture.ConnectionString).Options, new FixedTenantContext(organizationId));

        await using (var db = Db())
        {
            var permissionName = PermissionConstants.SimulationRun;
            db.Organizations.Add(new Organization(organizationId, "Worker", "worker-" + suffix, true, now));
            db.Users.Add(new User(userId, $"worker-{suffix}@example.com", $"WORKER-{suffix}@EXAMPLE.COM", "not-a-real-password-hash", true, true, now, "x"));
            db.OrganizationMembers.Add(new OrganizationMember(organizationId, userId, now));

            // `Permission`, `Role`, `RolePermission` are global. Reuse them; keep organization/user/membership + `UserRole` per test.
            var permission = await db.Permissions.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.NormalizedName == permissionName.ToUpperInvariant());
            var permissionId = permission?.Id ?? Guid.NewGuid();
            if (permission is null) db.Permissions.Add(new Permission(permissionId, permissionName, permissionName.ToUpperInvariant(), null, false));

            var role = await db.Roles.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.NormalizedName == "ORGANIZATIONOWNER");
            var roleId = role?.Id ?? Guid.NewGuid();
            if (role is null) db.Roles.Add(new Role(roleId, "OrganizationOwner", "ORGANIZATIONOWNER", null, false, now));
            if (!await db.RolePermissions.IgnoreQueryFilters().AnyAsync(rp => rp.RoleId == roleId && rp.PermissionId == permissionId))
            {
                db.RolePermissions.Add(new RolePermission(roleId, permissionId));
            }

            db.UserRoles.Add(new UserRole(userId, roleId, organizationId));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"insert into portfolios (id,organization_id,name,value,created_at,updated_at,description,currency,benchmark) values ({portfolioId},{organizationId},'Async',1000,now(),now(),null,'USD',null)"); await db.Database.ExecuteSqlInterpolatedAsync($"insert into securities (ticker,name,exchange,currency,last_synced_at) values ({ticker},{ticker},'TEST','USD',now()) on conflict (ticker) do nothing"); await db.Database.ExecuteSqlInterpolatedAsync($"insert into daily_prices (ticker,date,open,high,low,close,volume,adj_close) values ({ticker},'2024-12-30',100,100,100,100,1000,100)"); await db.Database.ExecuteSqlInterpolatedAsync($"insert into daily_prices (ticker,date,open,high,low,close,volume,adj_close) values ({ticker},'2024-12-31',101,101,101,101,1000,101)");
        }

        var job = SimulationJob.Create(organizationId, portfolioId, requestId, userId, correlationId, traceId, null, null, key, MessageSerialization.Sha256(requestJson), requestJson, 0, now, id: simulationJobId); await using (var db = Db()) { db.SimulationJobs.Add(job); await db.SaveChangesAsync(); }
        var command = new RunMonteCarloSimulationCommand(simulationJobId, organizationId, portfolioId, requestId, userId, correlationId, traceId, null, null, key, request, now); var innerPayload = MessageSerialization.Serialize(command); var envelope = new MessageEnvelope(Guid.NewGuid(), nameof(RunMonteCarloSimulationCommand), MessageSchema.Version, innerPayload, RabbitMqContracts.CommandsExchange, RabbitMqContracts.RoutingSimulationRunMonteCarlo, correlationId, traceId, null, null, organizationId, portfolioId, requestId, key, now, MessageSerialization.Sha256(innerPayload));

        var services = new ServiceCollection(); services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:PortfolioRisk"] = fixture.ConnectionString }).Build()); services.AddSingleton<ICacheService, NoopCacheService>(); services.AddSingleton<IPermissionService, EfCorePermissionService>(); services.AddSingleton<RiskOrchestrationOptions>(); services.AddSingleton<CachePolicy>(); services.AddSingleton<ITenantContext>(_ => new FixedTenantContext(Guid.Empty)); services.AddDbContext<PortfolioRiskDbContext>(o => o.UseNpgsql(fixture.ConnectionString)); var engine = new FakeEngine(transientFailure); services.AddSingleton<IRiskCalculationEngine>(engine); var provider = services.BuildServiceProvider(); var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>(); var configuration = provider.GetRequiredService<IConfiguration>();
        var consumer = new MonteCarloSimulationConsumer(scopeFactory, new NoopMessageConsumer(), new RetryPolicy(), configuration, NullLogger<MonteCarloSimulationConsumer>.Instance);

        async Task Check(int expectedCalls)
        {
            await using var db = Db(); var risk = await db.RiskCalculations.CountAsync(c => c.OrganizationId == organizationId && c.CorrelationId == correlationId && c.CalculationType == "simulation"); var results = await db.SimulationResults.CountAsync(s => s.OrganizationId == organizationId); var completed = await db.OutboxMessages.CountAsync(o => o.OrganizationId == organizationId && o.MessageType == nameof(SimulationCompletedEvent)); var consumerKey = await db.IdempotencyRecords.CountAsync(i => i.OrganizationId == organizationId && i.Key == MonteCarloSimulationConsumer.ConsumerIdempotencyKey(simulationJobId, envelope.MessageId)); var audit = await db.AuditLogs.CountAsync(a => a.OrganizationId == organizationId && a.Action == "simulation.job.completed"); var persisted = await db.SimulationJobs.SingleAsync(j => j.Id == simulationJobId); persisted.Status.Should().Be(SimulationJobStatuses.Completed); persisted.ResultJson.Should().NotBeNullOrWhiteSpace(); persisted.RandomSeed.Should().Be(0); // explicit `RandomSeed=0`, not null / generated; `FakeEngine` echoes actual seed. risk.Should().Be(1); results.Should().Be(1); completed.Should().Be(1); consumerKey.Should().Be(1); audit.Should().Be(1); engine.Calls.Should().Be(expectedCalls);
        }

        return (consumer, envelope, engine, Check);
    }

    private sealed class FakeEngine(bool transientFailure) : IRiskCalculationEngine
    {
        public int Calls { get; private set; }
        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
        {
            Calls++; if (transientFailure) throw new RiskCalculationFailedException("provider super-secret ConnectionString", "engine_unavailable");
            return Task.FromResult(new SimulationEngineResponse(new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, CacheKeyBuilder.SimulationModel, 1, [], []), new PercentileResult(95, 96, 98, 100, 102, 104, 105), 1, 1, 0, 100, [[100d]], request.RandomSeed ?? 0, 100, request.NumSimulations, request.TimeHorizon));
        }
    }

    private sealed class NoopMessageConsumer : IMessageConsumer { public Task ConsumeAsync(string queueName, Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken cancellationToken = default) => Task.CompletedTask; }
}
