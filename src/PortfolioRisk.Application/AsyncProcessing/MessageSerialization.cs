using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortfolioRisk.Application.AsyncProcessing;

public static class MessageSerialization
{
    public const string ContentType = "application/json";
    public const string ContentEncoding = "utf-8";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.Strict,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public static T Deserialize<T>(string payload)
    {
        try { return JsonSerializer.Deserialize<T>(payload, JsonOptions) ?? throw new PoisonMessageException("Message payload is null."); }
        catch (PoisonMessageException) { throw; }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException)
        {
            throw new PoisonMessageException("Message payload cannot be deserialized safely.", exception);
        }
    }

    public static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    public static string SafeCorrelation(string? value, string fallback)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return trimmed.Length <= 128 ? trimmed : trimmed[..128];
    }

    public static string SafeError(string? value, string fallback = "Simulation processing failed.") =>
        PortfolioRisk.Domain.AsyncProcessing.SimulationJob.SafeErrorMessage(string.IsNullOrWhiteSpace(value) ? fallback : value);
}
