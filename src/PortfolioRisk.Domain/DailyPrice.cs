namespace PortfolioRisk.Domain;

public sealed class DailyPrice
{
    private DailyPrice()
    {
    }

    public int Id { get; private set; }
    public string Ticker { get; private set; } = string.Empty;
    public DateOnly Date { get; private set; }
    public decimal? Open { get; private set; }
    public decimal? High { get; private set; }
    public decimal? Low { get; private set; }
    public decimal Close { get; private set; }
    public decimal? Volume { get; private set; }
    public decimal? AdjClose { get; private set; }
    public Security? Security { get; private set; }
}
