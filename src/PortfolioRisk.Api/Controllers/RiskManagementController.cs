using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/portfolios")]
[Authorize]
public sealed class RiskManagementController(RiskHistoryService riskHistoryService, RiskLimitService riskLimitService) : ControllerBase
{
    [HttpGet("{portfolioId:guid}/risk-history")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> RiskHistory(
        [FromRoute] Guid portfolioId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? method,
        [FromQuery] string? status,
        [FromQuery] string? calculationType,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string sortBy = "createdAtUtc",
        [FromQuery] string sortDirection = "desc",
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = new RiskHistoryQuery(portfolioId, from?.ToUniversalTime(), to?.ToUniversalTime(), method, status, calculationType, page, pageSize, sortBy, sortDirection);
            return Ok(await riskHistoryService.QueryAsync(portfolioId, query, cancellationToken));
        }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("{portfolioId:guid}/risk-history/{riskHistoryId:guid}")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> RiskHistoryDetail([FromRoute] Guid portfolioId, [FromRoute] Guid riskHistoryId, CancellationToken cancellationToken)
    {
        try { return Ok(await riskHistoryService.FindAsync(portfolioId, riskHistoryId, cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("{portfolioId:guid}/risk-limits")]
    [Authorize(Policy = PermissionConstants.RiskLimitsRead)]
    public async Task<IActionResult> ListRiskLimits(
        [FromRoute] Guid portfolioId,
        [FromQuery] bool? enabled,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? scope = null,
        [FromQuery] string? limitType = null,
        [FromQuery] string? metric = null,
        [FromQuery] string? severity = null,
        CancellationToken cancellationToken = default)
    {
        try { return Ok(await riskLimitService.ListAsync(portfolioId, enabled, page, pageSize, scope, limitType, metric, severity, cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("{portfolioId:guid}/risk-limits/{riskLimitId:guid}")] // additive read; required list + CRUD compatible; no output expansion
    [Authorize(Policy = PermissionConstants.RiskLimitsRead)]
    public async Task<IActionResult> RiskLimitDetail([FromRoute] Guid portfolioId, [FromRoute] Guid riskLimitId, CancellationToken cancellationToken)
    {
        try { return Ok(await riskLimitService.FindAsync(portfolioId, riskLimitId, cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpPost("{portfolioId:guid}/risk-limits")]
    [Authorize(Policy = PermissionConstants.RiskLimitsManage)]
    public async Task<IActionResult> CreateRiskLimit([FromRoute] Guid portfolioId, [FromBody] CreateRiskLimitRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var created = await riskLimitService.CreateAsync(portfolioId, request.ToCommand(), RequestContext(), cancellationToken);
            return CreatedAtAction(nameof(RiskLimitDetail), new { portfolioId, riskLimitId = created.RiskLimitId }, created);
        }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpPut("{portfolioId:guid}/risk-limits/{riskLimitId:guid}")]
    [Authorize(Policy = PermissionConstants.RiskLimitsManage)]
    public async Task<IActionResult> UpdateRiskLimit([FromRoute] Guid portfolioId, [FromRoute] Guid riskLimitId, [FromBody] UpdateRiskLimitRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await riskLimitService.UpdateAsync(portfolioId, riskLimitId, request.ToCommand(), RequestContext(), cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpDelete("{portfolioId:guid}/risk-limits/{riskLimitId:guid}")]
    [Authorize(Policy = PermissionConstants.RiskLimitsManage)]
    public async Task<IActionResult> DeleteRiskLimit([FromRoute] Guid portfolioId, [FromRoute] Guid riskLimitId, CancellationToken cancellationToken)
    {
        try { await riskLimitService.DeleteAsync(portfolioId, riskLimitId, RequestContext(), cancellationToken); return NoContent(); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("{portfolioId:guid}/risk-limit-breaches")]
    [Authorize(Policy = PermissionConstants.RiskLimitsRead)]
    public async Task<IActionResult> RiskLimitBreaches(
        [FromRoute] Guid portfolioId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] Guid? riskLimitId = null,
        [FromQuery] string? severity = null,
        [FromQuery] string? limitType = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var (items, totalCount, actualPage, actualPageSize) = await riskLimitService.ListBreachesAsync(portfolioId, page, pageSize, riskLimitId, severity, limitType, from?.ToUniversalTime(), to?.ToUniversalTime(), cancellationToken);
            return Ok(new { items, totalCount, page = actualPage, pageSize = actualPageSize, totalPages = (int)Math.Ceiling(totalCount / (double)actualPageSize) });
        }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    private RiskRequestContext RequestContext() => RiskRequestJson.RequestContext(HttpContext, Request.Headers.UserAgent.ToString());
}

public sealed record CreateRiskLimitRequest(
    string Name,
    string Scope = RiskLimitScopes.Portfolio,
    string LimitType = RiskLimitTypes.VaR,
    string Metric = "",
    decimal Threshold = 0,
    string ComparisonOperator = RiskLimitOperators.GreaterThan,
    string Severity = RiskLimitSeverities.Warning,
    bool Enabled = true,
    DateTimeOffset? EffectiveFromUtc = null,
    DateTimeOffset? EffectiveToUtc = null,
    string? Description = null)
{
    public CreateRiskLimitCommand ToCommand() => new(
        Name,
        Scope,
        LimitType,
        Metric,
        Threshold,
        ComparisonOperator,
        Severity,
        Enabled,
        (EffectiveFromUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
        EffectiveToUtc?.ToUniversalTime(),
        Description);
}

public sealed record UpdateRiskLimitRequest(
    string Name,
    string Scope = RiskLimitScopes.Portfolio,
    string LimitType = RiskLimitTypes.VaR,
    string Metric = "",
    decimal Threshold = 0,
    string ComparisonOperator = RiskLimitOperators.GreaterThan,
    string Severity = RiskLimitSeverities.Warning,
    bool Enabled = true,
    DateTimeOffset? EffectiveFromUtc = null,
    DateTimeOffset? EffectiveToUtc = null,
    string? Description = null)
{
    public UpdateRiskLimitCommand ToCommand() => new(
        Name,
        Scope,
        LimitType,
        Metric,
        Threshold,
        ComparisonOperator,
        Severity,
        Enabled,
        (EffectiveFromUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
        EffectiveToUtc?.ToUniversalTime(),
        Description);
}
