using FluentAssertions;
using Xunit;
using Grpc.Core;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.RiskGrpc;
using PortfolioRisk.RiskGrpc.V1;

namespace PortfolioRisk.ContractTests.Risk;

public sealed class RiskGrpcContractTests
{
    [Fact]
    public void Valid_calculate_risk_request_serializes_and_deserializes_without_field_loss()
    {
        var request = CreateCalculateRiskRequest();
        var bytes = request.ToByteArray();
        var roundTrip = CalculateRiskRequest.Parser.ParseFrom(bytes);

        roundTrip.Base.RequestId.Should().Be("request-1");
        roundTrip.Base.CorrelationId.Should().Be("correlation-1");
        roundTrip.Base.OrganizationId.Should().Be("organization-tracing-only");
        roundTrip.Base.PortfolioId.Should().Be("portfolio-1");
        roundTrip.Base.CalculationVersion.Should().Be("legacy-python-1");
        roundTrip.Base.PortfolioValue.Should().Be(100_000);
        roundTrip.Base.Currency.Should().Be("USD");
        roundTrip.Base.Holdings.Should().ContainSingle(h => h.Ticker == "AAA" && h.Weight == 1.0);
        roundTrip.Base.PriceHistory.Should().ContainSingle();
        roundTrip.Base.PriceHistory[0].Prices.Should().Equal(100, 101, 102);
        roundTrip.Method.Should().Be(RiskMethod.Historical);
        roundTrip.ConfidenceLevel.Should().Be(0.95);
        roundTrip.TimeHorizon.Should().Be(1);
    }

    [Fact]
    public void Calculation_metadata_round_trip_preserves_explicit_versioning_and_validation_fields()
    {
        var response = new CalculateRiskResponse
        {
            Metadata = new CalculationMetadata
            {
                RequestId = "request-1",
                CorrelationId = "correlation-1",
                EngineVersion = "1.0.0-phase2",
                CalculationVersion = "legacy-python-1",
                SimulationModel = "NONE",
                DurationMs = 123,
            },
            VarPct = 0.01,
            VarDollar = 1000,
            CvarPct = 0.02,
            CvarDollar = 2000,
        };
        response.Metadata.Warnings.Add("warning");
        response.Metadata.ValidationErrors.Add("none");

        var copy = CalculateRiskResponse.Parser.ParseFrom(response.ToByteArray());

        copy.Metadata.RequestId.Should().Be("request-1");
        copy.Metadata.CorrelationId.Should().Be("correlation-1");
        copy.Metadata.EngineVersion.Should().Be("1.0.0-phase2");
        copy.Metadata.CalculationVersion.Should().Be("legacy-python-1");
        copy.Metadata.SimulationModel.Should().Be("NONE");
        copy.Metadata.DurationMs.Should().Be(123);
        copy.Metadata.Warnings.Should().Contain("warning");
        copy.Metadata.ValidationErrors.Should().Contain("none");
    }

    [Fact]
    public void Monte_carlo_seed_zero_is_distinct_from_no_seed()
    {
        var noSeed = new RunMonteCarloRequest();
        var seedZero = new RunMonteCarloRequest { RandomSeed = 0 };

        noSeed.HasRandomSeed.Should().BeFalse();
        seedZero.HasRandomSeed.Should().BeTrue();
        seedZero.RandomSeed.Should().Be(0);
    }

