namespace PortfolioRisk.Domain.Assets;

/// <summary>
/// Global reference instrument. Instruments are shared across tenants; only portfolios,
/// holdings and transactions are tenant-scoped. Ticker uniqueness is never assumed: the
/// identity is (Exchange, Symbol), where an unknown venue is stored as the sentinel
/// <see cref="UnknownExchange"/> so the database unique constraint remains effective.
/// </summary>
public sealed class Instrument
{
    public const int SymbolMaxLength = 32;
    public const int NameMaxLength = 256;
    public const int ExchangeMaxLength = 16;
    public const string UnknownExchange = "NONE";
    public const int StatusMaxLength = 32;

    private Instrument()
    {
    }

    public Instrument(
        Guid id,
        string symbol,
        string name,
        AssetClass assetClass,
        string currency,
        string? exchange = null,
        string? country = null,
        string? isin = null,
        string? figi = null,
        string tradingStatus = "ACTIVE",
        string dataAvailability = "UNKNOWN",
        DateTimeOffset? createdAtUtc = null,
        DateTimeOffset? updatedAtUtc = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Instrument id is required.", nameof(id));
        if (!Enum.IsDefined(assetClass)) throw new ArgumentException("Unsupported asset class.", nameof(assetClass));

        Id = id;
        Symbol = AssetValidation.RequireText(symbol, nameof(symbol), SymbolMaxLength, upper: true);
        Name = AssetValidation.RequireText(name, nameof(name), NameMaxLength);
        AssetClass = assetClass;
        Currency = AssetValidation.Currency(currency);
        var venue = AssetValidation.OptionalText(exchange, nameof(exchange), ExchangeMaxLength, upper: true);
        Exchange = venue ?? UnknownExchange;
        Country = AssetValidation.Country(country);
        Isin = AssetValidation.FixedCode(isin, 12, nameof(isin));
        Figi = AssetValidation.FixedCode(figi, 12, nameof(figi));
        TradingStatus = AssetValidation.RequireText(tradingStatus, nameof(tradingStatus), StatusMaxLength, upper: true);
        DataAvailability = AssetValidation.RequireText(dataAvailability, nameof(dataAvailability), StatusMaxLength, upper: true);
        CreatedAtUtc = (createdAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        UpdatedAtUtc = (updatedAtUtc ?? createdAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public string Symbol { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public AssetClass AssetClass { get; private set; }
    public string Currency { get; private set; } = "USD";
    public string Exchange { get; private set; } = UnknownExchange;
    public string? Country { get; private set; }
    public string? Isin { get; private set; }
    public string? Figi { get; private set; }
    public string TradingStatus { get; private set; } = "ACTIVE";
    public string DataAvailability { get; private set; } = "UNKNOWN";
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public List<ProviderMapping> ProviderMappings { get; private set; } = [];

    public static Instrument Create(
        string symbol,
        string name,
        AssetClass assetClass,
        string currency,
        string? exchange = null,
        string? country = null,
        string? isin = null,
        string? figi = null,
        string tradingStatus = "ACTIVE",
        string dataAvailability = "UNKNOWN") =>
        new(Guid.NewGuid(), symbol, name, assetClass, currency, exchange, country, isin, figi,
            tradingStatus, dataAvailability);

    public ProviderMapping AddProviderMapping(string provider, string providerSymbol, bool isPrimary = false)
    {
        var mapping = new ProviderMapping(this, provider, providerSymbol, isPrimary);
        ProviderMappings.Add(mapping);
        Touch(DateTimeOffset.UtcNow);
        return mapping;
    }

    public void Touch(DateTimeOffset updatedAtUtc) => UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
}
