using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;
using Xunit;

namespace PortfolioRisk.Application.Tests;

public sealed class Phase4eRiskManagementTests
{
    private static readonly Guid OrganizationId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PortfolioId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void Risk_limit_supports_all_types_metrics_scope_threshold_operator_severity_dates_and_description()
    {
        var created = DateTimeOffset.UtcNow.AddDays(-2);
        var limit = RiskLimit.Create(OrganizationId, PortfolioId, RiskLimitScopes.Portfolio, " VaR ceiling ", RiskLimitTypes.VaR, "varDollar", 125_000m, RiskLimitOperators.GreaterThanOrEqual, RiskLimitSeverities.Critical, true, created, created.AddDays(3), "Daily VaR ceiling", UserId, created);

        limit.Scope.Should().Be(RiskLimitScopes.Portfolio);
        limit.PortfolioId.Should().Be(PortfolioId);
        limit.Name.Should().Be("VaR ceiling");
        limit.LimitType.Should().Be(RiskLimitTypes.VaR);
        limit.Metric.Should().Be("varDollar");
        limit.Threshold.Should().Be(125_000m);
        limit.ComparisonOperator.Should().Be(RiskLimitOperators.GreaterThanOrEqual);
        limit.Severity.Should().Be(RiskLimitSeverities.Critical);
        limit.Enabled.Should().BeTrue();
        limit.EffectiveFromUtc.Should().Be(created.ToUniversalTime());
        limit.EffectiveToUtc.Should().Be(created.AddDays(3).ToUniversalTime());
        limit.Description.Should().Be("Daily VaR ceiling");
        RiskLimitTypes.All.Should().Contain([RiskLimitTypes.VaR, RiskLimitTypes.CVaR, RiskLimitTypes.Volatility, RiskLimitTypes.Concentration, RiskLimitTypes.Drawdown, RiskLimitTypes.Exposure, RiskLimitTypes.Custom]);
    }

    [Fact]
    public void Risk_limit_organization_scope_and_effective_window_and_operators_are_enforced()
    {
        var at = DateTimeOffset.UtcNow;
        var organizationLimit = RiskLimit.Create(OrganizationId, PortfolioId, RiskLimitScopes.Organization, "Org-wide", RiskLimitTypes.Custom, "score", 10, RiskLimitOperators.LessThan, RiskLimitSeverities.Info, true, at.AddHours(-1), at.AddHours(1), null, UserId, at);
        organizationLimit.PortfolioId.Should().BeNull();
        organizationLimit.AppliesTo(OrganizationId, PortfolioId, at).Should().BeTrue();
        organizationLimit.AppliesTo(OrganizationId, Guid.NewGuid(), at).Should().BeTrue();
        organizationLimit.AppliesTo(Guid.NewGuid(), PortfolioId, at).Should().BeFalse();
        organizationLimit.AppliesTo(OrganizationId, PortfolioId, at.AddHours(2)).Should().BeFalse();
        organizationLimit.AppliesTo(OrganizationId, PortfolioId, at.AddHours(-2)).Should().BeFalse();

        organizationLimit.IsBreached(9m).Should().BeTrue();
        organizationLimit.IsBreached(10m).Should().BeFalse();
        RiskLimit.NormalizeOperator(">=").Should().Be(RiskLimitOperators.GreaterThanOrEqual);
        RiskLimit.NormalizeOperator("<=").Should().Be(RiskLimitOperators.LessThanOrEqual);
        RiskLimit.NormalizeOperator("==").Should().Be(RiskLimitOperators.Equal);
        RiskLimit.NormalizeOperator("!=").Should().Be(RiskLimitOperators.NotEqual);
    }

