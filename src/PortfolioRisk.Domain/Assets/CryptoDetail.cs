namespace PortfolioRisk.Domain.Assets;

public sealed class CryptoDetail
{
    private CryptoDetail()
    {
    }

    public CryptoDetail(Instrument instrument, string? network, decimal? maxSupply)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (maxSupply is < 0m) throw new ArgumentException("Max supply cannot be negative.", nameof(maxSupply));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        Network = AssetValidation.OptionalText(network, nameof(network), 64);
        MaxSupply = maxSupply;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string? Network { get; private set; }
    public decimal? MaxSupply { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static CryptoDetail Create(Instrument instrument, string? network, decimal? maxSupply) =>
        new(instrument, network, maxSupply);
}
