using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Application.Tests.Risk;

public sealed class Phase4aPortfolioApplicationTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _otherOrganizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();
    private readonly FakePortfolioRepository _repository = new();
    private readonly IPermissionService _permissionService = Substitute.For<IPermissionService>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly FakePriceProvider _priceProvider = new();

    public Phase4aPortfolioApplicationTests()
    {
        _currentUser.IsAuthenticated.Returns(true);
        _currentUser.UserId.Returns(_actorUserId);
        _tenantContext.OrganizationId.Returns(_organizationId);
        _tenantContext.IsSystemContext.Returns(false);
        _permissionService.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private PortfolioApplicationService Service() => new(_repository, _priceProvider, _permissionService, _tenantContext, _currentUser);

    private static PortfolioRequestContext Context() => new("corr", "trace", "127.0.0.1", "test-agent");

    [Fact]
    public async Task Portfolio_crud_holding_crud_permissions_tenant_validation_dto_mapping_and_audit_are_enforced()
    {
        var created = await Service().CreateAsync(new PortfolioCreateCommand("Tech", "desc", "USD", "SPY"), Context());
        created.Name.Should().Be("Tech");
        created.Currency.Should().Be("USD");
        _repository.AuditEvents.Should().ContainSingle(a => a.Action == PortfolioAuditActions.PortfolioCreated && a.OrganizationId == _organizationId && a.ActorUserId == _actorUserId);

        var id = created.Id;
        var replaced = await Service().ReplaceAsync(
            id,
            new PortfolioReplaceCommand(
                "Tech Growth",
                [new PortfolioHoldingInput(" aapl ", 2.5m, 100.5m, "equity"), new PortfolioHoldingInput("MSFT", 1m, 200m, "equity")],
                123.45m),
            Context());
        replaced.Name.Should().Be("Tech Growth");
        replaced.Value.Should().Be(123.45m);
        replaced.Description.Should().Be("desc");
        replaced.Currency.Should().Be("USD");
        replaced.Benchmark.Should().Be("SPY");
        replaced.Holdings.Should().HaveCount(2);
        replaced.Holdings[0].AvgCost.Should().Be(100.5m);
        replaced.Holdings[0].Quantity.Should().Be(2.5m);
        _repository.AuditEvents.Should().Contain(a => a.Action == PortfolioAuditActions.PortfolioUpdated);
        _repository.AuditEvents.Count(a => a.Action == PortfolioAuditActions.HoldingAdded).Should().Be(2);

        var patched = await Service().PatchAsync(id, new PortfolioPatchCommand(Name: "Renamed", DescriptionProvided: true, Description: null), Context());
        patched.Name.Should().Be("Renamed");
        patched.Description.Should().BeNull();
        patched.Holdings.Should().HaveCount(2);

        var holdingId = replaced.Holdings[0].Id;
        var holdingPatched = await Service().PatchHoldingAsync(
            id,
            holdingId,
            new HoldingPatchCommand(Quantity: 3m, AvgCost: 101m, AssetClass: "equity"),
            Context());
        var changed = holdingPatched.Holdings.Single(h => h.Id == holdingId);
        changed.Quantity.Should().Be(3m);
        changed.AvgCost.Should().Be(101m);
        _repository.AuditEvents.Should().Contain(a => a.Action == PortfolioAuditActions.HoldingUpdated);

        var removed = await Service().RemoveHoldingAsync(id, holdingId, Context());
        removed.Holdings.Should().NotContain(h => h.Id == holdingId);
        _repository.AuditEvents.Should().Contain(a => a.Action == PortfolioAuditActions.HoldingRemoved);

        var added = await Service().AddHoldingAsync(id, new HoldingAddCommand("GOOG", 4m, 50m, "equity"), Context());
        added.Holdings.Should().Contain(h => h.Ticker == "GOOG");
        await Service().DeleteAsync(id, Context());
        _repository.AuditEvents.Should().Contain(a => a.Action == PortfolioAuditActions.PortfolioDeleted);
    }

    [Fact]
    public async Task Patch_explicitly_provided_empty_benchmark_is_preserved_as_empty_not_omitted_or_null()
    {
        var created = await Service().CreateAsync(new PortfolioCreateCommand("Benchmark", Benchmark: "SPY"), Context());
        var patched = await Service().PatchAsync(created.Id, new PortfolioPatchCommand(BenchmarkProvided: true, Benchmark: string.Empty), Context());
        patched.Benchmark.Should().Be(string.Empty);
    }

    [Fact]
    public async Task Output_mapping_uses_decimal_market_value_pnl_return_holding_and_gain_fields_without_formula_changes()
    {
        var portfolio = Portfolio.Create(_organizationId, "Market", null, "USD", null, DateTimeOffset.UtcNow, value: 500m);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, _organizationId, "AAA", 10m, 8m, "equity"));
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, _organizationId, "BBB", 5m, 20m, "equity"));
        _repository.Portfolios.Add(portfolio);
        _priceProvider.Prices["AAA"] = 12m;
        _priceProvider.Prices["BBB"] = 16m;

        var output = await Service().GetAsync(portfolio.Id);

        output.Holdings[0].CurrentPrice.Should().Be(12m);
        output.Holdings[0].MarketValue.Should().Be(120m);
        output.Holdings[0].GainLoss.Should().Be(40m);
        output.Holdings[0].GainLossPct.Should().Be(50m);
        output.Holdings[0].Weight.Should().Be(120m / 200m);
        output.MarketValue.Should().Be(200m);
        output.Pnl.Should().Be(20m);
        output.ReturnPct.Should().Be(20m / 180m * 100m);
        output.Value.Should().Be(500m);
    }

    [Fact]
    public async Task No_current_price_emits_null_price_zero_market_value_and_legacy_zero_pnl_without_synthetic_data()
    {
        var portfolio = Portfolio.Create(_organizationId, "No prices", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, _organizationId, "AAA", 1m, 10m));
        _repository.Portfolios.Add(portfolio);

        var output = await Service().GetAsync(portfolio.Id);

        output.Holdings.Single().CurrentPrice.Should().BeNull();
        output.Holdings.Single().MarketValue.Should().Be(0m);
        output.Holdings.Single().GainLoss.Should().Be(0m);
        output.Holdings.Single().GainLossPct.Should().Be(0m);
        output.MarketValue.Should().Be(0m);
        output.Pnl.Should().Be(0m);
        output.ReturnPct.Should().Be(0m);
    }

    [Fact]
    public async Task Csv_export_contains_portfolio_metadata_and_holdings_and_audits_safely()
    {
        var portfolio = Portfolio.Create(_organizationId, "CSV, \"Portfolio\"", "notes", "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, _organizationId, "AAA", 1m, 10m));
        _repository.Portfolios.Add(portfolio);
        _priceProvider.Prices["AAA"] = 12m;

        var export = await Service().ExportCsvAsync(portfolio.Id, Context());

        export.ContentType.Should().Be("text/csv");
        export.ContentDisposition.Should().Contain("attachment").And.Contain(export.FileName);
        export.Content.Should().Contain("portfolioId,portfolioName,description,currency,benchmark,value,marketValue,pnl,returnPct");
        export.Content.Should().Contain("\"CSV, \"\"Portfolio\"\"\"");
        export.Content.Should().Contain("AAA");
        _repository.AuditEvents.Should().ContainSingle(a => a.Action == PortfolioAuditActions.PortfolioExported && a.PayloadJson == "{\"format\":\"csv\"}");
    }

    [Fact]
    public async Task Refresh_is_explicitly_not_implemented_without_synthetic_data_and_is_audited()
    {
        var portfolio = Portfolio.Create(_organizationId, "Refresh", null, "USD", null, DateTimeOffset.UtcNow);
        _repository.Portfolios.Add(portfolio);

        var refresh = async () => await Service().RefreshAsync(portfolio.Id, Context());

        var exception = (await refresh.Should().ThrowAsync<PortfolioNotImplementedException>()).Which;
        exception.Message.Should().Contain("no synthetic prices");
        _repository.AuditEvents.Should().ContainSingle(a => a.Action == PortfolioAuditActions.PortfolioRefreshed && a.PayloadJson == "{\"outcome\":\"not_implemented\"}");
    }

    [Fact]
    public async Task Permission_and_cross_tenant_denial_are_enforced_and_audit_metadata_is_safe()
    {
        _permissionService.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        var permission = async () => await Service().CreateAsync(new PortfolioCreateCommand("No"), Context());
        (await permission.Should().ThrowAsync<PortfolioForbiddenException>()).Which.ErrorCode.Should().Be("permission_denied");

        _permissionService.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var otherTenantPortfolio = Portfolio.Create(_otherOrganizationId, "Other", null, "USD", null, DateTimeOffset.UtcNow);
        _repository.Portfolios.Add(otherTenantPortfolio);
        var crossTenant = async () => await Service().GetAsync(otherTenantPortfolio.Id);
        await crossTenant.Should().ThrowAsync<PortfolioNotFoundException>();
    }

    [Fact]
    public async Task Concurrency_conflict_is_propagated_and_validation_rejects_bad_decimal_and_shape_inputs()
    {
        _repository.ThrowConflictOnSave = true;
        var createConflict = async () => await Service().CreateAsync(new PortfolioCreateCommand("Conflict"), Context());
        await createConflict.Should().ThrowAsync<PortfolioConflictException>();

        _repository.ThrowConflictOnSave = false;
        var portfolio = Portfolio.Create(_organizationId, "Valid", null, "USD", null, DateTimeOffset.UtcNow);
        _repository.Portfolios.Add(portfolio);
        var badReplace = async () => await Service().ReplaceAsync(
            portfolio.Id,
            new PortfolioReplaceCommand("Bad", [new PortfolioHoldingInput("AAA", -1m, 1m)], -1m),
            Context());
        await badReplace.Should().ThrowAsync<PortfolioValidationException>();
    }

    private sealed class FakePriceProvider : IPortfolioPriceProvider
    {
        public Dictionary<string, decimal> Prices { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyDictionary<string, decimal>> GetLatestPricesAsync(IReadOnlyList<string> tickers, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, decimal>>(Prices);
    }

    private sealed class FakePortfolioRepository : IPortfolioRepository
    {
        public List<Portfolio> Portfolios { get; } = [];
        public List<AuditEvent> AuditEvents { get; } = [];
        public bool ThrowConflictOnSave { get; set; }

        public Task<List<Portfolio>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Portfolios.Where(p => p.OrganizationId == organizationId).ToList());

        public Task<List<Portfolio>> ListByHoldingTickerAsync(string ticker, CancellationToken cancellationToken = default) =>
            Task.FromResult(Portfolios.Where(p => p.Holdings.Any(h => string.Equals(h.Ticker, ticker, StringComparison.OrdinalIgnoreCase))).ToList());

        public Task<Portfolio?> FindAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Portfolios.FirstOrDefault(p => p.Id == portfolioId && p.OrganizationId == organizationId));

        public Task<Portfolio?> FindForUpdateAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default) => FindAsync(portfolioId, organizationId, cancellationToken);

        public Portfolio Add(Portfolio portfolio)
        {
            Portfolios.Add(portfolio);
            return portfolio;
        }

        public void Remove(Portfolio portfolio) => Portfolios.Remove(portfolio);

        public Holding AddHolding(Holding holding)
        {
            var portfolio = Portfolios.Single(p => p.Id == holding.PortfolioId);
            portfolio.Holdings.Add(holding);
            return holding;
        }

        public void RemoveHolding(Holding holding)
        {
            var portfolio = Portfolios.Single(p => p.Id == holding.PortfolioId);
            portfolio.Holdings.Remove(holding);
        }

        public void ReplaceHoldings(Portfolio portfolio, IEnumerable<Holding> replacements)
        {
            portfolio.Holdings.Clear();
            portfolio.Holdings.AddRange(replacements);
        }

        public void AddAudit(AuditEvent auditEvent) => AuditEvents.Add(auditEvent);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (ThrowConflictOnSave) throw new PortfolioConflictException();
            return Task.CompletedTask;
        }
    }
}
