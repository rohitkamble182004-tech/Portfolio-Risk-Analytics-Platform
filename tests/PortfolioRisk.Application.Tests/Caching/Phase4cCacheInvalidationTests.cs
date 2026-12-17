using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.Application.Tests.Caching;

public sealed class Phase4cCacheInvalidationTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();

    [Fact]
    public async Task Portfolio_created_updated_deleted_and_holding_added_updated_removed_invalidate_targeted_verified_portfolio_keys()
    {
        var repository = Substitute.For<IPortfolioRepository>();
        var cache = Substitute.For<ICacheService>();
        var portfolio = Portfolio.Create(_organizationId, "Cache", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, _organizationId, "AAA", 1m, 1m));
        repository.FindForUpdateAsync(portfolio.Id, _organizationId, Arg.Any<CancellationToken>()).Returns(portfolio);
        repository.FindAsync(portfolio.Id, _organizationId, Arg.Any<CancellationToken>()).Returns(portfolio);
        var service = Service(repository, cache);
        var context = new PortfolioRequestContext();

        var created = await service.CreateAsync(new PortfolioCreateCommand("New"), context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, created.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        await service.PatchAsync(portfolio.Id, new PortfolioPatchCommand(Name: "Updated"), context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        await service.ReplaceAsync(portfolio.Id, new PortfolioReplaceCommand("Replace", [new PortfolioHoldingInput("BBB", 1m, 1m)], 1m), context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        await service.AddHoldingAsync(portfolio.Id, new HoldingAddCommand("CCC", 1m, 1m), context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        var holdingId = portfolio.Holdings.First().Id;
        await service.PatchHoldingAsync(portfolio.Id, holdingId, new HoldingPatchCommand(Quantity: 2m), context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        await service.RemoveHoldingAsync(portfolio.Id, holdingId, context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
        cache.ClearReceivedCalls();

        await service.DeleteAsync(portfolio.Id, context);
        await cache.Received().InvalidatePortfolioAsync(_organizationId, portfolio.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unknown_holding_remove_still_preserves_legacy_output_and_invalidation_is_safe_fallback()
    {
        var repository = Substitute.For<IPortfolioRepository>();
        var cache = Substitute.For<ICacheService>();
        var portfolio = Portfolio.Create(_organizationId, "Cache", null, "USD", null, DateTimeOffset.UtcNow);
        repository.FindForUpdateAsync(portfolio.Id, _organizationId, Arg.Any<CancellationToken>()).Returns(portfolio);
        cache.InvalidatePortfolioAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("Redis down")));
        var service = Service(repository, cache);

        var output = await service.RemoveHoldingAsync(portfolio.Id, Guid.NewGuid(), new PortfolioRequestContext());
        output.Id.Should().Be(portfolio.Id); // cache failure cannot turn legacy unknown-holding success into failure
    }

    [Fact]
    public async Task Market_data_change_invalidation_is_targeted_and_does_not_invalidate_fastapi_keys_or_broad_patterns()
    {
        var cache = Substitute.For<ICacheService>();
        var key = CacheKeyBuilder.MarketDataKey("daily_prices", "AAA", 252, "2024-12-31");
        key.Should().Be("market-data:v1:daily_prices:AAA:252:2024-12-31");
        await cache.InvalidateMarketDataAsync("daily_prices", "AAA", 252, "2024-12-31");
        await cache.Received().RemoveAsync(key, Arg.Any<CancellationToken>());
        await cache.DidNotReceive().RemoveAsync("risk", Arg.Any<CancellationToken>());
        await cache.DidNotReceive().RemoveAsync("sim", Arg.Any<CancellationToken>());
        await cache.DidNotReceive().RemoveAsync("prices", Arg.Any<CancellationToken>());
    }

    private PortfolioApplicationService Service(IPortfolioRepository repository, ICacheService cache)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(_organizationId);
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(_actorUserId);
        var prices = Substitute.For<IPortfolioPriceProvider>();
        return new PortfolioApplicationService(repository, prices, permissions, tenant, currentUser, cache);
    }
}
