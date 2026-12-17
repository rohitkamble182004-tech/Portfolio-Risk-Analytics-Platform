using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.Authorization;

/// <summary>Organization member administration. All organization identifiers are supplied by trusted server-side callers.</summary>
public interface IOrganizationManagementService
{
    Task<IReadOnlyList<MemberDto>> ListMembersAsync(Guid organizationId, CancellationToken cancellationToken = default);
    Task AddMemberAsync(Guid organizationId, Guid userId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task ChangeMemberRoleAsync(Guid organizationId, Guid userId, string roleName, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task RemoveMemberAsync(Guid organizationId, Guid userId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task AssignRoleAsync(Guid organizationId, Guid userId, Guid roleId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task RevokeRoleAsync(Guid organizationId, Guid userId, Guid roleId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task ChangeRolePermissionsAsync(Guid roleId, IReadOnlyCollection<Guid> permissionIds, Guid actorUserId, Guid organizationId, RequestContextMetadata context, CancellationToken cancellationToken = default);
    Task RecordSecurityPolicyChangedAsync(Guid organizationId, Guid actorUserId, RequestContextMetadata context, CancellationToken cancellationToken = default);
}

public sealed record RequestContextMetadata(string? CorrelationId = null, string? TraceId = null, string? IpAddress = null, string? UserAgent = null);
