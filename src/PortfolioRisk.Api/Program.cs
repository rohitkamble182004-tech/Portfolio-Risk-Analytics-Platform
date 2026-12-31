using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1_048_576;
});

// Structured JSON console logs; OpenTelemetry logs/traces/metrics are registered by extension.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddProblemDetails();
builder.Services.AddPortfolioRiskPersistence(builder.Configuration);
builder.Services.AddPortfolioRiskSecurity(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddRouting();
builder.Services.AddControllers();
builder.Services.Configure<JsonOptions>(options => ConfigureJson(options.JsonSerializerOptions));
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
builder.Services.AddPortfolioRiskApiVersioning();
builder.Services.AddPortfolioRiskApiDocumentation();
builder.Services.AddPortfolioRiskHealthChecks(builder.Configuration);
builder.Services.AddRiskEngineGrpcClient(builder.Configuration);
builder.Services.AddPortfolioRiskOpenTelemetry(builder.Configuration);
builder.Services.AddPortfolioRiskAi(builder.Configuration);
builder.Services.AddMarketDataServices(builder.Configuration);
builder.Services.AddLiveMarketDataProxy(builder.Configuration);

// CORS only from explicit configuration. No wildcard + credentials.
var allowedOrigins = ReadAllowedOrigins(builder.Configuration);
var originSet = allowedOrigins
    .Where(origin => Uri.TryCreate(origin, UriKind.Absolute, out _))
    .Where(origin => origin != "*")
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToList();
if (builder.Environment.IsDevelopment())
{
    foreach (var dev in new[] { "http://localhost:3000", "http://127.0.0.1:3000", "http://localhost:5280", "http://127.0.0.1:5280" })
        if (!originSet.Contains(dev, StringComparer.OrdinalIgnoreCase)) originSet.Add(dev);
}
var validOrigins = originSet.ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("ConfiguredFrontend", policy =>
    {
        if (validOrigins.Length > 0)
        {
            policy.WithOrigins(validOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
    });
});

if (builder.Environment.IsProduction())
{
    // Fail safe rather than accidentally permissive production CORS. Empty policy sends no CORS grants.
    builder.Services.PostConfigureAll<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>(_ => { });
}

var app = builder.Build();

var explicitUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (!string.IsNullOrWhiteSpace(explicitUrls))
{
    app.Urls.Clear();
    foreach (var url in explicitUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        app.Urls.Add(url);
    }
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsProduction())
{
    app.UseHttpsRedirection();
    app.UseHsts();
}

// Security headers (no relaxed CSP for internal app; no framing; no MIME sniffing; no referrer leakage).
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
    context.Response.Headers["Cache-Control"] = "no-store";
    await next();
});

app.UseCors("ConfiguredFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UsePortfolioRiskApiDocumentation();

app.MapPortfolioRiskHealthChecks();
app.MapControllers();
app.MapHub<PortfolioRisk.Api.Hubs.MarketHub>("/hubs/market");
app.MapHub<PortfolioRisk.Api.Hubs.PortfolioHub>("/hubs/portfolio");

app.Run();

static string[] ReadAllowedOrigins(IConfiguration configuration)
{
    var section = configuration.GetSection("Cors:AllowedOrigins");
    if (!section.Exists())
    {
        var raw = configuration["Cors__AllowedOrigins"];
        return raw?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
    }

    if (section.Value?.TrimStart().StartsWith("[", StringComparison.Ordinal) == true)
    {
        return section.Get<string[]>() ?? [];
    }

    var children = section.GetChildren().Select(child => child.Value).OfType<string>().ToArray();
    if (children.Length > 0) return children;
    return section.Value?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
}

static void ConfigureJson(JsonSerializerOptions options)
{
    options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    options.PropertyNameCaseInsensitive = true;
    options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
}

public partial class Program; // integration tests
