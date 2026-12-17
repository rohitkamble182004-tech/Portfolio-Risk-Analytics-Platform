using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests.AsyncProcessing;

public sealed class EfCoreOutboxStoreTests(Phase3PostgresFixture fixture) : IClassFixture<Phase3PostgresFixture>
{
    [Fact]
    public async Task Concurrent_claims_with_SKIP_LOCKED_are_disjoint_bounded_then_markPublished_is_duplicate_safe()
    {
        await ClearOutboxAsync();
        var organization = NewOrganization("Outbox");
        var otherOrganization = NewOrganization("Other");
        await using (var setup = fixture.CreateContext())
        {
            setup.Organizations.Add(organization); setup.Organizations.Add(otherOrganization); await setup.SaveChangesAsync();
        }

        var message1 = CreateMessage(organization.Id, createdAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        var message2 = CreateMessage(organization.Id, createdAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        var other = CreateMessage(otherOrganization.Id, createdAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        await using (var db = fixture.CreateContext()) { db.OutboxMessages.Add(message1); db.OutboxMessages.Add(message2); db.OutboxMessages.Add(other); await db.SaveChangesAsync(); }

        var now = DateTimeOffset.UtcNow;
        await using var firstDb = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        await using var secondDb = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        var firstStore = new EfCoreOutboxStore(firstDb);
        var secondStore = new EfCoreOutboxStore(secondDb);

        var batches = await Task.WhenAll(
            firstStore.ClaimPendingAsync(1, "worker-1", now, TimeSpan.FromSeconds(30)),
            secondStore.ClaimPendingAsync(1, "worker-2", now, TimeSpan.FromSeconds(30)));
        var claimed = batches.SelectMany(b => b).ToList();
        claimed.Should().HaveCount(2);
        claimed.Select(m => m.Id).Should().OnlyHaveUniqueItems();
        claimed.Should().OnlyContain(m => m.Status == OutboxMessageStatuses.Publishing && m.LockToken != null && m.LockedUntilUtc != null && m.AttemptCount == 1);

        var claimedMessage = claimed.First();
        var claimToken = claimedMessage.LockToken!.Value;
        await firstStore.MarkPublishedAsync(claimedMessage.Id, claimToken, DateTimeOffset.UtcNow);
        await firstStore.MarkPublishedAsync(claimedMessage.Id, claimToken, DateTimeOffset.UtcNow); // duplicate safe
        await firstDb.Entry(claimedMessage).ReloadAsync(); // `ExecuteUpdate` + claim reads: reload after `MarkPublished`

        await using var verifyDb = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        var published = await verifyDb.OutboxMessages.SingleAsync(m => m.Id == claimedMessage.Id);
        published.Status.Should().Be(OutboxMessageStatuses.Published);
        published.PublishedAtUtc.Should().NotBeNull();
        published.LockToken.Should().BeNull();
        published.LockedUntilUtc.Should().BeNull();
        published.LastError.Should().BeNull();
    }

    [Fact]
    public async Task Failed_messages_retry_release_claim_then_deadLetter_and_last_error_is_safe()
    {
        await ClearOutboxAsync();
        var organization = NewOrganization("Retry");
        await using (var setup = fixture.CreateContext()) { setup.Organizations.Add(organization); await setup.SaveChangesAsync(); }
        var message = CreateMessage(organization.Id, createdAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        await using (var db = fixture.CreateContext()) { db.OutboxMessages.Add(message); await db.SaveChangesAsync(); }

        await using var workDb = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        var store = new EfCoreOutboxStore(workDb);
        var claimed = (await store.ClaimPendingAsync(1, "retry-worker", DateTimeOffset.UtcNow, TimeSpan.FromSeconds(30))).Single();
        var retryAt = DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(500);
        await store.MarkFailedAsync(message.Id, claimed.LockToken!.Value, "ConnectionString=super-secret", retryAt);

        var retry = await workDb.OutboxMessages.IgnoreQueryFilters().SingleAsync(m => m.Id == message.Id);
        await workDb.Entry(retry).ReloadAsync(); // `ExecuteUpdate` doesn't mutate tracked claimed entity; reload `MarkFailed` result
        retry.Status.Should().Be(OutboxMessageStatuses.Retry);
        retry.AttemptCount.Should().Be(1);
        retry.NextAttemptAtUtc.Should().BeCloseTo(retryAt, TimeSpan.FromSeconds(1));
        retry.LastError.Should().NotContain("super-secret").And.NotContain("ConnectionString");
        retry.LockToken.Should().BeNull();
        retry.LockedUntilUtc.Should().BeNull();

        var claimedAgain = (await store.ClaimPendingAsync(1, "retry-worker", retryAt + TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30))).Single();
        await workDb.Entry(claimedAgain).ReloadAsync(); // `ExecuteUpdate` doesn't reload an already tracked `Retry` entity
        await store.MarkFailedAsync(message.Id, claimedAgain.LockToken!.Value, "poison", DateTimeOffset.UtcNow, deadLettered: true);
        var dead = await workDb.OutboxMessages.IgnoreQueryFilters().SingleAsync(m => m.Id == message.Id);
        await workDb.Entry(dead).ReloadAsync();
        dead.Status.Should().Be(OutboxMessageStatuses.DeadLettered);
        dead.LastError.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Expired_processing_lock_can_be_reclaimed_but_live_lock_cannot()
    {
        await ClearOutboxAsync();
        var organization = NewOrganization("Lease");
        await using (var setup = fixture.CreateContext()) { setup.Organizations.Add(organization); await setup.SaveChangesAsync(); }
        var message = CreateMessage(organization.Id, createdAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        await using (var db = fixture.CreateContext()) { db.OutboxMessages.Add(message); await db.SaveChangesAsync(); }

        await using var workDb = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        var store = new EfCoreOutboxStore(workDb);
        var claimedAt = DateTimeOffset.UtcNow;
        (await store.ClaimPendingAsync(1, "worker-a", claimedAt, TimeSpan.FromSeconds(1))).Should().ContainSingle();
        (await store.ClaimPendingAsync(1, "worker-b", claimedAt + TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1))).Should().BeEmpty();
        (await store.ClaimPendingAsync(1, "worker-b", claimedAt + TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1))).Should().ContainSingle(); // expired lease + attempt+1
    }

    [Fact]
    public async Task Tenant_isolation_and_safe_audit_are_enforced()
    {
        var organization = NewOrganization("Tenant");
        var other = NewOrganization("Other");
        await using (var setup = fixture.CreateContext()) { setup.Organizations.Add(organization); setup.Organizations.Add(other); await setup.SaveChangesAsync(); }

        var message = CreateMessage(organization.Id, createdAt: DateTimeOffset.UtcNow);
        var entityId = Guid.NewGuid().ToString();
        var audit = new AuditEvent("simulation.job.created", nameof(SimulationJob), entityId, organization.Id, Guid.NewGuid(), PayloadJson: "{\"password\":\"super-secret\"}");
        await using var db = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        db.OutboxMessages.Add(message); db.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(audit))); await db.SaveChangesAsync();

        await using var otherDb = fixture.CreateContext(TenantFor(other.Id));
        (await otherDb.OutboxMessages.AnyAsync(m => m.Id == message.Id)).Should().BeFalse();
        (await otherDb.AuditLogs.AnyAsync(a => a.EntityId == entityId)).Should().BeFalse();

        var safeAudit = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(a => a.EntityId == entityId);
        safeAudit.PayloadJson.Should().BeNull(); // sensitive keys fail closed; raw secret not persisted
    }

    private async Task ClearOutboxAsync()
    {
        await using var db = fixture.CreateContext(Phase3PostgresFixture.SystemTenant());
        await db.OutboxMessages.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    private static OutboxMessage CreateMessage(Guid organizationId, DateTimeOffset createdAt)
    {
        var payload = "{\"safe\":true}";
        return OutboxMessage.Create(organizationId, null, Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", null, null, nameof(RunMonteCarloSimulationCommand), RabbitMqContracts.RoutingSimulationRunMonteCarlo, MessageSchema.Version, payload, MessageSerialization.Sha256(payload), "key-" + Guid.NewGuid().ToString("N"), createdAt.ToUniversalTime());
    }

    private static Organization NewOrganization(string name)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        return new Organization(Guid.NewGuid(), name, name.ToLowerInvariant() + "-" + suffix, true, DateTimeOffset.UtcNow);
    }

    private static ITenantContext TenantFor(Guid organizationId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(organizationId); tenant.IsSystemContext.Returns(false); return tenant;
    }
}
