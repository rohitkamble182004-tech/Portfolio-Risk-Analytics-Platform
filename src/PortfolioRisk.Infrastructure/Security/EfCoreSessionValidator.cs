using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class EfCoreSessionValidator(PortfolioRiskDbContext dbContext) : ISessionValidator
{
    public async Task<bool> ValidateAsync(
        Guid userId,
        Guid organizationId,
        string securityStamp,
        Guid? sessionId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || organizationId == Guid.Empty || string.IsNullOrWhiteSpace(securityStamp)) return false;

        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || !user.IsActive || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal)) return false;

        var membership = await dbContext.OrganizationMembers.IgnoreQueryFilters().AnyAsync(m =>
            m.UserId == userId && m.OrganizationId == organizationId && m.IsActive, cancellationToken);
        if (!membership) return false;

        var organization = await dbContext.Organizations.AsNoTracking().AnyAsync(o => o.Id == organizationId && o.IsActive, cancellationToken);
        if (!organization) return false;

        if (sessionId.HasValue)
        {
            var now = DateTimeOffset.UtcNow;
            var sessionActive = await dbContext.RefreshTokens.IgnoreQueryFilters().AnyAsync(t =>
                t.TokenFamilyId == sessionId.Value &&
                t.UserId == userId &&
                t.OrganizationId == organizationId &&
                t.RevokedAtUtc == null &&
                t.ExpiresAtUtc > now, cancellationToken);
            if (!sessionActive) return false;
        }

        return true;
    }
}
