using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;

namespace PortfolioRisk.Application.Tests.AsyncProcessing;

public sealed partial class SimulationJobServiceTests
{
    private SimulationJobService Service(ISimulationJobRepository repo, IPortfolioRepository portfolios, IPermissionService permissions)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(_organizationId);
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(_actorUserId);
        currentUser.OrganizationId.Returns(_organizationId);
        return new SimulationJobService(repo, portfolios, permissions, tenant, currentUser, new RiskOrchestrationOptions(), new RetryPolicy());
    }

    private IPortfolioRepository PortfolioRepo(bool portfolio)
    {
        var repository = Substitute.For<IPortfolioRepository>();
        if (portfolio)
        {
            var value = Portfolio.Create(_organizationId, "Async", null, "USD", null, DateTimeOffset.UtcNow);
            repository.FindAsync(Arg.Any<Guid>(), _organizationId, Arg.Any<CancellationToken>()).Returns(value);
            // `SimulationJobService` checks portfolio.OrganizationId == organizationId; generated Portfolio id need not match repo query arg in this fake.
        }
        return repository;
    }

    private static IPermissionService Permissions(bool allow)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(allow);
        permissions.IsActiveMemberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(allow);
        return permissions;
    }

    private static SimulationRequest Request() => new(["AAA"], [1m], NumSimulations: 100, TimeHorizon: 30, LookbackDays: 30, ConfidenceLevel: .95m, RandomSeed: 0);

    private static SimulationJobRequestContext Context() => new("corr-4d", "trace-4d", "trace-parent", "trace-state", "127.0.0.1", "xunit");
}
