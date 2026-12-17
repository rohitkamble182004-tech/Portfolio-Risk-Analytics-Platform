namespace PortfolioRisk.Application.Authentication;

/// <summary>
/// Validates verified token claims against currently persisted identity, membership, and session state.
/// No caller-controlled tenant or user selection is accepted; all values originate from verified claims.
/// </summary>
public interface ISessionValidator
{
    Task<bool> ValidateAsync(
        Guid userId,
        Guid organizationId,
        string securityStamp,
        Guid? sessionId,
        CancellationToken cancellationToken = default);
}
