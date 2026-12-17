using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class EfCorePermissionService(PortfolioRiskDbContext dbContext) : IPermissionService
{
    public async Task<bool> HasPermissionAsync(Guid userId, Guid organizationId, string permission, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || organizationId == Guid.Empty || string.IsNullOrWhiteSpace(permission)) return false;
        var permissions = await GetPermissionsAsync(userId, organizationId, cancellationToken);
        return permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        if (!await IsActiveMemberAsync(userId, organizationId, cancellationToken)) return [];
        return await dbContext.UserRoles.IgnoreQueryFilters().AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.OrganizationId == organizationId)
            .Join(dbContext.RolePermissions.IgnoreQueryFilters().AsNoTracking(), ur => ur.RoleId, rp => rp.RoleId, (_, rp) => rp.PermissionId)
            .Join(dbContext.Permissions.IgnoreQueryFilters().AsNoTracking(), permissionId => permissionId, p => p.Id, (_, p) => p.Name)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        if (!await IsActiveMemberAsync(userId, organizationId, cancellationToken)) return [];
        return await dbContext.UserRoles.IgnoreQueryFilters().AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.OrganizationId == organizationId)
            .Join(dbContext.Roles.IgnoreQueryFilters().AsNoTracking(), ur => ur.RoleId, r => r.Id, (_, r) => r.Name)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsActiveMemberAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || organizationId == Guid.Empty) return false;
        var userActive = await dbContext.Users.IgnoreQueryFilters().AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);
        if (!userActive) return false;
        return await dbContext.OrganizationMembers.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.OrganizationId == organizationId && m.IsActive, cancellationToken);
    }
}