    [Fact]
    public void Risk_history_is_immutable_and_preserves_snapshot_provenance_correlation_trace_and_version()
    {
        var created = DateTimeOffset.UtcNow.AddMinutes(-1);
        var history = RiskHistory.Create(OrganizationId, PortfolioId, UserId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "simulation", "monte_carlo", "{\"x\":1}", "abc", "{\"varDollar\":12}", "calc-v1", "engine-v1", "CORRELATED_ARITHMETIC_NORMAL_V1", "daily_prices", "today", false, 0, 123, 42, ["w"], ["v"], "corr", "trace", "{}", "traceparent", "tracestate", created, created.AddSeconds(1));

        history.OrganizationId.Should().Be(OrganizationId);
        history.PortfolioId.Should().Be(PortfolioId);
        history.RequestSnapshotJson.Should().Be("{\"x\":1}");
        history.ResultSnapshotJson.Should().Be("{\"varDollar\":12}");
        history.RequestSnapshotHash.Should().Be("abc");
        history.CalculationVersion.Should().Be("calc-v1");
        history.EngineVersion.Should().Be("engine-v1");
        history.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        history.RandomSeed.Should().Be(0);
        history.ActualRandomSeed.Should().Be(123);
        history.CorrelationId.Should().Be("corr");
        history.TraceId.Should().Be("trace");
        history.TraceParent.Should().Be("traceparent");
        history.TraceState.Should().Be("tracestate");
        history.WarningsJson.Should().Contain("w");
        history.ValidationErrorsJson.Should().Contain("v");
        typeof(RiskHistory).GetProperties().Should().OnlyContain(p => p.SetMethod == null || !p.SetMethod.IsPublic);
        typeof(RiskHistory).GetConstructors().Should().NotContain(c => c.IsPublic);
    }

    [Fact]
    public void Breach_is_immutable_safe_and_idempotently_keyed_with_limit_and_history_snapshots()
    {
        var limit = MakeLimit(RiskLimitTypes.VaR, "varDollar", 100m, name: "password=hunter2");
        var history = MakeHistory("{\"varDollar\":150}");
        var breach = RiskLimitBreach.Create(limit, history, "varDollar", 150m, "password=hunter2; secret=abc", DateTimeOffset.UtcNow);

        breach.FailureCode.Should().Be("risk_limit_breached");
        breach.SafeMessage.Should().NotContain("hunter2").And.NotContain("password=").And.NotContain("secret=");
        breach.LimitName.Should().NotContain("hunter2").And.NotContain("password=");
        breach.IdempotencyKey.Should().Contain("risk.limit.breached").And.Contain(limit.Id.ToString("D")).And.Contain("varDollar");
        breach.OrganizationId.Should().Be(OrganizationId);
        breach.PortfolioId.Should().Be(PortfolioId);
        breach.RiskLimitId.Should().Be(limit.Id);
        breach.RiskHistoryId.Should().Be(history.Id);
        breach.SourceRiskCalculationId.Should().Be(history.SourceRiskCalculationId);
        breach.ActualValue.Should().Be(150m);
        breach.Threshold.Should().Be(100m);
        typeof(RiskLimitBreach).GetProperties().Should().OnlyContain(p => p.SetMethod == null || !p.SetMethod.IsPublic);
    }

    [Fact]
    public async Task Evaluation_emits_canonical_RiskLimitBreachedEvent_outbox_and_audit_for_breach_only()
    {
        var limit = MakeLimit(RiskLimitTypes.VaR, "varDollar", 100m);
        var repository = Substitute.For<IRiskLimitRepository>();
        repository.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([limit]);
        RiskLimitBreach? breach = null; OutboxMessage? outbox = null; AuditEvent? audit = null;
        repository.When(r => r.AddBreach(Arg.Any<RiskLimitBreach>())).Do(c => breach = c.Arg<RiskLimitBreach>());
        repository.When(r => r.AddOutboxMessage(Arg.Any<OutboxMessage>())).Do(c => outbox = c.Arg<OutboxMessage>());
        repository.When(r => r.AddAudit(Arg.Any<AuditEvent>())).Do(c => audit = c.Arg<AuditEvent>());
        var service = new RiskLimitEvaluationService(repository);
        var history = MakeHistory("{\"varDollar\":150,\"other\":1}");

        await service.EvaluateAsync(history, MakeCalculation(history), cancellationToken: CancellationToken.None);

        breach.Should().NotBeNull(); outbox.Should().NotBeNull(); audit.Should().NotBeNull();
        outbox!.MessageType.Should().Be(nameof(RiskLimitBreachedEvent));
        outbox.SchemaVersion.Should().Be(MessageSchema.Version);
        outbox.RoutingKey.Should().Be(RabbitMqContracts.RoutingRiskLimitBreached);
        outbox.PayloadHash.Should().Be(MessageSerialization.Sha256(outbox.PayloadJson));
        outbox.IdempotencyKey.Should().Be(breach!.IdempotencyKey);
        var payload = MessageSerialization.Deserialize<RiskLimitBreachedEvent>(outbox.PayloadJson);
        payload.BreachId.Should().Be(breach.Id); payload.RiskLimitId.Should().Be(limit.Id); payload.RiskHistoryId.Should().Be(history.Id); payload.SourceRiskCalculationId.Should().Be(history.SourceRiskCalculationId);
        payload.OrganizationId.Should().Be(OrganizationId); payload.PortfolioId.Should().Be(PortfolioId); payload.ActualValue.Should().Be(150m); payload.Threshold.Should().Be(100m); payload.FailureCode.Should().Be("risk_limit_breached");
        payload.CorrelationId.Should().Be(history.CorrelationId); payload.TraceId.Should().Be(history.TraceId); payload.RequestId.Should().Be(history.RequestId);
        payload.SafeMessage.Should().NotContain("password").And.NotContain("secret").And.NotContain("jwt");
        audit!.Action.Should().Be("risk.limit.breached");
    }

