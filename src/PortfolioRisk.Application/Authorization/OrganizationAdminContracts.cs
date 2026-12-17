namespace PortfolioRisk.Application.Authorization;

public sealed record MemberDto(
    Guid UserId,
    string Email,
    DateTimeOffset JoinedAtUtc,
    bool IsActive,
    IReadOnlyList<string> Roles);

public sealed record InviteDto(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string Role,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? UsedAtUtc,
    DateTimeOffset? RevokedAtUtc,
    DateTimeOffset CreatedAtUtc,
    string Status);

public sealed record CreatedInviteDto(InviteDto Invite, string Token);

public static class InviteRoles
{
    public static readonly IReadOnlyList<string> All =
    [
        RoleNames.OrganizationAdmin,
        RoleNames.Member,
        RoleNames.Auditor,
    ];
}

public interface IInviteService
{
    Task<CreatedInviteDto> CreateAsync(
        Guid organizationId,
        string email,
        string role,
        Guid actorUserId,
        Authentication.RequestContext context,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InviteDto>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default);

    Task RevokeAsync(
        Guid organizationId,
        Guid inviteId,
        Guid actorUserId,
        Authentication.RequestContext context,
        CancellationToken cancellationToken = default);
}
