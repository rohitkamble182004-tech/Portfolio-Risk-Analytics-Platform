using System.Diagnostics;
using Grpc.Core;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.RiskGrpc.V1;

namespace PortfolioRisk.RiskGrpc;

/// <summary>Thin mapping adapter. No business rules, no formula logic, no authorization decisions.</summary>
public sealed class RiskEngineGrpcClient : IRiskEngineClient
{
    private readonly RiskEngineService.RiskEngineServiceClient _client;
    private readonly RiskEngineOptions _options;

    public RiskEngineGrpcClient(
        RiskEngineService.RiskEngineServiceClient client,
        IOptions<RiskEngineOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public async Task<RiskEngineHealthResult> CheckEngineHealthAsync(
        string requestId,
        string correlationId,
        string organizationId,
        CancellationToken cancellationToken = default)
    {
        var request = new EngineHealthRequest
        {
            RequestId = requestId,
            CorrelationId = correlationId,
            OrganizationId = organizationId, // opaque tracing only; never authorization
        };

        var callOptions = new CallOptions(
            headers: CreateMetadata(correlationId, requestId),
            deadline: DateTime.UtcNow.AddSeconds(_options.HealthTimeoutSeconds),
            cancellationToken: cancellationToken);

        var response = await _client.CheckEngineHealthAsync(request, callOptions);
        return new RiskEngineHealthResult(
            IsAvailable: response.NumpyOk && response.PandasOk && response.ScipyOk && response.LegacyAnalyticsAvailable,
            EngineVersion: response.EngineVersion,
            NumpyOk: response.NumpyOk,
            PandasOk: response.PandasOk,
            ScipyOk: response.ScipyOk,
            LegacyAnalyticsAvailable: response.LegacyAnalyticsAvailable,
            Warnings: response.Warnings.ToArray());
    }


    /// <summary>Thin generated-contract passthrough for contract verification; no application risk policy.</summary>
    public async Task<CalculateRiskResponse> CalculateRiskAsync(CalculateRiskRequest request, CancellationToken cancellationToken = default)
    {
        var correlationId = request.Base?.CorrelationId ?? Guid.NewGuid().ToString("N");
        var requestId = request.Base?.RequestId ?? Guid.NewGuid().ToString("N");
        var callOptions = new CallOptions(
            headers: CreateMetadata(correlationId, requestId),
            deadline: DateTime.UtcNow.AddSeconds(_options.DefaultDeadlineSeconds),
            cancellationToken: cancellationToken);
        return await _client.CalculateRiskAsync(request, callOptions);
    }

    public async Task<RunMonteCarloResponse> RunMonteCarloAsync(RunMonteCarloRequest request, CancellationToken cancellationToken = default)
    {
        var correlationId = request.Base?.CorrelationId ?? Guid.NewGuid().ToString("N");
        var requestId = request.Base?.RequestId ?? Guid.NewGuid().ToString("N");
        var callOptions = new CallOptions(
            headers: CreateMetadata(correlationId, requestId),
            deadline: DateTime.UtcNow.AddSeconds(_options.DefaultDeadlineSeconds),
            cancellationToken: cancellationToken);
        return await _client.RunMonteCarloAsync(request, callOptions);
    }

    /// <summary>M4 additive call: advanced traceable risk metrics. No risk math in .NET.</summary>
    public async Task<AdvancedRiskResponse> CalculateAdvancedRiskAsync(AdvancedRiskRequest request, CancellationToken cancellationToken = default)
    {
        var correlationId = string.IsNullOrWhiteSpace(request.CorrelationId) ? Guid.NewGuid().ToString("N") : request.CorrelationId;
        var requestId = string.IsNullOrWhiteSpace(request.RequestId) ? Guid.NewGuid().ToString("N") : request.RequestId;
        var callOptions = new CallOptions(
            headers: CreateMetadata(correlationId, requestId),
            deadline: DateTime.UtcNow.AddSeconds(_options.DefaultDeadlineSeconds),
            cancellationToken: cancellationToken);
        return await _client.CalculateAdvancedRiskAsync(request, callOptions);
    }

    private static Metadata CreateMetadata(string correlationId, string requestId)
    {
        var metadata = new Metadata
        {
            { "x-correlation-id", correlationId },
            { "x-request-id", requestId },
        };
        var activity = Activity.Current;
        if (!string.IsNullOrWhiteSpace(activity?.Id)) metadata.Add("traceparent", activity.Id);
        if (!string.IsNullOrWhiteSpace(activity?.TraceStateString)) metadata.Add("tracestate", activity.TraceStateString);
        return metadata; // no JWT or caller credentials are forwarded
    }
}
