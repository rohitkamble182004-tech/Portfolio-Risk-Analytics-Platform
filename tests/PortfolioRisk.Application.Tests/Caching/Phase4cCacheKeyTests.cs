using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.RiskOrchestration;
using Xunit;

namespace PortfolioRisk.Application.Tests.Caching;

public sealed class Phase4cCacheKeyTests
{
    private static readonly Guid OrganizationId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PortfolioId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void Cache_key_formats_are_tenant_aware_versioned_and_requestHash_is_canonical_sha256()
    {
        var risk = CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk());
        var simulation = CacheKeyBuilder.SimulationKey(OrganizationId, PortfolioId, BaseSimulation());

        risk.Should().MatchRegex("^portfolio-risk:v1:[a-f0-9-]{36}:[a-f0-9-]{36}:[a-f0-9]{64}$");
        risk.Should().StartWith($"portfolio-risk:v1:{OrganizationId:D}:{PortfolioId:D}:");
        simulation.Should().MatchRegex("^portfolio-simulation:v1:[a-f0-9-]{36}:[a-f0-9-]{36}:[a-f0-9]{64}$");
        simulation.Should().StartWith($"portfolio-simulation:v1:{OrganizationId:D}:{PortfolioId:D}:");
        risk.Should().NotContain("AAA").And.NotContain("1.0").And.NotContain("jwt").And.NotContain("secret");
        CacheKeyBuilder.Version.Should().Be("v1");
        CacheKeyBuilder.CalculationVersion.Should().Be("legacy-python-1");
        CacheKeyBuilder.EngineVersion.Should().Be("1.0.0-phase2");
        CacheKeyBuilder.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
    }

    [Fact]
    public void Request_hash_is_deterministic_property_order_independent_caller_order_sensitive_and_SHA256()
    {
        var dictionary = new Dictionary<string, object?> { ["B"] = 1, ["A"] = "x" };
        var reverse = new Dictionary<string, object?> { ["A"] = "x", ["B"] = 1 };
        CacheKeyBuilder.Sha256Canonical(dictionary).Should().Be(CacheKeyBuilder.Sha256Canonical(reverse));
        var canonicalJson = "{\"a\":\"x\",\"b\":1}";
        var independentlyComputed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson))).ToLowerInvariant();
        CacheKeyBuilder.Sha256Canonical(dictionary).Should().Be(independentlyComputed);

        CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk()).Should().Be(CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk()));
        var reordered = BaseRisk() with { Tickers = ["BBB", "AAA"], Weights = [.4m, .6m] };
        CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk()).Should().NotBe(CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, reordered));
        CacheKeyBuilder.Sha256Canonical(new[] { "A", "B" }).Should().NotBe(CacheKeyBuilder.Sha256Canonical(new[] { "B", "A" }));
    }

    [Fact]
    public void Every_risk_cache_input_changes_requestHash()
    {
        var baseline = CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk());
        var mutations = new Func<RiskCacheKeyInput, RiskCacheKeyInput>[]
        {
            x => x with { Tickers = ["BBB", "AAA"] }, // content + caller order
            x => x with { Tickers = ["AAA", "CCC"] },
            x => x with { Weights = [.4m, .6m] },
            x => x with { Weights = [.7m, .3m] },
            x => x with { PortfolioValue = x.PortfolioValue + 1 },
            x => x with { LookbackDays = x.LookbackDays + 1 },
            x => x with { Method = "parametric" },
            x => x with { ConfidenceLevel = .9m },
            x => x with { TimeHorizon = x.TimeHorizon + 1 },
            x => x with { RiskFreeRate = .06m },
            x => x with { MinimumAcceptableReturn = .06m },
            x => x with { MarketDataSource = "other" },
            x => x with { MarketDataAsOfReference = "2025-01-01" },
            x => x with { MarketDataIsSynthetic = !x.MarketDataIsSynthetic },
            x => x with { MarketDataContentHash = new string('b', 64) },
            x => x with { MarketDataVersion = "version-2" },
            x => x with { CalculationVersion = "calc-v2" },
            x => x with { EngineVersion = "engine-v2" },
            x => x with { HoldingsWeightsSnapshot = "[{\"ticker\":\"AAA\",\"weight\":1}]" },
            x => x with { Currency = "EUR" },
            x => x with { OrganizationId = Guid.NewGuid() }, // also included in hashed request snapshot
            x => x with { PortfolioId = Guid.NewGuid() },
        };

        // Baseline has two assets; adjust matching ticker/weight mutations independently to preserve validity for test purposes.
        var baseWithTwo = BaseRisk() with { Tickers = ["AAA", "BBB"], Weights = [.6m, .4m] };
        var baseKey = CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, baseWithTwo);
        baseline.Should().NotBe(baseKey); // BaseRisk itself is one asset; just verify baseline construction.

        for (var mutationIndex = 0; mutationIndex < mutations.Length; mutationIndex++)
        {
            var changed = mutations[mutationIndex](baseWithTwo);
            var mutatedKey = CacheKeyBuilder.RiskKey(
                changed.OrganizationId,
                changed.PortfolioId,
                changed);
            var unchangedKey = CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, baseWithTwo);
            mutatedKey.Should().NotBe(unchangedKey, $"mutation {mutationIndex}");
        }

        // Cross-check mutations against matching two-asset baseline, not the one-asset key above.
        baseline.Should().NotBe(CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, BaseRisk() with { PortfolioValue = BaseRisk().PortfolioValue + 1 }));
    }

    [Fact]
    public void Risk_cache_key_includes_organization_and_optional_portfolio_and_rejects_collisions()
    {
        var input = BaseRisk();
        var key = CacheKeyBuilder.RiskKey(OrganizationId, PortfolioId, input);
        key.Should().NotBe(CacheKeyBuilder.RiskKey(Guid.NewGuid(), PortfolioId, input));
        key.Should().NotBe(CacheKeyBuilder.RiskKey(OrganizationId, Guid.NewGuid(), input));
        key.Should().NotBe(CacheKeyBuilder.RiskKey(OrganizationId, null, input));
        CacheKeyBuilder.RiskKey(OrganizationId, null, input).Should().Contain(Guid.Empty.ToString("D"));
    }

    [Fact]
    public void Every_simulation_cache_input_changes_requestHash_including_all_risk_inputs_and_seed_policy()
    {
        var baseline = BaseSimulation();
        var baseKey = CacheKeyBuilder.SimulationKey(OrganizationId, PortfolioId, baseline);
        var mutations = new Func<SimulationCacheKeyInput, SimulationCacheKeyInput>[]
        {
            x => x with { Tickers = ["BBB"] },
            x => x with { Weights = [0.5m] },
            x => x with { PortfolioValue = 100_001m },
            x => x with { LookbackDays = 251 },
            x => x with { Method = "historical" }, // invalid production but proves key sensitivity
            x => x with { MarketDataSource = "other" },
            x => x with { MarketDataAsOfReference = "2025-01-01" },
            x => x with { MarketDataIsSynthetic = true },
            x => x with { MarketDataContentHash = new string('c', 64) },
            x => x with { MarketDataVersion = "v2" },
            x => x with { ConfidenceLevel = .9m },
            x => x with { TimeHorizon = 30 },
            x => x with { RiskFreeRate = .06m },
            x => x with { MinimumAcceptableReturn = .06m },
            x => x with { HoldingsWeightsSnapshot = "[{\"ticker\":\"AAA\",\"weight\":.5}]" },
            x => x with { Currency = "EUR" },
            x => x with { NumSimulations = 101 },
            x => x with { SimulationModel = "OTHER" },
            x => x with { RandomSeedPolicy = "explicit" },
            x => x with { RandomSeedPolicy = "explicit_cached" },
            x => x with { RandomSeed = 0 },
            x => x with { RandomSeed = 1 },
            x => x with { CalculationVersion = "v2" },
            x => x with { EngineVersion = "v2" },
        };

        for (var mutationIndex = 0; mutationIndex < mutations.Length; mutationIndex++)
        {
            var changed = mutations[mutationIndex](baseline);
            CacheKeyBuilder.SimulationKey(OrganizationId, PortfolioId, changed).Should().NotBe(baseKey, $"mutation {mutationIndex}");
        }

        // `Weights=[1m]` equals baseline, so test actual changed weight independently.
        CacheKeyBuilder.SimulationKey(OrganizationId, PortfolioId, baseline with { Weights = [1m] }).Should().Be(baseKey); // baseline weight already [1]; sanity
        CacheKeyBuilder.SimulationKey(OrganizationId, PortfolioId, baseline with { Weights = [0.5m] }).Should().NotBe(baseKey);
        CacheKeyBuilder.SimulationKey(Guid.NewGuid(), PortfolioId, baseline).Should().NotBe(baseKey);
        CacheKeyBuilder.SimulationKey(OrganizationId, Guid.NewGuid(), baseline).Should().NotBe(baseKey);
    }

    [Fact]
    public void Market_data_key_is_versioned_targeted_asOf_source_ticker_lookback_and_synthetic_separated()
    {
        var key = CacheKeyBuilder.MarketDataKey("daily_prices", "AAA", 252, "2024-12-31");
        key.Should().Be("market-data:v1:daily_prices:AAA:252:2024-12-31");
        key.Should().NotBe(CacheKeyBuilder.MarketDataKey("daily_prices", "AAA", 252, "2024-12-31", isSynthetic: true));
        key.Should().NotBe(CacheKeyBuilder.MarketDataKey("other", "AAA", 252, "2024-12-31"));
        key.Should().NotBe(CacheKeyBuilder.MarketDataKey("daily_prices", "BBB", 252, "2024-12-31"));
        key.Should().NotBe(CacheKeyBuilder.MarketDataKey("daily_prices", "AAA", 120, "2024-12-31"));
        key.Should().NotBe(CacheKeyBuilder.MarketDataKey("daily_prices", "AAA", 252, "2025-01-01"));
        CacheKeyBuilder.MarketDataKey("a:b", "x:y", 1, "z:z").Should().Contain("a%3Ab").And.Contain("x%3Ay");
    }

    [Fact]
    public void Cache_serialization_options_are_versioned_camelCase_and_round_trip_contract_shapes()
    {
        CacheSerializationOptions.CurrentSerializationVersion.Should().Be(1);
        CacheSerializationOptions.VersionedNamespace.Should().Be("v1");
        var options = CacheSerializationOptions.CreateJsonSerializerOptions();
        options.PropertyNamingPolicy.Should().Be(System.Text.Json.JsonNamingPolicy.CamelCase);
        options.PropertyNameCaseInsensitive.Should().BeTrue();

        var metrics = new RiskMetrics(
            new VaRResult(.01, 100, .95m, 1, "historical"),
            new CVaRResult(.02, 200, .95m, 1),
            1.1, 1.2, .3, .1, .2, null, [[1d]], ["AAA"]);
        var envelope = new CacheEnvelope<RiskMetrics>(CacheSerializationOptions.CurrentSerializationVersion, DateTimeOffset.UtcNow, metrics);
        var json = System.Text.Json.JsonSerializer.Serialize(envelope, options);
        json.Should().Contain("varPct").And.Contain("cvarPct").And.Contain("serializationVersion").And.Contain("correlationMatrix");
        System.Text.Json.JsonSerializer.Deserialize<CacheEnvelope<RiskMetrics>>(json, options).Should().BeEquivalentTo(envelope);
    }

    private static RiskCacheKeyInput BaseRisk() => new(
        OrganizationId,
        PortfolioId,
        ["AAA"],
        [1m],
        100_000m,
        252,
        "historical",
        .95m,
        1,
        .05m,
        .05m,
        "daily_prices",
        "2024-12-31",
        false,
        new string('a', 64),
        "2024-12-31:" + new string('a', 64),
        CacheKeyBuilder.CalculationVersion,
        CacheKeyBuilder.EngineVersion,
        "[{\"ticker\":\"AAA\",\"weight\":1,\"quantity\":1,\"currentPrice\":1}]",
        CacheKeyBuilder.Currency);

    private static SimulationCacheKeyInput BaseSimulation() => new(
        OrganizationId,
        PortfolioId,
        ["AAA"],
        [1m],
        100_000m,
        252,
        Method: "monte_carlo",
        MarketDataSource: "daily_prices",
        MarketDataAsOfReference: "2024-12-31",
        MarketDataIsSynthetic: false,
        MarketDataContentHash: new string('a', 64),
        MarketDataVersion: "v1",
        ConfidenceLevel: .95m,
        TimeHorizon: 252,
        RiskFreeRate: .05m,
        MinimumAcceptableReturn: .05m,
        HoldingsWeightsSnapshot: "[{\"ticker\":\"AAA\",\"weight\":1}]",
        Currency: CacheKeyBuilder.Currency,
        NumSimulations: 100,
        SimulationModel: CacheKeyBuilder.SimulationModel,
        RandomSeedPolicy: "generate_and_record",
        RandomSeed: null,
        CalculationVersion: CacheKeyBuilder.CalculationVersion,
        EngineVersion: CacheKeyBuilder.EngineVersion);
}
