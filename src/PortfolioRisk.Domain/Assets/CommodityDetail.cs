namespace PortfolioRisk.Domain.Assets;

public sealed class CommodityDetail
{
    private CommodityDetail()
    {
    }

    public CommodityDetail(Instrument instrument, string? unit, decimal? contractSize)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (contractSize is < 0m) throw new ArgumentException("Contract size cannot be negative.", nameof(contractSize));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        Unit = AssetValidation.OptionalText(unit, nameof(unit), 32);
        ContractSize = contractSize;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? Unit { get; private set; }
    public decimal? ContractSize { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static CommodityDetail Create(Instrument instrument, string? unit, decimal? contractSize) =>
        new(instrument, unit, contractSize);
}
