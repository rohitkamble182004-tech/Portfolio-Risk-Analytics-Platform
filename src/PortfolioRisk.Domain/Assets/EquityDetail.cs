namespace PortfolioRisk.Domain.Assets;

public sealed class EquityDetail
{
    private EquityDetail()
    {
    }

    public EquityDetail(Instrument instrument, string? sector, string? industry, string? marketCapBand)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        Instrument = instrument;
        InstrumentId = instrument.Id;
        Sector = AssetValidation.OptionalText(sector, nameof(sector), 128);
        Industry = AssetValidation.OptionalText(industry, nameof(industry), 128);
        MarketCapBand = AssetValidation.OptionalText(marketCapBand, nameof(marketCapBand), 32);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? Sector { get; private set; }
    public string? Industry { get; private set; }
    public string? MarketCapBand { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static EquityDetail Create(Instrument instrument, string? sector, string? industry, string? marketCapBand) =>
        new(instrument, sector, industry, marketCapBand);
}
