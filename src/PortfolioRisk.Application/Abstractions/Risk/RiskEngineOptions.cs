namespace PortfolioRisk.Application.Abstractions.Risk;

public sealed class RiskEngineOptions
{
    public const string SectionName = "RiskEngine";
    public string GrpcAddress { get; set; } = "http://127.0.0.1:50051";
    public int HealthTimeoutSeconds { get; set; } = 5;
    public int DefaultDeadlineSeconds { get; set; } = 30;

    public void Validate()
    {
        if (!Uri.TryCreate(GrpcAddress, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("RiskEngine:GrpcAddress must be an absolute URI.");
        }
        if (HealthTimeoutSeconds <= 0) throw new InvalidOperationException("RiskEngine:HealthTimeoutSeconds must be positive.");
        if (DefaultDeadlineSeconds <= 0) throw new InvalidOperationException("RiskEngine:DefaultDeadlineSeconds must be positive.");
    }
}
