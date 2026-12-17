namespace PortfolioRisk.Domain.Assets;

public sealed class ReitDetail
{
    private ReitDetail()
    {
    }

    public ReitDetail(Instrument instrument, string? propertySector, decimal? leverageRatio)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (leverageRatio is < 0m) throw new ArgumentException("Leverage ratio cannot be negative.", nameof(leverageRatio));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        PropertySector = AssetValidation.OptionalText(propertySector, nameof(propertySector), 64);
        LeverageRatio = leverageRatio;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? PropertySector { get; private set; }
    public decimal? LeverageRatio { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static ReitDetail Create(Instrument instrument, string? propertySector, decimal? leverageRatio) =>
        new(instrument, propertySector, leverageRatio);
}
