using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Assets;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase5MultiAssetTests : IClassFixture<Phase3PostgresFixture>
{
    private readonly Phase3PostgresFixture _fixture;

    public Phase5MultiAssetTests(Phase3PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Fresh_database_replay_applies_AddMultiAssetDomain_and_all_new_tables()
    {
        await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            select "MigrationId" from "__EFMigrationsHistory"
            where "MigrationId" = '20261217125145_AddMultiAssetDomain';
            """;
        (await command.ExecuteScalarAsync() as string).Should().Be("20261217125145_AddMultiAssetDomain");

        command.CommandText = """
            select count(*) from information_schema.tables
            where table_schema = 'public' and table_name in (
                'instruments', 'provider_mappings', 'equity_details', 'bond_details',
                'etf_details', 'fund_details', 'commodity_details', 'forex_details',
                'crypto_details', 'reit_details', 'asset_holdings', 'asset_transactions');
            """;
        var tableCount = (long)(await command.ExecuteScalarAsync() ?? 0L);
        tableCount.Should().Be(12);
    }

    [Fact]
    public async Task Instrument_uniqueness_is_enforced_per_Exchange_and_Symbol()
    {
        await using var db = _fixture.CreateContext();

        // The seeded AAPL on XNAS proves the constraint, not just an in-memory rule.
        db.Instruments.Add(new Instrument(Guid.NewGuid(), "AAPL", "Duplicate ticker",
            AssetClass.Equity, "USD", "XNAS"));

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Same_symbol_on_a_different_exchange_is_allowed()
    {
        await using var db = _fixture.CreateContext();

        // A private symbol avoids polluting the shared seeded fixture for other tests.
        var symbol = $"DUP{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        db.Instruments.Add(new Instrument(Guid.NewGuid(), symbol, "US listing",
            AssetClass.Equity, "USD", "XNAS"));
        db.Instruments.Add(new Instrument(Guid.NewGuid(), symbol, "Tokyo listing",
            AssetClass.Equity, "JPY", "XTKS"));
        await db.SaveChangesAsync();

        (await db.Instruments.CountAsync(i => i.Symbol == symbol)).Should().Be(2);
    }

    [Fact]
    public async Task Provider_mapping_uniqueness_is_enforced_per_Provider_and_ProviderSymbol()
    {
        await using var db = _fixture.CreateContext();

        db.ProviderMappings.Add(new ProviderMapping(
            await db.Instruments.SingleAsync(i => i.Id == MultiAssetSeed.Microsoft),
            MultiAssetSeed.Finnhub, "AAPL", isPrimary: true));

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Asset_class_details_link_correctly_and_a_crypto_has_no_bond_detail()
    {
        await using var db = _fixture.CreateContext();

        var apple = await db.Instruments.SingleAsync(i => i.Symbol == "AAPL" && i.Exchange == "XNAS");
        var equity = await db.EquityDetails.SingleAsync(d => d.InstrumentId == apple.Id);
        equity.Sector.Should().Be("Technology");
        equity.MarketCapBand.Should().Be("MEGA");

        var spy = await db.Instruments.SingleAsync(i => i.Symbol == "SPY");
        var etf = await db.EtfDetails.SingleAsync(d => d.InstrumentId == spy.Id);
        etf.UnderlyingIndex.Should().Be("S&P 500");

        var bitcoin = await db.Instruments.SingleAsync(i => i.Symbol == "BTC/USD");
        var crypto = await db.CryptoDetails.SingleAsync(d => d.InstrumentId == bitcoin.Id);
        crypto.Network.Should().Be("Bitcoin");
        crypto.MaxSupply.Should().Be(21_000_000m);

        (await db.BondDetails.CountAsync(d => d.InstrumentId == bitcoin.Id)).Should().Be(0);
        (await db.FundDetails.CountAsync(d => d.InstrumentId == bitcoin.Id)).Should().Be(0);
        (await db.EquityDetails.CountAsync(d => d.InstrumentId == bitcoin.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Crypto_quantity_of_0_00000001_round_trips_without_precision_loss()
    {
        var organizationId = Guid.NewGuid();
        var portfolioId = Guid.NewGuid();

        await using (var db = _fixture.CreateContext())
        {
            db.Organizations.Add(new Organization(organizationId, "Precision Org",
                $"precision-{Guid.NewGuid():N}", true, DateTimeOffset.UtcNow));
            db.Portfolios.Add(new Portfolio(portfolioId, organizationId, "Precision Portfolio",
                0m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        Guid holdingId;
        Guid transactionId;
        await using (var db = _fixture.CreateContext())
        {
            const decimal dust = 0.00000001m;
            var holding = AssetHolding.Create(portfolioId, organizationId, MultiAssetSeed.Bitcoin,
                dust, 50_000m, "USD", DateTimeOffset.UtcNow);
            var transaction = Transaction.Create(portfolioId, organizationId, MultiAssetSeed.Bitcoin,
                TransactionType.Buy, dust, 50_000m, "USD", DateTimeOffset.UtcNow);
            db.AssetHoldings.Add(holding);
            db.AssetTransactions.Add(transaction);
            await db.SaveChangesAsync();
            holdingId = holding.Id;
            transactionId = transaction.Id;
        }

        await using (var db = _fixture.CreateContext())
        {
            var holding = await db.AssetHoldings.AsNoTracking().SingleAsync(h => h.Id == holdingId);
            var transaction = await db.AssetTransactions.AsNoTracking().SingleAsync(t => t.Id == transactionId);

            holding.Quantity.Should().Be(0.00000001m);
            transaction.Quantity.Should().Be(0.00000001m);
            holding.CostCurrency.Should().Be("USD");
            transaction.Currency.Should().Be("USD");
        }
    }

    [Fact]
    public async Task Converted_base_value_does_not_overwrite_the_original_currency()
    {
        var organizationId = Guid.NewGuid();
        var portfolioId = Guid.NewGuid();
        await using (var db = _fixture.CreateContext())
        {
            db.Organizations.Add(new Organization(organizationId, "Currency Org",
                $"currency-{Guid.NewGuid():N}", true, DateTimeOffset.UtcNow));
            db.Portfolios.Add(new Portfolio(portfolioId, organizationId, "Currency Portfolio",
                0m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        Guid id;
        await using (var db = _fixture.CreateContext())
        {
            var holding = AssetHolding.Create(portfolioId, organizationId, MultiAssetSeed.Bitcoin,
                0.5m, 50_000m, "USD", DateTimeOffset.UtcNow);
            holding.SetConvertedBaseValue(0.9m, 22_500m);
            db.AssetHoldings.Add(holding);
            await db.SaveChangesAsync();
            id = holding.Id;
        }

        await using (var db = _fixture.CreateContext())
        {
            var holding = await db.AssetHoldings.AsNoTracking().SingleAsync(h => h.Id == id);
            holding.CostCurrency.Should().Be("USD");
            holding.FxRateToBase.Should().Be(0.9m);
            holding.BaseValue.Should().Be(22_500m);
        }
    }

    [Fact]
    public async Task Seeded_universe_contains_only_the_verified_finnhub_subset()
    {
        await using var db = _fixture.CreateContext();

        var seededIds = new[]
        {
            MultiAssetSeed.Apple, MultiAssetSeed.Microsoft, MultiAssetSeed.Alphabet,
            MultiAssetSeed.Amazon, MultiAssetSeed.Nvidia, MultiAssetSeed.Spy,
            MultiAssetSeed.Qqq, MultiAssetSeed.Vti, MultiAssetSeed.Bitcoin, MultiAssetSeed.Ethereum
        };
        var seeded = await db.Instruments.AsNoTracking()
            .Where(i => seededIds.Contains(i.Id))
            .ToListAsync();

        seeded.Should().HaveCount(10);
        seeded.Count(i => i.AssetClass == AssetClass.Equity).Should().Be(5);
        seeded.Count(i => i.AssetClass == AssetClass.Etf).Should().Be(3);
        seeded.Count(i => i.AssetClass == AssetClass.Crypto).Should().Be(2);
        seeded.Count(i => i.DataAvailability == "QUOTE_ONLY").Should().Be(2);
        (await db.ProviderMappings.CountAsync(p => seededIds.Contains(p.InstrumentId))).Should().Be(10);
    }
}
