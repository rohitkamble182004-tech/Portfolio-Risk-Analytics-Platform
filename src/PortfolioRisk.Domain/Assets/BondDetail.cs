namespace PortfolioRisk.Domain.Assets;

public sealed class BondDetail
{
    private BondDetail()
    {
    }

    public BondDetail(Instrument instrument, decimal couponRate, DateTimeOffset maturityDate,
        string creditRating, decimal? duration)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (couponRate < 0m) throw new ArgumentException("Coupon rate cannot be negative.", nameof(couponRate));
        if (duration is < 0m) throw new ArgumentException("Duration cannot be negative.", nameof(duration));

        Instrument = instrument;
        InstrumentId = instrument.Id;
        CouponRate = couponRate;
        MaturityDate = maturityDate.ToUniversalTime();
        CreditRating = AssetValidation.RequireText(creditRating, nameof(creditRating), 16);
        Duration = duration;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InstrumentId { get; private set; }
    public decimal CouponRate { get; private set; }
    public DateTimeOffset MaturityDate { get; private set; }
    public string CreditRating { get; private set; } = string.Empty;
    public decimal? Duration { get; private set; }
    public Instrument? Instrument { get; private set; }

    public static BondDetail Create(Instrument instrument, decimal couponRate, DateTimeOffset maturityDate,
        string creditRating, decimal? duration) => new(instrument, couponRate, maturityDate, creditRating, duration);
}
