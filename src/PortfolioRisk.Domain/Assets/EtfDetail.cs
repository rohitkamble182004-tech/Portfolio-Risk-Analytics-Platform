namespace PortfolioRisk.Domain.Assets;

public sealed class EtfDetail
{
    private EtfDetail()
    {
    }

    public EtfDetail(Instrument instrument, string? underlyingIndex, decimal? expenseRatio, string? replicationMethod)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (expenseRatio is < 0m) throw new ArgumentException("Expense ratio cannot be negative.", nameof(expenseRatio));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        UnderlyingIndex = AssetValidation.OptionalText(underlyingIndex, nameof(underlyingIndex), 128);
        ExpenseRatio = expenseRatio;
        ReplicationMethod = AssetValidation.OptionalText(replicationMethod, nameof(replicationMethod), 32);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? UnderlyingIndex { get; private set; }
    public decimal? ExpenseRatio { get; private set; }
    public string? ReplicationMethod { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static EtfDetail Create(Instrument instrument, string? underlyingIndex, decimal? expenseRatio,
        string? replicationMethod) => new(instrument, underlyingIndex, expenseRatio, replicationMethod);
}
