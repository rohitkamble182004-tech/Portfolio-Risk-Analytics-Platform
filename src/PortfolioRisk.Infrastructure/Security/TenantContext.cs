using PortfolioRisk.Application.Abstractions;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class TenantContext(ICurrentUser currentUser) : ICurrentTenant, ITenantContext
{
    private readonly AsyncLocal<SystemScope?> _systemScope = new();

    public Guid OrganizationId => OrganizationIdOrNull ?? throw new InvalidOperationException("No valid organization tenant claim.");
    public Guid? OrganizationIdOrNull => _systemScope.Value?.OrganizationId ?? currentUser.OrganizationId;
    Guid? ITenantContext.OrganizationId => OrganizationIdOrNull;
    public bool HasTenant => OrganizationIdOrNull.HasValue;
    public bool IsSystemContext => _systemScope.Value is not null;
    public string? SystemContextReason => _systemScope.Value?.Reason;
    public string? SystemContextName => SystemContextReason;
    public Guid? SystemActorUserId => _systemScope.Value?.ActorUserId ?? currentUser.UserId;
    bool ICurrentTenant.IsSystemContext => IsSystemContext;

    public IDisposable BeginSystemContext(string reason, Guid? actorUserId = null)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("System context requires a reason.", nameof(reason));
        var previous = _systemScope.Value;
        _systemScope.Value = new SystemScope(reason.Trim(), actorUserId ?? currentUser.UserId, OrganizationIdOrNull);
        return new ScopeRestorer(() => _systemScope.Value = previous);
    }

    private sealed record SystemScope(string Reason, Guid? ActorUserId, Guid? OrganizationId);

    private sealed class ScopeRestorer(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
