namespace PortfolioRisk.Domain;

public sealed class Security
{
    private Security()
    {
    }

    public string Ticker { get; private set; } = string.Empty;
    public string? Name { get; private set; }
    public string? Exchange { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public List<DailyPrice> Prices { get; private set; } = [];
}
