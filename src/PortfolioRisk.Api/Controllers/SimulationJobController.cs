using System.Diagnostics;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.RiskOrchestration;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Authorize]
public sealed class SimulationJobController(SimulationJobService service) : ControllerBase
{
    [HttpPost]
    [Route("api/v{version:apiVersion}/portfolios/{portfolioId:guid}/simulations")]
    [Authorize(Policy = PermissionConstants.SimulationRun)]
    public async Task<IActionResult> Create(
        [FromRoute] Guid portfolioId,
        [FromBody] SimulationRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.CreateAsync(portfolioId, request, idempotencyKey, RequestContext(), cancellationToken);
            return Accepted(result.StatusUrl, result);
        }
        catch (Exception exception)
        {
            return RiskProblemMapping.Map(HttpContext, exception);
        }
    }

    [HttpGet]
    [Route("api/v{version:apiVersion}/simulations/{simulationId:guid}")]
    [Authorize(Policy = PermissionConstants.SimulationRun)]
    public async Task<IActionResult> Result([FromRoute] Guid simulationId, CancellationToken cancellationToken)
    {
        try { return Ok(await service.GetResultAsync(simulationId, cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet]
    [Route("api/v{version:apiVersion}/simulations/{simulationId:guid}/status")]
    [Authorize(Policy = PermissionConstants.SimulationRun)]
    public async Task<IActionResult> Status([FromRoute] Guid simulationId, CancellationToken cancellationToken)
    {
        try { return Ok(await service.GetStatusAsync(simulationId, cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    private SimulationJobRequestContext RequestContext() =>
        new(
            CorrelationIdMiddleware.GetCorrelationId(HttpContext),
            Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier,
            Request.Headers.TraceParent.FirstOrDefault() ?? Activity.Current?.Id,
            Request.Headers.TraceState.FirstOrDefault() ?? Activity.Current?.TraceStateString,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString() is { Length: > 0 } userAgent ? userAgent[..Math.Min(512, userAgent.Length)] : null);
}
