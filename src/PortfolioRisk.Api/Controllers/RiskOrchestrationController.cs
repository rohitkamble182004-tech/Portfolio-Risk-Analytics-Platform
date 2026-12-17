using System.Diagnostics;
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/risk")]
[Authorize]
public sealed class RiskController(RiskApplicationService service) : ControllerBase
{
    [HttpPost("metrics")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> Metrics([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        try { return Ok(await service.RunRiskMetricsAsync(RiskRequestJson.ParseRiskRequest(body), RequestContext(), cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("methods")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public IActionResult Methods()
    {
        try { return Ok(service.ListMethods()); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    private RiskRequestContext RequestContext() => RiskRequestJson.RequestContext(HttpContext, Request.Headers.UserAgent.ToString());
}

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/simulation")]
[Authorize]
public sealed class SimulationController(RiskApplicationService service) : ControllerBase
{
    [HttpPost("run")]
    [Authorize(Policy = PermissionConstants.SimulationRun)]
    public async Task<IActionResult> Run([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        try { return Ok(await service.RunSimulationAsync(RiskRequestJson.ParseSimulationRequest(body), RequestContext(), cancellationToken)); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    [HttpGet("defaults")]
    [Authorize(Policy = PermissionConstants.SimulationRun)]
    public IActionResult Defaults()
    {
        try { return Ok(service.SimulationDefaults()); }
        catch (Exception exception) { return RiskProblemMapping.Map(HttpContext, exception); }
    }

    private RiskRequestContext RequestContext() => RiskRequestJson.RequestContext(HttpContext, Request.Headers.UserAgent.ToString());
}

public static class RiskRequestJson
{
    public static RiskRequestContext RequestContext(HttpContext httpContext, string? userAgent)
    {
        var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
        var traceId = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
        var traceParent = ReadHeader(httpContext, "traceparent") ?? Activity.Current?.Id;
        var traceState = ReadHeader(httpContext, "tracestate") ?? Activity.Current?.TraceStateString;
        var traceContext = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["correlationId"] = correlationId,
            ["traceId"] = traceId,
            ["traceParent"] = traceParent,
            ["traceState"] = traceState,
        }); // safe `TraceContext`; arbitrary trace-context payloads are not accepted; no secrets/JWT
        return new RiskRequestContext(
            correlationId,
            traceId,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            !string.IsNullOrEmpty(userAgent) ? userAgent[..Math.Min(512, userAgent.Length)] : null,
            Truncate(traceParent, 256),
            Truncate(traceState, 256),
            traceContext);
    }

    private static string? ReadHeader(HttpContext httpContext, string name) =>
        httpContext.Request.Headers.TryGetValue(name, out var values) && !string.IsNullOrWhiteSpace(values.ToString())
            ? Truncate(values.ToString().Trim(), 256)
            : null;

    private static string? Truncate(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];

    public static RiskRequest ParseRiskRequest(JsonElement body)
    {
        RequireObject(body);
        var method = ReadOptionalString(body, "method") ?? "historical";
        return new RiskRequest(
            ReadStringList(Required(body, "tickers"), "tickers"),
            ReadDecimalList(Required(body, "weights"), "weights"),
            ReadDecimal(body, 100_000m, "portfolio_value", "portfolioValue"),
            ReadDecimal(body, 0.95m, "confidence_level", "confidenceLevel"),
            ReadInt(body, 1, "time_horizon", "timeHorizon"),
            ReadInt(body, 252, "lookback_days", "lookbackDays"),
            method,
            ReadGuid(body, "portfolio_id", "portfolioId"));
    }

    public static SimulationRequest ParseSimulationRequest(JsonElement body)
    {
        RequireObject(body);
        return new SimulationRequest(
            ReadStringList(Required(body, "tickers"), "tickers"),
            ReadDecimalList(Required(body, "weights"), "weights"),
            ReadDecimal(body, 100_000m, "portfolio_value", "portfolioValue"),
            ReadInt(body, 10_000, "num_simulations", "numSimulations"),
            ReadInt(body, 252, "time_horizon", "timeHorizon"),
            ReadInt(body, 252, "lookback_days", "lookbackDays"),
            ReadDecimal(body, 0.95m, "confidence_level", "confidenceLevel"),
            ReadNullableInt(body, "random_seed", "randomSeed"),
            ReadGuid(body, "portfolio_id", "portfolioId"));
    }

    private static JsonElement Required(JsonElement element, string name)
    {
        if (TryGetProperty(element, name, out var value)) return value;
        throw new RiskValidationException($"{name} is required.", [$"{name} is required."]);
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            var pascal = char.ToUpperInvariant(name[0]) + name[1..];
            if (element.TryGetProperty(pascal, out value)) return true;
            var camel = name.Replace("_", string.Empty);
            if (element.TryGetProperty(camel, out value)) return true;
            var lowerCamel = char.ToLowerInvariant(camel[0]) + camel[1..];
            if (element.TryGetProperty(lowerCamel, out value)) return true;
        }
        value = default;
        return false;
    }

    private static void RequireObject(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new RiskValidationException("JSON object request body is required.", ["JSON object request body is required."]);
    }

    private static string? ReadOptionalString(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Null) throw new RiskValidationException($"{name} cannot be null.");
        if (value.ValueKind != JsonValueKind.String) throw new RiskValidationException($"{name} must be a string.");
        return value.GetString();
    }

    private static List<string> ReadStringList(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Array) throw new RiskValidationException($"{name} must be an array.");
        var result = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new RiskValidationException($"{name} items must be strings.");
            result.Add(item.GetString() ?? string.Empty);
        }
        return result;
    }

    private static List<decimal> ReadDecimalList(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Array) throw new RiskValidationException($"{name} must be an array.");
        var result = new List<decimal>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !TryGetDecimal(item, out var value)) throw new RiskValidationException($"{name} items must be finite numbers.");
            result.Add(value);
        }
        return result;
    }

    private static decimal ReadDecimal(JsonElement element, decimal fallback, params string[] names)
    {
        var name = names[0];
        foreach (var candidate in names)
        {
            if (!TryGetProperty(element, candidate, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Null) throw new RiskValidationException($"{name} cannot be null.");
            if (value.ValueKind != JsonValueKind.Number || !TryGetDecimal(value, out var parsed)) throw new RiskValidationException($"{name} must be a number.");
            return parsed;
        }
        return fallback;
    }

    private static bool TryGetDecimal(JsonElement element, out decimal value)
    {
        value = default;
        try { return element.TryGetDecimal(out value); }
        catch (FormatException) { return false; }
        catch (OverflowException) { return false; }
    }

    private static int ReadInt(JsonElement element, int fallback, params string[] names)
    {
        var name = names[0];
        foreach (var candidate in names)
        {
            if (!TryGetProperty(element, candidate, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Null) throw new RiskValidationException($"{name} cannot be null.");
            if (value.ValueKind != JsonValueKind.Number || !TryGetInt32(value, out var parsed)) throw new RiskValidationException($"{name} must be an integer.");
            return parsed;
        }
        return fallback;
    }

    private static bool TryGetInt32(JsonElement element, out int value)
    {
        value = default;
        try { return element.TryGetInt32(out value); }
        catch (FormatException) { return false; }
        catch (OverflowException) { return false; }
    }

    private static int? ReadNullableInt(JsonElement element, params string[] names)
    {
        var name = names[0];
        foreach (var candidate in names)
        {
            if (!TryGetProperty(element, candidate, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Null) return null;
            if (value.ValueKind != JsonValueKind.Number || !TryGetInt32(value, out var parsed)) throw new RiskValidationException($"{name} must be an integer or null.");
            return parsed;
        }
        return null;
    }

    private static Guid? ReadGuid(JsonElement element, params string[] names)
    {
        var name = names[0];
        foreach (var candidate in names)
        {
            if (!TryGetProperty(element, candidate, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Null) return null;
            if (value.ValueKind != JsonValueKind.String || !Guid.TryParse(value.GetString(), out var id)) throw new RiskValidationException($"{name} must be a UUID or null.");
            return id;
        }
        return null;
    }
}

public static class RiskProblemMapping
{
    public static IActionResult Map(HttpContext httpContext, Exception exception)
    {
        switch (exception)
        {
            case DomainValidationException invalidDomain:
                return Problem(httpContext, 422, "validation_error", "Validation error", Safe(invalidDomain.Message));
            case SimulationJobConflictException conflict:
                return Problem(httpContext, StatusCodes.Status409Conflict, conflict.ErrorCode, "Simulation conflict", Safe(conflict.Message));
            case RiskValidationException validation:
                return Problem(httpContext, 422, validation.ErrorCode, "Validation error", Safe(validation.Message), validation.ValidationErrors);
            case RiskInsufficientDataException insufficient:
                return Problem(httpContext, 422, insufficient.ErrorCode, "Insufficient data", Safe(insufficient.Message));
            case RiskNotFoundException notFound:
                return Problem(httpContext, StatusCodes.Status404NotFound, notFound.ErrorCode, "Not found", Safe(notFound.Message));
            case RiskForbiddenException forbidden:
                return Problem(httpContext, StatusCodes.Status403Forbidden, forbidden.ErrorCode, "Forbidden", Safe(forbidden.Message));
            case RiskCalculationFailedException failed:
                return Problem(httpContext, StatusCodes.Status500InternalServerError, failed.ErrorCode, "Risk calculation failed", Safe(failed.Message));
            case OperationCanceledException:
                return Problem(httpContext, 499, "cancelled", "Cancelled", "Request was cancelled.");
            default:
                return Problem(httpContext, StatusCodes.Status500InternalServerError, "calculation_failed", "Risk calculation failed", "Risk calculation failed.");
        }
    }

    private static IActionResult Problem(HttpContext httpContext, int status, string errorCode, string title, string safeDetail, IReadOnlyList<string>? validationErrors = null)
    {
        var result = (ObjectResult)ProblemResults.Problem(httpContext, status, errorCode, title, safeDetail);
        if (result.Value is Microsoft.AspNetCore.Mvc.ProblemDetails problem && validationErrors is { Count: > 0 })
        {
            problem.Extensions["validationErrors"] = validationErrors.Take(100).Select(Safe).ToList();
        }
        return result;
    }

    private static string Safe(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "Risk calculation failed.";
        var trimmed = message.Trim();
        string[] sensitiveMarkers = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "connection-string", "apikey", "api_key"];
        if (sensitiveMarkers.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase))) return "Sensitive details omitted.";
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }
}
