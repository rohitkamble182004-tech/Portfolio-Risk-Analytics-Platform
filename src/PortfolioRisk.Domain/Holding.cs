namespace PortfolioRisk.Domain;

public sealed class Holding
{
    public const int TickerMaxLength = 10;
    public const int AssetClassMaxLength = 50;

    private Holding()
    {
    }

    public Holding(
        Guid id,
        Guid portfolioId,
        Guid organizationId,
        string ticker,
        decimal weight,
        decimal quantity,
        decimal avgCost,
        string assetClass)
    {
        Id = id;
        PortfolioId = portfolioId;
        OrganizationId = organizationId;
        Ticker = NormalizeTicker(ticker);
        Weight = weight;
        Quantity = quantity;
        AvgCost = avgCost;
        AssetClass = NormalizeAssetClass(assetClass);
    }

    public Guid Id { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Ticker { get; private set; } = string.Empty;
    public decimal Weight { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal AvgCost { get; private set; }
    public string AssetClass { get; private set; } = "equity";
    public uint RowVersion { get; private set; }
    public Portfolio? Portfolio { get; private set; }

    public static Holding Create(
        Guid portfolioId,
        Guid organizationId,
        string ticker,
        decimal quantity,
        decimal avgCost,
        string assetClass = "equity")
    {
        if (portfolioId == Guid.Empty) throw new ArgumentException("Portfolio is required.", nameof(portfolioId));
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization is required.", nameof(organizationId));
        if (quantity <= 0m) throw new ArgumentException("Quantity must be greater than zero.", nameof(quantity));
        if (avgCost <= 0m) throw new ArgumentException("Average cost must be greater than zero.", nameof(avgCost));
        return new Holding(Guid.NewGuid(), portfolioId, organizationId, ticker, weight: 0m, quantity, avgCost, assetClass);
    }

    public void Update(decimal quantity, decimal avgCost, string assetClass)
    {
        if (quantity <= 0m) throw new ArgumentException("Quantity must be greater than zero.", nameof(quantity));
        if (avgCost <= 0m) throw new ArgumentException("Average cost must be greater than zero.", nameof(avgCost));
        Quantity = quantity;
        AvgCost = avgCost;
        AssetClass = NormalizeAssetClass(assetClass);
    }

    private static string NormalizeTicker(string ticker)
    {
        if (string.IsNullOrWhiteSpace(ticker)) throw new ArgumentException("Ticker is required.", nameof(ticker));
        var trimmed = ticker.Trim().ToUpperInvariant();
        if (trimmed.Length > TickerMaxLength) throw new ArgumentException($"Ticker cannot exceed {TickerMaxLength} characters.", nameof(ticker));
        return trimmed;
    }

    private static string NormalizeAssetClass(string? assetClass)
    {
        var trimmed = string.IsNullOrWhiteSpace(assetClass) ? "equity" : assetClass.Trim();
        if (trimmed.Length > AssetClassMaxLength) throw new ArgumentException($"Asset class cannot exceed {AssetClassMaxLength} characters.", nameof(assetClass));
        return trimmed;
    }
}
