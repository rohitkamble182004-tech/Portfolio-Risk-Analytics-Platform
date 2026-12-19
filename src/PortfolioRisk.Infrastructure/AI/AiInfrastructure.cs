using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class InMemoryAiUsageTracker : IAiUsageTracker
{
    private readonly AiOptions _options;
    private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStart, int Count)> _rpm = new();
    private readonly ConcurrentDictionary<string, (DateOnly Day, int Tokens)> _daily = new();
    private readonly ConcurrentQueue<AiUsageRecord> _records = new();
    public IReadOnlyCollection<AiUsageRecord> Records => _records.ToArray();

    public InMemoryAiUsageTracker(IOptions<AiOptions> options) { _options = options.Value; }

    public Task CheckAndReserveAsync(string userId, int estimatedTokens, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var minuteKey = $"{userId}:{now:yyyyMMddHHmm}";
        var rpm = _rpm.AddOrUpdate(minuteKey, _ => (now, 1), (_, v) => (v.WindowStart, v.Count + 1));
        if (rpm.Count > _options.Guards.PerUserPerMinute)
            throw new InvalidOperationException("AI rate limit exceeded. Try again later.");

        var dayKey = $"{userId}:{DateOnly.FromDateTime(now.UtcDateTime):O}";
        var daily = _daily.AddOrUpdate(dayKey, _ => (DateOnly.FromDateTime(now.UtcDateTime), estimatedTokens), (_, v) => (v.Day, v.Tokens + estimatedTokens));
        if (daily.Tokens > _options.Guards.DailyTokenQuotaPerUser)
            throw new InvalidOperationException("AI daily token quota exceeded.");

        return Task.CompletedTask;
    }

    public Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken = default)
    {
        _records.Enqueue(record);
        return Task.CompletedTask;
    }
}

public sealed class ConfigModelCapabilityRegistry : IModelCapabilityRegistry
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiOptions _options;
    private readonly ILogger<ConfigModelCapabilityRegistry> _logger;

    public ConfigModelCapabilityRegistry(IHttpClientFactory httpClientFactory, IOptions<AiOptions> options, ILogger<ConfigModelCapabilityRegistry> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> ResolveModelAsync(string provider, string configuredModel, CancellationToken cancellationToken = default)
    {
        // Startup verification: if configured model is missing, pick newest Flash-class and log substitution.
        if (provider.Equals("gemini", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(_options.Gemini.ApiKey))
                return configuredModel;
            try
            {
                var client = _httpClientFactory.CreateClient("ai-gemini");
                using var resp = await client.GetAsync($"/v1beta/models?key={Uri.EscapeDataString(_options.Gemini.ApiKey)}", cancellationToken);
                if (!resp.IsSuccessStatusCode) return configuredModel;
                using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                if (!doc.RootElement.TryGetProperty("models", out var models)) return configuredModel;
                var names = models.EnumerateArray()
                    .Select(m => m.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty)
                    .Where(n => n.Contains("gemini", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var normalizedConfigured = configuredModel.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? configuredModel : $"models/{configuredModel}";
                if (names.Any(n => string.Equals(n, normalizedConfigured, StringComparison.OrdinalIgnoreCase)))
                    return configuredModel;

                var flash = names
                    .Where(n => n.Contains("flash", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(flash))
                {
                    var selected = flash.Replace("models/", string.Empty, StringComparison.OrdinalIgnoreCase);
                    _logger.LogWarning("Configured Gemini model {Configured} not found; substituted newest Flash-class model {Selected}", configuredModel, selected);
                    return selected;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not verify Gemini model list; using configured model {Configured}", configuredModel);
            }
        }
        return configuredModel;
    }
}

public sealed class GeminiProvider : IAIProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<AiOptions> _options;
    private readonly IModelCapabilityRegistry _registry;
    public string ProviderName => "gemini";

    public GeminiProvider(IHttpClientFactory httpClientFactory, IOptions<AiOptions> options, IModelCapabilityRegistry registry)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _registry = registry;
    }

    public Task<IReadOnlyList<AiModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AiModelInfo>>(Array.Empty<AiModelInfo>());

    public async Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var o = _options.Value;
        if (string.IsNullOrWhiteSpace(o.Gemini.ApiKey)) throw new InvalidOperationException("Ai:Gemini:ApiKey is not configured.");
        var model = await _registry.ResolveModelAsync("gemini", o.Gemini.Model, cancellationToken);
        var prompt = string.Join("\n\n", request.Messages.Select(m => $"[{m.Role}] {m.Content}"));
        var body = new
        {
            contents = new[] { new { parts = new[] { new { text = prompt } } } },
            generationConfig = new { maxOutputTokens = request.MaxOutputTokens ?? o.Guards.MaxOutputTokens }
        };
        var sw = Stopwatch.StartNew();
        var http = _httpClientFactory.CreateClient("ai-gemini");
        using var resp = await http.PostAsJsonAsync($"/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(o.Gemini.ApiKey)}", body, cancellationToken);
        var raw = await resp.Content.ReadAsStringAsync(cancellationToken);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Gemini request failed ({(int)resp.StatusCode}): {Truncate(raw, 300)}");
        using var doc = JsonDocument.Parse(raw);
        var text = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString() ?? string.Empty;
        sw.Stop();
        return new AiCompletionResult("gemini", model, text, new AiUsage(0, 0, 0m), sw.Elapsed, false);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

public sealed class GroqProvider : IAIProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<AiOptions> _options;
    public string ProviderName => "groq";

    public GroqProvider(IHttpClientFactory httpClientFactory, IOptions<AiOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
    }

    public Task<IReadOnlyList<AiModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AiModelInfo>>(Array.Empty<AiModelInfo>());

    public async Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var o = _options.Value;
        if (string.IsNullOrWhiteSpace(o.Groq.ApiKey)) throw new InvalidOperationException("Ai:Groq:ApiKey is not configured.");
        var body = new
        {
            model = o.Groq.Model,
            messages = request.Messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            max_tokens = request.MaxOutputTokens ?? o.Guards.MaxOutputTokens
        };
        var sw = Stopwatch.StartNew();
        using var msg = new HttpRequestMessage(HttpMethod.Post, "/openai/v1/chat/completions") { Content = JsonContent.Create(body) };
        msg.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", o.Groq.ApiKey);
        var http = _httpClientFactory.CreateClient("ai-groq");
        using var resp = await http.SendAsync(msg, cancellationToken);
        var raw = await resp.Content.ReadAsStringAsync(cancellationToken);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Groq request failed ({(int)resp.StatusCode}): {Truncate(raw, 300)}");
        using var doc = JsonDocument.Parse(raw);
        var text = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
        sw.Stop();
        return new AiCompletionResult("groq", o.Groq.Model, text, new AiUsage(0, 0, 0m), sw.Elapsed, false);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
