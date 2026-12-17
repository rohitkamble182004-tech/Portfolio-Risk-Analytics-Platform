namespace PortfolioRisk.Domain.Assets;

public sealed class FundDetail
{
    private FundDetail()
    {
    }

    public FundDetail(Instrument instrument, string? fundFamily, decimal? expenseRatio)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (expenseRatio is < 0m) throw new ArgumentException("Expense ratio cannot be negative.", nameof(expenseRatio));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        FundFamily = AssetValidation.OptionalText(fundFamily, nameof(fundFamily), 128);
        ExpenseRatio = expenseRatio;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? FundFamily { get; private set; }
    public decimal? ExpenseRatio { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static FundDetail Create(Instrument instrument, string? fundFamily, decimal? expenseRatio) =>
        new(instrument, fundFamily, expenseRatio);
}
