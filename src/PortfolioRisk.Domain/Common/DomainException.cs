namespace PortfolioRisk.Domain.Common;

public class DomainException : Exception
{
    public string ErrorCode { get; }

    public DomainException(string message, string errorCode = "domain_error")
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public DomainException(string message, Exception innerException, string errorCode = "domain_error")
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }
}