    [Fact]
    public async Task Evaluation_reads_var_cvar_volatility_drawdown_custom_concentration_exposure_and_simulation_metrics()
    {
        var history = MakeHistory("""
            {"varDollar":11,"varPct":12,"var":{"varDollar":13,"varPct":14},"cvarDollar":21,"cvarPct":22,"cvar":{"cvarDollar":23,"cvarPct":24},"annualizedVolatility":0.3,"maxDrawdown":0.2,"customScore":42,"initialValue":1000,"simulationVarDollar":999}
            """);
        var calc = MakeCalculation(history, holdingsWeightsJson: "[0.4,0.3,0.3]", portfolioValue: 2_000m);
        var cases = new (string Type, string Metric, decimal Threshold, string Json)[]
        {
            (RiskLimitTypes.VaR, RiskLimitMetrics.VaRDollar, 10m, ""),
            (RiskLimitTypes.VaR, RiskLimitMetrics.VaRPercent, 10m, ""),
            (RiskLimitTypes.CVaR, RiskLimitMetrics.CVaRDollar, 10m, ""),
            (RiskLimitTypes.CVaR, RiskLimitMetrics.CVaRPercent, 10m, ""),
            (RiskLimitTypes.Volatility, RiskLimitMetrics.AnnualizedVolatility, 0.1m, ""),
            (RiskLimitTypes.Drawdown, RiskLimitMetrics.MaxDrawdown, 0.1m, ""),
            (RiskLimitTypes.Custom, "customScore", 40m, ""),
            (RiskLimitTypes.Concentration, RiskLimitMetrics.Concentration, 0.3m, ""),
            (RiskLimitTypes.Exposure, RiskLimitMetrics.Exposure, 1_000m, ""),
        };
        foreach (var test in cases)
        {
            var repository = Substitute.For<IRiskLimitRepository>(); var breach = false;
            repository.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([MakeLimit(test.Type, test.Metric, test.Threshold)]);
            repository.When(r => r.AddBreach(Arg.Any<RiskLimitBreach>())).Do(_ => breach = true);
            await new RiskLimitEvaluationService(repository).EvaluateAsync(history, calc, cancellationToken: CancellationToken.None);
            breach.Should().BeTrue(test.Metric);
        }
    }

