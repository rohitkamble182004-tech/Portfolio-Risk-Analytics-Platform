using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/portfolios")]
[Authorize]
public sealed class PortfolioController(PortfolioApplicationService service) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.ListAsync(cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPost]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> Create([FromBody] PortfolioCreateRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.CreateAsync(
                new PortfolioCreateCommand(request.Name, request.Description, request.Currency ?? "USD", request.Benchmark),
                RequestContext(),
                cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.GetAsync(id, cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> Replace(Guid id, [FromBody] PortfolioReplaceRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var holdings = (request.Holdings ?? [])
                .Select(h => new PortfolioHoldingInput(h.Ticker, h.Quantity, h.AvgCost, h.AssetClass ?? "equity"))
                .ToList();
            return Ok(await service.ReplaceAsync(id, new PortfolioReplaceCommand(request.Name, holdings, request.Value), RequestContext(), cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPatch("{id:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> Patch(Guid id, [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        try
        {
            var nameProvided = TryGetProperty(body, "name", out var nameElement);
            string? name = null;
            if (nameProvided)
            {
                if (nameElement.ValueKind == JsonValueKind.Null) return ProblemResponse(422, "name_cannot_be_null", "Validation error", "Name cannot be null.");
                if (nameElement.ValueKind != JsonValueKind.String) return ProblemResponse(422, "invalid_name", "Validation error", "Name must be a string.");
                name = nameElement.GetString();
            }

            var descriptionProvided = TryGetProperty(body, "description", out var descriptionElement);
            var description = descriptionProvided ? JsonStringOrNull(descriptionElement, "Description") : null;
            var currencyProvided = TryGetProperty(body, "currency", out var currencyElement);
            var currency = currencyProvided ? JsonStringOrNull(currencyElement, "Currency") : null;
            var benchmarkProvided = TryGetProperty(body, "benchmark", out var benchmarkElement);
            var benchmark = benchmarkProvided ? JsonStringOrNull(benchmarkElement, "Benchmark") : null;

            var result = await service.PatchAsync(
                id,
                new PortfolioPatchCommand(
                    name,
                    descriptionProvided,
                    description,
                    currencyProvided,
                    currency,
                    benchmarkProvided,
                    benchmark),
                RequestContext(),
                cancellationToken);
            return Ok(result);
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioDelete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await service.DeleteAsync(id, RequestContext(), cancellationToken);
            return NoContent();
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPost("{id:guid}/holdings")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> AddHolding(Guid id, [FromBody] HoldingAddRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.AddHoldingAsync(
                id,
                new HoldingAddCommand(request.Ticker, request.Quantity, request.AvgCost, request.AssetClass ?? "equity"),
                RequestContext(),
                cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPatch("{id:guid}/holdings/{holdingId:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> PatchHolding(Guid id, Guid holdingId, [FromBody] HoldingPatchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.PatchHoldingAsync(
                id,
                holdingId,
                new HoldingPatchCommand(request.Quantity, request.AvgCost, request.AssetClass),
                RequestContext(),
                cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpDelete("{id:guid}/holdings/{holdingId:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> RemoveHolding(Guid id, Guid holdingId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.RemoveHoldingAsync(id, holdingId, RequestContext(), cancellationToken));
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpPost("{id:guid}/refresh")]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> Refresh(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await service.RefreshAsync(id, RequestContext(), cancellationToken);
            return Ok();
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    [HttpGet("{id:guid}/export")]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> Export(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var export = await service.ExportCsvAsync(id, RequestContext(), cancellationToken);
            var bytes = Encoding.UTF8.GetBytes(export.Content);
            Response.Headers.ContentDisposition = export.ContentDisposition;
            return File(bytes, export.ContentType, export.FileName);
        }
        catch (Exception exception)
        {
            return Map(exception);
        }
    }

    private PortfolioRequestContext RequestContext() =>
        new(
            CorrelationIdMiddleware.GetCorrelationId(HttpContext),
            Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString() is { Length: > 0 } userAgent ? userAgent[..Math.Min(512, userAgent.Length)] : null);

    private IActionResult Map(Exception exception)
    {
        switch (exception)
        {
            case PortfolioValidationException validation:
                return ProblemResponse(422, validation.ErrorCode, "Validation error", Safe(validation.Message));
            case PortfolioNotFoundException notFound:
                return ProblemResponse(StatusCodes.Status404NotFound, notFound.ErrorCode, "Not found", Safe(notFound.Message));
            case PortfolioConflictException conflict:
                return ProblemResponse(StatusCodes.Status409Conflict, conflict.ErrorCode, "Conflict", Safe(conflict.Message));
            case PortfolioForbiddenException forbidden:
                return ProblemResponse(StatusCodes.Status403Forbidden, forbidden.ErrorCode, "Forbidden", Safe(forbidden.Message));
            case PortfolioNotImplementedException notImplemented:
                return ProblemResponse(StatusCodes.Status501NotImplemented, notImplemented.ErrorCode, "Not implemented", Safe(notImplemented.Message));
            default:
                throw exception;
        }
    }

    private IActionResult ProblemResponse(int statusCode, string errorCode, string title, string safeDetail) =>
        ProblemResults.Problem(HttpContext, statusCode, errorCode, title, safeDetail);

    private static string Safe(string message) => message;

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            var camel = char.ToLowerInvariant(name[0]) + name[1..];
            if (element.TryGetProperty(camel, out value)) return true;
            var pascal = char.ToUpperInvariant(name[0]) + name[1..];
            if (element.TryGetProperty(pascal, out value)) return true;
        }
        value = default;
        return false;
    }

    private static string? JsonStringOrNull(JsonElement element, string fieldName)
    {
        if (element.ValueKind == JsonValueKind.Null) return null;
        if (element.ValueKind != JsonValueKind.String) throw new PortfolioValidationException($"{fieldName} must be a string or null.");
        return element.GetString();
    }
}

public sealed record PortfolioCreateRequest(
    string Name,
    string? Description = null,
    string? Currency = "USD",
    string? Benchmark = null);

public sealed record PortfolioReplaceRequest(
    string Name,
    List<HoldingAddRequest>? Holdings,
    decimal Value);

public sealed record HoldingAddRequest(
    string Ticker,
    decimal Quantity,
    decimal AvgCost,
    string? AssetClass = "equity");

public sealed record HoldingPatchRequest(
    decimal? Quantity = null,
    decimal? AvgCost = null,
    string? AssetClass = null);
