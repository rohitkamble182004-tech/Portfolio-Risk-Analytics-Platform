namespace PortfolioRisk.Domain.Assets;

/// <summary>Provider-specific symbol for an instrument; unique per (Provider, ProviderSymbol).</summary>
public sealed class ProviderMapping
{
    public const int ProviderMaxLength = 64;
    public const int ProviderSymbolMaxLength = 64;

    private ProviderMapping()
    {
    }

    public ProviderMapping(Instrument instrument, string provider, string providerSymbol, bool isPrimary)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        Instrument = instrument;
        InstrumentId = instrument.Id;
        Provider = AssetValidation.RequireText(provider, nameof(provider), ProviderMaxLength);
        ProviderSymbol = AssetValidation.RequireText(providerSymbol, nameof(providerSymbol), ProviderSymbolMaxLength);
        IsPrimary = isPrimary;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string ProviderSymbol { get; private set; } = string.Empty;
    public bool IsPrimary { get; private set; }
    public Instrument? Instrument { get; private set; }

    public void SetPrimary(bool isPrimary) => IsPrimary = isPrimary;
}
