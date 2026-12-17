using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Middleware;

namespace PortfolioRisk.Api.Extensions;

public static class ProblemResults
{
    public static IActionResult Problem(
        HttpContext httpContext,
        int statusCode,
        string errorCode,
        string title,
        string safeDetail)
    {
        var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
        var traceId = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
        var problem = new ProblemDetails
        {
            Type = $"https://httpstatuses.com/{statusCode}",
            Title = title,
            Status = statusCode,
            Detail = safeDetail,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["correlationId"] = correlationId;
        problem.Extensions["traceId"] = traceId;
        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" },
        };
    }
}
