namespace PortfolioRisk.Application.Common;

public sealed record Error(string Code, string Message, int? StatusCode = null)
{
    public static Error Validation(string message) => new("validation_error", message, 400);
    public static Error NotFound(string message) => new("not_found", message, 404);
    public static Error Internal(string message) => new("internal_error", message, 500);
    public static Error RiskEngine(string message) => new("risk_engine_error", message, 502);
}
