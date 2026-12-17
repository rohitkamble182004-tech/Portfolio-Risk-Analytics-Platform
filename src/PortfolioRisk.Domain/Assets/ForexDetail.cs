namespace PortfolioRisk.Domain.Assets;

public sealed class ForexDetail
{
    private ForexDetail()
    {
    }

    public ForexDetail(Instrument instrument, string baseCurrency, string quoteCurrency)
    {
        ArgumentNullException.ThrowIfNull(instrument);

        Instrument = instrument;
        InstrumentId = instrument.Id;
        BaseCurrency = AssetValidation.Currency(baseCurrency, nameof(baseCurrency));
        QuoteCurrency = AssetValidation.Currency(quoteCurrency, nameof(quoteCurrency));
        if (BaseCurrency == QuoteCurrency)
            throw new ArgumentException("Base and quote currencies must differ.", nameof(quoteCurrency));
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string BaseCurrency { get; private set; } = string.Empty;
    public string QuoteCurrency { get; private set; } = string.Empty;
    public Instrument? Instrument { get; private set; }

    public static ForexDetail Create(Instrument instrument, string baseCurrency, string quoteCurrency) =>
        new(instrument, baseCurrency, quoteCurrency);
}
