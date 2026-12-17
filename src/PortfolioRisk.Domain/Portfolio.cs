namespace PortfolioRisk.Domain;

public sealed class Portfolio
{
    public const int NameMaxLength = 128;
    public const int CurrencyMaxLength = 10;
    public const int BenchmarkMaxLength = 100;

    private Portfolio()
    {
    }

    public Portfolio(
        Guid id,
        Guid organizationId,
        string name,
        decimal value,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        string? description = null,
        string currency = "USD",
        string? benchmark = null)
    {
        Id = id;
        OrganizationId = organizationId;
        SetMetadata(name, description, currency, benchmark, validate: false);
        Value = value;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Value { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public string? Description { get; private set; }
    public string Currency { get; private set; } = "USD";
    public string? Benchmark { get; private set; }
    public uint RowVersion { get; private set; }
    public List<Holding> Holdings { get; private set; } = [];

    public static Portfolio Create(
        Guid organizationId,
        string name,
        string? description,
        string currency,
        string? benchmark,
        DateTimeOffset createdAtUtc,
        decimal value = 0m)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization is required.", nameof(organizationId));
        var id = Guid.NewGuid();
        var portfolio = new Portfolio(
            id,
            organizationId,
            name,
            value,
            createdAtUtc,
            createdAtUtc,
            description,
            currency,
            benchmark);
        return portfolio;
    }

    public void UpdateMetadata(string name, string? description, string currency, string? benchmark, DateTimeOffset updatedAtUtc)
    {
        SetMetadata(name, description, currency, benchmark, validate: true);
        Touch(updatedAtUtc);
    }

    public void PatchMetadata(
        string? name,
        bool descriptionProvided,
        string? description,
        bool currencyProvided,
        string? currency,
        bool benchmarkProvided,
        string? benchmark,
        DateTimeOffset updatedAtUtc)
    {
        if (name is not null) Name = Required(name, nameof(name), NameMaxLength);
        if (descriptionProvided) Description = description?.Trim();
        if (currencyProvided) Currency = Required(currency ?? string.Empty, nameof(currency), CurrencyMaxLength);
        if (benchmarkProvided) Benchmark = Limited(benchmark, nameof(benchmark), BenchmarkMaxLength);
        Touch(updatedAtUtc);
    }

    public void Replace(string name, decimal value, DateTimeOffset updatedAtUtc)
    {
        Name = Required(name, nameof(name), NameMaxLength);
        Value = value;
        Touch(updatedAtUtc);
    }

    public void Touch(DateTimeOffset updatedAtUtc) => UpdatedAtUtc = updatedAtUtc.ToUniversalTime();

    private void SetMetadata(string name, string? description, string currency, string? benchmark, bool validate)
    {
        _ = validate;
        Name = Required(name, nameof(name), NameMaxLength);
        Description = description?.Trim();
        Currency = Required(currency, nameof(currency), CurrencyMaxLength);
        Benchmark = Limited(benchmark, nameof(benchmark), BenchmarkMaxLength);
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value is required.", name);
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", name);
        return trimmed;
    }

    private static string? Limited(string? value, string name, int maxLength)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", name);
        return trimmed;
    }
}
