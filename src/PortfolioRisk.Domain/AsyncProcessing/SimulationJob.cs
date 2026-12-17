namespace PortfolioRisk.Domain.AsyncProcessing;

public sealed class SimulationJob
{
    private SimulationJob() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid InitiatingUserId { get; private set; }
    public string CorrelationId { get; private set; } = string.Empty;
    public string TraceId { get; private set; } = string.Empty;
    public string TraceContext { get; private set; } = "{}";
    public string? TraceParent { get; private set; }
    public string? TraceState { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string InputSnapshotHash { get; private set; } = string.Empty;
    public string RequestPayload { get; private set; } = "{}";
    public string Status { get; private set; } = SimulationJobStatuses.Queued;
    public int? RandomSeed { get; private set; }
    public string SimulationModel { get; private set; } = CacheSimulationModel;
    public string CalculationVersion { get; private set; } = "legacy-python-1";
    public string EngineVersion { get; private set; } = "unknown";
    public string? ResultJson { get; private set; }
    public string? FailureCode { get; private set; }
    public string? SafeError { get; private set; }
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; } = 3;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? ClaimedAtUtc { get; private set; }
    public string? ClaimedBy { get; private set; }
    public Guid? ClaimToken { get; private set; }
    public uint RowVersion { get; private set; }

    private const string CacheSimulationModel = "CORRELATED_ARITHMETIC_NORMAL_V1";

    public static SimulationJob Create(
        Guid organizationId,
        Guid portfolioId,
        Guid requestId,
        Guid initiatingUserId,
        string correlationId,
        string traceId,
        string? traceParent,
        string? traceState,
        string idempotencyKey,
        string inputSnapshotHash,
        string requestPayload,
        int? randomSeed,
        DateTimeOffset createdAtUtc,
        int maxAttempts = 3,
        Guid? id = null,
        string? traceContext = null)
    {
        var now = createdAtUtc.ToUniversalTime();
        return new SimulationJob
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            PortfolioId = portfolioId,
            RequestId = requestId,
            InitiatingUserId = initiatingUserId,
            CorrelationId = Required(correlationId, nameof(correlationId), 128),
            TraceId = Required(traceId, nameof(traceId), 128),
            TraceParent = Truncate(traceParent, 256),
            TraceState = Truncate(traceState, 256),
            TraceContext = string.IsNullOrWhiteSpace(traceContext) ? "{}" : traceContext,
            IdempotencyKey = Required(idempotencyKey, nameof(idempotencyKey), 256),
            InputSnapshotHash = Required(inputSnapshotHash, nameof(inputSnapshotHash), 128),
            RequestPayload = string.IsNullOrWhiteSpace(requestPayload) ? "{}" : requestPayload,
            RandomSeed = randomSeed,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            MaxAttempts = maxAttempts > 0 ? maxAttempts : 1,
        };
    }

    public void MarkProcessing(Guid claimToken, string claimedBy, DateTimeOffset startedAtUtc)
    {
        Status = SimulationJobStatuses.Processing;
        ClaimToken = claimToken;
        ClaimedBy = Truncate(claimedBy, 128);
        ClaimedAtUtc = startedAtUtc.ToUniversalTime();
        StartedAtUtc ??= ClaimedAtUtc;
        UpdatedAtUtc = ClaimedAtUtc.Value;
        FailureCode = null;
        SafeError = null;
    }

    public void MarkCompleted(string resultJson, string engineVersion, string calculationVersion, DateTimeOffset completedAtUtc, int? actualRandomSeed = null)
    {
        Status = SimulationJobStatuses.Completed;
        ResultJson = string.IsNullOrWhiteSpace(resultJson) ? throw new ArgumentException("Value is required.", nameof(resultJson)) : resultJson;
        EngineVersion = Required(engineVersion, nameof(engineVersion), 128);
        CalculationVersion = Required(calculationVersion, nameof(calculationVersion), 128);
        if (actualRandomSeed.HasValue) RandomSeed = actualRandomSeed.Value; // generated + recorded; explicit `RandomSeed=0` remains valid
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
        UpdatedAtUtc = CompletedAtUtc.Value;
        FailureCode = null;
        SafeError = null;
        ClearClaim();
    }

    public void MarkFailed(string failureCode, string safeError, DateTimeOffset completedAtUtc, bool retryable = false)
    {
        Status = retryable && AttemptCount < MaxAttempts ? SimulationJobStatuses.Retrying : SimulationJobStatuses.Failed;
        FailureCode = Required(failureCode, nameof(failureCode), 128);
        SafeError = Required(SafeErrorMessage(safeError), nameof(safeError), 512);
        CompletedAtUtc = Status == SimulationJobStatuses.Failed ? completedAtUtc.ToUniversalTime() : null;
        UpdatedAtUtc = completedAtUtc.ToUniversalTime();
        ResultJson = null;
        ClearClaim();
    }

    public static string SafeErrorMessage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Simulation processing failed.";
        var trimmed = value.Trim();
        string[] sensitive = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "apikey", "api_key"];
        if (sensitive.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase))) return "Sensitive details omitted.";
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }

    private void ClearClaim()
    {
        ClaimedAtUtc = null;
        ClaimedBy = null;
        ClaimToken = null;
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value is required.", name);
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string? Truncate(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}

public static class SimulationJobStatuses
{
    public const string Queued = "queued";
    public const string Processing = "processing";
    public const string Retrying = "retrying";
    public const string Completed = "completed";
    public const string Failed = "failed";
}
