using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.Caching;
using StackExchange.Redis;

namespace PortfolioRisk.Infrastructure.Caching;

public sealed class RedisCacheService : ICacheService, IAsyncDisposable
{
    public const string MeterName = "PortfolioRisk.Cache";
    public const string HitsMetric = "portfolio_risk_cache_hits_total";
    public const string MissesMetric = "portfolio_risk_cache_misses_total";
    public const string ErrorsMetric = "portfolio_risk_cache_errors_total";
    public const string InvalidationsMetric = "portfolio_risk_cache_invalidations_total";
    public const string LockAcquisitionsMetric = "portfolio_risk_cache_lock_acquisitions_total";
    public const string LockContentionsMetric = "portfolio_risk_cache_lock_contentions_total";
    public const string LockFailuresMetric = "portfolio_risk_cache_lock_failures_total";
    public const string SerializationFailuresMetric = "portfolio_risk_cache_serialization_failures_total";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> CacheHits = Meter.CreateCounter<long>(HitsMetric);
    private static readonly Counter<long> CacheMisses = Meter.CreateCounter<long>(MissesMetric);
    private static readonly Counter<long> CacheErrors = Meter.CreateCounter<long>(ErrorsMetric);
    private static readonly Counter<long> CacheInvalidations = Meter.CreateCounter<long>(InvalidationsMetric);
    private static readonly Counter<long> LockAcquisitions = Meter.CreateCounter<long>(LockAcquisitionsMetric);
    private static readonly Counter<long> LockContentions = Meter.CreateCounter<long>(LockContentionsMetric);
    private static readonly Counter<long> LockFailures = Meter.CreateCounter<long>(LockFailuresMetric);
    private static readonly Counter<long> SerializationFailures = Meter.CreateCounter<long>(SerializationFailuresMetric);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LocalSingleFlight = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions SerializerOptions = CacheSerializationOptions.CreateJsonSerializerOptions();

    private readonly ILogger<RedisCacheService> _logger;
    private readonly CachePolicy _policy;
    private readonly string _redisConnection;
    private readonly IConnectionMultiplexer? _injectedMultiplexer;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private IConnectionMultiplexer? _multiplexer;
    private bool _disposed;

    public RedisCacheService(ILogger<RedisCacheService> logger, CachePolicy policy, IConfiguration configuration)
    {
        _logger = logger;
        _policy = policy;
        _redisConnection = configuration["Cache:RedisConnection"]
            ?? configuration["Cache:RedisConnectionString"]
            ?? configuration["REDIS_URL"]
            ?? configuration["Redis:ConnectionString"]
            ?? configuration["ConnectionStrings:Redis"]
            ?? "localhost:6379";
    }

