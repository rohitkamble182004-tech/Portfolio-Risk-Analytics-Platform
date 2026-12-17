using Grpc.Core;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.RiskGrpc;
using PortfolioRisk.RiskGrpc.V1;

namespace PortfolioRisk.Infrastructure.RiskOrchestration;

public sealed class RiskEngineGrpcCalculationClient(RiskEngineGrpcClient grpcClient) : IRiskCalculationEngine
{
    public async Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default)
    {
        var grpcRequest = new CalculateRiskRequest
        {
            Base = BuildBase(request.Base),
            ConfidenceLevel = request.ConfidenceLevel,
            TimeHorizon = request.TimeHorizon,
            Method = request.Method switch
            {
                "historical" => RiskMethod.Historical,
                "parametric" => RiskMethod.Parametric,
                "monte_carlo" => RiskMethod.MonteCarlo,
                _ => throw new RiskValidationException("Unsupported risk method.", ["Unsupported risk method."]),
            },
        };
        grpcRequest.Base.Holdings.AddRange(request.Holdings.Select(h => new HoldingInput
        {
            Ticker = h.Ticker,
            Weight = h.Weight,
            Quantity = h.Quantity,
            CurrentPrice = h.CurrentPrice,
        }));
        grpcRequest.Base.PriceHistory.AddRange(request.PriceHistory.Select(BuildPriceSeries));

        try
        {
            var response = await grpcClient.CalculateRiskAsync(grpcRequest, cancellationToken);
            return new RiskCalculationEngineResponse(
                MapMetadata(response.Metadata),
                response.VarPct,
                response.VarDollar,
                response.CvarPct,
                response.CvarDollar,
                response.HasAnnualizedReturn ? response.AnnualizedReturn : null,
                response.HasAnnualizedVolatility ? response.AnnualizedVolatility : null,
                response.HasSharpeRatio ? response.SharpeRatio : null,
                response.HasSortinoRatio ? response.SortinoRatio : null,
                response.HasMaxDrawdown ? response.MaxDrawdown : null,
                response.CorrelationMatrix.Select(row => row.Values.ToList()).ToList(),
                response.Tickers.ToList());
        }
        catch (RpcException exception)
        {
            throw MapRpcException(exception);
        }
    }

    public async Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
    {
        var grpcRequest = new RunMonteCarloRequest
        {
            Base = BuildBase(request.Base),
            NumSimulations = request.NumSimulations,
            TimeHorizon = request.TimeHorizon,
            ConfidenceLevel = request.ConfidenceLevel,
            SimulationModel = SimulationModel.CorrelatedArithmeticNormalV1,
        };
        if (request.RandomSeed.HasValue) grpcRequest.RandomSeed = request.RandomSeed.Value;
        grpcRequest.Base.Holdings.AddRange(request.Holdings.Select(h => new HoldingInput
        {
            Ticker = h.Ticker,
            Weight = h.Weight,
            Quantity = h.Quantity,
            CurrentPrice = h.CurrentPrice,
        }));
        grpcRequest.Base.PriceHistory.AddRange(request.PriceHistory.Select(BuildPriceSeries));

        try
        {
            var response = await grpcClient.RunMonteCarloAsync(grpcRequest, cancellationToken);
            return new SimulationEngineResponse(
                MapMetadata(response.Metadata),
                new PercentileResult(
                    response.FinalValues.P5,
                    response.FinalValues.P10,
                    response.FinalValues.P25,
                    response.FinalValues.P50,
                    response.FinalValues.P75,
                    response.FinalValues.P90,
                    response.FinalValues.P95),
                response.VarDollar,
                response.CvarDollar,
                response.ProbabilityOfLoss,
                response.ExpectedFinalValue,
                response.SampledPaths.Select(row => row.Values.ToList()).ToList(),
                response.ActualRandomSeed,
                response.InitialValue,
                response.NumSimulations,
                response.TimeHorizon);
        }
        catch (RpcException exception)
        {
            throw MapRpcException(exception);
        }
    }

    private static RiskInputBase BuildBase(RiskEngineInput input) => new()
    {
        RequestId = input.RequestId,
        CorrelationId = input.CorrelationId,
        OrganizationId = input.OrganizationId, // opaque tracing only; never authorization; no JWT
        PortfolioId = input.PortfolioId,
        CalculationVersion = input.CalculationVersion,
        InputSnapshotHash = input.InputSnapshotHash,
        Currency = input.Currency,
        PortfolioValue = input.PortfolioValue,
        LookbackDays = input.LookbackDays,
        RiskFreeRate = input.RiskFreeRate,
        MinimumAcceptableReturn = input.MinimumAcceptableReturn,
        MarketDataSource = input.MarketDataSource,
        MarketDataAsOf = input.MarketDataAsOfReference,
        MarketDataIsSynthetic = input.MarketDataIsSynthetic,
    };

    private static PortfolioRisk.RiskGrpc.V1.PriceSeries BuildPriceSeries(RiskPriceSeries series)
    {
        var result = new PortfolioRisk.RiskGrpc.V1.PriceSeries { Ticker = series.Ticker };
        result.Prices.AddRange(series.Prices);
        result.Dates.AddRange(series.Dates);
        return result;
    }

    private static RiskEngineMetadata MapMetadata(CalculationMetadata metadata) => new(
        metadata.RequestId,
        metadata.CorrelationId,
        metadata.EngineVersion,
        metadata.CalculationVersion,
        metadata.SimulationModel,
        metadata.DurationMs > int.MaxValue ? int.MaxValue : metadata.DurationMs < 0 ? 0 : (int)metadata.DurationMs,
        metadata.Warnings.ToList(),
        metadata.ValidationErrors.ToList());

    private static Exception MapRpcException(RpcException exception)
    {
        var detail = SafeDetail(exception.Status.Detail);
        return exception.StatusCode switch
        {
            StatusCode.InvalidArgument => new RiskValidationException(detail, [detail]),
            StatusCode.FailedPrecondition => new RiskInsufficientDataException(detail),
            StatusCode.DeadlineExceeded => new RiskCalculationFailedException("Python risk engine timed out.", "deadline_exceeded"),
            StatusCode.Unavailable => new RiskCalculationFailedException("Python risk engine is unavailable.", "engine_unavailable"),
            StatusCode.Cancelled => new OperationCanceledException("Python risk engine call was cancelled."),
            StatusCode.ResourceExhausted => new RiskCalculationFailedException("Python risk engine resource limit exceeded.", "resource_exhausted"),
            _ => new RiskCalculationFailedException("Python risk calculation failed.", "python_risk_engine_failed"),
        };
    }

    private static string SafeDetail(string? value)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? "Invalid calculation input." : value.Trim();
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }
}
