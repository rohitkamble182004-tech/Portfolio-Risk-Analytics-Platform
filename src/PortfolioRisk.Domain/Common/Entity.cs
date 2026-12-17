namespace PortfolioRisk.Domain.Common;

/// <summary>Base type for persistent domain entities. Phase 2 does not add persistence.</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
}

/// <summary>Alias retained for callers that expect an Entity base.</summary>
public abstract class DomainEntity : Entity
{
}
