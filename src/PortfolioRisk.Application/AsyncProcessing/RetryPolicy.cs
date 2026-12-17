using PortfolioRisk.Application.RiskOrchestration;

namespace PortfolioRisk.Application.AsyncProcessing;

public sealed class RetryPolicy
{
    public const string SectionName = "RabbitMq";

    public int MaxAttempts { get; set; } = 3;
    public int InitialDelayMilliseconds { get; set; } = 500;
    public int MaxDelayMilliseconds { get; set; } = 30_000;
    public double BackoffMultiplier { get; set; } = 2d;

    public TimeSpan GetDelay(int attemptCount)
    {
        var attempt = Math.Max(1, attemptCount);
        var initial = Math.Max(1, InitialDelayMilliseconds);
        var max = Math.Max(initial, MaxDelayMilliseconds);
        var multiplier = Math.Max(1d, BackoffMultiplier);
        var delay = initial * Math.Pow(multiplier, attempt - 1);
        var bounded = Math.Min(max, delay);
        return TimeSpan.FromMilliseconds(Math.Max(1, (int)Math.Round(bounded)));
    }

    public bool ShouldRetry(int attemptCount, bool retryable) => retryable && attemptCount < Math.Max(1, MaxAttempts);
    public bool ShouldRetry(Exception exception, int attemptCount) => ShouldRetry(attemptCount, IsRetryable(exception));

    public static bool IsRetryable(Exception exception) => exception switch
    {
        PoisonMessageException => false,
        UnsupportedSchemaVersionException => false,
        MessageContractException => false,
        RiskValidationException => false,
        RiskInsufficientDataException => false,
        RiskNotFoundException => false,
        RiskForbiddenException => false,
        RiskCalculationFailedException failed => IsRetryableFailureCode(failed.ErrorCode),
        OperationCanceledException => true,
        _ => true,
    };

    public static bool IsRetryableFailureCode(string errorCode) => errorCode switch
    {
        "validation_error" => false,
        "insufficient_data" => false,
        "not_found" => false,
        "permission_denied" => false,
        "unauthenticated" => false,
        "missing_user" => false,
        "missing_tenant" => false,
        "cross_tenant_denied" => false,
        "synthetic_market_data_blocked" => false,
        "forbidden" => false,
        _ => true,
    };
}
