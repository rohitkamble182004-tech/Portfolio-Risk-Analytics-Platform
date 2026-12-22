using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Infrastructure.AI;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/ai")]
[Authorize]
public sealed class AiController(IAiAskService aiAskService, IReportGenerationService reportService, ICurrentUser currentUser) : ControllerBase
{
    public sealed record AskRequest(string Question, Guid PortfolioId, string? DataScope);
    public sealed record ReportRequestDto(Guid PortfolioId, string? DataScope, string? Format);

    [HttpPost("ask")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> Ask([FromBody] AskRequest request, CancellationToken cancellationToken)
    {
        try
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null || currentUser.OrganizationId is null)
                return ProblemResults.Problem(HttpContext, StatusCodes.Status401Unauthorized, "unauthorized", "Unauthorized", "Authenticated user context is missing.");

            var result = await aiAskService.AskAsync(
                currentUser.UserId.Value.ToString(),
                currentUser.OrganizationId.Value.ToString(),
                new AiAskRequest(request.Question, request.PortfolioId, request.DataScope ?? "real"),
                cancellationToken);

            var toolResults = (result.ToolResults is { Count: > 0 }
                    ? result.ToolResults
                    : new[] { new AgentToolResult(result.ToolName, result.ToolResultJson) })
                .Select(t => new { name = t.Name, output = System.Text.Json.JsonSerializer.Deserialize<object>(t.Json) })
                .ToArray();

            return Ok(new
            {
                agent = result.AgentName,
                answer = result.Answer,
                provider = result.Provider,
                model = result.Model,
                toolResultsUsed = toolResults,
                dataSourceDisclosure = new
                {
                    riskEngine = "Python risk engine (authoritative, stored output)",
                    marketData = "Recorded per calculation (yfinance beta fallback until Finnhub verified/licensed); delayed/EOD, not live",
                    news = "Configurable provider; unavailable when not configured",
                    fundamentals = "Not connected (unavailable)",
                    aiGrounded = true
                },
                fallbackUsed = result.FallbackUsed,
                fallbackReason = result.FallbackReason
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status403Forbidden, "forbidden", "Forbidden", ex.Message);
        }
        catch (KeyNotFoundException ex)
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status404NotFound, "not_found", "Not found", ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("FreeTier", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("quota", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status400BadRequest, "ai_guard_blocked", "AI request blocked", ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("grounding", StringComparison.OrdinalIgnoreCase))
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status502BadGateway, "ai_grounding_violation", "AI response rejected", ex.Message);
        }
        catch (Exception)
        {
            // AI failure must not block portfolio/risk features; return explicit failure.
            return ProblemResults.Problem(HttpContext, StatusCodes.Status502BadGateway, "ai_provider_failure", "AI request failed", "The AI provider could not complete the request. Portfolio and risk features remain available.");
        }
    }

    [HttpPost("report")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> Report([FromBody] ReportRequestDto request, CancellationToken cancellationToken)
    {
        try
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null || currentUser.OrganizationId is null)
                return ProblemResults.Problem(HttpContext, StatusCodes.Status401Unauthorized, "unauthorized", "Unauthorized", "Authenticated user context is missing.");

            var result = await reportService.GenerateAsync(
                currentUser.UserId.Value.ToString(),
                currentUser.OrganizationId.Value.ToString(),
                new PortfolioRisk.Infrastructure.AI.ReportRequest(request.PortfolioId, request.DataScope ?? "real", request.Format ?? "md"),
                cancellationToken);

            return File(result.Bytes, result.ContentType, result.FileName);
        }
        catch (UnauthorizedAccessException ex)
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status403Forbidden, "forbidden", "Forbidden", ex.Message);
        }
        catch (KeyNotFoundException ex)
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status404NotFound, "not_found", "Not found", ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("FreeTier", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("quota", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status400BadRequest, "ai_guard_blocked", "AI request blocked", ex.Message);
        }
        catch (Exception)
        {
            return ProblemResults.Problem(HttpContext, StatusCodes.Status502BadGateway, "report_failure", "Report generation failed", "The risk report could not be generated. Portfolio and risk features remain available.");
        }
    }
}
