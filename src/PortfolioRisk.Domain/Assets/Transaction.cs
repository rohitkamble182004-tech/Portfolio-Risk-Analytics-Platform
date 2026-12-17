namespace PortfolioRisk.Domain.Assets;

/// <summary>
/// Tenant-scoped ledger entry. The instrument currency is stored verbatim in
/// <see cref="Currency"/>; converted values live only in <see cref="BaseValue"/>.
/// </summary>
public sealed class Transaction
{
    private Transaction()
    {
    }

    public Transaction(
        Guid id,
        Guid portfolioId,
        Guid organizationId,
        Guid instrumentId,
        TransactionType type,
        decimal quantity,
        decimal price,
        string currency,
        decimal? fxRateToBase,
        decimal? baseValue,
        DateTimeOffset occurredAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Transaction id is required.", nameof(id));
        if (portfolioId == Guid.Empty) throw new ArgumentException("Portfolio is required.", nameof(portfolioId));
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization is required.", nameof(organizationId));
        if (instrumentId == Guid.Empty) throw new ArgumentException("Instrument is required.", nameof(instrumentId));
        if (!Enum.IsDefined(type)) throw new ArgumentException("Unsupported transaction type.", nameof(type));

        Id = id;
        PortfolioId = portfolioId;
        OrganizationId = organizationId;
        InstrumentId = instrumentId;
        Type = type;
        Quantity = quantity;
        Price = price;
        Currency = AssetValidation.Currency(currency, nameof(currency));
        FxRateToBase = fxRateToBase;
        BaseValue = baseValue;
        OccurredAtUtc = occurredAtUtc.ToUniversalTime();
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid InstrumentId { get; private set; }
    public TransactionType Type { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal Price { get; private set; }
    /// <summary>Original instrument currency. Never overwritten by a conversion.</summary>
    public string Currency { get; private set; } = string.Empty;
    public decimal? FxRateToBase { get; private set; }
    public decimal? BaseValue { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public PortfolioRisk.Domain.Portfolio? Portfolio { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static Transaction Create(
        Guid portfolioId,
        Guid organizationId,
        Guid instrumentId,
        TransactionType type,
        decimal quantity,
        decimal price,
        string currency,
        DateTimeOffset occurredAtUtc,
        decimal? fxRateToBase = null,
        decimal? baseValue = null) =>
        new(Guid.NewGuid(), portfolioId, organizationId, instrumentId, type, quantity, price,
            currency, fxRateToBase, baseValue, occurredAtUtc);
}
