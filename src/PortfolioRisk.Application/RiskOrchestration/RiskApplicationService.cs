using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.RiskOrchestration;

public sealed class RiskApplicationService(
    IRiskCalculationEngine riskEngine,
    IRiskMarketDataProvider marketDataProvider,
    IRiskCalculationRepository riskRepository,
    IPortfolioRepository portfolioRepository,
    IPermissionService permissionService,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    RiskOrchestrationOptions options,
    ICacheService? cacheService = null,
    CachePolicy? cachePolicy = null,
    RiskHistoryService? riskHistoryService = null,
    RiskLimitEvaluationService? riskLimitEvaluationService = null)
{
    private static readonly HashSet<string> SupportedMethods = ["historical", "parametric", "monte_carlo"];
    private readonly RiskOrchestrationOptions _options = options;
    private readonly ICacheService _cacheService = cacheService ?? new NoopCacheService();
    private readonly CachePolicy _cachePolicy = cachePolicy ?? new CachePolicy();
    private readonly RiskHistoryService? _riskHistoryService = riskHistoryService;
    private readonly RiskLimitEvaluationService? _riskLimitEvaluationService = riskLimitEvaluationService;
    private readonly RiskMonitoringMetrics _monitoring = RiskMonitoringMetrics.Shared;

    public RiskMethods ListMethods() =>
        new(
        [
            new RiskMethodInfo("historical", "Historical simulation – uses empirical returns"),
            new RiskMethodInfo("parametric", "Delta-normal with EWMA covariance"),
            new RiskMethodInfo("monte_carlo", "Monte Carlo simulation"),
        ]);

    public SimulationDefaults SimulationDefaults() =>
        new(_options.DefaultSimulations, _options.MaxSimulations, _options.DefaultTimeHorizon, _options.DefaultConfidenceLevel);

    public async Task<RiskMetrics> RunRiskMetricsAsync(RiskRequest request, RiskRequestContext context, CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.RiskCalculate, cancellationToken);
        var requestId = Guid.NewGuid();
        var correlationId = SafeCorrelation(context.CorrelationId);
        var traceId = Truncate(context.TraceId, 128) ?? requestId.ToString("N");
        var started = Stopwatch.GetTimestamp();
        var calculationType = "risk_metrics";
        var method = request.Method ?? string.Empty;
        var holdingsSnapshot = HoldingsSnapshot(request.Tickers ?? [], request.Weights ?? []);
        var inputSnapshotJson = SafeSerialize(request);
        var inputSnapshotHash = Sha256(inputSnapshotJson);
        var calculation = RiskCalculation.Create(
            organizationId,
            request.PortfolioId,
            requestId,
            correlationId,
            traceId,
            calculationType,
            string.IsNullOrWhiteSpace(method) ? "unknown" : method,
            "legacy-python-1",
            inputSnapshotJson,
            inputSnapshotHash,
            SafeSerialize(holdingsSnapshot),
            marketDataSource: "not_loaded",
            marketDataAsOfReference: "not_loaded",
            marketDataIsSynthetic: false,
            confidenceLevel: request.ConfidenceLevel,
            timeHorizon: request.TimeHorizon,
            lookbackDays: request.LookbackDays,
            portfolioValue: request.PortfolioValue,
            riskFreeRate: request.RiskFreeRate,
            minimumAcceptableReturn: request.MinimumAcceptableReturn,
            randomSeed: null,
            initiatingUserId: actorUserId,
            createdAtUtc: DateTimeOffset.UtcNow);

        riskRepository.Add(calculation);
        AddAudit(RiskAuditActions.RiskCalculationRequested, calculation, organizationId, actorUserId, correlationId, traceId, context, safePayloadJson: "{}");
        await riskRepository.SaveChangesAsync(cancellationToken);

        try
        {
            ValidateRiskRequest(request);
            await VerifyPortfolioOwnershipAsync(request.PortfolioId, organizationId, cancellationToken);

            var marketData = await marketDataProvider.GetPriceHistoryAsync(request.Tickers!, request.LookbackDays, cancellationToken);
            calculation.SetMarketDataProvenance(marketData.Source, marketData.AsOfReference, marketData.IsSynthetic);
            if (marketData.PriceSeries.Count == 0) throw new RiskInsufficientDataException($"Risk not computed: needs {request.LookbackDays} days of price history (have 0).");
            RejectSyntheticMarketData(marketData);

            var holdings = BuildHoldings(request.Tickers!, request.Weights!);
            var engineRequest = new RiskCalculationEngineRequest(
                BuildBase(requestId, correlationId, organizationId, request.PortfolioId, request.PortfolioValue, request.LookbackDays, request.RiskFreeRate, request.MinimumAcceptableReturn, marketData, inputSnapshotHash),
                holdings,
                marketData.PriceSeries,
                (double)request.ConfidenceLevel,
                request.TimeHorizon,
                method);

            RiskCalculationEngineResponse response;
            var cacheRisk = _cachePolicy.Enabled && _cachePolicy.RiskCacheEnabled;
            if (cacheRisk)
            {
                var factoryEntered = false;
                var factoryFailed = false;
                try
                {
                    var cacheKey = CacheKeyBuilder.RiskKey(organizationId, request.PortfolioId, BuildRiskCacheKeyInput(
                        organizationId, request, marketData, SafeSerialize(holdingsSnapshot), _cachePolicy.EngineVersion));
                    response = await _cacheService.GetOrCreateAsync<RiskCalculationEngineResponse>(
                        cacheKey,
                        TimeSpan.FromSeconds(Math.Max(1, _cachePolicy.RiskCacheTtlSeconds)),
                        async cancellationToken =>
                        {
                            factoryEntered = true;
                            try { return await riskEngine.CalculateRiskAsync(engineRequest, cancellationToken); }
                            catch { factoryFailed = true; throw; }
                        },
                        cancellationToken)
                        ?? await riskEngine.CalculateRiskAsync(engineRequest, cancellationToken);
                }
                catch (Exception exception) when (IsCacheInfrastructureFailure(exception) && !(factoryEntered && factoryFailed))
                {
                    // Cache failure/serialization/lock/key construction is acceleration-only; calculate correctly without cache.
                    response = await riskEngine.CalculateRiskAsync(engineRequest, cancellationToken);
                }
            }
            else
            {
                response = await riskEngine.CalculateRiskAsync(engineRequest, cancellationToken);
            }
            var output = MapRiskResponse(response, request);
            var resultJson = SafeSerialize(output);
            var warnings = response.Metadata.Warnings.ToList();
            var validationErrors = response.Metadata.ValidationErrors.ToList();
            var durationMs = response.Metadata.DurationMs > 0 ? response.Metadata.DurationMs : ElapsedMilliseconds(started);

            calculation.MarkCompleted(
                response.Metadata.EngineVersion,
                response.Metadata.CalculationVersion,
                resultJson,
                warnings,
                validationErrors,
                durationMs,
                response.Metadata.SimulationModel,
                DateTimeOffset.UtcNow,
                holdingsWeightsSnapshotJson: SafeSerialize(holdingsSnapshot),
                marketDataAsOfReference: marketData.AsOfReference,
                marketDataSource: marketData.Source,
                marketDataIsSynthetic: marketData.IsSynthetic);
            // SHA-256 covers the original request snapshot; market-data provenance is stored separately.
            AddAudit(RiskAuditActions.RiskCalculationCompleted, calculation, organizationId, actorUserId, correlationId, traceId, context, SafePayload("method", method));
            await riskRepository.SaveChangesAsync(cancellationToken);
            _monitoring.RiskCalculation(calculationType, "completed", method, string.Empty, durationMs);
            await TryEvaluateAfterCompletionAsync(calculation, context, resultSnapshotJson: null, simulationResult: null, cancellationToken); // risk-history + limit evaluation cannot block output
            return output;
        }
        catch (Exception exception)
        {
            _monitoring.RiskCalculation(calculationType, "failed", method, FailureCode(exception), ElapsedMilliseconds(started));
            await FailCalculationAsync(calculation, RiskAuditActions.RiskCalculationFailed, organizationId, actorUserId, correlationId, traceId, context, exception, started);
            throw;
        }
    }

    public async Task<SimulationResult> RunSimulationAsync(SimulationRequest request, RiskRequestContext context, CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.SimulationRun, cancellationToken);
        var requestId = Guid.NewGuid();
        var correlationId = SafeCorrelation(context.CorrelationId);
        var traceId = Truncate(context.TraceId, 128) ?? requestId.ToString("N");
        var started = Stopwatch.GetTimestamp();
        var calculationType = "simulation";
        var holdingsSnapshot = HoldingsSnapshot(request.Tickers ?? [], request.Weights ?? []);
        var inputSnapshotJson = SafeSerialize(request);
        var inputSnapshotHash = Sha256(inputSnapshotJson);
        var calculation = RiskCalculation.Create(
            organizationId,
            request.PortfolioId,
            requestId,
            correlationId,
            traceId,
            calculationType,
            "monte_carlo",
            "legacy-python-1",
            inputSnapshotJson,
            inputSnapshotHash,
            SafeSerialize(holdingsSnapshot),
            marketDataSource: "not_loaded",
            marketDataAsOfReference: "not_loaded",
            marketDataIsSynthetic: false,
            confidenceLevel: request.ConfidenceLevel,
            timeHorizon: request.TimeHorizon,
            lookbackDays: request.LookbackDays,
            portfolioValue: request.PortfolioValue,
            riskFreeRate: request.RiskFreeRate,
            minimumAcceptableReturn: request.MinimumAcceptableReturn,
            randomSeed: request.RandomSeed,
            initiatingUserId: actorUserId,
            createdAtUtc: DateTimeOffset.UtcNow,
            simulationModel: "CORRELATED_ARITHMETIC_NORMAL_V1");

        riskRepository.Add(calculation);
        AddAudit(RiskAuditActions.SimulationRequested, calculation, organizationId, actorUserId, correlationId, traceId, context, SafePayload("randomSeedPolicy", request.RandomSeed.HasValue ? "explicit" : "generate_and_record"));
        await riskRepository.SaveChangesAsync(cancellationToken);

        try
        {
            ValidateSimulationRequest(request);
            ValidateSimulationMax(request);
            await VerifyPortfolioOwnershipAsync(request.PortfolioId, organizationId, cancellationToken);

            var marketData = await marketDataProvider.GetPriceHistoryAsync(request.Tickers!, request.LookbackDays, cancellationToken);
            calculation.SetMarketDataProvenance(marketData.Source, marketData.AsOfReference, marketData.IsSynthetic);
            if (marketData.PriceSeries.Count == 0) throw new RiskInsufficientDataException($"Risk not computed: needs {request.LookbackDays} days of price history (have 0).");
            RejectSyntheticMarketData(marketData);

            var holdings = BuildHoldings(request.Tickers!, request.Weights!);
            var engineRequest = new SimulationEngineRequest(
                BuildBase(requestId, correlationId, organizationId, request.PortfolioId, request.PortfolioValue, request.LookbackDays, request.RiskFreeRate, request.MinimumAcceptableReturn, marketData, inputSnapshotHash),
                holdings,
                marketData.PriceSeries,
                request.NumSimulations,
                request.TimeHorizon,
                request.RandomSeed,
                (double)request.ConfidenceLevel);

            SimulationEngineResponse response;
            var cacheSimulation = _cachePolicy.Enabled
                && _cachePolicy.SimulationCacheEnabled
                && (!request.RandomSeed.HasValue || _cachePolicy.CacheSeededSimulation);
            if (cacheSimulation)
            {
                var factoryEntered = false;
                var factoryFailed = false;
                try
                {
                    var cacheKey = CacheKeyBuilder.SimulationKey(organizationId, request.PortfolioId, BuildSimulationCacheKeyInput(
                        organizationId, request, marketData, SafeSerialize(holdingsSnapshot), _cachePolicy.EngineVersion));
                    response = await _cacheService.GetOrCreateAsync<SimulationEngineResponse>(
                        cacheKey,
                        TimeSpan.FromSeconds(Math.Max(1, _cachePolicy.SimulationCacheTtlSeconds)),
                        async cancellationToken =>
                        {
                            factoryEntered = true;
                            try { return await riskEngine.RunMonteCarloAsync(engineRequest, cancellationToken); }
                            catch { factoryFailed = true; throw; }
                        },
                        cancellationToken)
                        ?? await riskEngine.RunMonteCarloAsync(engineRequest, cancellationToken);
                }
                catch (Exception exception) when (IsCacheInfrastructureFailure(exception) && !(factoryEntered && factoryFailed))
                {
                    response = await riskEngine.RunMonteCarloAsync(engineRequest, cancellationToken);
                }
            }
            else
            {
                response = await riskEngine.RunMonteCarloAsync(engineRequest, cancellationToken);
            }
            var output = new SimulationResult(
                response.NumSimulations,
                response.TimeHorizon,
                response.InitialValue,
                response.FinalValues,
                response.VarDollar,
                response.CvarDollar,
                response.ProbabilityOfLoss,
                response.ExpectedFinalValue,
                response.SampledPaths);
            var resultJson = SafeSerialize(output);
            var warnings = response.Metadata.Warnings.ToList();
            var validationErrors = response.Metadata.ValidationErrors.ToList();
            var durationMs = response.Metadata.DurationMs > 0 ? response.Metadata.DurationMs : ElapsedMilliseconds(started);

            calculation.MarkCompleted(
                response.Metadata.EngineVersion,
                response.Metadata.CalculationVersion,
                resultJson,
                warnings,
                validationErrors,
                durationMs,
                response.Metadata.SimulationModel,
                DateTimeOffset.UtcNow,
                randomSeed: response.ActualRandomSeed,
                holdingsWeightsSnapshotJson: SafeSerialize(holdingsSnapshot),
                marketDataAsOfReference: marketData.AsOfReference,
                marketDataSource: marketData.Source,
                marketDataIsSynthetic: marketData.IsSynthetic);

            var simulationResult = PortfolioRisk.Domain.SimulationResult.Create(
                calculation.Id,
                organizationId,
                response.NumSimulations,
                response.TimeHorizon,
                (decimal)response.InitialValue,
                SafeSerialize(response.FinalValues),
                (decimal)response.VarDollar,
                (decimal)response.CvarDollar,
                (decimal)response.ProbabilityOfLoss,
                (decimal)response.ExpectedFinalValue,
                SafeSerialize(response.SampledPaths),
                response.ActualRandomSeed,
                DateTimeOffset.UtcNow);
            riskRepository.AddSimulationResult(simulationResult);
            AddAudit(RiskAuditActions.SimulationCompleted, calculation, organizationId, actorUserId, correlationId, traceId, context, SafePayload("actualRandomSeed", response.ActualRandomSeed.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            await riskRepository.SaveChangesAsync(cancellationToken);
            _monitoring.Simulation("simulation", "completed", "monte_carlo", string.Empty, durationMs);
            await TryEvaluateAfterCompletionAsync(calculation, context, resultSnapshotJson: resultJson, simulationResult: simulationResult, cancellationToken); // risk-history + `RiskLimitBreachedEvent` cannot block output
            return output;
        }
        catch (Exception exception)
        {
            _monitoring.Simulation("simulation", "failed", "monte_carlo", FailureCode(exception), ElapsedMilliseconds(started));
            await FailCalculationAsync(calculation, RiskAuditActions.SimulationFailed, organizationId, actorUserId, correlationId, traceId, context, exception, started);
            throw;
        }
    }

    private async Task TryEvaluateAfterCompletionAsync(
        RiskCalculation calculation,
        RiskRequestContext context,
        string? resultSnapshotJson,
        PortfolioRisk.Domain.SimulationResult? simulationResult,
        CancellationToken cancellationToken)
    {
        try
        {
            if (_riskHistoryService is null) return;
            var history = simulationResult is not null && resultSnapshotJson is not null
                ? await _riskHistoryService.RecordSimulationResultAsync(calculation, simulationResult, resultSnapshotJson, context, cancellationToken)
                : await _riskHistoryService.RecordRiskCalculationAsync(calculation, context, cancellationToken);
            if (history is null || _riskLimitEvaluationService is null) return;
            await _riskLimitEvaluationService.EvaluateAsync(
                history,
                calculation,
                context.TraceContext,
                context.TraceParent,
                context.TraceState,
                cancellationToken);
        }
        catch (Exception exception)
        {
            // Risk history + risk-limit evaluation cannot block calculation output. Failure is counted + safe logged + audited inside evaluation when possible.
            _monitoring.RiskLimitEvaluation(calculation.CalculationType, "failed", failureCode: "risk_history_or_limit_failed", reason: exception.GetType().Name);
            Console.Error.WriteLine($"RiskHistoryOrLimitEvaluationFailed ExceptionType={exception.GetType().Name}"); // no raw error, payload, secret, tenant, key
        }
    }

    private async Task FailCalculationAsync(
        RiskCalculation calculation,
        string action,
        Guid organizationId,
        Guid actorUserId,
        string correlationId,
        string traceId,
        RiskRequestContext context,
        Exception exception,
        long started)
    {
        var failureCode = FailureCode(exception);
        var validationErrors = exception is RiskValidationException validation ? validation.ValidationErrors.ToList() : [];
        var safeMessage = SafeErrorMessage(exception);
        try
        {
            calculation.MarkFailed(failureCode, safeMessage, validationErrors, warnings: [], durationMs: ElapsedMilliseconds(started), completedAtUtc: DateTimeOffset.UtcNow);
            AddAudit(action, calculation, organizationId, actorUserId, correlationId, traceId, context, SafePayload("failureCode", failureCode));
            await riskRepository.SaveChangesAsync(CancellationToken.None);
        }
        catch
        {
            // Preserve the original safe application error; audit/persistence failure does not leak provider details.
        }
    }

    private static bool IsCacheInfrastructureFailure(Exception exception) =>
        exception is not RiskValidationException
            and not RiskInsufficientDataException
            and not RiskNotFoundException
            and not RiskForbiddenException
            and not RiskCalculationFailedException
            and not OperationCanceledException;

    private static RiskCacheKeyInput BuildRiskCacheKeyInput(
        Guid organizationId,
        RiskRequest request,
        RiskMarketDataSnapshot marketData,
        string holdingsWeightsSnapshot,
        string engineVersion)
    {
        var marketDataContentHash = CacheKeyBuilder.Sha256Canonical(marketData.PriceSeries);
        return new RiskCacheKeyInput(
            organizationId,
            request.PortfolioId,
            request.Tickers ?? [],
            request.Weights ?? [],
            request.PortfolioValue,
            request.LookbackDays,
            request.Method ?? "historical",
            request.ConfidenceLevel,
            request.TimeHorizon,
            request.RiskFreeRate,
            request.MinimumAcceptableReturn,
            marketData.Source,
            marketData.AsOfReference,
            marketData.IsSynthetic,
            marketDataContentHash,
            MarketDataVersion(marketData, marketDataContentHash),
            CacheKeyBuilder.CalculationVersion,
            engineVersion,
            holdingsWeightsSnapshot,
            CacheKeyBuilder.Currency);
    }

    private static SimulationCacheKeyInput BuildSimulationCacheKeyInput(
        Guid organizationId,
        SimulationRequest request,
        RiskMarketDataSnapshot marketData,
        string holdingsWeightsSnapshot,
        string engineVersion)
    {
        var marketDataContentHash = CacheKeyBuilder.Sha256Canonical(marketData.PriceSeries);
        return new SimulationCacheKeyInput(
            organizationId,
            request.PortfolioId,
            request.Tickers ?? [],
            request.Weights ?? [],
            request.PortfolioValue,
            request.LookbackDays,
            Method: "monte_carlo",
            MarketDataSource: marketData.Source,
            MarketDataAsOfReference: marketData.AsOfReference,
            MarketDataIsSynthetic: marketData.IsSynthetic,
            MarketDataContentHash: marketDataContentHash,
            MarketDataVersion: MarketDataVersion(marketData, marketDataContentHash),
            ConfidenceLevel: request.ConfidenceLevel,
            TimeHorizon: request.TimeHorizon,
            RiskFreeRate: request.RiskFreeRate,
            MinimumAcceptableReturn: request.MinimumAcceptableReturn,
            HoldingsWeightsSnapshot: holdingsWeightsSnapshot,
            Currency: CacheKeyBuilder.Currency,
            NumSimulations: request.NumSimulations,
            SimulationModel: CacheKeyBuilder.SimulationModel,
            RandomSeedPolicy: request.RandomSeed.HasValue ? "explicit" : "generate_and_record",
            RandomSeed: request.RandomSeed,
            CalculationVersion: CacheKeyBuilder.CalculationVersion,
            EngineVersion: engineVersion);
    }

    private static string MarketDataVersion(RiskMarketDataSnapshot marketData, string marketDataContentHash) =>
        marketData.AsOfReference + ":" + marketDataContentHash;

    private static void RejectSyntheticMarketData(RiskMarketDataSnapshot marketData)
    {
        if (marketData.IsSynthetic)
        {
            throw new RiskCalculationFailedException(
                "Synthetic market data cannot be used for approved risk calculations.",
                "synthetic_market_data_blocked");
        }
    }

    private static RiskMetrics MapRiskResponse(RiskCalculationEngineResponse response, RiskRequest request) =>
        new(
            new VaRResult(response.VarPct, response.VarDollar, request.ConfidenceLevel, request.TimeHorizon, request.Method ?? "historical"),
            new CVaRResult(response.CvarPct, response.CvarDollar, request.ConfidenceLevel, request.TimeHorizon),
            response.SharpeRatio,
            response.SortinoRatio,
            response.MaxDrawdown,
            response.AnnualizedReturn,
            response.AnnualizedVolatility,
            Beta: null,
            response.CorrelationMatrix,
            response.Tickers);

    private static RiskEngineInput BuildBase(
        Guid requestId,
        string correlationId,
        Guid organizationId,
        Guid? portfolioId,
        decimal portfolioValue,
        int lookbackDays,
        decimal riskFreeRate,
        decimal minimumAcceptableReturn,
        RiskMarketDataSnapshot marketData,
        string inputSnapshotHash) =>
        new(
            requestId.ToString(),
            correlationId,
            organizationId.ToString(),
            (portfolioId ?? requestId).ToString(),
            CalculationVersion: "legacy-python-1",
            InputSnapshotHash: inputSnapshotHash,
            Currency: "USD",
            PortfolioValue: (double)portfolioValue,
            LookbackDays: lookbackDays,
            RiskFreeRate: (double)riskFreeRate,
            MinimumAcceptableReturn: (double)minimumAcceptableReturn,
            MarketDataSource: marketData.Source,
            MarketDataAsOfReference: marketData.AsOfReference,
            MarketDataIsSynthetic: marketData.IsSynthetic);

    private static List<RiskHoldingInput> BuildHoldings(List<string> tickers, List<decimal> weights) =>
        tickers.Zip(weights, (ticker, weight) => new RiskHoldingInput(ticker, (double)weight, Quantity: 1d, CurrentPrice: 1d)).ToList();

    private static List<object> HoldingsSnapshot(List<string> tickers, List<decimal> weights)
    {
        var result = new List<object>();
        var count = Math.Min(tickers.Count, weights.Count);
        for (var i = 0; i < count; i++)
        {
            result.Add(new { ticker = tickers[i], weight = weights[i], quantity = 1m, currentPrice = 1m });
        }
        return result;
    }

    private static void ValidateRiskRequest(RiskRequest request)
    {
        ValidateCommon(request.Tickers, request.Weights, request.PortfolioValue, request.ConfidenceLevel, request.TimeHorizon, request.LookbackDays);
        if (request.TimeHorizon > 252) throw new RiskValidationException("time_horizon must be less than or equal to 252.");
        if (!SupportedMethods.Contains(request.Method ?? string.Empty)) throw new RiskValidationException("Unsupported risk method.", ["Unsupported risk method."]);
    }

    private static void ValidateSimulationRequest(SimulationRequest request)
    {
        ValidateCommon(request.Tickers, request.Weights, request.PortfolioValue, request.ConfidenceLevel, request.TimeHorizon, request.LookbackDays);
        if (request.TimeHorizon > 1260) throw new RiskValidationException("time_horizon must be less than or equal to 1260.");
        if (request.NumSimulations < 100) throw new RiskValidationException("num_simulations must be at least 100.", ["num_simulations must be at least 100."]);
        if (request.RandomSeed is < 0) throw new RiskValidationException("random_seed must be non-negative.", ["random_seed must be non-negative."]);
    }

    private void ValidateSimulationMax(SimulationRequest request)
    {
        if (request.NumSimulations > _options.MaxSimulations) throw new RiskValidationException($"num_simulations exceeds maximum of {_options.MaxSimulations}", [$"num_simulations exceeds maximum of {_options.MaxSimulations}"]);
    }

    private static void ValidateCommon(List<string>? tickers, List<decimal>? weights, decimal portfolioValue, decimal confidenceLevel, int timeHorizon, int lookbackDays)
    {
        if (tickers is null || tickers.Count < 1 || tickers.Count > 50) throw new RiskValidationException("tickers must contain between 1 and 50 items.");
        if (weights is null || weights.Count < 1 || weights.Count > 50) throw new RiskValidationException("weights must contain between 1 and 50 items.");
        if (tickers.Count != weights.Count) throw new RiskValidationException("tickers and weights must have the same length");
        if (tickers.Any(string.IsNullOrWhiteSpace)) throw new RiskValidationException("tickers cannot contain empty values.");
        var normalized = tickers.Select(t => t.Trim().ToUpperInvariant()).ToList();
        if (normalized.Distinct(StringComparer.Ordinal).Count() != normalized.Count) throw new RiskValidationException("tickers must contain unique tickers.");
        // System.Decimal cannot contain NaN/Infinity; transport rejects non-finite JSON numbers. Check sign/range here.
        if (portfolioValue <= 0m) throw new RiskValidationException("portfolio_value must be finite and greater than zero.");
        if (confidenceLevel < 0.90m || confidenceLevel >= 1m) throw new RiskValidationException("confidence_level must satisfy 0.90 <= confidence_level < 1.0.");
        if (timeHorizon < 1) throw new RiskValidationException("time_horizon must be at least 1.");
        if (lookbackDays < 30 || lookbackDays > 1260) throw new RiskValidationException("lookback_days must satisfy 30 <= lookback_days <= 1260.");
    }

    private async Task VerifyPortfolioOwnershipAsync(Guid? portfolioId, Guid organizationId, CancellationToken cancellationToken)
    {
        if (portfolioId is not { } id) return;
        if (id == Guid.Empty) throw new RiskValidationException("portfolioId cannot be empty.");
        var portfolio = await portfolioRepository.FindAsync(id, organizationId, cancellationToken);
        if (portfolio is null) throw new RiskNotFoundException();
        if (portfolio.OrganizationId != organizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");
    }

    private async Task<(Guid OrganizationId, Guid ActorUserId)> RequirePermissionAsync(string permission, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new RiskForbiddenException("Authentication is required.", "unauthenticated");
        if (currentUser.UserId is not { } actorUserId || actorUserId == Guid.Empty) throw new RiskForbiddenException("Verified user identity is required.", "missing_user");
        if (tenantContext.OrganizationId is not { } organizationId || organizationId == Guid.Empty) throw new RiskForbiddenException("Verified organization identity is required.", "missing_tenant");
        if (!await permissionService.HasPermissionAsync(actorUserId, organizationId, permission, cancellationToken)) throw new RiskForbiddenException(errorCode: "permission_denied");
        return (organizationId, actorUserId);
    }

    private void AddAudit(
        string action,
        RiskCalculation calculation,
        Guid organizationId,
        Guid actorUserId,
        string correlationId,
        string traceId,
        RiskRequestContext context,
        string safePayloadJson)
    {
        riskRepository.AddAudit(new AuditEvent(
            action,
            nameof(RiskCalculation),
            calculation.Id.ToString(),
            organizationId,
            actorUserId,
            CorrelationId: correlationId,
            TraceId: traceId,
            IpAddress: Truncate(context.IpAddress, 64),
            UserAgent: Truncate(context.UserAgent, 512),
            PayloadJson: safePayloadJson,
            OccurredAtUtc: DateTimeOffset.UtcNow));
    }

    private static string SafePayload(string key, string value) => SafeSerialize(new Dictionary<string, string> { [key] = value });

    private static readonly JsonSerializerOptions CamelCaseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
    };

    private static string SafeSerialize<T>(T value)
    {
        try { return JsonSerializer.Serialize(value, CamelCaseJson); }
        catch { return "{}"; }
    }

    private static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string SafeCorrelation(string? value) => Truncate(value, 128) ?? Guid.NewGuid().ToString("N");

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    private static int ElapsedMilliseconds(long started) => (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private static string FailureCode(Exception exception) => exception switch
    {
        RiskValidationException => "validation_error",
        RiskInsufficientDataException => "insufficient_data",
        RiskNotFoundException => "not_found",
        RiskForbiddenException forbidden => forbidden.ErrorCode,
        RiskCalculationFailedException failed => failed.ErrorCode,
        OperationCanceledException => "cancelled",
        _ => "calculation_failed",
    };

    private static string SafeErrorMessage(Exception exception) => exception switch
    {
        RiskValidationException validation => SafeErrorText(validation.Message, "Validation error."),
        RiskInsufficientDataException insufficient => SafeErrorText(insufficient.Message, "Insufficient data."),
        RiskNotFoundException notFound => SafeErrorText(notFound.Message, "Portfolio not found."),
        RiskForbiddenException forbidden => SafeErrorText(forbidden.Message, "Forbidden."),
        RiskCalculationFailedException failed => SafeErrorText(failed.Message, "Risk calculation failed."),
        OperationCanceledException => "Calculation was cancelled.",
        _ => "Risk calculation failed.",
    };

    private static string SafeErrorText(string? message, string fallback)
    {
        if (string.IsNullOrWhiteSpace(message)) return fallback;
        var trimmed = message.Trim();
        if (ContainsSensitiveMarker(trimmed)) return fallback;
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }

    private static bool ContainsSensitiveMarker(string value)
    {
        string[] markers = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "apikey", "api_key"];
        return markers.Any(marker => value.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
