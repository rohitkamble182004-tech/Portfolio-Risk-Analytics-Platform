using FluentAssertions;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Infrastructure.RiskOrchestration;
using PortfolioRisk.RiskGrpc;
using PortfolioRisk.RiskGrpc.V1;
using Xunit;

namespace PortfolioRisk.ContractTests.Risk;

public sealed class Phase4bRiskGrpcContractTests
{
    [Fact]
    public async Task CalculateRisk_maps_every_legacy_python_grpc_field_without_jwt_and_preserves_monte_carlo_dispatch()
    {
        var invoker = new RecordingCallInvoker(new CalculateRiskResponse
        {
            Metadata = Metadata("calc-1"),
            VarPct = .01,
            VarDollar = 100,
            CvarPct = .02,
            CvarDollar = 200,
            AnnualizedReturn = .1,
            AnnualizedVolatility = .2,
            SharpeRatio = 1.1,
            SortinoRatio = 1.2,
            MaxDrawdown = .3,
            Tickers = { "AAA" },
        });
        ((CalculateRiskResponse)invoker.Response).CorrelationMatrix.Add(new DoubleArray { Values = { 1d } });
        var engine = Engine(invoker);

        var result = await engine.CalculateRiskAsync(new RiskCalculationEngineRequest(
            Base("calc-1"),
            [new RiskHoldingInput("AAA", .5, Quantity: 3, CurrentPrice: 100)],
            [new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100, 101])],
            ConfidenceLevel: .95,
            TimeHorizon: 7,
            Method: "monte_carlo"));

        invoker.Captured.Should().BeOfType<CalculateRiskRequest>();
        var request = (CalculateRiskRequest)invoker.Captured!;
        request.Method.Should().Be(RiskMethod.MonteCarlo); // legacy fallback remains Python-owned; no formula rewrite
        request.ConfidenceLevel.Should().Be(.95);
        request.TimeHorizon.Should().Be(7);
        request.Base.RequestId.Should().Be("calc-1");
        request.Base.CorrelationId.Should().Be("correlation-calc-1");
        request.Base.OrganizationId.Should().Be("organization-calc-1");
        request.Base.PortfolioId.Should().Be("portfolio-calc-1");
        request.Base.CalculationVersion.Should().Be("legacy-python-1");
        request.Base.InputSnapshotHash.Should().Be("sha256-calc-1");
        request.Base.Currency.Should().Be("USD");
        request.Base.PortfolioValue.Should().Be(125_000);
        request.Base.LookbackDays.Should().Be(120);
        request.Base.RiskFreeRate.Should().Be(.05);
        request.Base.MinimumAcceptableReturn.Should().Be(.05);
        request.Base.MarketDataSource.Should().Be("daily_prices");
        request.Base.MarketDataAsOf.Should().Be("2024-12-31");
        request.Base.MarketDataIsSynthetic.Should().BeFalse();
        request.Base.Holdings.Should().ContainSingle(h =>
            h.Ticker == "AAA" && h.Weight == .5 && h.Quantity == 3 && h.CurrentPrice == 100);
        request.Base.PriceHistory.Should().ContainSingle(p =>
            p.Ticker == "AAA" && p.Dates.SequenceEqual(new[] { "2024-12-30", "2024-12-31" }) && p.Prices.SequenceEqual(new[] { 100d, 101d }));

        result.VarPct.Should().Be(.01);
        result.VarDollar.Should().Be(100);
        result.CvarPct.Should().Be(.02);
        result.CvarDollar.Should().Be(200);
        result.AnnualizedReturn.Should().Be(.1);
        result.AnnualizedVolatility.Should().Be(.2);
        result.SharpeRatio.Should().Be(1.1);
        result.SortinoRatio.Should().Be(1.2);
        result.MaxDrawdown.Should().Be(.3);
        result.CorrelationMatrix.Single().Single().Should().Be(1d);
        result.Tickers.Should().Equal(["AAA"]);
        result.Metadata.EngineVersion.Should().Be("1.0.0-phase2");
        result.Metadata.CalculationVersion.Should().Be("legacy-python-1");
        result.Metadata.SimulationModel.Should().Be("NONE");
        result.Metadata.DurationMs.Should().Be(12);
        result.Metadata.Warnings.Should().Contain("warning");
        result.Metadata.ValidationErrors.Should().Contain("none");
        AssertSafeHeaders(invoker);
    }

    [Fact]
    public async Task Historical_and_parametric_dispatch_are_unchanged()
    {
        foreach (var method in new[] { "historical", "parametric" })
        {
            var invoker = new RecordingCallInvoker(new CalculateRiskResponse { Metadata = Metadata(method) });
            var engine = Engine(invoker);
            await engine.CalculateRiskAsync(new RiskCalculationEngineRequest(Base(method), [new("AAA", 1d)], Prices(), .95, 1, method));
            invoker.Captured.Should().BeOfType<CalculateRiskRequest>();
            var request = (CalculateRiskRequest)invoker.Captured!;
            request.Method.Should().Be(method == "historical" ? RiskMethod.Historical : RiskMethod.Parametric);
        }
    }

    [Fact]
    public async Task RunMonteCarlo_maps_correlated_arithmetic_normal_seed_zero_no_seed_explicit_seed_and_reproducible_seeded_requests()
    {
        var first = await RunSimulationWithSeed(0);
        var second = await RunSimulationWithSeed(0);
        var absent = await RunSimulationWithSeed(null);
        var explicitSeed = await RunSimulationWithSeed(123);

        first.Request.HasRandomSeed.Should().BeTrue();
        first.Request.RandomSeed.Should().Be(0); // explicit presence; zero is not treated as absent
        first.Request.NumSimulations.Should().Be(100);
        first.Request.TimeHorizon.Should().Be(30);
        first.Request.ConfidenceLevel.Should().Be(.95);
        first.Request.SimulationModel.Should().Be(SimulationModel.CorrelatedArithmeticNormalV1); // proto value CORRELATED_ARITHMETIC_NORMAL_V1
        first.Request.Base.PriceHistory.Should().ContainSingle(p => p.Prices.Count == p.Dates.Count && p.Prices.Count == 2);
        first.Request.Base.RiskFreeRate.Should().Be(.05);
        first.Request.Base.MinimumAcceptableReturn.Should().Be(.05);
        first.Response.FinalValues.P50.Should().Be(100_000);
        first.Response.FinalValues.P5.Should().Be(95_000);
        first.Response.FinalValues.P95.Should().Be(105_000);
        first.Response.VarDollar.Should().Be(5_000);
        first.Response.CvarDollar.Should().Be(7_000);
        first.Response.ProbabilityOfLoss.Should().Be(.42);
        first.Response.ExpectedFinalValue.Should().Be(100_500);
        first.Response.ActualRandomSeed.Should().Be(0);
        first.Response.InitialValue.Should().Be(100_000);
        first.Response.NumSimulations.Should().Be(100);
        first.Response.TimeHorizon.Should().Be(30);
        first.Response.SampledPaths.Should().NotBeEmpty();
        first.Response.Metadata.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        first.Response.Metadata.Warnings.Should().Contain("simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM");
        first.Response.Metadata.Warnings.Should().NotContain(w => w.Contains("GBM", StringComparison.Ordinal) && !w.Contains("not conventional lognormal GBM", StringComparison.Ordinal));
        // Same seeded inputs serialize identically; no hidden seed, cache, formula rewrite, or randomness is added by ASP.NET.
        first.Request.ToByteArray().Should().Equal(second.Request.ToByteArray());
        second.Request.ToByteArray().Should().NotEqual(absent.Request.ToByteArray());
        explicitSeed.Request.RandomSeed.Should().Be(123);
        AssertSafeHeaders(first.Invoker);
    }

    [Fact]
    public async Task Python_validation_insufficient_data_unavailable_and_internal_errors_are_safe_and_distinct_where_contracted()
    {
        var invalid = Engine(new RecordingCallInvoker(new CalculateRiskResponse(), new RpcException(new Status(StatusCode.InvalidArgument, "safe validation"))));
        var invalidAct = async () => await invalid.CalculateRiskAsync(new RiskCalculationEngineRequest(Base("bad"), [new("AAA", 1d)], Prices(), .95, 1, "historical"));
        await invalidAct.Should().ThrowAsync<RiskValidationException>();

        var insufficient = Engine(new RecordingCallInvoker(new CalculateRiskResponse(), new RpcException(new Status(StatusCode.FailedPrecondition, "safe insufficient"))));
        var insufficientAct = async () => await insufficient.CalculateRiskAsync(new RiskCalculationEngineRequest(Base("empty"), [new("AAA", 1d)], Prices(), .95, 1, "historical"));
        await insufficientAct.Should().ThrowAsync<RiskInsufficientDataException>();

        var unavailable = Engine(new RecordingCallInvoker(new CalculateRiskResponse(), new RpcException(new Status(StatusCode.Unavailable, "ConnectionString=super-secret; raw stack"))));
        var unavailableAct = async () => await unavailable.CalculateRiskAsync(new RiskCalculationEngineRequest(Base("down"), [new("AAA", 1d)], Prices(), .95, 1, "historical"));
        var thrown = (await unavailableAct.Should().ThrowAsync<RiskCalculationFailedException>()).Which;
        thrown.Message.Should().Be("Python risk engine is unavailable.");
        thrown.Message.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("stack");
    }

    private static async Task<(RunMonteCarloRequest Request, SimulationEngineResponse Response, RecordingCallInvoker Invoker)> RunSimulationWithSeed(int? randomSeed)
    {
        var metadata = Metadata("sim");
        metadata.SimulationModel = "CORRELATED_ARITHMETIC_NORMAL_V1";
        metadata.Warnings.Add("simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM");
        var responseProto = new RunMonteCarloResponse
        {
            Metadata = metadata,
            FinalValues = new PercentileSet { P5 = 95_000, P10 = 96_000, P25 = 98_000, P50 = 100_000, P75 = 102_000, P90 = 104_000, P95 = 105_000 },
            VarDollar = 5_000,
            CvarDollar = 7_000,
            ProbabilityOfLoss = .42,
            ExpectedFinalValue = 100_500,
            ActualRandomSeed = randomSeed ?? 0,
            InitialValue = 100_000,
            NumSimulations = 100,
            TimeHorizon = 30,
        };
        responseProto.SampledPaths.Add(new DoubleArray { Values = { 100_000, 100_500 } });
        var invoker = new RecordingCallInvoker(responseProto);

        var engine = Engine(invoker);
        var output = await engine.RunMonteCarloAsync(new SimulationEngineRequest(
            Base("sim"),
            [new RiskHoldingInput("AAA", 1d)],
            Prices(),
            NumSimulations: 100,
            TimeHorizon: 30,
            RandomSeed: randomSeed,
            ConfidenceLevel: .95));

        invoker.Captured.Should().BeOfType<RunMonteCarloRequest>();
        var request = (RunMonteCarloRequest)invoker.Captured!;
        return (request, output, invoker);
    }

    private static RiskEngineGrpcCalculationClient Engine(RecordingCallInvoker invoker)
    {
        var generated = new RiskEngineService.RiskEngineServiceClient(invoker);
        var grpc = new RiskEngineGrpcClient(generated, Options.Create(new RiskEngineOptions()));
        return new RiskEngineGrpcCalculationClient(grpc);
    }

    private static RiskEngineInput Base(string id) => new(
        RequestId: id,
        CorrelationId: "correlation-" + id,
        OrganizationId: "organization-" + id,
        PortfolioId: "portfolio-" + id,
        CalculationVersion: "legacy-python-1",
        InputSnapshotHash: "sha256-" + id,
        Currency: "USD",
        PortfolioValue: 125_000,
        LookbackDays: 120,
        RiskFreeRate: .05,
        MinimumAcceptableReturn: .05,
        MarketDataSource: "daily_prices",
        MarketDataAsOfReference: "2024-12-31",
        MarketDataIsSynthetic: false);

    private static List<RiskPriceSeries> Prices() => [new("AAA", ["2024-12-30", "2024-12-31"], [100d, 101d])];

    private static CalculationMetadata Metadata(string id)
    {
        var metadata = new CalculationMetadata
        {
            RequestId = id,
            CorrelationId = "correlation-" + id,
            EngineVersion = "1.0.0-phase2",
            CalculationVersion = "legacy-python-1",
            SimulationModel = "NONE",
            DurationMs = 12,
        };
        metadata.Warnings.Add("warning");
        metadata.ValidationErrors.Add("none");
        return metadata;
    }

    private static void AssertSafeHeaders(RecordingCallInvoker invoker)
    {
        var headers = invoker.Options.Headers!;
        headers.Should().Contain(h => h.Key == "x-correlation-id");
        headers.Should().Contain(h => h.Key == "x-request-id");
        headers.Should().NotContain(h => h.Key.Equals("authorization", StringComparison.OrdinalIgnoreCase));
        headers.Should().NotContain(h => h.Key.Contains("jwt", StringComparison.OrdinalIgnoreCase));
        headers.Should().NotContain(h => h.Key.Contains("secret", StringComparison.OrdinalIgnoreCase));
        headers.Should().NotContain(h => h.Key.Contains("token", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class RecordingCallInvoker(object response, RpcException? error = null) : CallInvoker
    {
        public object Response { get; } = response;
        public object? Captured { get; private set; }
        public CallOptions Options { get; private set; }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
        {
            Captured = request;
            Options = options;
            if (error is not null)
            {
                return new AsyncUnaryCall<TResponse>(
                    Task.FromException<TResponse>(error),
                    Task.FromResult(new Metadata()),
                    () => error.Status,
                    () => new Metadata(),
                    () => { });
            }

            var response = (TResponse)Response;
            return new AsyncUnaryCall<TResponse>(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
        }

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) => throw new NotSupportedException();
        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();
        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();
        public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) => throw new NotSupportedException();
    }
}
