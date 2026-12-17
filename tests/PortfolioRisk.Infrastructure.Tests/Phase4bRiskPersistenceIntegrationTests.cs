using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.RiskOrchestration;
using Xunit;

using DomainSimulationResult = PortfolioRisk.Domain.SimulationResult;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase4bRiskPersistenceIntegrationTests(Phase3PostgresFixture fixture) : IClassFixture<Phase3PostgresFixture>
{
    [Fact]
    public async Task Additive_risk_calculation_and_simulation_results_persist_traceability_atomic_audit_and_tenant_filters()
    {
        var organization = NewOrganization("RiskPersistence");
        var otherOrganization = NewOrganization("RiskPersistenceOther");
        var portfolio = Portfolio.Create(organization.Id, "Risk", null, "USD", null, DateTimeOffset.UtcNow);
        var requestId = Guid.NewGuid();
        var correlationId = "corr-phase4b-persistence";
        var traceId = "trace-phase4b-persistence";
        var initiatingUserId = Guid.NewGuid();

        await using (var setup = fixture.CreateContext())
        {
            setup.Organizations.Add(organization);
            setup.Organizations.Add(otherOrganization);
            setup.Portfolios.Add(portfolio);
            await setup.SaveChangesAsync();
        }

        await using var db = fixture.CreateContext(TenantFor(organization.Id));
        var repository = new EfCoreRiskCalculationRepository(db);
        var calculation = RiskCalculation.Create(
            organization.Id,
            portfolio.Id,
            requestId,
            correlationId,
            traceId,
            "simulation",
            "monte_carlo",
            calculationVersion: "legacy-python-1",
            inputSnapshotJson: "{\"tickers\":[\"AAA\"],\"weights\":[1],\"randomSeed\":0}",
            inputSnapshotHash: new string('a', 64),
            holdingsWeightsSnapshotJson: "[{\"ticker\":\"AAA\",\"weight\":1}]",
            marketDataSource: "not_loaded",
            marketDataAsOfReference: "not_loaded",
            marketDataIsSynthetic: false,
            confidenceLevel: .95m,
            timeHorizon: 30,
            lookbackDays: 252,
            portfolioValue: 100_000m,
            riskFreeRate: .05m,
            minimumAcceptableReturn: .05m,
            randomSeed: 0,
            initiatingUserId: initiatingUserId,
            createdAtUtc: DateTimeOffset.UtcNow,
            simulationModel: "CORRELATED_ARITHMETIC_NORMAL_V1",
            engineVersion: "unknown");

        calculation.MarkCompleted(
            "1.0.0-phase2",
            "legacy-python-1",
            resultJson: "{\"numSimulations\":100,\"timeHorizon\":30,\"finalValues\":{\"p5\":1}}",
            warnings: ["simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM"],
            validationErrors: [],
            durationMs: 12,
            simulationModel: "CORRELATED_ARITHMETIC_NORMAL_V1",
            completedAtUtc: DateTimeOffset.UtcNow,
            randomSeed: 0,
            marketDataAsOfReference: "2024-12-31",
            marketDataSource: "daily_prices",
            marketDataIsSynthetic: false);

        repository.Add(calculation);
        var domainSimulationResult = DomainSimulationResult.Create(
            calculation.Id,
            organization.Id,
            numSimulations: 100,
            timeHorizon: 30,
            initialValue: 100_000m,
            finalValuesJson: "{\"p5\":95,\"p10\":96,\"p25\":98,\"p50\":100,\"p75\":102,\"p90\":104,\"p95\":105}",
            varDollar: 5_000m,
            cVarDollar: 7_000m,
            probabilityOfLoss: .42m,
            expectedFinalValue: 100_500m,
            pathsSampleJson: "[[100,100.5]]",
            actualRandomSeed: 0,
            createdAtUtc: DateTimeOffset.UtcNow);
        repository.AddSimulationResult(domainSimulationResult);
        repository.AddAudit(new AuditEvent(
            RiskAuditActions.SimulationCompleted,
            nameof(RiskCalculation),
            calculation.Id.ToString(),
            organization.Id,
            initiatingUserId,
            CorrelationId: correlationId,
            TraceId: traceId,
            PayloadJson: "{\"actualRandomSeed\":\"0\",\"password\":\"super-secret\"}", // sanitizer must fail closed, not scrub+keep secrets
            OccurredAtUtc: DateTimeOffset.UtcNow));
        await repository.SaveChangesAsync();

        var persisted = await repository.FindAsync(calculation.Id, organization.Id);
        persisted.Should().NotBeNull();
        persisted!.OrganizationId.Should().Be(organization.Id);
        persisted.PortfolioId.Should().Be(portfolio.Id);
        persisted.RequestId.Should().Be(requestId);
        persisted.CorrelationId.Should().Be(correlationId);
        persisted.TraceId.Should().Be(traceId);
        persisted.CalculationType.Should().Be("simulation");
        persisted.Method.Should().Be("monte_carlo");
        persisted.Status.Should().Be(RiskCalculationStatuses.Completed);
        persisted.CalculationVersion.Should().Be("legacy-python-1");
        persisted.EngineVersion.Should().Be("1.0.0-phase2");
        persisted.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        persisted.InputSnapshotJson.Should().Contain("randomSeed");
        persisted.InputSnapshotHash.Should().Be(new string('a', 64));
        persisted.HoldingsWeightsSnapshotJson.Should().Contain("AAA");
        persisted.MarketDataSource.Should().Be("daily_prices");
        persisted.MarketDataAsOfReference.Should().Be("2024-12-31");
        persisted.MarketDataIsSynthetic.Should().BeFalse();
        persisted.ConfidenceLevel.Should().Be(.95m);
        persisted.TimeHorizon.Should().Be(30);
        persisted.LookbackDays.Should().Be(252);
        persisted.PortfolioValue.Should().Be(100_000m);
        persisted.RiskFreeRate.Should().Be(.05m);
        persisted.MinimumAcceptableReturn.Should().Be(.05m);
        persisted.RandomSeed.Should().Be(0);
        persisted.ResultJson.Should().Contain("numSimulations");
        persisted.WarningsJson.Should().Contain("CORRELATED_ARITHMETIC_NORMAL_V1");
        persisted.ValidationErrorsJson.Should().Be("[]");
        persisted.DurationMs.Should().Be(12);
        persisted.InitiatingUserId.Should().Be(initiatingUserId);
        persisted.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        persisted.CompletedAtUtc.Should().NotBeNull();
        (await repository.ListAsync(organization.Id)).Should().ContainSingle(c => c.Id == calculation.Id);
        (await repository.FindAsync(calculation.Id, otherOrganization.Id)).Should().BeNull();
        (await repository.ListAsync(otherOrganization.Id)).Should().BeEmpty();

        var simulation = await db.SimulationResults.SingleAsync(s => s.Id == domainSimulationResult.Id);
        simulation.OrganizationId.Should().Be(organization.Id);
        simulation.RiskCalculationId.Should().Be(calculation.Id);
        simulation.NumSimulations.Should().Be(100);
        simulation.TimeHorizon.Should().Be(30);
        simulation.InitialValue.Should().Be(100_000m);
        simulation.FinalValuesJson.Should().Contain("p50");
        simulation.VarDollar.Should().Be(5_000m);
        simulation.CVarDollar.Should().Be(7_000m);
        simulation.ProbabilityOfLoss.Should().Be(.42m);
        simulation.ExpectedFinalValue.Should().Be(100_500m);
        simulation.PathsSampleJson.Should().Contain("100.5");
        simulation.ActualRandomSeed.Should().Be(0);
        simulation.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);

        await using var otherDb = fixture.CreateContext(TenantFor(otherOrganization.Id));
        (await otherDb.RiskCalculations.AnyAsync(c => c.Id == calculation.Id)).Should().BeFalse();
        (await otherDb.SimulationResults.AnyAsync(s => s.Id == domainSimulationResult.Id)).Should().BeFalse();

        var audit = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(a =>
            a.Action == RiskAuditActions.SimulationCompleted && a.EntityId == calculation.Id.ToString() && a.CorrelationId == correlationId);
        audit.OrganizationId.Should().Be(organization.Id);
        audit.ActorUserId.Should().Be(initiatingUserId);
        audit.TraceId.Should().Be(traceId);
        audit.PayloadJson.Should().BeNull(); // EfCoreAuditStore.Sanitize fails closed for sensitive keys; raw secrets never persist
    }

    [Fact]
    public async Task Failed_calculation_persistence_keeps_safe_error_validation_warnings_duration_provenance_and_failed_audit()
    {
        var organization = NewOrganization("RiskFailed");
        await using var setup = fixture.CreateContext();
        setup.Organizations.Add(organization);
        await setup.SaveChangesAsync();

        await using var db = fixture.CreateContext(TenantFor(organization.Id));
        var repository = new EfCoreRiskCalculationRepository(db);
        var calculation = RiskCalculation.Create(
            organization.Id, null, Guid.NewGuid(), "corr-failed", "trace-failed", "risk_metrics", "historical", "legacy-python-1",
            "{}", new string('b', 64), "[]", "daily_prices", "2024-12-31", false, .95m, 1, 252, 100m, .05m, .05m, null, Guid.NewGuid(), DateTimeOffset.UtcNow);
        calculation.SetMarketDataProvenance("daily_prices", "2024-12-31", true);
        calculation.MarkFailed("insufficient_data", "Insufficient price history.", ["safe validation detail"], ["safe warning"], 3, DateTimeOffset.UtcNow);
        repository.Add(calculation);
        repository.AddAudit(new AuditEvent(RiskAuditActions.RiskCalculationFailed, nameof(RiskCalculation), calculation.Id.ToString(), organization.Id, Guid.NewGuid(), CorrelationId: "corr-failed", TraceId: "trace-failed", PayloadJson: "{\"failureCode\":\"insufficient_data\"}"));
        await repository.SaveChangesAsync();

        var persisted = await repository.FindAsync(calculation.Id, organization.Id);
        persisted!.Status.Should().Be(RiskCalculationStatuses.Failed);
        persisted.FailureCode.Should().Be("insufficient_data");
        persisted.SafeError.Should().Be("Insufficient price history.");
        persisted.ValidationErrorsJson.Should().Contain("safe validation detail");
        persisted.WarningsJson.Should().Contain("safe warning");
        persisted.DurationMs.Should().Be(3);
        persisted.MarketDataIsSynthetic.Should().BeTrue(); // provenance is retained even when approved calculation is blocked
        persisted.ResultJson.Should().BeNull();
        (await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.Action == RiskAuditActions.RiskCalculationFailed && a.EntityId == calculation.Id.ToString())).Should().BeTrue();
    }

    private static Organization NewOrganization(string name)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        return new Organization(Guid.NewGuid(), name, name.ToLowerInvariant() + "-" + suffix, true, DateTimeOffset.UtcNow);
    }

    private static ITenantContext TenantFor(Guid organizationId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(organizationId);
        tenant.IsSystemContext.Returns(false);
        return tenant;
    }
}
