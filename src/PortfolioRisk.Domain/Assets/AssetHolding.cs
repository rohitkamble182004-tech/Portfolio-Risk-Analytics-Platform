namespace PortfolioRisk.Domain.Assets;

/// <summary>
/// Multi-asset position. This is the M2 holding model; the legacy
/// <see cref="PortfolioRisk.Domain.Holding"/> is retained untouched for the risk engine (M4).
/// The original cost currency is immutable; the converted base value is stored separately.
/// </summary>
public sealed class AssetHolding
{
    private AssetHolding()
    {
    }

    public AssetHolding(
        Guid id,
        Guid portfolioId,
        Guid organizationId,
        Guid instrumentId,
        decimal quantity,
        decimal averageCost,
        string costCurrency,
        DateTimeOffset openedAtUtc,
        decimal? fxRateToBase = null,
        decimal? baseValue = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Holding id is required.", nameof(id));
        if (portfolioId == Guid.Empty) throw new ArgumentException("Portfolio is required.", nameof(portfolioId));
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization is required.", nameof(organizationId));
        if (instrumentId == Guid.Empty) throw new ArgumentException("Instrument is required.", nameof(instrumentId));

        Id = id;
        PortfolioId = portfolioId;
        OrganizationId = organizationId;
        InstrumentId = instrumentId;
        Quantity = quantity;
        AverageCost = averageCost;
        CostCurrency = AssetValidation.Currency(costCurrency, nameof(costCurrency));
        OpenedAtUtc = openedAtUtc.ToUniversalTime();
        FxRateToBase = fxRateToBase;
        BaseValue = baseValue;
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid InstrumentId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal AverageCost { get; private set; }
    /// <summary>Original cost currency of the position. Never overwritten by a conversion.</summary>
    public string CostCurrency { get; private set; } = string.Empty;
    public DateTimeOffset OpenedAtUtc { get; private set; }
    public decimal? FxRateToBase { get; private set; }
    /// <summary>Converted value in the portfolio base currency, kept separate from CostCurrency.</summary>
    public decimal? BaseValue { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public PortfolioRisk.Domain.Portfolio? Portfolio { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static AssetHolding Create(
        Guid portfolioId,
        Guid organizationId,
        Guid instrumentId,
        decimal quantity,
        decimal averageCost,
        string costCurrency,
        DateTimeOffset openedAtUtc,
        decimal? fxRateToBase = null,
        decimal? baseValue = null) =>
        new(Guid.NewGuid(), portfolioId, organizationId, instrumentId, quantity, averageCost,
            costCurrency, openedAtUtc, fxRateToBase, baseValue);

    /// <summary>Records a converted base value without altering the original cost currency.</summary>
    public void SetConvertedBaseValue(decimal fxRateToBase, decimal baseValue, DateTimeOffset? openedAtUtc = null)
    {
        if (fxRateToBase <= 0m) throw new ArgumentException("FX rate must be greater than zero.", nameof(fxRateToBase));
        FxRateToBase = fxRateToBase;
        BaseValue = baseValue;
        if (openedAtUtc is not null) OpenedAtUtc = openedAtUtc.Value.ToUniversalTime();
    }
}
