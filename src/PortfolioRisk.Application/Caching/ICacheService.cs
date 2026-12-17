namespace PortfolioRisk.Application.Caching;

/// <summary>Optional acceleration only. Cache failures must never prevent correct calculation.</summary>
public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);

    Task<T?> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken = default);

    Task InvalidatePortfolioAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default);
}
