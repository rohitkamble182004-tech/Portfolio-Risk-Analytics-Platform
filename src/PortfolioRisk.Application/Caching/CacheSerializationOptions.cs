using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortfolioRisk.Application.Caching;

public static class CacheSerializationOptions
{
    public const int CurrentSerializationVersion = 1;
    public const string VersionedNamespace = "v1";

    public static JsonSerializerOptions CreateJsonSerializerOptions() => new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.Strict,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
