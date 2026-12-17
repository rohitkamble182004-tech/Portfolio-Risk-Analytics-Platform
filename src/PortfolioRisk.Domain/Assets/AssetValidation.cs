namespace PortfolioRisk.Domain.Assets;

internal static class AssetValidation
{
    internal static string RequireText(string? value, string name, int maxLength, bool upper = false)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException($"{name} is required.", name);
        var text = value.Trim();
        if (text.Length > maxLength) throw new ArgumentException($"{name} cannot exceed {maxLength} characters.", name);
        return upper ? text.ToUpperInvariant() : text;
    }

    internal static string? OptionalText(string? value, string name, int maxLength, bool upper = false)
    {
        if (value is null) return null;
        var text = value.Trim();
        if (text.Length == 0) return null;
        if (text.Length > maxLength) throw new ArgumentException($"{name} cannot exceed {maxLength} characters.", name);
        return upper ? text.ToUpperInvariant() : text;
    }

    /// <summary>ISO 4217 alpha-3 currency code.</summary>
    internal static string Currency(string? value, string name = "currency")
    {
        var text = RequireText(value, name, 3, upper: true);
        if (text.Length != 3 || text.Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException($"{name} must be a 3-letter ISO 4217 code.", name);
        return text;
    }

    /// <summary>ISO 3166-1 alpha-2 country code, when known.</summary>
    internal static string? Country(string? value)
    {
        var text = OptionalText(value, "country", 2, upper: true);
        if (text is null) return null;
        if (text.Length != 2 || text.Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException("country must be a 2-letter ISO 3166 alpha-2 code.", "country");
        return text;
    }

    internal static string? FixedCode(string? value, int length, string name) =>
        OptionalText(value, name, length, upper: true);
}
