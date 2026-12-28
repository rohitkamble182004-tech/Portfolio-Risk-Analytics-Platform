namespace PortfolioRisk.Application.PortfolioManagement;

public sealed record PortfolioSummary(
    Guid Id,
    string Name,
    decimal Value,
    int HoldingCount,
    DateTimeOffset CreatedAt,
    string? Description = null,
    string Currency = "USD",
    string? Benchmark = null);

public sealed record HoldingOut(
    Guid Id,
    string Ticker,
    decimal Quantity,
    decimal AvgCost,
    string AssetClass,
    decimal? CurrentPrice = null,
    decimal MarketValue = 0m,
    decimal Weight = 0m,
    decimal GainLoss = 0m,
    decimal GainLossPct = 0m,
    string Name = "");

public sealed record PortfolioOut(
    Guid Id,
    string Name,
    string? Description,
    string Currency,
    string? Benchmark,
    List<HoldingOut> Holdings,
    decimal Value,
    decimal MarketValue,
    decimal Pnl,
    decimal ReturnPct,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PortfolioCreateResponse(
    Guid Id,
    string Name,
    string? Description = null,
    string Currency = "USD",
    string? Benchmark = null);

public sealed record PortfolioCreateCommand(
    string Name,
    string? Description = null,
    string Currency = "USD",
    string? Benchmark = null);

public sealed record PortfolioHoldingInput(
    string Ticker,
    decimal Quantity,
    decimal AvgCost,
    string AssetClass = "equity");

public sealed record PortfolioReplaceCommand(
    string Name,
    List<PortfolioHoldingInput> Holdings,
    decimal Value);

public sealed record PortfolioPatchCommand(
    string? Name = null,
    bool DescriptionProvided = false,
    string? Description = null,
    bool CurrencyProvided = false,
    string? Currency = null,
    bool BenchmarkProvided = false,
    string? Benchmark = null);

public sealed record HoldingAddCommand(
    string Ticker,
    decimal Quantity,
    decimal AvgCost,
    string AssetClass = "equity");

public sealed record HoldingPatchCommand(
    decimal? Quantity = null,
    decimal? AvgCost = null,
    string? AssetClass = null);

public sealed record PortfolioRequestContext(
    string? CorrelationId = null,
    string? TraceId = null,
    string? IpAddress = null,
    string? UserAgent = null);

public sealed record PortfolioCsvExport(
    string FileName,
    string ContentType,
    string ContentDisposition,
    string Content);

public static class PortfolioAuditActions
{
    public const string PortfolioCreated = "portfolio.created";
    public const string PortfolioUpdated = "portfolio.updated";
    public const string PortfolioDeleted = "portfolio.deleted";
    public const string HoldingAdded = "holding.added";
    public const string HoldingUpdated = "holding.updated";
    public const string HoldingRemoved = "holding.removed";
    public const string PortfolioRefreshed = "portfolio.refreshed";
    public const string PortfolioExported = "portfolio.exported";
}

public sealed class PortfolioValidationException(string message, string errorCode = "validation_error") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class PortfolioNotFoundException(string message = "Portfolio not found.") : Exception(message)
{
    public string ErrorCode { get; } = "not_found";
}

public sealed class PortfolioConflictException(string message = "Portfolio was modified by another request.", string errorCode = "concurrency_conflict") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class PortfolioForbiddenException(string message = "You do not have permission for this operation.", string errorCode = "forbidden") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class PortfolioNotImplementedException(string message) : Exception(message)
{
    public string ErrorCode { get; } = "not_implemented";
}
