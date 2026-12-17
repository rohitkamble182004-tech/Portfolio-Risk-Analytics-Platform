namespace PortfolioRisk.Application.Caching;

public sealed record CacheEnvelope<T>(
    int SerializationVersion,
    DateTimeOffset CreatedAtUtc,
    T Value);