    public RedisCacheService(ILogger<RedisCacheService> logger, CachePolicy policy, IConnectionMultiplexer multiplexer)
    {
        _logger = logger;
        _policy = policy;
        _injectedMultiplexer = multiplexer;
        _multiplexer = multiplexer;
        _redisConnection = string.Empty;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        RequireKey(key);
        var read = await ReadAsync<T>(key, "get", cancellationToken);
        if (read.Found)
        {
            CacheHits.Add(1, Tags("get", "hit", key));
            return read.Value;
        }
        CacheMisses.Add(1, Tags("get", read.Outcome, key));
        return default;
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        RequireKey(key);
        RequireTtl(ttl);
        ArgumentNullException.ThrowIfNull(value);

        string payload;
        try
        {
            payload = JsonSerializer.Serialize(
                new CacheEnvelope<T>(CacheSerializationOptions.CurrentSerializationVersion, DateTimeOffset.UtcNow, value),
                SerializerOptions);
        }
        catch (Exception exception) when (IsSerializationFailure(exception))
        {
            SerializationFailures.Add(1, Tags("set", "serialization", key));
            CacheErrors.Add(1, Tags("set", "serialization", key));
            LogSafe("cache_serialization_failed", "set", exception);
            return; // acceleration only; cache write failure never prevents output
        }

        var db = await GetDatabaseAsync("set");
        if (db is null)
        {
            CacheErrors.Add(1, Tags("set", "redis_unavailable", key));
            return;
        }

        try
        {
            await db.StringSetAsync(key, payload, ttl);
        }
        catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
        {
            CacheErrors.Add(1, Tags("set", "redis_error", key));
            LogSafe("cache_set_failed", "set", exception);
            return; // cancellation of an optional cache write must not cancel correct output
        }

        await RegisterKeyForInvalidationAsync(db, key, ttl, cancellationToken);
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        RequireKey(key);
        var db = await GetDatabaseAsync("remove");
        if (db is null)
        {
            CacheErrors.Add(1, Tags("remove", "redis_unavailable", key));
            return;
        }

        try
        {
            var removed = await db.KeyDeleteAsync(key);
            if (removed) CacheInvalidations.Add(1, Tags("remove", "removed", key));
            if (TryParsePortfolioKey(key, out var keyNamespace, out var organizationId, out var portfolioId))
            {
                await db.SetRemoveAsync(CacheKeyBuilder.PortfolioRegistryKey(keyNamespace, organizationId, portfolioId), key);
            }
        }
        catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
        {
            CacheErrors.Add(1, Tags("remove", "redis_error", key));
            LogSafe("cache_invalidation_failed", "remove", exception);
            // cache invalidation is safe-fallback only; source-of-truth mutation remains committed
        }
    }

