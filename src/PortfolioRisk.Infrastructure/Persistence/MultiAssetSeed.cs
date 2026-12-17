namespace PortfolioRisk.Infrastructure.Persistence;

/// <summary>
/// Small, verified reference universe. Finnhub free tier coverage is quote + daily candles
/// for US equities/ETFs and quote-only for crypto; no global coverage is implied.
/// </summary>
public static class MultiAssetSeed
{
    public static readonly Guid Apple = Guid.Parse("11111111-1111-1111-1111-000000000001");
    public static readonly Guid Microsoft = Guid.Parse("11111111-1111-1111-1111-000000000002");
    public static readonly Guid Alphabet = Guid.Parse("11111111-1111-1111-1111-000000000003");
    public static readonly Guid Amazon = Guid.Parse("11111111-1111-1111-1111-000000000004");
    public static readonly Guid Nvidia = Guid.Parse("11111111-1111-1111-1111-000000000005");

    public static readonly Guid Spy = Guid.Parse("22222222-2222-2222-2222-000000000001");
    public static readonly Guid Qqq = Guid.Parse("22222222-2222-2222-2222-000000000002");
    public static readonly Guid Vti = Guid.Parse("22222222-2222-2222-2222-000000000003");

    public static readonly Guid Bitcoin = Guid.Parse("33333333-3333-3333-3333-000000000001");
    public static readonly Guid Ethereum = Guid.Parse("33333333-3333-3333-3333-000000000002");

    public static readonly DateTimeOffset SeededAtUtc =
        new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid[] ProviderMappings =
    [
        Guid.Parse("77777777-7777-7777-7777-000000000001"),
        Guid.Parse("77777777-7777-7777-7777-000000000002"),
        Guid.Parse("77777777-7777-7777-7777-000000000003"),
        Guid.Parse("77777777-7777-7777-7777-000000000004"),
        Guid.Parse("77777777-7777-7777-7777-000000000005"),
        Guid.Parse("77777777-7777-7777-7777-000000000006"),
        Guid.Parse("77777777-7777-7777-7777-000000000007"),
        Guid.Parse("77777777-7777-7777-7777-000000000008"),
        Guid.Parse("77777777-7777-7777-7777-000000000009"),
        Guid.Parse("77777777-7777-7777-7777-000000000010")
    ];

    public const string Finnhub = "Finnhub";
}
