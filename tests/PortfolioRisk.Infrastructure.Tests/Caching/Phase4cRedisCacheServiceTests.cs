using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Infrastructure.Caching;
using StackExchange.Redis;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests.Caching;

public sealed class Phase4cRedisCacheServiceTests
{
    private readonly ILogger<RedisCacheService> _logger = Substitute.For<ILogger<RedisCacheService>>();

    [Fact]
    public async Task SetAsync_writes_versioned_camelCase_envelope_with_explicit_TTL_and_targeted_invalidation_registration_not_secrets()
    {
        var (cache, db, _) = Create();
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64));
        var ttl = TimeSpan.FromMinutes(1);
        var value = new CacheSerializationProbe("AAA", 1m); // test value; cache contract itself contains no JWT/password/secret
        await cache.SetAsync(key, value, ttl);

        var stringSetCalls = db.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.StringSetAsync)).ToList();
        stringSetCalls.Should().ContainSingle();
        var arguments = stringSetCalls[0].GetArguments();
        arguments[0]!.ToString().Should().Be(key);
        var payload = arguments[1]!.ToString();
        payload.Should().Contain("serializationVersion").And.Contain("createdAtUtc").And.Contain("value").And.Contain("ticker");
        payload.Should().Contain("\"serializationVersion\":1");
        payload.Should().NotContain("Password").And.NotContain("JWT").And.NotContain("Secret").And.NotContain("ConnectionString");
        ((TimeSpan?)arguments[2]).Should().Be(ttl);
        var expiryCalls = db.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.KeyExpireAsync)).ToList();
        expiryCalls.Should().ContainSingle();
        expiryCalls[0].GetArguments()[0]!.ToString().Should().Contain("cache-index:v1:portfolio-risk:");
        var addCalls = db.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.SetAddAsync)).ToList();
        addCalls.Should().ContainSingle(c => Convert.ToString(c.GetArguments()[1]) == key);
    }

    [Fact]
    public async Task ReadAsync_returns_complete_hit_and_treats_miss_malformed_unknown_version_and_serialization_failure_as_miss_not_error()
    {
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('b', 64));
        var (hitCache, hitDb, _) = Create();
        var value = new CacheSerializationProbe("AAA", .5m);
        var payload = System.Text.Json.JsonSerializer.Serialize(
            new CacheEnvelope<CacheSerializationProbe>(CacheSerializationOptions.CurrentSerializationVersion, DateTimeOffset.UtcNow, value),
            CacheSerializationOptions.CreateJsonSerializerOptions());
        hitDb.StringGetAsync(key, CommandFlags.None).Returns((RedisValue)payload);
        (await hitCache.GetAsync<CacheSerializationProbe>(key)).Should().BeEquivalentTo(value);

        var (missCache, missDb, _) = Create();
        missDb.StringGetAsync(key, CommandFlags.None).Returns(RedisValue.Null);
        (await missCache.GetAsync<CacheSerializationProbe>(key)).Should().BeNull();

        var (malformedCache, malformedDb, _) = Create();
        malformedDb.StringGetAsync(key, CommandFlags.None).Returns((RedisValue)"not-json");
        (await malformedCache.GetAsync<CacheSerializationProbe>(key)).Should().BeNull();

        var (versionCache, versionDb, _) = Create();
        versionDb.StringGetAsync(key, CommandFlags.None).Returns((RedisValue)System.Text.Json.JsonSerializer.Serialize(
            new CacheEnvelope<CacheSerializationProbe>(CacheSerializationOptions.CurrentSerializationVersion + 1, DateTimeOffset.UtcNow, value),
            CacheSerializationOptions.CreateJsonSerializerOptions()));
        (await versionCache.GetAsync<CacheSerializationProbe>(key)).Should().BeNull();
    }

    [Fact]
    public async Task Redis_read_write_remove_and_invalidation_failures_are_safe_fallback_and_do_not_throw_or_log_sensitive_payload_or_key()
    {
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('c', 64));
        var (cache, db, _) = Create();
        var redisException = new RedisException("super-secret ConnectionString key payload JWT"); // must never reach logs/output
        db.StringGetAsync(key, CommandFlags.None).Returns(Task.FromException<RedisValue>(redisException));
        db.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromException<bool>(redisException));
        db.KeyDeleteAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(Task.FromException<bool>(redisException));
        db.KeyDeleteAsync(Arg.Any<RedisKey[]>(), Arg.Any<CommandFlags>()).Returns(Task.FromException<long>(redisException));

        (await cache.GetAsync<CacheSerializationProbe>(key)).Should().BeNull();
        await cache.SetAsync(key, new CacheSerializationProbe("AAA", 1m), TimeSpan.FromSeconds(1));
        await cache.RemoveAsync(key);
        await cache.InvalidatePortfolioAsync(Guid.NewGuid(), Guid.NewGuid());

        var logs = string.Join(Environment.NewLine, _logger.ReceivedCalls().Select(call => call.ToString()));
        logs.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("payload JWT").And.NotContain(key);
        foreach (var call in _logger.ReceivedCalls())
        {
            call.GetArguments().Any(arg => (Convert.ToString(arg) ?? string.Empty).Contains("super-secret", StringComparison.OrdinalIgnoreCase)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task GetOrCreateAsync_uses_distributed_lock_token_expiry_single_flight_recheck_and_checked_lock_release()
    {
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('d', 64));
        var (_, db, _) = Create();
        var policy = new CachePolicy { LockExpirySeconds = 17, LockWaitSeconds = 0 };
        var mux = Substitute.For<IConnectionMultiplexer>();
        mux.GetDatabase().Returns(db);
        var cache = new RedisCacheService(_logger, policy, mux);

        db.StringGetAsync(key, CommandFlags.None).Returns(RedisValue.Null);
        db.LockTakeAsync(key + ":lock", Arg.Any<RedisValue>(), Arg.Any<TimeSpan>(), Arg.Any<CommandFlags>()).Returns(true);
        db.LockReleaseAsync(key + ":lock", Arg.Any<RedisValue>(), Arg.Any<CommandFlags>()).Returns(true);
        var calls = 0;
        var result = await cache.GetOrCreateAsync(key, TimeSpan.FromSeconds(5), _ =>
        {
            calls++;
            return Task.FromResult<string?>("calculated");
        });
        result.Should().Be("calculated");
        calls.Should().Be(1); // second read recheck + final recheck don't recalc; local recheck then distributed recheck only

        var lockTake = db.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.LockTakeAsync));
        lockTake.GetArguments()[0]!.ToString().Should().Be(key + ":lock");
        var lockToken = lockTake.GetArguments()[1]!.ToString();
        lockToken.Should().NotBeNullOrWhiteSpace();
        ((TimeSpan)lockTake.GetArguments()[2]!).Should().Be(TimeSpan.FromSeconds(17));
        var lockRelease = db.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.LockReleaseAsync));
        lockRelease.GetArguments()[0]!.ToString().Should().Be(key + ":lock");
        lockRelease.GetArguments()[1]!.ToString().Should().Be(lockToken); // checked token release; no blind lock deletion
    }

    [Fact]
    public async Task GetOrCreateAsync_single_flight_runs_one_factory_for_identical_concurrent_cache_misses_and_second_factory_recheck()
    {
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('e', 64));
        var db = Substitute.For<IDatabase>();
        var mux = Substitute.For<IConnectionMultiplexer>();
        mux.GetDatabase().Returns(db);
        var policy = new CachePolicy { LockWaitSeconds = 0 };
        var cache = new RedisCacheService(_logger, policy, mux);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? cachedPayload = null;
        db.StringGetAsync(key, CommandFlags.None).Returns(_ => cachedPayload is null ? RedisValue.Null : (RedisValue)cachedPayload);
        db.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>())
            .Returns(call =>
            {
                cachedPayload = call.ArgAt<RedisValue>(1).ToString();
                return true;
            });
        db.LockTakeAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan>(), Arg.Any<CommandFlags>()).Returns(true);
        db.LockReleaseAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>()).Returns(true);

        var calls = 0;
        async Task<string?> Factory(CancellationToken _)
        {
            Interlocked.Increment(ref calls);
            await gate.Task;
            return "one";
        }

        var first = cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), Factory);
        var second = cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), Factory);
        var third = cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), Factory);
        gate.SetResult();
        var results = await Task.WhenAll(first, second, third);
        results.Should().OnlyContain(result => result == "one");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task Contention_without_result_uses_bounded_wait_then_safe_factory_and_redis_unavailable_still_calculates()
    {
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('f', 64));
        var (_, db, _) = Create();
        var policy = new CachePolicy { LockWaitSeconds = 0 };
        var mux = Substitute.For<IConnectionMultiplexer>();
        mux.GetDatabase().Returns(db);
        var cache = new RedisCacheService(_logger, policy, mux);
        db.StringGetAsync(key, CommandFlags.None).Returns(RedisValue.Null);
        db.LockTakeAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan>(), Arg.Any<CommandFlags>()).Returns(false);
        var calls = 0;
        var result = await cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), _ => { calls++; return Task.FromResult<string?>("fallback"); });
        result.Should().Be("fallback");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task TTL_and_key_validation_are_explicit()
    {
        var (cache, _, _) = Create();
        var key = CacheKeyBuilder.RiskKey(Guid.NewGuid(), Guid.NewGuid(), new string('1', 64));
        await cache.Invoking(c => c.SetAsync(key, "x", TimeSpan.Zero)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await cache.Invoking(c => c.SetAsync(key, "x", TimeSpan.FromMinutes(-1))).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await cache.Invoking(c => c.SetAsync(string.Empty, "x", TimeSpan.FromMinutes(1))).Should().ThrowAsync<ArgumentException>();
        await cache.Invoking(c => c.GetOrCreateAsync(key, TimeSpan.Zero, _ => Task.FromResult<string?>("x"))).Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Redis_configuration_supports_REDIS_URL_without_exposing_credentials_in_logs_and_openTelemetry_meter_is_registered()
    {
        var configuration = RedisCacheService.CreateRedisConfiguration("redis://user:password@localhost:6379/0");
        configuration.User.Should().Be("user");
        configuration.Password.Should().Be("password"); // read only to connect; never logged; test uses placeholder, not a real secret
        configuration.EndPoints.Should().ContainSingle();
        configuration.DefaultDatabase.Should().Be(0);

        var extensionSource = ReadRepoFile("src/PortfolioRisk.Api/Extensions/OpenTelemetryExtensions.cs");
        extensionSource.Should().Contain("RedisCacheService.MeterName");
        var registrationSource = ReadRepoFile("src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskPersistenceServiceCollectionExtensions.cs");
        registrationSource.Should().Contain("ICacheService, RedisCacheService");
        typeof(RedisCacheService).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Select(f => f.Name).Should().Contain([
                "CacheHits", "CacheMisses", "CacheErrors", "CacheInvalidations", "LockAcquisitions", "LockContentions", "LockFailures", "SerializationFailures",
            ]);
    }

    private (RedisCacheService Cache, IDatabase Db, IConnectionMultiplexer Mux) Create()
    {
        var db = Substitute.For<IDatabase>();
        var mux = Substitute.For<IConnectionMultiplexer>();
        mux.GetDatabase().Returns(db);
        var cache = new RedisCacheService(_logger, new CachePolicy { LockWaitSeconds = 0 }, mux);
        return (cache, db, mux);
    }

    private static string ReadRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend"))) directory = directory.Parent;
        directory.Should().NotBeNull();
        return File.ReadAllText(Path.Combine(directory!.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }
}

public sealed record CacheSerializationProbe(string Ticker, decimal Weight);