    public async Task<T?> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken = default)
    {
        RequireKey(key);
        RequireTtl(ttl);
        ArgumentNullException.ThrowIfNull(factory);

        var firstRead = await ReadAsync<T>(key, "get_or_create_first", cancellationToken);
        if (firstRead.Found)
        {
            CacheHits.Add(1, Tags("get_or_create", "hit", key));
            return firstRead.Value;
        }
        CacheMisses.Add(1, Tags("get_or_create", firstRead.Outcome, key));

        var local = LocalSingleFlight.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await local.WaitAsync(cancellationToken);
        var lockKey = key + ":lock";
        var lockToken = Guid.NewGuid().ToString("N");
        var lockAcquired = false;
        IDatabase? lockDatabase = null;
        try
        {
            var secondRead = await ReadAsync<T>(key, "get_or_create_recheck", cancellationToken);
            if (secondRead.Found)
            {
                CacheHits.Add(1, Tags("get_or_create", "hit_after_wait", key));
                return secondRead.Value;
            }

            lockDatabase = await GetDatabaseAsync("lock");
            var lockExpiry = TimeSpan.FromSeconds(Math.Max(1, _policy.LockExpirySeconds));
            var lockWait = TimeSpan.FromSeconds(Math.Max(0, _policy.LockWaitSeconds));

            if (lockDatabase is not null)
            {
                try
                {
                    lockAcquired = await lockDatabase.LockTakeAsync(lockKey, lockToken, lockExpiry);
                    if (lockAcquired)
                    {
                        LockAcquisitions.Add(1, Tags("lock_take", "acquired", key));
                    }
                    else
                    {
                        LockContentions.Add(1, Tags("lock_take", "contended", key));
                    }
                }
                catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
                {
                    LockFailures.Add(1, Tags("lock_take", "failed", key));
                    CacheErrors.Add(1, Tags("lock_take", "failed", key));
                    LogSafe("cache_lock_failed", "lock_take", exception);
                }
            }

            if (!lockAcquired && lockDatabase is not null && lockWait > TimeSpan.Zero)
            {
                var cachedAfterContention = await WaitForCachedValueAsync<T>(key, lockWait, cancellationToken);
                if (cachedAfterContention.Found)
                {
                    CacheHits.Add(1, Tags("get_or_create", "hit_after_contention", key));
                    return cachedAfterContention.Value;
                }
            }

            // Whether Redis is down, another worker failed, or bounded waiting expires, correctness never depends on cache lock success.
            if (lockAcquired)
            {
                // Re-check after acquiring distributed lock; another worker may have just filled cache.
                var thirdRead = await ReadAsync<T>(key, "get_or_create_locked_recheck", cancellationToken);
                if (thirdRead.Found)
                {
                    CacheHits.Add(1, Tags("get_or_create", "hit_after_lock", key));
                    return thirdRead.Value;
                }
            }

            var value = await factory(cancellationToken);
            if (value is not null)
            {
                // SetAsync itself swallows cache failures; source-of-truth result is returned.
                await SetAsync(key, value, ttl, cancellationToken);
            }
            return value;
        }
        finally
        {
            local.Release();
            if (lockAcquired && lockDatabase is not null)
            {
                try
                {
                    var released = await lockDatabase.LockReleaseAsync(lockKey, lockToken);
                    if (!released)
                    {
                        LockFailures.Add(1, Tags("lock_release", "not_owned_or_expired", key));
                    }
                }
                catch (Exception exception) when (IsRedisFailure(exception))
                {
                    LockFailures.Add(1, Tags("lock_release", "failed", key));
                    LogSafe("cache_lock_release_failed", "lock_release", exception);
                    // lock has bounded expiry; correct output is already available
                }
            }
        }
    }

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync("health_check"); if (db is null) return false;
        try { await db.PingAsync(); return true; }
        catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken)) { LogSafe("cache_health_check_failed", "health_check", exception); return false; } // no key/payload/secret output
    }

    public async Task InvalidatePortfolioAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default)
    {
        if (organizationId == Guid.Empty || portfolioId == Guid.Empty) return;
        var db = await GetDatabaseAsync("invalidate_portfolio");
        if (db is null)
        {
            CacheErrors.Add(1, new TagList { { "operation", "invalidate_portfolio" }, { "result", "redis_unavailable" } });
            return;
        }

        foreach (var keyNamespace in new[] { CacheKeyBuilder.RiskNamespace, CacheKeyBuilder.SimulationNamespace })
        {
            try
            {
                var registryKey = CacheKeyBuilder.PortfolioRegistryKey(keyNamespace, organizationId, portfolioId);
                var members = await db.SetMembersAsync(registryKey);
                var cacheKeys = members
                    .Where(member => !member.IsNullOrEmpty)
                    .Select(member => member.ToString())
                    .Where(member => member.StartsWith(keyNamespace + ":v1:", StringComparison.Ordinal))
                    .Select(member => (RedisKey)member)
                    .ToArray();
                long removed = 0;
                if (cacheKeys.Length > 0) removed = await db.KeyDeleteAsync(cacheKeys);
                await db.KeyDeleteAsync(registryKey); // targeted registry only; never KEYS/SCAN/FLUSH
                if (removed > 0) CacheInvalidations.Add(removed, Tags("invalidate_portfolio", keyNamespace, string.Empty));
                CacheInvalidations.Add(1, Tags("invalidate_portfolio", "called", string.Empty));
            }
            catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
            {
                CacheErrors.Add(1, new TagList { { "operation", "invalidate_portfolio" }, { "result", keyNamespace + "_failed" } });
                LogSafe("cache_invalidation_failed", "invalidate_portfolio", exception);
                // invalidation failure cannot roll back source-of-truth portfolio/holding changes
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _connectLock.Dispose();
        if (_injectedMultiplexer is null && _multiplexer is not null)
        {
            await _multiplexer.DisposeAsync();
            _multiplexer = null;
        }
    }

    private async Task<CacheRead<T>> ReadAsync<T>(string key, string operation, CancellationToken cancellationToken)
    {
        var db = await GetDatabaseAsync(operation);
        if (db is null)
        {
            CacheErrors.Add(1, Tags(operation, "redis_unavailable", key));
            return new CacheRead<T>(false, default, "redis_unavailable");
        }

        RedisValue raw;
        try
        {
            raw = await db.StringGetAsync(key);
        }
        catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
        {
            CacheErrors.Add(1, Tags(operation, "redis_error", key));
            LogSafe("cache_get_failed", operation, exception);
            return new CacheRead<T>(false, default, "redis_error");
        }

        if (raw.IsNullOrEmpty) return new CacheRead<T>(false, default, "miss");

        try
        {
            var envelope = JsonSerializer.Deserialize<CacheEnvelope<T>>(raw.ToString(), SerializerOptions);
            if (envelope is null || envelope.SerializationVersion != CacheSerializationOptions.CurrentSerializationVersion || envelope.Value is null)
            {
                // Cache serialization versioning: unknown/stale shapes are misses, never misdeserialized output.
                SerializationFailures.Add(1, Tags(operation, "version_or_shape", key));
                return new CacheRead<T>(false, default, "serialization_version");
            }
            return new CacheRead<T>(true, envelope.Value, "hit");
        }
        catch (Exception exception) when (IsSerializationFailure(exception))
        {
            SerializationFailures.Add(1, Tags(operation, "deserialization", key));
            CacheErrors.Add(1, Tags(operation, "deserialization", key));
            LogSafe("cache_serialization_failed", operation, exception);
            return new CacheRead<T>(false, default, "serialization");
        }
    }

    private async Task<CacheRead<T>> WaitForCachedValueAsync<T>(string key, TimeSpan maxWait, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var pollInterval = TimeSpan.FromMilliseconds(Math.Max(10, _policy.LockPollIntervalMilliseconds));
        while (Stopwatch.GetElapsedTime(started) < maxWait)
        {
            await Task.Delay(pollInterval, cancellationToken);
            var read = await ReadAsync<T>(key, "get_or_create_poll", cancellationToken);
            if (read.Found) return read;
        }
        return new CacheRead<T>(false, default, "contention_timeout");
    }

    private async Task RegisterKeyForInvalidationAsync(IDatabase db, string key, TimeSpan ttl, CancellationToken cancellationToken)
    {
        if (!TryParsePortfolioKey(key, out var keyNamespace, out var organizationId, out var portfolioId)) return;
        try
        {
            var registryKey = CacheKeyBuilder.PortfolioRegistryKey(keyNamespace, organizationId, portfolioId);
            await db.SetAddAsync(registryKey, key);
            var registryTtl = TimeSpan.FromSeconds(Math.Max(60, _policy.RegistryTtlSeconds)) + ttl;
            await db.KeyExpireAsync(registryKey, registryTtl, ExpireWhen.GreaterThanCurrentExpiry);
        }
        catch (Exception exception) when (IsRedisFailure(exception) || IsCancellation(exception, cancellationToken))
        {
            CacheErrors.Add(1, Tags("register_invalidation", "failed", key));
            LogSafe("cache_invalidation_registration_failed", "register_invalidation", exception);
            // Do not leave an unregistered cache key that targeted invalidation cannot remove.
            try { await db.KeyDeleteAsync(key); } catch { /* safe fallback; cache is optional */ }
        }
    }

    private async Task<IDatabase?> GetDatabaseAsync(string operation)
    {
        if (_injectedMultiplexer is not null)
        {
            try { return _injectedMultiplexer.GetDatabase(); }
            catch (Exception exception) when (IsRedisFailure(exception))
            {
                CacheErrors.Add(1, Tags(operation, "redis_unavailable", string.Empty));
                LogSafe("cache_redis_unavailable", operation, exception);
                return null;
            }
        }

        if (_multiplexer is not null) return _multiplexer.GetDatabase();
        if (_disposed) return null;

        await _connectLock.WaitAsync(CancellationToken.None);
        try
        {
            if (_multiplexer is not null) return _multiplexer.GetDatabase();
            var configuration = CreateRedisConfiguration(_redisConnection);
            configuration.AbortOnConnectFail = false;
            configuration.AllowAdmin = false;
            configuration.ConnectTimeout = 1_000;
            configuration.SyncTimeout = 1_000;
            configuration.AsyncTimeout = 1_000;
            _multiplexer = await ConnectionMultiplexer.ConnectAsync(configuration);
            return _multiplexer.GetDatabase();
        }
        catch (Exception exception) when (IsRedisFailure(exception))
        {
            _multiplexer = null;
            CacheErrors.Add(1, Tags(operation, "redis_unavailable", string.Empty));
            LogSafe("cache_redis_unavailable", operation, exception);
            return null;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public static ConfigurationOptions CreateRedisConfiguration(string value)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? "localhost:6379" : value.Trim();
        if (trimmed.StartsWith("redis+asyncio://", StringComparison.OrdinalIgnoreCase)) trimmed = "redis://" + trimmed["redis+asyncio://".Length..];
        if (trimmed.StartsWith("rediss+asyncio://", StringComparison.OrdinalIgnoreCase)) trimmed = "rediss://" + trimmed["rediss+asyncio://".Length..];

        if ((trimmed.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            var configuration = new ConfigurationOptions
            {
                Ssl = trimmed.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase),
                Password = string.IsNullOrEmpty(uri.UserInfo) ? null : Uri.UnescapeDataString(uri.UserInfo.Split(':', 2).Last()),
                User = string.IsNullOrEmpty(uri.UserInfo) ? null : Uri.UnescapeDataString(uri.UserInfo.Split(':', 2)[0]),
                DefaultDatabase = uri.AbsolutePath.Trim('/') is { Length: > 0 } db && int.TryParse(db, out var database) ? database : null,
            };
            configuration.EndPoints.Add(uri.Host, uri.Port > 0 ? uri.Port : configuration.Ssl ? 6380 : 6379);
            return configuration;
        }

        return ConfigurationOptions.Parse(trimmed);
    }

    private static bool TryParsePortfolioKey(string key, out string keyNamespace, out Guid organizationId, out Guid portfolioId)
    {
        keyNamespace = string.Empty;
        organizationId = Guid.Empty;
        portfolioId = Guid.Empty;
        var parts = key.Split(':');
        if (parts.Length != 5 || parts[1] != CacheKeyBuilder.Version) return false;
        if (parts[0] != CacheKeyBuilder.RiskNamespace && parts[0] != CacheKeyBuilder.SimulationNamespace) return false;
        if (!Guid.TryParse(parts[2], out organizationId) || !Guid.TryParse(parts[3], out portfolioId)) return false;
        keyNamespace = parts[0];
        return true;
    }

    private static TagList Tags(string operation, string result, string key)
    {
        var keyType = key.StartsWith(CacheKeyBuilder.RiskNamespace + ":", StringComparison.Ordinal) ? "risk"
            : key.StartsWith(CacheKeyBuilder.SimulationNamespace + ":", StringComparison.Ordinal) ? "simulation"
            : key.StartsWith(CacheKeyBuilder.MarketDataNamespace + ":", StringComparison.Ordinal) ? "market_data"
            : "other";
        return new TagList { { "operation", operation }, { "result", result }, { "key_type", keyType } };
    }

    private void LogSafe(string eventName, string operation, Exception exception)
    {
        // Never log cache key, Redis payload, request data, exception message, secrets, or JWT.
        _logger.LogWarning("{Event} Operation={Operation} ExceptionType={ExceptionType}", eventName, operation, exception.GetType().FullName);
    }

    private static bool IsSerializationFailure(Exception exception) =>
        exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException;

    private static bool IsRedisFailure(Exception exception) =>
        exception is RedisException or RedisTimeoutException or TimeoutException or IOException or ObjectDisposedException or SocketException;

    private static bool IsCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private static void RequireKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Cache key is required.", nameof(key));
    }

    private static void RequireTtl(TimeSpan ttl)
    {
        if (ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ttl), "Explicit positive TTL is required.");
    }

    private sealed record CacheRead<T>(bool Found, T? Value, string Outcome);
}
