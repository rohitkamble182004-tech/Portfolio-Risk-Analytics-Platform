using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using RequestContext = PortfolioRisk.Application.Authentication.RequestContext;

#pragma warning disable CS8602 // Dereference of a possibly null reference; Guid struct treated per project nullable config.
namespace PortfolioRisk.Infrastructure.Security;

public sealed class EfCoreOrganizationManagementService(PortfolioRiskDbContext dbContext) : IOrganizationManagementService
{
    public async Task AddMemberAsync(Guid organizationId, Guid userId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var exists = await dbContext.OrganizationMembers.IgnoreQueryFilters().AnyAsync(m => m.OrganizationId == organizationId && m.UserId == userId, cancellationToken);
        if (!exists)
        {
            dbContext.OrganizationMembers.Add(new OrganizationMember(organizationId, userId, DateTimeOffset.UtcNow));
        }
        AddAudit(organizationId, actorUserId, AuditActions.OrganizationMemberAdded, nameof(OrganizationMember), userId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(Guid organizationId, Guid userId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var member = await dbContext.OrganizationMembers.IgnoreQueryFilters().SingleOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId, cancellationToken);
        if (member is not null) dbContext.OrganizationMembers.Remove(member);
        AddAudit(organizationId, actorUserId, AuditActions.OrganizationMemberRemoved, nameof(OrganizationMember), userId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task AssignRoleAsync(Guid organizationId, Guid userId, Guid roleId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var exists = await dbContext.UserRoles.IgnoreQueryFilters().AnyAsync(ur => ur.OrganizationId == organizationId && ur.UserId == userId && ur.RoleId == roleId, cancellationToken);
        if (!exists) dbContext.UserRoles.Add(new UserRole(userId, roleId, organizationId));
        AddAudit(organizationId, actorUserId, AuditActions.RoleAssigned, nameof(UserRole), roleId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task RevokeRoleAsync(Guid organizationId, Guid userId, Guid roleId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var userRole = await dbContext.UserRoles.IgnoreQueryFilters().SingleOrDefaultAsync(ur => ur.OrganizationId == organizationId && ur.UserId == userId && ur.RoleId == roleId, cancellationToken);
        if (userRole is not null) dbContext.UserRoles.Remove(userRole);
        AddAudit(organizationId, actorUserId, AuditActions.RoleRevoked, nameof(UserRole), roleId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task ChangeMemberRoleAsync(Guid organizationId, Guid userId, string roleName, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var exists = await dbContext.UserRoles.IgnoreQueryFilters().AnyAsync(ur => ur.OrganizationId == organizationId && ur.UserId == userId && ur.Role.Name == roleName, cancellationToken);
        if (!exists)
        {
            var roleId = await dbContext.Roles.IgnoreQueryFilters().Where(r => r.Name == roleName).Select(r => r.Id).SingleOrDefaultAsync(cancellationToken);
            if (roleId == Guid.Empty) throw new DomainValidationException($"Role '{roleName}' not found.");
            dbContext.UserRoles.Add(new UserRole(userId, roleId, organizationId));
        }
        AddAudit(organizationId, actorUserId, AuditActions.RoleAssigned, nameof(UserRole), roleName, context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task ChangeRolePermissionsAsync(Guid roleId, IReadOnlyCollection<Guid> permissionIds, Guid actorUserId, Guid organizationId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.RolePermissions.IgnoreQueryFilters().Where(rp => rp.RoleId == roleId).ToListAsync(cancellationToken);
        dbContext.RolePermissions.RemoveRange(existing);
        foreach (var permissionId in permissionIds.Distinct())
        {
            dbContext.RolePermissions.Add(new RolePermission(roleId, permissionId));
        }
        AddAudit(organizationId, actorUserId, AuditActions.PermissionChanged, nameof(RolePermission), roleId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task RecordSecurityPolicyChangedAsync(Guid organizationId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        AddAudit(organizationId, actorUserId, AuditActions.SecurityPolicyChanged, "SecurityPolicy", organizationId.ToString(), context);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MemberDto>> ListMembersAsync(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var members = await dbContext.OrganizationMembers.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.OrganizationId == organizationId)
            .Join(
                dbContext.Users,
                member => member.UserId,
                user => user.Id,
                (member, user) => new MemberDto(
                    user.Id,
                    user.Email,
                    member.JoinedAtUtc,
                    member.IsActive,
                    null!))
            .ToListAsync(cancellationToken);
        return members;
    }

    private void AddAudit(Guid organizationId, Guid actorUserId, string action, string entityType, string entityId, RequestContextMetadata context)
    {
        dbContext.AuditLogs.Add(AuditLog.Create(new AuditEvent(
            action,
            entityType,
            entityId,
            organizationId,
            actorUserId,
            ActorType: "user",
            CorrelationId: context.CorrelationId,
            TraceId: context.TraceId,
            IpAddress: context.IpAddress,
            UserAgent: context.UserAgent,
            PayloadJson: "{}",
            OccurredAtUtc: DateTimeOffset.UtcNow)));
    }
}
