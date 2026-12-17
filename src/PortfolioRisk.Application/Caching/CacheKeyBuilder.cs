using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PortfolioRisk.Application.Caching;

public static class CacheKeyBuilder
{
    public const string RiskNamespace = "portfolio-risk";
    public const string SimulationNamespace = "portfolio-simulation";
    public const string MarketDataNamespace = "market-data";
    public const string Version = "v1";
    public const string CalculationVersion = "legacy-python-1";
    public const string EngineVersion = "1.0.0-phase2";
    public const string SimulationModel = "CORRELATED_ARITHMETIC_NORMAL_V1";
    public const string Currency = "USD";

    private static readonly JsonSerializerOptions CanonicalJsonOptions = CacheSerializationOptions.CreateJsonSerializerOptions();

    public static string RiskKey(Guid organizationId, Guid? portfolioId, RiskCacheKeyInput input)
    {
        var canonicalInput = input with { OrganizationId = organizationId, PortfolioId = portfolioId };
        var requestHash = Sha256Canonical(canonicalInput);
        return RiskKey(organizationId, portfolioId, requestHash);
    }

    public static string RiskKey(Guid organizationId, Guid? portfolioId, string requestHash)
    {
        var safeHash = NormalizeSha256(requestHash);
        return $"{RiskNamespace}:{Version}:{Organization(organizationId)}:{Portfolio(portfolioId)}:{safeHash}";
    }

    public static string SimulationKey(Guid organizationId, Guid? portfolioId, SimulationCacheKeyInput input)
    {
        var canonicalInput = input with { OrganizationId = organizationId, PortfolioId = portfolioId };
        var requestHash = Sha256Canonical(canonicalInput);
        return SimulationKey(organizationId, portfolioId, requestHash);
    }

    public static string SimulationKey(Guid organizationId, Guid? portfolioId, string requestHash)
    {
        var safeHash = NormalizeSha256(requestHash);
        return $"{SimulationNamespace}:{Version}:{Organization(organizationId)}:{Portfolio(portfolioId)}:{safeHash}";
    }

    public static string MarketDataKey(string source, string ticker, int lookback, string asOf, bool isSynthetic = false)
    {
        // Real market data uses the required key shape; synthetic data is explicitly namespaced away from real data.
        var sourceNamespace = RequiredSegment(source, nameof(source)).Trim() + (isSynthetic ? ".synthetic" : string.Empty);
        return string.Join(':',
            MarketDataNamespace,
            Version,
            Escape(sourceNamespace),
            Escape(RequiredSegment(ticker, nameof(ticker))),
            lookback.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Escape(RequiredSegment(asOf, nameof(asOf))));
    }

    public static string Sha256Canonical<T>(T value)
    {
        var node = JsonSerializer.SerializeToNode(value, CanonicalJsonOptions);
        var canonical = Canonicalize(node);
        var json = canonical?.ToJsonString(CanonicalJsonOptions) ?? "null";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    public static string PortfolioRegistryKey(string keyNamespace, Guid organizationId, Guid portfolioId) =>
        $"cache-index:{Version}:{Escape(keyNamespace)}:{Organization(organizationId)}:{Portfolio(portfolioId)}";

    private static JsonNode? Canonicalize(JsonNode? node)
    {
        if (node is null) return null;
        if (node is JsonObject obj)
        {
            var output = new JsonObject();
            foreach (var property in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                output[property.Key] = Canonicalize(property.Value?.DeepClone());
            }
            return output;
        }
        if (node is JsonArray array)
        {
            var output = new JsonArray();
            foreach (var item in array) output.Add(Canonicalize(item?.DeepClone()));
            return output;
        }
        return node.DeepClone();
    }

    private static string NormalizeSha256(string value)
    {
        if (value.Length != 64 || !value.All(Uri.IsHexDigit)) throw new ArgumentException("requestHash must be a SHA-256 hex digest.", nameof(value));
        return value.ToLowerInvariant();
    }

    private static string Organization(Guid id) => id == Guid.Empty ? Guid.Empty.ToString("D") : id.ToString("D");
    private static string Portfolio(Guid? id) => (id ?? Guid.Empty).ToString("D");
    private static string RequiredSegment(string value, string name) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Value is required.", name) : value.Trim();
    private static string Escape(string value) => Uri.EscapeDataString(value);
}
