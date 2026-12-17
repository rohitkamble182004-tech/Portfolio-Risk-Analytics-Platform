namespace PortfolioRisk.Application.Caching;

/// <summary>Test/direct-call fallback; production DI registers RedisCacheService.</summary>
public sealed class NoopCacheService : ICacheService
{
    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) => Task.FromResult<T?>(default);
    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public async Task<T?> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken = default) =>
        await factory(cancellationToken);
    public Task InvalidatePortfolioAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
