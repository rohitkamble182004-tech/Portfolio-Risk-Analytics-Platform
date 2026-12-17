using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortfolioRisk.Domain.Assets;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Infrastructure.Persistence;

public sealed partial class PortfolioRiskDbContext
{
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<ProviderMapping> ProviderMappings => Set<ProviderMapping>();
    public DbSet<EquityDetail> EquityDetails => Set<EquityDetail>();
    public DbSet<BondDetail> BondDetails => Set<BondDetail>();
    public DbSet<EtfDetail> EtfDetails => Set<EtfDetail>();
    public DbSet<FundDetail> FundDetails => Set<FundDetail>();
    public DbSet<CommodityDetail> CommodityDetails => Set<CommodityDetail>();
    public DbSet<ForexDetail> ForexDetails => Set<ForexDetail>();
    public DbSet<CryptoDetail> CryptoDetails => Set<CryptoDetail>();
    public DbSet<ReitDetail> ReitDetails => Set<ReitDetail>();
    public DbSet<AssetHolding> AssetHoldings => Set<AssetHolding>();
    public DbSet<Transaction> AssetTransactions => Set<Transaction>();

    private void ConfigureMultiAssetSchema(ModelBuilder modelBuilder)
    {
        var seededAt = MultiAssetSeed.SeededAtUtc;

        modelBuilder.Entity<Instrument>(entity =>
        {
            entity.ToTable("instruments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.Symbol).HasColumnName("symbol").HasColumnType("character varying(32)").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasColumnType("character varying(256)").IsRequired();
            entity.Property(e => e.AssetClass).HasColumnName("asset_class").HasColumnType("integer").IsRequired();
            entity.Property(e => e.Currency).HasColumnName("currency").HasColumnType("character varying(3)").IsRequired();
            entity.Property(e => e.Exchange).HasColumnName("exchange").HasColumnType("character varying(16)").IsRequired();
            entity.Property(e => e.Country).HasColumnName("country").HasColumnType("character varying(2)");
            entity.Property(e => e.Isin).HasColumnName("isin").HasColumnType("character varying(12)");
            entity.Property(e => e.Figi).HasColumnName("figi").HasColumnType("character varying(12)");
            entity.Property(e => e.TradingStatus).HasColumnName("trading_status").HasColumnType("character varying(32)").IsRequired();
            entity.Property(e => e.DataAvailability).HasColumnName("data_availability").HasColumnType("character varying(32)").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone").IsRequired();

            // Ticker uniqueness is never assumed: the venue is part of the identity.
            entity.HasIndex(e => new { e.Exchange, e.Symbol }).IsUnique().HasDatabaseName("IX_instruments_Exchange_Symbol");

            entity.HasMany(e => e.ProviderMappings)
                .WithOne(e => e.Instrument)
                .HasForeignKey(e => e.InstrumentId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_provider_mappings_instruments_InstrumentId");

            entity.HasData(
                new { Id = MultiAssetSeed.Apple, Symbol = "AAPL", Name = "Apple Inc.", AssetClass = AssetClass.Equity, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Microsoft, Symbol = "MSFT", Name = "Microsoft Corporation", AssetClass = AssetClass.Equity, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Alphabet, Symbol = "GOOGL", Name = "Alphabet Inc. Class A", AssetClass = AssetClass.Equity, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Amazon, Symbol = "AMZN", Name = "Amazon.com Inc.", AssetClass = AssetClass.Equity, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Nvidia, Symbol = "NVDA", Name = "NVIDIA Corporation", AssetClass = AssetClass.Equity, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Spy, Symbol = "SPY", Name = "SPDR S&P 500 ETF Trust", AssetClass = AssetClass.Etf, Currency = "USD", Exchange = "ARCX", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Qqq, Symbol = "QQQ", Name = "Invesco QQQ Trust", AssetClass = AssetClass.Etf, Currency = "USD", Exchange = "XNAS", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Vti, Symbol = "VTI", Name = "Vanguard Total Stock Market ETF", AssetClass = AssetClass.Etf, Currency = "USD", Exchange = "ARCX", Country = "US", Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_AND_DAILY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Bitcoin, Symbol = "BTC/USD", Name = "Bitcoin", AssetClass = AssetClass.Crypto, Currency = "USD", Exchange = Instrument.UnknownExchange, Country = (string?)null, Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_ONLY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt },
                new { Id = MultiAssetSeed.Ethereum, Symbol = "ETH/USD", Name = "Ethereum", AssetClass = AssetClass.Crypto, Currency = "USD", Exchange = Instrument.UnknownExchange, Country = (string?)null, Isin = (string?)null, Figi = (string?)null, TradingStatus = "ACTIVE", DataAvailability = "QUOTE_ONLY", CreatedAtUtc = seededAt, UpdatedAtUtc = seededAt });
        });

        modelBuilder.Entity<ProviderMapping>(entity =>
        {
            entity.ToTable("provider_mappings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Provider).HasColumnName("provider").HasColumnType("character varying(64)").IsRequired();
            entity.Property(e => e.ProviderSymbol).HasColumnName("provider_symbol").HasColumnType("character varying(64)").IsRequired();
            entity.Property(e => e.IsPrimary).HasColumnName("is_primary").HasColumnType("boolean").IsRequired();
            entity.HasIndex(e => new { e.Provider, e.ProviderSymbol }).IsUnique().HasDatabaseName("IX_provider_mappings_Provider_ProviderSymbol");
            entity.HasIndex(e => e.InstrumentId).HasDatabaseName("IX_provider_mappings_InstrumentId");

            entity.HasData(
                ProviderSeed(0, MultiAssetSeed.Apple, "AAPL"),
                ProviderSeed(1, MultiAssetSeed.Microsoft, "MSFT"),
                ProviderSeed(2, MultiAssetSeed.Alphabet, "GOOGL"),
                ProviderSeed(3, MultiAssetSeed.Amazon, "AMZN"),
                ProviderSeed(4, MultiAssetSeed.Nvidia, "NVDA"),
                ProviderSeed(5, MultiAssetSeed.Spy, "SPY"),
                ProviderSeed(6, MultiAssetSeed.Qqq, "QQQ"),
                ProviderSeed(7, MultiAssetSeed.Vti, "VTI"),
                ProviderSeed(8, MultiAssetSeed.Bitcoin, "BINANCE:BTCUSDT"),
                ProviderSeed(9, MultiAssetSeed.Ethereum, "BINANCE:ETHUSDT"));
        });

        ConfigureDetail<EquityDetail>(modelBuilder, "equity_details", "FK_equity_details_instruments_InstrumentId",
            e =>
            {
                e.Property(x => x.Sector).HasColumnName("sector").HasColumnType("character varying(128)");
                e.Property(x => x.Industry).HasColumnName("industry").HasColumnType("character varying(128)");
                e.Property(x => x.MarketCapBand).HasColumnName("market_cap_band").HasColumnType("character varying(32)");
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-000000000001"), InstrumentId = MultiAssetSeed.Apple,
                Sector = "Technology", Industry = "Consumer Electronics", MarketCapBand = "MEGA"
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-000000000002"), InstrumentId = MultiAssetSeed.Microsoft,
                Sector = "Technology", Industry = "Software", MarketCapBand = "MEGA"
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-000000000003"), InstrumentId = MultiAssetSeed.Alphabet,
                Sector = "Communication Services", Industry = "Internet Services", MarketCapBand = "MEGA"
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-000000000004"), InstrumentId = MultiAssetSeed.Amazon,
                Sector = "Consumer Discretionary", Industry = "E-Commerce", MarketCapBand = "MEGA"
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-000000000005"), InstrumentId = MultiAssetSeed.Nvidia,
                Sector = "Technology", Industry = "Semiconductors", MarketCapBand = "MEGA"
            });

        ConfigureDetail<EtfDetail>(modelBuilder, "etf_details", "FK_etf_details_instruments_InstrumentId",
            e =>
            {
                e.Property(x => x.UnderlyingIndex).HasColumnName("underlying_index").HasColumnType("character varying(128)");
                e.Property(x => x.ExpenseRatio).HasColumnName("expense_ratio").HasColumnType("numeric(18,8)");
                e.Property(x => x.ReplicationMethod).HasColumnName("replication_method").HasColumnType("character varying(32)");
            },
            new { Id = Guid.Parse("55555555-5555-5555-5555-000000000001"), InstrumentId = MultiAssetSeed.Spy, UnderlyingIndex = "S&P 500", ExpenseRatio = (decimal?)0.0945m, ReplicationMethod = "PHYSICAL" },
            new { Id = Guid.Parse("55555555-5555-5555-5555-000000000002"), InstrumentId = MultiAssetSeed.Qqq, UnderlyingIndex = "Nasdaq-100", ExpenseRatio = (decimal?)0.20m, ReplicationMethod = "PHYSICAL" },
            new { Id = Guid.Parse("55555555-5555-5555-5555-000000000003"), InstrumentId = MultiAssetSeed.Vti, UnderlyingIndex = "CRSP US Total Market", ExpenseRatio = (decimal?)0.03m, ReplicationMethod = "PHYSICAL" });

        ConfigureDetail<CryptoDetail>(modelBuilder, "crypto_details", "FK_crypto_details_instruments_InstrumentId",
            e =>
            {
                e.Property(x => x.Network).HasColumnName("network").HasColumnType("character varying(64)");
                e.Property(x => x.MaxSupply).HasColumnName("max_supply").HasColumnType("numeric(30,8)");
            },
            new { Id = Guid.Parse("66666666-6666-6666-6666-000000000001"), InstrumentId = MultiAssetSeed.Bitcoin, Network = "Bitcoin", MaxSupply = (decimal?)21000000m },
            new { Id = Guid.Parse("66666666-6666-6666-6666-000000000002"), InstrumentId = MultiAssetSeed.Ethereum, Network = "Ethereum", MaxSupply = (decimal?)null });

        ConfigureDetail<BondDetail>(modelBuilder, "bond_details", "FK_bond_details_instruments_InstrumentId", e =>
        {
            e.Property(x => x.CouponRate).HasColumnName("coupon_rate").HasColumnType("numeric(18,8)");
            e.Property(x => x.MaturityDate).HasColumnName("maturity_date").HasColumnType("timestamp with time zone");
            e.Property(x => x.CreditRating).HasColumnName("credit_rating").HasColumnType("character varying(16)");
            e.Property(x => x.Duration).HasColumnName("duration").HasColumnType("numeric(18,8)");
        });

        ConfigureDetail<FundDetail>(modelBuilder, "fund_details", "FK_fund_details_instruments_InstrumentId", e =>
        {
            e.Property(x => x.FundFamily).HasColumnName("fund_family").HasColumnType("character varying(128)");
            e.Property(x => x.ExpenseRatio).HasColumnName("expense_ratio").HasColumnType("numeric(18,8)");
        });

        ConfigureDetail<CommodityDetail>(modelBuilder, "commodity_details", "FK_commodity_details_instruments_InstrumentId", e =>
        {
            e.Property(x => x.Unit).HasColumnName("unit").HasColumnType("character varying(32)");
            e.Property(x => x.ContractSize).HasColumnName("contract_size").HasColumnType("numeric(30,8)");
        });

        ConfigureDetail<ForexDetail>(modelBuilder, "forex_details", "FK_forex_details_instruments_InstrumentId", e =>
        {
            e.Property(x => x.BaseCurrency).HasColumnName("base_currency").HasColumnType("character varying(3)");
            e.Property(x => x.QuoteCurrency).HasColumnName("quote_currency").HasColumnType("character varying(3)");
        });

        ConfigureDetail<ReitDetail>(modelBuilder, "reit_details", "FK_reit_details_instruments_InstrumentId", e =>
        {
            e.Property(x => x.PropertySector).HasColumnName("property_sector").HasColumnType("character varying(64)");
            e.Property(x => x.LeverageRatio).HasColumnName("leverage_ratio").HasColumnType("numeric(18,8)");
        });

        modelBuilder.Entity<AssetHolding>(entity =>
        {
            entity.ToTable("asset_holdings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(30,18)").IsRequired();
            entity.Property(e => e.AverageCost).HasColumnName("average_cost").HasColumnType("numeric(30,18)").IsRequired();
            entity.Property(e => e.CostCurrency).HasColumnName("cost_currency").HasColumnType("character varying(3)").IsRequired();
            entity.Property(e => e.OpenedAtUtc).HasColumnName("opened_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(e => e.FxRateToBase).HasColumnName("fx_rate_to_base").HasColumnType("numeric(18,8)");
            entity.Property(e => e.BaseValue).HasColumnName("base_value").HasColumnType("numeric(18,4)");
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();

            entity.HasOne(e => e.Portfolio).WithMany().HasForeignKey(e => e.PortfolioId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_asset_holdings_portfolios_PortfolioId");
            entity.HasOne(e => e.Instrument).WithMany().HasForeignKey(e => e.InstrumentId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_asset_holdings_instruments_InstrumentId");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_asset_holdings_organizations_OrganizationId");

            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_asset_holdings_OrganizationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId }).HasDatabaseName("IX_asset_holdings_OrganizationId_PortfolioId");
            entity.HasIndex(e => e.InstrumentId).HasDatabaseName("IX_asset_holdings_InstrumentId");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.ToTable("asset_transactions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Type).HasColumnName("type").HasColumnType("integer").IsRequired();
            entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(30,18)").IsRequired();
            entity.Property(e => e.Price).HasColumnName("price").HasColumnType("numeric(30,18)").IsRequired();
            entity.Property(e => e.Currency).HasColumnName("currency").HasColumnType("character varying(3)").IsRequired();
            entity.Property(e => e.FxRateToBase).HasColumnName("fx_rate_to_base").HasColumnType("numeric(18,8)");
            entity.Property(e => e.BaseValue).HasColumnName("base_value").HasColumnType("numeric(18,4)");
            entity.Property(e => e.OccurredAtUtc).HasColumnName("occurred_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();

            entity.HasOne(e => e.Portfolio).WithMany().HasForeignKey(e => e.PortfolioId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_asset_transactions_portfolios_PortfolioId");
            entity.HasOne(e => e.Instrument).WithMany().HasForeignKey(e => e.InstrumentId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_asset_transactions_instruments_InstrumentId");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_asset_transactions_organizations_OrganizationId");

            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_asset_transactions_OrganizationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.OccurredAtUtc })
                .HasDatabaseName("IX_asset_transactions_OrganizationId_PortfolioId_OccurredAtUtc");
            entity.HasIndex(e => e.InstrumentId).HasDatabaseName("IX_asset_transactions_InstrumentId");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });
    }

    private static object ProviderSeed(int index, Guid instrumentId, string providerSymbol) => new
    {
        Id = MultiAssetSeed.ProviderMappings[index],
        InstrumentId = instrumentId,
        Provider = MultiAssetSeed.Finnhub,
        ProviderSymbol = providerSymbol,
        IsPrimary = true
    };

    private static void ConfigureDetail<TDetail>(
        ModelBuilder modelBuilder,
        string tableName,
        string constraintName,
        Action<EntityTypeBuilder<TDetail>> configureProperties,
        params object[] seed) where TDetail : class
    {
        modelBuilder.Entity<TDetail>(entity =>
        {
            entity.ToTable(tableName);
            entity.HasKey("Id");
            entity.Property<Guid>("Id").HasColumnName("id").HasColumnType("uuid");
            entity.Property<Guid>("InstrumentId").HasColumnName("instrument_id").HasColumnType("uuid").IsRequired();
            configureProperties(entity);
            entity.HasIndex("InstrumentId").IsUnique().HasDatabaseName($"IX_{tableName}_InstrumentId");
            entity.HasOne<Instrument>("Instrument").WithMany().HasForeignKey("InstrumentId")
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName(constraintName);
            if (seed.Length > 0) entity.HasData(seed);
        });
    }
}
