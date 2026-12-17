using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using RequestContext = PortfolioRisk.Application.Authentication.RequestContext;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class EfCoreInviteService(
    PortfolioRiskDbContext dbContext,
    IInviteTokenService inviteTokenService) : IInviteService
{
    private static readonly TimeSpan InviteLifetime = TimeSpan.FromHours(72);

    public async Task<CreatedInviteDto> CreateAsync(
        Guid organizationId,
        string email,
        string role,
        Guid actorUserId,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = (email ?? string.Empty).Trim();
        if (normalizedEmail.Length == 0 || !normalizedEmail.Contains('@'))
            throw new DomainValidationException("A valid invite email is required.");
        if (!InviteRoles.All.Contains(role, StringComparer.Ordinal))
            throw new DomainValidationException("Unsupported invite role.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var organizationActive = await dbContext.Organizations.IgnoreQueryFilters()
            .AnyAsync(o => o.Id == organizationId && o.IsActive, cancellationToken);
        if (!organizationActive) throw new DomainValidationException("Organization is not available.");

        var actorActive = await dbContext.OrganizationMembers.IgnoreQueryFilters()
            .AnyAsync(m => m.OrganizationId == organizationId && m.UserId == actorUserId && m.IsActive, cancellationToken);
        if (!actorActive) throw new DomainValidationException("Actor is not an active organization member.");

        var rawToken = inviteTokenService.GenerateToken();
        var now = DateTimeOffset.UtcNow;
        var invite = new Invite(
            organizationId,
            normalizedEmail,
            role,
            inviteTokenService.HashToken(rawToken),
            now.Add(InviteLifetime),
            actorUserId,
            now);
        dbContext.Invites.Add(invite);
        AddAudit(organizationId, actorUserId, AuditActions.InviteCreated, invite.Id, context, now, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CreatedInviteDto(ToDto(invite, now), rawToken);
    }

    public async Task<IReadOnlyList<InviteDto>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var invites = await dbContext.Invites.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return invites.Select(i => ToDto(i, now)).ToArray();
    }

    public async Task RevokeAsync(
        Guid organizationId,
        Guid inviteId,
        Guid actorUserId,
        RequestContext context,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var invite = await dbContext.Invites.IgnoreQueryFilters()
            .SingleOrDefaultAsync(i => i.Id == inviteId && i.OrganizationId == organizationId, cancellationToken);
        if (invite is null) throw new DomainValidationException("Invite was not found.");

        var now = DateTimeOffset.UtcNow;
        invite.Revoke(now);
        AddAudit(organizationId, actorUserId, AuditActions.InviteRevoked, invite.Id, context, now, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public static InviteDto ToDto(Invite invite, DateTimeOffset now) => new(
        invite.Id,
        invite.OrganizationId,
        invite.Email,
        invite.Role,
        invite.ExpiresAtUtc,
        invite.UsedAtUtc,
        invite.RevokedAtUtc,
        invite.CreatedAtUtc,
        invite.Status(now));

    private void AddAudit(
        Guid organizationId,
        Guid actorUserId,
        string action,
        Guid inviteId,
        RequestContext context,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        dbContext.AuditLogs.Add(AuditLog.Create(new AuditEvent(
            action,
            nameof(Invite),
            inviteId.ToString(),
            organizationId,
            actorUserId,
            "user",
            context.CorrelationId,
            context.TraceId,
            context.IpAddress,
            context.UserAgent,
            "{}",
            now)));
    }
}
