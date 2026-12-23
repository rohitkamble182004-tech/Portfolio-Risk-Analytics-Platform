namespace PortfolioRisk.Application.Abstractions.AI;

public sealed class AiOptions
{
    public const string SectionName = "Ai";
    public GeminiOptions Gemini { get; set; } = new();
    public GroqOptions Groq { get; set; } = new();
    public AiGuardOptions Guards { get; set; } = new();
    public NewsOptions News { get; set; } = new();
}

public sealed class GeminiOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-flash-lite-latest";
    public bool FreeTier { get; set; } = true;
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
}

public sealed class GroqOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "openai/gpt-oss-120b";
    public bool FreeTier { get; set; } = true;
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1";
}

public sealed class AiGuardOptions
{
    public int MaxOutputTokens { get; set; } = 512;
    public int PerUserPerMinute { get; set; } = 10;
    public int DailyTokenQuotaPerUser { get; set; } = 20000;
    public int TimeoutSeconds { get; set; } = 20;
    public int MaxRetries { get; set; } = 2;
}

public sealed class NewsOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Provider { get; set; } = "finnhub";
    public string BaseUrl { get; set; } = "https://finnhub.io/api/v1";
}
