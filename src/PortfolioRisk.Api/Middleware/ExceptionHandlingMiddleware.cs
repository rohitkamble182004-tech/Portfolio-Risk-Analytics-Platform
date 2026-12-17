using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Domain.Common;

namespace PortfolioRisk.Api.Middleware;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            var correlationId = CorrelationIdMiddleware.GetCorrelationId(context);
            var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            var errorCode = exception is DomainException domainException ? domainException.ErrorCode : "internal_error";
            var statusCode = StatusCodes.Status500InternalServerError;

            // Scrub secrets before logging. Log only a safe message; never emit stack traces,
            // inner-exception details, exception data, connection strings, tokens, or provider secrets.
            var safeExceptionMessage = SensitiveDataRedactor.Redact(exception.Message);
            _logger.LogError(
                "Unhandled exception. CorrelationId={CorrelationId} TraceId={TraceId} ErrorCode={ErrorCode} ExceptionType={ExceptionType} ExceptionMessage={ExceptionMessage}",
                correlationId,
                traceId,
                errorCode,
                exception.GetType().FullName,
                safeExceptionMessage);

            if (context.Response.HasStarted)
            {
                // Cannot safely rewrite a partially sent response; close it.
                context.Response.HttpContext.Abort();
                return;
            }

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            context.Response.Headers[CorrelationIdMiddleware.HeaderName] = correlationId;

            // No exception type, message, stack trace, path, connection string, secret, or provider detail crosses HTTP.
            // Environment changes logging verbosity only; response safety is identical.
            var title = "An unexpected error occurred.";
            var safeDetail = "An unexpected error occurred. Please provide the correlation ID to support.";

            var problem = new ProblemDetails
            {
                Type = $"https://httpstatuses.com/{statusCode}",
                Title = title,
                Status = statusCode,
                Detail = safeDetail,
                Instance = context.Request.Path.ToString(),
            };
            problem.Extensions["errorCode"] = errorCode;
            problem.Extensions["correlationId"] = correlationId;
            problem.Extensions["traceId"] = traceId;

            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
    }
}
