using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PortfolioRisk.Api.Middleware;

public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    public const string HttpContextItemKey = "PortfolioRisk.CorrelationId";
    public const string LogScopeKey = "CorrelationId";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].FirstOrDefault();
        var correlationId = IsSafe(incoming) ? incoming! : Guid.NewGuid().ToString("N");

        context.Items[HttpContextItemKey] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;
        Activity.Current?.SetTag("correlation.id", correlationId);
        Activity.Current?.SetTag("request.id", context.TraceIdentifier);

        using (_logger.BeginScope(new Dictionary<string, object>
               {
                   [LogScopeKey] = correlationId,
                   ["TraceId"] = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier,
                   ["RequestPath"] = context.Request.Path.ToString(),
               }))
        {
            await _next(context);
        }
    }

    public static string GetCorrelationId(HttpContext? httpContext)
    {
        if (httpContext?.Items.TryGetValue(HttpContextItemKey, out var value) == true &&
            value is string correlationId && IsSafe(correlationId))
        {
            return correlationId;
        }
        return Guid.NewGuid().ToString("N");
    }

    private static bool IsSafe(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
               && value.Length <= 128
               && SafeCorrelationRegex().IsMatch(value);
    }

    [GeneratedRegex("^[A-Za-z0-9._:-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeCorrelationRegex();
}
