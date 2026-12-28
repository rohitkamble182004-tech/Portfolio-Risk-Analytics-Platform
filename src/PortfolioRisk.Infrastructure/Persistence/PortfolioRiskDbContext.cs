using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Infrastructure.MarketData.Capabilities;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Infrastructure.Persistence;

public sealed partial class PortfolioRiskDbContext(
    DbContextOptions<PortfolioRiskDbContext> options,
    ITenantContext tenantContext) : DbContext(options)
{
    private readonly ITenantContext _tenantContext = tenantContext;

    public DbSet<Portfolio> Portfolios => Set<Portfolio>();
    public DbSet<Holding> Holdings => Set<Holding>();
    public DbSet<RiskCalculation> RiskCalculations => Set<RiskCalculation>();
    public DbSet<SimulationResult> SimulationResults => Set<SimulationResult>();
    public DbSet<RiskHistory> RiskHistory => Set<RiskHistory>();
    public DbSet<RiskLimit> RiskLimits => Set<RiskLimit>();
    public DbSet<RiskLimitBreach> RiskLimitBreaches => Set<RiskLimitBreach>();
    public DbSet<SimulationJob> SimulationJobs => Set<SimulationJob>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<global::PortfolioRisk.Domain.Security> Securities => Set<global::PortfolioRisk.Domain.Security>();
    public DbSet<DailyPrice> DailyPrices => Set<DailyPrice>();
    public DbSet<PortfolioTransaction> PortfolioTransactions => Set<PortfolioTransaction>();

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<CapabilityEntity> CapabilityEntities => Set<CapabilityEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureExistingSchema(modelBuilder);
        ConfigureIdentitySchema(modelBuilder);
        ConfigureRiskOrchestrationSchema(modelBuilder);
        ConfigurePhase4eRiskManagementSchema(modelBuilder);
        ConfigurePhase4dAsyncSchema(modelBuilder);
        ConfigureMultiAssetSchema(modelBuilder);
    }

    private void ConfigureExistingSchema(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Portfolio>(entity =>
        {
            entity.ToTable("portfolios");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasColumnType("character varying(128)").IsRequired();
            entity.Property(e => e.Value).HasColumnName("value").HasColumnType("numeric(18,4)");
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at").HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at").HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
            entity.Property(e => e.Description).HasColumnName("description").HasColumnType("text");
            entity.Property(e => e.Currency).HasColumnName("currency").HasColumnType("character varying(10)").IsRequired();
            entity.Property(e => e.Benchmark).HasColumnName("benchmark").HasColumnType("character varying(100)");
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_portfolios_organizations_OrganizationId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_portfolios_OrganizationId");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<Holding>(entity =>
        {
            entity.ToTable("holdings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Ticker).HasColumnName("ticker").HasColumnType("character varying(10)").IsRequired();
            entity.Property(e => e.Weight).HasColumnName("weight").HasColumnType("numeric(10,6)").HasDefaultValue(0m);
            entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(18,6)");
            entity.Property(e => e.AvgCost).HasColumnName("avg_cost").HasColumnType("numeric(18,6)");
            entity.Property(e => e.AssetClass).HasColumnName("asset_class").HasColumnType("character varying(50)").IsRequired().HasDefaultValue("equity");
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne(e => e.Portfolio).WithMany(p => p.Holdings).HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("holdings_portfolio_id_fkey");
            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_holdings_organizations_OrganizationId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_holdings_OrganizationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId }).HasDatabaseName("IX_holdings_OrganizationId_PortfolioId");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<global::PortfolioRisk.Domain.Security>(entity =>
        {
            entity.ToTable("securities");
            entity.HasKey(e => e.Ticker);
            entity.Property(e => e.Ticker).HasColumnName("ticker").HasColumnType("character varying(10)").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasColumnType("character varying(256)");
            entity.Property(e => e.Exchange).HasColumnName("exchange").HasColumnType("character varying(32)");
            entity.Property(e => e.Currency).HasColumnName("currency").HasColumnType("character varying(8)").IsRequired();
            entity.Property(e => e.LastSyncedAt).HasColumnName("last_synced_at").HasColumnType("timestamp with time zone");
        });

        modelBuilder.Entity<DailyPrice>(entity =>
        {
            entity.ToTable("daily_prices");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(e => e.Ticker).HasColumnName("ticker").HasColumnType("character varying(10)").IsRequired();
            entity.Property(e => e.Date).HasColumnName("date").HasColumnType("date");
            entity.Property(e => e.Open).HasColumnName("open").HasColumnType("double precision");
            entity.Property(e => e.High).HasColumnName("high").HasColumnType("double precision");
            entity.Property(e => e.Low).HasColumnName("low").HasColumnType("double precision");
            entity.Property(e => e.Close).HasColumnName("close").HasColumnType("double precision");
            entity.Property(e => e.Volume).HasColumnName("volume").HasColumnType("double precision");
            entity.Property(e => e.AdjClose).HasColumnName("adj_close").HasColumnType("double precision");
            entity.HasOne(e => e.Security).WithMany(s => s.Prices).HasForeignKey(e => e.Ticker).OnDelete(DeleteBehavior.Cascade).HasConstraintName("daily_prices_ticker_fkey");
            entity.HasIndex(e => new { e.Ticker, e.Date }).IsUnique().HasDatabaseName("daily_prices_ticker_date_key");
        });

        modelBuilder.Entity<PortfolioTransaction>(entity =>
        {
            entity.ToTable("portfolio_transactions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.Ticker).HasColumnName("ticker").HasMaxLength(16).IsRequired();
            entity.Property(e => e.Side).HasColumnName("side").HasMaxLength(16).IsRequired();
            entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.Price).HasColumnName("price").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.Fees).HasColumnName("fees").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.TradeDate).HasColumnName("trade_date").HasColumnType("date").IsRequired();
            entity.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(500);
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.IsDeleted).HasColumnName("is_deleted").IsRequired();
            entity.Property(e => e.DeletedAtUtc).HasColumnName("deleted_at_utc");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.TradeDate }).HasDatabaseName("ix_portfolio_transactions_org_portfolio_date");
            entity.HasIndex(e => e.PortfolioId).HasDatabaseName("ix_portfolio_transactions_portfolio_id");
        });
    }

    private void ConfigureRiskOrchestrationSchema(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RiskCalculation>(entity =>
        {
            entity.ToTable("risk_calculations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid");
            entity.Property(e => e.RequestId).HasColumnName("request_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.CalculationType).HasColumnName("calculation_type").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Method).HasColumnName("method").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.CalculationVersion).HasColumnName("calculation_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.EngineVersion).HasColumnName("engine_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.SimulationModel).HasColumnName("simulation_model").HasMaxLength(128).IsRequired();
            entity.Property(e => e.InputSnapshotJson).HasColumnName("input_snapshot_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.InputSnapshotHash).HasColumnName("input_snapshot_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.HoldingsWeightsSnapshotJson).HasColumnName("holdings_weights_snapshot_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.MarketDataSource).HasColumnName("market_data_source").HasMaxLength(128).IsRequired();
            entity.Property(e => e.MarketDataAsOfReference).HasColumnName("market_data_as_of_reference").HasMaxLength(256).IsRequired();
            entity.Property(e => e.MarketDataIsSynthetic).HasColumnName("market_data_is_synthetic").IsRequired();
            entity.Property(e => e.ConfidenceLevel).HasColumnName("confidence_level").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.TimeHorizon).HasColumnName("time_horizon").IsRequired();
            entity.Property(e => e.LookbackDays).HasColumnName("lookback_days").IsRequired();
            entity.Property(e => e.PortfolioValue).HasColumnName("portfolio_value").HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.RiskFreeRate).HasColumnName("risk_free_rate").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.MinimumAcceptableReturn).HasColumnName("minimum_acceptable_return").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.RandomSeed).HasColumnName("random_seed");
            entity.Property(e => e.ResultJson).HasColumnName("result_json").HasColumnType("jsonb");
            entity.Property(e => e.WarningsJson).HasColumnName("warnings_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.ValidationErrorsJson).HasColumnName("validation_errors_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms").IsRequired();
            entity.Property(e => e.InitiatingUserId).HasColumnName("initiating_user_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.CompletedAtUtc).HasColumnName("completed_at_utc");
            entity.Property(e => e.FailureCode).HasColumnName("failure_code").HasMaxLength(128);
            entity.Property(e => e.SafeError).HasColumnName("safe_error").HasMaxLength(512);
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_calculations_organizations_OrganizationId");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_risk_calculations_portfolios_PortfolioId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_risk_calculations_OrganizationId");
            entity.HasIndex(e => e.PortfolioId).HasDatabaseName("IX_risk_calculations_PortfolioId");
            entity.HasIndex(e => e.RequestId).IsUnique().HasDatabaseName("IX_risk_calculations_RequestId");
            entity.HasIndex(e => e.InputSnapshotHash).HasDatabaseName("IX_risk_calculations_InputSnapshotHash");
            entity.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("IX_risk_calculations_CreatedAtUtc");
            entity.HasIndex(e => new { e.OrganizationId, e.CreatedAtUtc }).HasDatabaseName("IX_risk_calculations_OrganizationId_CreatedAtUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<SimulationResult>(entity =>
        {
            entity.ToTable("simulation_results");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.RiskCalculationId).HasColumnName("risk_calculation_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.NumSimulations).HasColumnName("num_simulations").IsRequired();
            entity.Property(e => e.TimeHorizon).HasColumnName("time_horizon").IsRequired();
            entity.Property(e => e.InitialValue).HasColumnName("initial_value").HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.FinalValuesJson).HasColumnName("final_values_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.VarDollar).HasColumnName("var_dollar").HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.CVarDollar).HasColumnName("cvar_dollar").HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.ProbabilityOfLoss).HasColumnName("probability_of_loss").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.ExpectedFinalValue).HasColumnName("expected_final_value").HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.PathsSampleJson).HasColumnName("paths_sample_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.ActualRandomSeed).HasColumnName("actual_random_seed").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.HasOne<RiskCalculation>().WithMany().HasForeignKey(e => e.RiskCalculationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_simulation_results_risk_calculations_RiskCalculationId");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_simulation_results_organizations_OrganizationId");
            entity.HasIndex(e => e.RiskCalculationId).IsUnique().HasDatabaseName("IX_simulation_results_RiskCalculationId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_simulation_results_OrganizationId");
            entity.HasIndex(e => new { e.OrganizationId, e.CreatedAtUtc }).HasDatabaseName("IX_simulation_results_OrganizationId_CreatedAtUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });
    }

    private void ConfigurePhase4eRiskManagementSchema(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RiskHistory>(entity =>
        {
            entity.ToTable("risk_history");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id");
            entity.Property(e => e.InitiatingUserId).HasColumnName("initiating_user_id").IsRequired();
            entity.Property(e => e.RequestId).HasColumnName("request_id").IsRequired();
            entity.Property(e => e.SourceRiskCalculationId).HasColumnName("source_risk_calculation_id").IsRequired();
            entity.Property(e => e.SourceSimulationResultId).HasColumnName("source_simulation_result_id");
            entity.Property(e => e.CalculationType).HasColumnName("calculation_type").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Method).HasColumnName("method").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.RequestSnapshotJson).HasColumnName("request_snapshot_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.RequestSnapshotHash).HasColumnName("request_snapshot_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.ResultSnapshotJson).HasColumnName("result_snapshot_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.CalculationVersion).HasColumnName("calculation_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.EngineVersion).HasColumnName("engine_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.SimulationModel).HasColumnName("simulation_model").HasMaxLength(128).IsRequired();
            entity.Property(e => e.MarketDataSource).HasColumnName("market_data_source").HasMaxLength(128).IsRequired();
            entity.Property(e => e.MarketDataAsOfReference).HasColumnName("market_data_as_of_reference").HasMaxLength(256).IsRequired();
            entity.Property(e => e.MarketDataIsSynthetic).HasColumnName("market_data_is_synthetic").IsRequired();
            entity.Property(e => e.RandomSeed).HasColumnName("random_seed");
            entity.Property(e => e.ActualRandomSeed).HasColumnName("actual_random_seed");
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms").IsRequired();
            entity.Property(e => e.WarningsJson).HasColumnName("warnings_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.ValidationErrorsJson).HasColumnName("validation_errors_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceContext).HasColumnName("trace_context").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.TraceParent).HasColumnName("trace_parent").HasMaxLength(256);
            entity.Property(e => e.TraceState).HasColumnName("trace_state").HasMaxLength(256);
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.CompletedAtUtc).HasColumnName("completed_at_utc").IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_history_organizations_OrganizationId");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_history_portfolios_PortfolioId");
            entity.HasOne<RiskCalculation>().WithMany().HasForeignKey(e => e.SourceRiskCalculationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_history_risk_calculations_SourceRiskCalculationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.CreatedAtUtc }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_CreatedAtUtc");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.Method }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_Method");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.CalculationType }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_CalculationType");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.Status }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_Status");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.CorrelationId }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_CorrelationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.RequestId }).HasDatabaseName("IX_risk_history_OrganizationId_PortfolioId_RequestId");
            entity.HasIndex(e => new { e.OrganizationId, e.SourceRiskCalculationId, e.CalculationType }).IsUnique().HasDatabaseName("IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType");
            entity.HasIndex(e => e.CompletedAtUtc).HasDatabaseName("IX_risk_history_CompletedAtUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<RiskLimit>(entity =>
        {
            entity.ToTable("risk_limits");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id");
            entity.Property(e => e.Scope).HasColumnName("scope").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(128).IsRequired();
            entity.Property(e => e.LimitType).HasColumnName("limit_type").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Metric).HasColumnName("metric").HasMaxLength(128).IsRequired();
            entity.Property(e => e.Threshold).HasColumnName("threshold").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.ComparisonOperator).HasColumnName("comparison_operator").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Severity).HasColumnName("severity").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
            entity.Property(e => e.EffectiveFromUtc).HasColumnName("effective_from_utc").IsRequired();
            entity.Property(e => e.EffectiveToUtc).HasColumnName("effective_to_utc");
            entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(512).IsRequired();
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_limits_organizations_OrganizationId");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_limits_portfolios_PortfolioId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_risk_limits_OrganizationId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId }).HasDatabaseName("IX_risk_limits_OrganizationId_PortfolioId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.Name }).IsUnique().HasDatabaseName("IX_risk_limits_OrganizationId_PortfolioId_Name");
            entity.HasIndex(e => new { e.OrganizationId, e.Enabled }).HasDatabaseName("IX_risk_limits_OrganizationId_Enabled");
            entity.HasIndex(e => e.EffectiveFromUtc).HasDatabaseName("IX_risk_limits_EffectiveFromUtc");
            entity.HasIndex(e => e.EffectiveToUtc).HasDatabaseName("IX_risk_limits_EffectiveToUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<RiskLimitBreach>(entity =>
        {
            entity.ToTable("risk_limit_breaches");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").IsRequired();
            entity.Property(e => e.RiskLimitId).HasColumnName("risk_limit_id").IsRequired();
            entity.Property(e => e.RiskHistoryId).HasColumnName("risk_history_id").IsRequired();
            entity.Property(e => e.SourceRiskCalculationId).HasColumnName("source_risk_calculation_id").IsRequired();
            entity.Property(e => e.RequestId).HasColumnName("request_id").IsRequired();
            entity.Property(e => e.InitiatingUserId).HasColumnName("initiating_user_id").IsRequired();
            entity.Property(e => e.LimitName).HasColumnName("limit_name").HasMaxLength(128).IsRequired();
            entity.Property(e => e.LimitType).HasColumnName("limit_type").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Metric).HasColumnName("metric").HasMaxLength(128).IsRequired();
            entity.Property(e => e.ActualValue).HasColumnName("actual_value").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.Threshold).HasColumnName("threshold").HasColumnType("numeric(18,8)").IsRequired();
            entity.Property(e => e.ComparisonOperator).HasColumnName("comparison_operator").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Severity).HasColumnName("severity").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Scope).HasColumnName("scope").HasMaxLength(32).IsRequired();
            entity.Property(e => e.CalculationType).HasColumnName("calculation_type").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Method).HasColumnName("method").HasMaxLength(64).IsRequired();
            entity.Property(e => e.SafeMessage).HasColumnName("safe_message").HasMaxLength(512).IsRequired();
            entity.Property(e => e.FailureCode).HasColumnName("failure_code").HasMaxLength(128).IsRequired();
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceContext).HasColumnName("trace_context").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.TraceParent).HasColumnName("trace_parent").HasMaxLength(256);
            entity.Property(e => e.TraceState).HasColumnName("trace_state").HasMaxLength(256);
            entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(256).IsRequired();
            entity.Property(e => e.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_limit_breaches_organizations_OrganizationId");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_risk_limit_breaches_portfolios_PortfolioId");
            entity.HasIndex(e => new { e.OrganizationId, e.IdempotencyKey }).IsUnique().HasDatabaseName("IX_risk_limit_breaches_OrganizationId_IdempotencyKey");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.OccurredAtUtc }).HasDatabaseName("IX_risk_limit_breaches_OrganizationId_PortfolioId_OccurredAtUtc");
            entity.HasIndex(e => new { e.OrganizationId, e.RiskLimitId }).HasDatabaseName("IX_risk_limit_breaches_OrganizationId_RiskLimitId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.Severity }).HasDatabaseName("IX_risk_limit_breaches_OrganizationId_PortfolioId_Severity");
            entity.HasIndex(e => new { e.OrganizationId, e.CorrelationId }).HasDatabaseName("IX_risk_limit_breaches_OrganizationId_CorrelationId");
            entity.HasIndex(e => e.RiskHistoryId).HasDatabaseName("IX_risk_limit_breaches_RiskHistoryId");
            entity.HasIndex(e => e.SourceRiskCalculationId).HasDatabaseName("IX_risk_limit_breaches_SourceRiskCalculationId");
            entity.HasIndex(e => e.RequestId).HasDatabaseName("IX_risk_limit_breaches_RequestId");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });
    }

    private void ConfigurePhase4dAsyncSchema(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SimulationJob>(entity =>
        {
            entity.ToTable("simulation_jobs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.RequestId).HasColumnName("request_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.InitiatingUserId).HasColumnName("initiating_user_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceContext).HasColumnName("trace_context").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.TraceParent).HasColumnName("trace_parent").HasMaxLength(256);
            entity.Property(e => e.TraceState).HasColumnName("trace_state").HasMaxLength(256);
            entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(256).IsRequired();
            entity.Property(e => e.InputSnapshotHash).HasColumnName("input_snapshot_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.RequestPayload).HasColumnName("request_payload").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.RandomSeed).HasColumnName("random_seed");
            entity.Property(e => e.SimulationModel).HasColumnName("simulation_model").HasMaxLength(128).IsRequired();
            entity.Property(e => e.CalculationVersion).HasColumnName("calculation_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.EngineVersion).HasColumnName("engine_version").HasMaxLength(128).IsRequired();
            entity.Property(e => e.ResultJson).HasColumnName("result_json").HasColumnType("jsonb");
            entity.Property(e => e.FailureCode).HasColumnName("failure_code").HasMaxLength(128);
            entity.Property(e => e.SafeError).HasColumnName("safe_error").HasMaxLength(512);
            entity.Property(e => e.AttemptCount).HasColumnName("attempt_count").IsRequired();
            entity.Property(e => e.MaxAttempts).HasColumnName("max_attempts").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.Property(e => e.StartedAtUtc).HasColumnName("started_at_utc");
            entity.Property(e => e.CompletedAtUtc).HasColumnName("completed_at_utc");
            entity.Property(e => e.ClaimedAtUtc).HasColumnName("claimed_at_utc");
            entity.Property(e => e.ClaimedBy).HasColumnName("claimed_by").HasMaxLength(128);
            entity.Property(e => e.ClaimToken).HasColumnName("claim_token").HasColumnType("uuid");
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_simulation_jobs_organizations_OrganizationId");
            entity.HasOne<Portfolio>().WithMany().HasForeignKey(e => e.PortfolioId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_simulation_jobs_portfolios_PortfolioId");
            entity.HasIndex(e => new { e.OrganizationId, e.PortfolioId, e.IdempotencyKey }).IsUnique().HasDatabaseName("IX_simulation_jobs_OrganizationId_PortfolioId_IdempotencyKey");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_simulation_jobs_OrganizationId");
            entity.HasIndex(e => e.PortfolioId).HasDatabaseName("IX_simulation_jobs_PortfolioId");
            entity.HasIndex(e => e.RequestId).IsUnique().HasDatabaseName("IX_simulation_jobs_RequestId");
            entity.HasIndex(e => e.CorrelationId).HasDatabaseName("IX_simulation_jobs_CorrelationId");
            entity.HasIndex(e => e.TraceId).HasDatabaseName("IX_simulation_jobs_TraceId");
            entity.HasIndex(e => e.ClaimToken).HasDatabaseName("IX_simulation_jobs_ClaimToken");
            entity.HasIndex(e => e.InputSnapshotHash).HasDatabaseName("IX_simulation_jobs_InputSnapshotHash");
            entity.HasIndex(e => e.Status).HasDatabaseName("IX_simulation_jobs_Status");
            entity.HasIndex(e => new { e.Status, e.UpdatedAtUtc }).HasDatabaseName("IX_simulation_jobs_Status_UpdatedAtUtc");
            entity.HasIndex(e => new { e.OrganizationId, e.CreatedAtUtc }).HasDatabaseName("IX_simulation_jobs_OrganizationId_CreatedAtUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.PortfolioId).HasColumnName("portfolio_id").HasColumnType("uuid");
            entity.Property(e => e.AggregateId).HasColumnName("aggregate_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.RequestId).HasColumnName("request_id").HasColumnType("uuid").IsRequired();
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TraceContext).HasColumnName("trace_context").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.TraceParent).HasColumnName("trace_parent").HasMaxLength(256);
            entity.Property(e => e.TraceState).HasColumnName("trace_state").HasMaxLength(256);
            entity.Property(e => e.MessageType).HasColumnName("message_type").HasMaxLength(128).IsRequired();
            entity.Property(e => e.RoutingKey).HasColumnName("routing_key").HasMaxLength(256).IsRequired();
            entity.Property(e => e.SchemaVersion).HasColumnName("schema_version").IsRequired();
            entity.Property(e => e.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.PayloadHash).HasColumnName("payload_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(256).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.AttemptCount).HasColumnName("attempt_count").IsRequired();
            entity.Property(e => e.NextAttemptAtUtc).HasColumnName("next_attempt_at_utc").IsRequired();
            entity.Property(e => e.PublishedAtUtc).HasColumnName("published_at_utc");
            entity.Property(e => e.LastError).HasColumnName("last_error").HasMaxLength(512);
            entity.Property(e => e.LockToken).HasColumnName("lock_token").HasColumnType("uuid");
            entity.Property(e => e.LockedUntilUtc).HasColumnName("locked_until_utc");
            entity.Property(e => e.ClaimedBy).HasColumnName("claimed_by").HasMaxLength(128);
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_outbox_messages_organizations_OrganizationId");
            entity.HasIndex(e => e.Status).HasDatabaseName("IX_outbox_messages_Status");
            entity.HasIndex(e => new { e.Status, e.NextAttemptAtUtc }).HasDatabaseName("IX_outbox_messages_Status_NextAttemptAtUtc");
            entity.HasIndex(e => e.LockedUntilUtc).HasDatabaseName("IX_outbox_messages_LockedUntilUtc");
            entity.HasIndex(e => e.AggregateId).HasDatabaseName("IX_outbox_messages_AggregateId");
            entity.HasIndex(e => e.OrganizationId).HasDatabaseName("IX_outbox_messages_OrganizationId");
            entity.HasIndex(e => e.PortfolioId).HasDatabaseName("IX_outbox_messages_PortfolioId");
            entity.HasIndex(e => e.RequestId).HasDatabaseName("IX_outbox_messages_RequestId");
            entity.HasIndex(e => e.CorrelationId).HasDatabaseName("IX_outbox_messages_CorrelationId");
            entity.HasIndex(e => e.TraceId).HasDatabaseName("IX_outbox_messages_TraceId");
            entity.HasIndex(e => e.LockToken).HasDatabaseName("IX_outbox_messages_LockToken");
            entity.HasIndex(e => e.PayloadHash).HasDatabaseName("IX_outbox_messages_PayloadHash");
            entity.HasIndex(e => e.IdempotencyKey).HasDatabaseName("IX_outbox_messages_IdempotencyKey");
            entity.HasIndex(e => new { e.OrganizationId, e.CreatedAtUtc }).HasDatabaseName("IX_outbox_messages_OrganizationId_CreatedAtUtc");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });
    }

    private void ConfigureIdentitySchema(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(entity =>
        {
            entity.ToTable("organizations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(Organization.NameMaxLength).IsRequired();
            entity.Property(e => e.Slug).HasMaxLength(Organization.SlugMaxLength).IsRequired();
            entity.HasIndex(e => e.Slug).IsUnique();
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.UpdatedAtUtc).IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin"); // existing PostgreSQL xmin; no schema column created
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Email).HasMaxLength(User.EmailMaxLength).IsRequired();
            entity.Property(e => e.NormalizedEmail).HasMaxLength(User.EmailMaxLength).IsRequired();
            entity.Property(e => e.PasswordHash).HasMaxLength(User.PasswordHashMaxLength).IsRequired(); // hash, never plaintext
            entity.Property(e => e.SecurityStamp).HasMaxLength(64).IsRequired();
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.UpdatedAtUtc).IsRequired();
            entity.HasIndex(e => e.NormalizedEmail).IsUnique();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
        });

        modelBuilder.Entity<OrganizationMember>(entity =>
        {
            entity.ToTable("organization_members");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OrganizationId).IsRequired();
            entity.Property(e => e.UserId).IsRequired();
            entity.Property(e => e.JoinedAtUtc).IsRequired();
            entity.HasOne(e => e.Organization).WithMany(o => o.Members).HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.User).WithMany(u => u.OrganizationMemberships).HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.OrganizationId, e.UserId }).IsUnique();
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.UserId);
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.ToTable("roles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(Role.NameMaxLength).IsRequired();
            entity.Property(e => e.NormalizedName).HasMaxLength(Role.NameMaxLength).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(512);
            entity.HasIndex(e => e.NormalizedName).IsUnique();
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
        });

        modelBuilder.Entity<Permission>(entity =>
        {
            entity.ToTable("permissions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(Permission.NameMaxLength).IsRequired();
            entity.Property(e => e.NormalizedName).HasMaxLength(Permission.NameMaxLength).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(512);
            entity.HasIndex(e => e.NormalizedName).IsUnique();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.ToTable("role_permissions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.RoleId).IsRequired();
            entity.Property(e => e.PermissionId).IsRequired();
            entity.HasOne(e => e.Role).WithMany(r => r.RolePermissions).HasForeignKey(e => e.RoleId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Permission).WithMany(p => p.RolePermissions).HasForeignKey(e => e.PermissionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.RoleId, e.PermissionId }).IsUnique();
            entity.HasIndex(e => e.PermissionId);
        });

        modelBuilder.Entity<UserRole>(entity =>
        {
            entity.ToTable("user_roles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserId).IsRequired();
            entity.Property(e => e.RoleId).IsRequired();
            entity.Property(e => e.OrganizationId).IsRequired();
            entity.HasOne(e => e.User).WithMany(u => u.UserRoles).HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Role).WithMany(r => r.UserRoles).HasForeignKey(e => e.RoleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Organization).WithMany(o => o.UserRoles).HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.UserId, e.RoleId, e.OrganizationId }).IsUnique();
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.UserId);
            // Apply tenant filter only when a tenant exists; system/bootstrap checks are explicit.
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TokenHash).HasMaxLength(128).IsRequired(); // SHA-256 hash, not raw token
            entity.Property(e => e.TokenFamilyId).IsRequired();
            entity.Property(e => e.ExpiresAtUtc).IsRequired();
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.CreatedByIpAddress).HasMaxLength(64);
            entity.Property(e => e.UserAgent).HasMaxLength(512);
            entity.HasOne(e => e.User).WithMany(u => u.RefreshTokens).HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Organization).WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.TokenHash).IsUnique();
            entity.HasIndex(e => e.TokenFamilyId);
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.ExpiresAtUtc);
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<Invite>(entity =>
        {
            entity.ToTable("invites");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasColumnType("uuid");
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id").IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(User.EmailMaxLength).IsRequired();
            entity.Property(e => e.NormalizedEmail).HasColumnName("normalized_email").HasMaxLength(User.EmailMaxLength).IsRequired();
            entity.Property(e => e.Role).HasColumnName("role").HasMaxLength(Role.NameMaxLength).IsRequired();
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at").IsRequired();
            entity.Property(e => e.UsedAtUtc).HasColumnName("used_at");
            entity.Property(e => e.RevokedAtUtc).HasColumnName("revoked_at");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasOne(e => e.Organization).WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_invites_organizations_OrganizationId");
            entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName("IX_invites_TokenHash");
            entity.HasIndex(e => new { e.OrganizationId, e.NormalizedEmail }).HasDatabaseName("IX_invites_OrganizationId_NormalizedEmail");
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ActorType).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Action).HasMaxLength(128).IsRequired();
            entity.Property(e => e.EntityType).HasMaxLength(128).IsRequired();
            entity.Property(e => e.EntityId).HasMaxLength(128);
            entity.Property(e => e.CorrelationId).HasMaxLength(128);
            entity.Property(e => e.TraceId).HasMaxLength(128);
            entity.Property(e => e.IpAddress).HasMaxLength(64);
            entity.Property(e => e.UserAgent).HasMaxLength(512);
            entity.Property(e => e.PayloadJson).HasColumnType("jsonb");
            entity.Property(e => e.OccurredAtUtc).IsRequired();
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.OccurredAtUtc);
            entity.HasIndex(e => e.ActorUserId);
            entity.HasIndex(e => e.Action);
            entity.HasIndex(e => new { e.OrganizationId, e.OccurredAtUtc });
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });

        modelBuilder.Entity<CapabilityEntity>(entity =>
        {
            entity.ToTable("capability_registry");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExchangeRegion).HasMaxLength(64).IsRequired();
            entity.Property(e => e.QuoteAvailable).HasDefaultValue(false);
            entity.Property(e => e.HistoricalAvailable).HasDefaultValue(false);
            entity.Property(e => e.FundamentalAvailable).HasDefaultValue(false);
            entity.Property(e => e.Frequency).HasMaxLength(16);
            entity.Property(e => e.EntitlementTier).HasMaxLength(32).HasDefaultValue("free");
            entity.Property(e => e.LicensingNotes).HasMaxLength(256);
            entity.Property(e => e.RateLimitPerSecond).HasColumnType("double precision");
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("idempotency_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(256).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(32).IsRequired();
            entity.Property(e => e.ResponseSnapshotJson).HasColumnType("jsonb");
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin");
            entity.HasIndex(e => new { e.OrganizationId, e.Key }).IsUnique();
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.ExpiresAtUtc);
            entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
        });
    }
}
