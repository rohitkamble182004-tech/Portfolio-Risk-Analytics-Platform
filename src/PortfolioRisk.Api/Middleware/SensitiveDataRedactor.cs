using System.Text.RegularExpressions;

namespace PortfolioRisk.Api.Middleware;

/// <summary>Best-effort scrubbing for internal diagnostic logs; never use scrubbed data for authorization.</summary>
public static partial class SensitiveDataRedactor
{
    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        var scrubbed = value;
        scrubbed = SensitiveAssignmentRegex().Replace(
            scrubbed,
            match => match.Groups["key"].Value + match.Groups["separator"].Value + "[REDACTED]");
        scrubbed = BearerTokenRegex().Replace(scrubbed, "Bearer [REDACTED]");
        scrubbed = JwtRegex().Replace(scrubbed, "[REDACTED_JWT]");
        return scrubbed;
    }

    [GeneratedRegex(
        @"(?i)(?<key>password|passwd|pwd|secret|client_secret|clientsecret|token|access_token|refresh_token|refreshtoken|jwt|api[_-]?key|apikey|authorization|connectionstring|connectionstrings|connection_string|connection_strings|connection string|connection strings)(?<separator>\s*[=:]\s*)(?<value>""[^""]*""|'[^']*'|[^;,\s]+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveAssignmentRegex();

    [GeneratedRegex(@"(?i)\bBearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex JwtRegex();
}