    [Fact]
    public async Task Generated_client_can_issue_CalculateRisk_and_propagate_correlation_metadata()
    {
        var response = new CalculateRiskResponse
        {
            Metadata = new CalculationMetadata
            {
                RequestId = "request-1",
                CorrelationId = "correlation-1",
                EngineVersion = "test-engine",
                CalculationVersion = "legacy-python-1",
            },
        };
        var invoker = new RecordingCallInvoker(response);
        var generated = new RiskEngineService.RiskEngineServiceClient(invoker);
        var client = new RiskEngineGrpcClient(generated, Options.Create(new RiskEngineOptions { DefaultDeadlineSeconds = 17 }));

        var result = await client.CalculateRiskAsync(CreateCalculateRiskRequest(), CancellationToken.None);

        result.Metadata.CorrelationId.Should().Be("correlation-1");
        invoker.MethodName.Should().EndWith("CalculateRisk");
        invoker.Options.Headers!.Should().Contain(h => h.Key == "x-correlation-id" && h.Value == "correlation-1");
        invoker.Options.Headers!.Should().Contain(h => h.Key == "x-request-id" && h.Value == "request-1");
        invoker.Options.Headers!.Should().NotContain(h => h.Key.Equals("authorization", StringComparison.OrdinalIgnoreCase));
        invoker.Options.Deadline.Should().NotBeNull();
        invoker.Options.Deadline!.Value.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public async Task Deadline_cancellation_is_propagated_to_grpc()
    {
        var invoker = new RecordingCallInvoker(new CalculateRiskResponse());
        var generated = new RiskEngineService.RiskEngineServiceClient(invoker);
        var client = new RiskEngineGrpcClient(generated, Options.Create(new RiskEngineOptions()));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        Func<Task> act = async () => await client.CalculateRiskAsync(CreateCalculateRiskRequest(), cts.Token);

        // Fake invoker can't simulate runtime cancellation; assert the CallOptions carries the token.
        await act(); // recording fake ignores it
        invoker.Options.CancellationToken.Should().Be(cts.Token);
    }

    [Fact]
    public void InvalidArgument_rpc_status_is_distinct_from_Internal()
    {
        var invalid = new RpcException(new Status(StatusCode.InvalidArgument, "safe validation"));
        var internalError = new RpcException(new Status(StatusCode.Internal, "safe internal"));

        invalid.StatusCode.Should().Be(StatusCode.InvalidArgument);
        internalError.StatusCode.Should().Be(StatusCode.Internal);
        invalid.StatusCode.Should().NotBe(internalError.StatusCode);
    }

    private static CalculateRiskRequest CreateCalculateRiskRequest()
    {
        var baseRequest = new RiskInputBase
        {
            RequestId = "request-1",
            CorrelationId = "correlation-1",
            OrganizationId = "organization-tracing-only", // never authorization
            PortfolioId = "portfolio-1",
            CalculationVersion = "legacy-python-1",
            InputSnapshotHash = "sha256-placeholder",
            Currency = "USD",
            PortfolioValue = 100_000,
            LookbackDays = 252,
            RiskFreeRate = 0.05,
            MinimumAcceptableReturn = 0.05,
            MarketDataAsOf = "2024-12-31",
            MarketDataSource = "test",
            MarketDataIsSynthetic = true,
        };
        baseRequest.Holdings.Add(new HoldingInput { Ticker = "AAA", Weight = 1.0, Quantity = 1, CurrentPrice = 100 });
        baseRequest.PriceHistory.Add(new PriceSeries { Ticker = "AAA" });
        baseRequest.PriceHistory[0].Prices.AddRange(new[] { 100.0, 101.0, 102.0 });
        return new CalculateRiskRequest
        {
            Base = baseRequest,
            Method = RiskMethod.Historical,
            ConfidenceLevel = 0.95,
            TimeHorizon = 1,
        };
    }

    private sealed class RecordingCallInvoker : CallInvoker
    {
        private readonly object _response;
        public RecordingCallInvoker(object response) => _response = response;
        public string MethodName { get; private set; } = string.Empty;
        public CallOptions Options { get; private set; }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options,
            TRequest request)
        {
            MethodName = method.FullName;
            Options = options;
            var typedResponse = (TResponse)_response;
            return new AsyncUnaryCall<TResponse>(
                Task.FromResult(typedResponse),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { });
        }

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
            => throw new NotSupportedException();

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options)
            => throw new NotSupportedException();

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options)
            => throw new NotSupportedException();

        public override TResponse BlockingUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
            => throw new NotSupportedException();
    }
}
