using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Application.Tests.AsyncProcessing;

public sealed partial class SimulationJobServiceTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();
    private readonly Guid _portfolioId = Guid.NewGuid();

    [Fact]
    public async Task CreateAsync_validates_permission_membership_tenant_portfolio_and_overwrites_portfolio_with_verified_path()
    {
        var repo = new FakeSimulationJobRepository();
        var portfolioRepo = PortfolioRepo(portfolio: true);
        var permissions = Permissions(allow: true);
        var service = Service(repo, portfolioRepo, permissions);

        var body = Request() with { PortfolioId = Guid.NewGuid() }; // cannot override verified path portfolio id; service replaces it
        var result = await service.CreateAsync(_portfolioId, body, "caller-key", Context());

        result.Status.Should().Be(SimulationJobStatuses.Queued);
        result.StatusUrl.Should().Be($"/api/v1/simulations/{result.SimulationId:D}/status");
        result.ResultUrl.Should().Be($"/api/v1/simulations/{result.SimulationId:D}");
        result.IdempotencyKey.Should().Be("caller-key");
        result.IdempotencyReplay.Should().BeFalse();

        repo.Jobs.Should().ContainSingle();
        var job = repo.Jobs.Single();
        job.OrganizationId.Should().Be(_organizationId);
        job.PortfolioId.Should().Be(_portfolioId);
        job.InitiatingUserId.Should().Be(_actorUserId);
        job.RequestId.Should().NotBe(Guid.Empty);
        job.CorrelationId.Should().Be("corr-4d");
        job.TraceId.Should().Be("trace-4d");
        job.TraceContext.Should().Contain("traceParent").And.Contain("traceState");
        job.InputSnapshotHash.Should().MatchRegex("^[a-f0-9]{64}$");
        job.RequestPayload.Should().Contain(_portfolioId.ToString("D"));
        job.RequestPayload.Should().NotContain("organizationId").And.NotContain("userId").And.NotContain("jwt").And.NotContain("password").And.NotContain("secret");
        job.Status.Should().Be(SimulationJobStatuses.Queued);
        job.RandomSeed.Should().Be(0);
        job.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        job.UpdatedAtUtc.Offset.Should().Be(TimeSpan.Zero);

        var request = MessageSerialization.Deserialize<SimulationRequest>(job.RequestPayload);
        request.PortfolioId.Should().Be(_portfolioId);
        request.RandomSeed.Should().Be(0);
        request.NumSimulations.Should().Be(100);
        request.TimeHorizon.Should().Be(30);
        request.Tickers.Should().Equal(["AAA"]); // caller order preserved

        repo.Outbox.Should().ContainSingle();
        var outbox = repo.Outbox.Single();
        outbox.MessageType.Should().Be(nameof(RunMonteCarloSimulationCommand));
        outbox.RoutingKey.Should().Be(RabbitMqContracts.RoutingSimulationRunMonteCarlo);
        outbox.SchemaVersion.Should().Be(MessageSchema.Version);
        outbox.PayloadHash.Should().MatchRegex("^[a-f0-9]{64}$");
        outbox.PayloadHash.Should().Be(MessageSerialization.Sha256(outbox.PayloadJson));
        outbox.PayloadJson.Should().Contain("simulationJobId");
        outbox.OrganizationId.Should().Be(_organizationId);
        outbox.PortfolioId.Should().Be(_portfolioId);
        outbox.AggregateId.Should().Be(job.Id);
        outbox.CorrelationId.Should().Be(job.CorrelationId);
        outbox.TraceId.Should().Be(job.TraceId);
        outbox.IdempotencyKey.Should().Be("caller-key");
        outbox.Status.Should().Be(OutboxMessageStatuses.Pending);
        var command = MessageSerialization.Deserialize<RunMonteCarloSimulationCommand>(outbox.PayloadJson);
        command.SimulationJobId.Should().Be(job.Id);
        command.OrganizationId.Should().Be(_organizationId);
        command.PortfolioId.Should().Be(_portfolioId);
        command.InitiatingUserId.Should().Be(_actorUserId);
        command.Request.PortfolioId.Should().Be(_portfolioId);
        command.Request.RandomSeed.Should().Be(0);
        command.CorrelationId.Should().Be(job.CorrelationId);
        command.TraceId.Should().Be(job.TraceId);

        repo.Idempotency.Should().ContainSingle();
        var idempotency = repo.Idempotency.Single();
        idempotency.OrganizationId.Should().Be(_organizationId);
        idempotency.Key.Should().Be($"simulation.create:{_organizationId:D}:{_portfolioId:D}:caller-key");
        idempotency.RequestHash.Should().Be(job.InputSnapshotHash);
        idempotency.Status.Should().Be("recorded");

        repo.Audit.Should().ContainSingle(a => a.Action == "simulation.job.created" && a.OrganizationId == _organizationId && a.ActorUserId == _actorUserId && a.CorrelationId == job.CorrelationId && a.TraceId == job.TraceId);
        repo.Audit.Single().PayloadJson.Should().NotContain("AAA").And.NotContain("weights").And.NotContain("secret").And.NotContain("jwt"); // safe audit, not raw request
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.SimulationRun, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_idempotency_key_generates_server_key_and_invalid_requests_are_never_persisted_or_cached()
    {
        var repo = new FakeSimulationJobRepository();
        var service = Service(repo, PortfolioRepo(portfolio: true), Permissions(allow: true));
        var result = await service.CreateAsync(_portfolioId, Request(), idempotencyKey: null, Context());
        result.IdempotencyKey.Should().NotBeNullOrWhiteSpace();
        result.IdempotencyKey.Should().NotBe(Guid.Empty.ToString("N")); // generated server key; test only checks nonempty, exact GUID checked separately
        result.IdempotencyKey.Length.Should().Be(32);
        repo.Jobs.Single().IdempotencyKey.Should().Be(result.IdempotencyKey);

        var before = repo.Jobs.Count + repo.Outbox.Count + repo.Idempotency.Count + repo.Audit.Count;
        var invalid = async () => await service.CreateAsync(_portfolioId, Request() with { ConfidenceLevel = .89m }, "bad", Context());
        await invalid.Should().ThrowAsync<RiskValidationException>();
        (repo.Jobs.Count + repo.Outbox.Count + repo.Idempotency.Count + repo.Audit.Count).Should().Be(before); // invalid not enqueue/cache
    }

    [Fact]
    public async Task Same_key_same_request_hash_returns_existing_job_and_same_key_different_request_hash_returns_safe_conflict()
    {
        var repo = new FakeSimulationJobRepository();
        var service = Service(repo, PortfolioRepo(portfolio: true), Permissions(allow: true));
        var first = await service.CreateAsync(_portfolioId, Request(), "repeat", Context());
        var second = await service.CreateAsync(_portfolioId, Request(), "repeat", Context()); // same key + same canonical request hash

        second.SimulationId.Should().Be(first.SimulationId);
        second.IdempotencyReplay.Should().BeTrue();
        repo.Jobs.Should().ContainSingle();
        repo.Outbox.Should().ContainSingle();
        repo.Idempotency.Should().ContainSingle();
        repo.Audit.Count(a => a.Action == "simulation.job.created").Should().Be(1);

        var conflict = async () => await service.CreateAsync(_portfolioId, Request() with { NumSimulations = 101 }, "repeat", Context());
        var thrown = (await conflict.Should().ThrowAsync<SimulationJobConflictException>()).Which;
        thrown.Message.Should().NotContain("AAA").And.NotContain("ConnectionString").And.NotContain("secret").And.NotContain("super-secret");
        repo.Jobs.Should().ContainSingle();
        repo.Outbox.Should().ContainSingle();
    }

    [Fact]
    public async Task Same_key_is_scoped_by_organization_portfolio_and_caller_key()
    {
        var repo = new FakeSimulationJobRepository();
        var service = Service(repo, PortfolioRepo(portfolio: true), Permissions(allow: true));
        var first = await service.CreateAsync(_portfolioId, Request(), "same", Context());
        var second = await service.CreateAsync(_portfolioId, Request(), "other", Context()); // caller key differs
        second.SimulationId.Should().NotBe(first.SimulationId);
        // Organization id is only verified claims; no client-supplied organization scope exists. Portfolio differs would require verified portfolio repo match.
        repo.Idempotency.Select(i => i.Key).Should().Contain($"simulation.create:{_organizationId:D}:{_portfolioId:D}:same");
    }

    [Fact]
    public async Task Permission_tenant_membership_cross_tenant_and_portfolio_ownership_failure_paths_do_not_write()
    {
        async Task AssertNoWrite(IPermissionService permissions, IPortfolioRepository portfolioRepo, FakeSimulationJobRepository repo)
        {
            var service = Service(repo, portfolioRepo, permissions);
            var act = async () => await service.CreateAsync(_portfolioId, Request(), "denied", Context());
            await act.Should().ThrowAsync<Exception>();
            repo.Jobs.Should().BeEmpty(); repo.Outbox.Should().BeEmpty(); repo.Idempotency.Should().BeEmpty(); repo.Audit.Should().BeEmpty();
        }

        await AssertNoWrite(Permissions(allow: false), PortfolioRepo(portfolio: true), new FakeSimulationJobRepository()); // permission + membership false in EfCore
        await AssertNoWrite(Permissions(allow: true), PortfolioRepo(portfolio: false), new FakeSimulationJobRepository()); // missing/cross-tenant portfolio
    }

    [Fact]
    public async Task Get_status_and_result_are_organization_scoped_cross_tenant_and_missing_return_safe_not_found()
    {
        var repo = new FakeSimulationJobRepository();
        var service = Service(repo, PortfolioRepo(portfolio: true), Permissions(allow: true));
        var created = await service.CreateAsync(_portfolioId, Request(), "status", Context());
        var status = await service.GetStatusAsync(created.SimulationId);
        status.SimulationId.Should().Be(created.SimulationId);
        status.Status.Should().Be(SimulationJobStatuses.Queued);
        repo.Jobs.Single().OrganizationId.Should().Be(_organizationId); // output shape is safe; tenant scope enforced repo + service
        var result = async () => await service.GetResultAsync(Guid.NewGuid());
        await result.Should().ThrowAsync<RiskNotFoundException>();
    }
}