    [Fact]
    public async Task Evaluation_reads_simulation_shape_and_exposure_without_inventing_missing_metrics()
    {
        var repository = Substitute.For<IRiskLimitRepository>(); RiskLimitBreachedEvent? captured = null;
        repository.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([MakeLimit(RiskLimitTypes.VaR, RiskLimitMetrics.VaRDollar, 10m)]);
        repository.When(r => r.AddOutboxMessage(Arg.Any<OutboxMessage>())).Do(c => captured = MessageSerialization.Deserialize<RiskLimitBreachedEvent>(c.Arg<OutboxMessage>().PayloadJson));
        var simulationHistory = MakeHistory("{\"varDollar\":11,\"cvarDollar\":21,\"initialValue\":1000}");
        await new RiskLimitEvaluationService(repository).EvaluateAsync(simulationHistory, MakeCalculation(simulationHistory), cancellationToken: CancellationToken.None);
        captured.Should().NotBeNull(); captured!.ActualValue.Should().Be(11m); captured.Metric.Should().Be("varDollar");

        var absentRepository = Substitute.For<IRiskLimitRepository>(); var absent = false;
        absentRepository.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([MakeLimit(RiskLimitTypes.CVaR, "notPresent", -1m)]);
        // Truly missing metric: no invented numeric value; no breach.
        absentRepository.When(r => r.AddBreach(Arg.Any<RiskLimitBreach>())).Do(_ => absent = true);
        await new RiskLimitEvaluationService(absentRepository).EvaluateAsync(simulationHistory, MakeCalculation(simulationHistory), cancellationToken: CancellationToken.None);
        absent.Should().BeFalse();
    }

    [Fact]
    public async Task Evaluation_duplicate_is_suppressed_and_failure_never_propagates_or_leaks_raw_error()
    {
        var limit = MakeLimit(RiskLimitTypes.VaR, "varDollar", 100m);
        var repository = Substitute.For<IRiskLimitRepository>();
        repository.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([limit]);
        repository.BreachExistsAsync(OrganizationId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var duplicateService = new RiskLimitEvaluationService(repository); var history = MakeHistory("{\"varDollar\":150}");
        await duplicateService.EvaluateAsync(history, MakeCalculation(history), cancellationToken: CancellationToken.None);
        repository.DidNotReceive().AddBreach(Arg.Any<RiskLimitBreach>()); repository.DidNotReceive().AddOutboxMessage(Arg.Any<OutboxMessage>());

        var failing = Substitute.For<IRiskLimitRepository>();
        failing.ListForEvaluationAsync(OrganizationId, PortfolioId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([limit]);
        failing.When(r => r.BreachExistsAsync(OrganizationId, Arg.Any<string>(), Arg.Any<CancellationToken>())).Do(_ => throw new InvalidOperationException("password=hunter2 raw provider error"));
        AuditEvent? failureAudit = null; failing.When(r => r.AddAudit(Arg.Any<AuditEvent>())).Do(c => { var a = c.Arg<AuditEvent>(); if (a.Action == "risk.limits.evaluation_failed") failureAudit = a; });
        var failingService = new RiskLimitEvaluationService(failing);
        var act = () => failingService.EvaluateAsync(history, MakeCalculation(history), cancellationToken: CancellationToken.None);
        await act.Should().NotThrowAsync(); // output can't be blocked
        failureAudit.Should().NotBeNull(); failureAudit!.PayloadJson.Should().NotContain("hunter2").And.NotContain("password=").And.NotContain("raw provider error");
    }

    private static RiskLimit MakeLimit(string type, string metric, decimal threshold, string name = "Limit") => RiskLimit.Create(
        OrganizationId, PortfolioId, RiskLimitScopes.Portfolio, name, type, metric, threshold, RiskLimitOperators.GreaterThan, RiskLimitSeverities.Warning, true, DateTimeOffset.UtcNow.AddDays(-1), null, null, UserId, DateTimeOffset.UtcNow.AddDays(-1));

    private static RiskHistory MakeHistory(string resultJson) => RiskHistory.Create(
        OrganizationId, PortfolioId, UserId, Guid.NewGuid(), Guid.NewGuid(), null, "risk", "historical", "{}", "hash", resultJson, "calc-v1", "engine-v1", "NONE", "test", "test", false, null, null, 1, [], [], "corr", "trace", "{}", null, null, DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow);

    private static RiskCalculation MakeCalculation(RiskHistory history, string holdingsWeightsJson = "[]", decimal portfolioValue = 100_000m) => RiskCalculation.Create(
        OrganizationId, PortfolioId, Guid.NewGuid(), history.CorrelationId, history.TraceId, history.CalculationType, history.Method, history.CalculationVersion, "{}", history.RequestSnapshotHash, holdingsWeightsJson, "test", "test", false, 0.95m, 1, 252, portfolioValue, 0.05m, 0.05m, null, history.InitiatingUserId, DateTimeOffset.UtcNow, history.SimulationModel, history.EngineVersion);
}
