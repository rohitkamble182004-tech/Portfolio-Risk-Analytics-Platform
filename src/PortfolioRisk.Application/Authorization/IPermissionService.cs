namespace PortfolioRisk.Application.Authorization;

public interface IPermissionService
{
    Task<bool> HasPermissionAsync(Guid userId, Guid organizationId, string permission, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default);
    Task<bool> IsActiveMemberAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default);
}
