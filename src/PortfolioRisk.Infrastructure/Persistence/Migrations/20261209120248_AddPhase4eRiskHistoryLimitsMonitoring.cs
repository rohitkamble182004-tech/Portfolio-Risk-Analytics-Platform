using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase4eRiskHistoryLimitsMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "risk_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    initiating_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_risk_calculation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_simulation_result_id = table.Column<Guid>(type: "uuid", nullable: true),
                    calculation_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    method = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    request_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    request_snapshot_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    result_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    calculation_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    simulation_model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    market_data_source = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    market_data_as_of_reference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    market_data_is_synthetic = table.Column<bool>(type: "boolean", nullable: false),
                    random_seed = table.Column<int>(type: "integer", nullable: true),
                    actual_random_seed = table.Column<int>(type: "integer", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    warnings_json = table.Column<string>(type: "jsonb", nullable: false),
                    validation_errors_json = table.Column<string>(type: "jsonb", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_context = table.Column<string>(type: "jsonb", nullable: false),
                    trace_parent = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    trace_state = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_risk_history_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_history_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_history_risk_calculations_SourceRiskCalculationId",
                        column: x => x.source_risk_calculation_id,
                        principalTable: "risk_calculations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "risk_limit_breaches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_limit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_history_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_risk_calculation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    initiating_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    limit_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    limit_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    metric = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    actual_value = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    comparison_operator = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    calculation_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    method = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    safe_message = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    failure_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_context = table.Column<string>(type: "jsonb", nullable: false),
                    trace_parent = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    trace_state = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_limit_breaches", x => x.id);
                    table.ForeignKey(
                        name: "FK_risk_limit_breaches_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_limit_breaches_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "risk_limits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    limit_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    metric = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    comparison_operator = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    effective_from_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_limits", x => x.id);
                    table.ForeignKey(
                        name: "FK_risk_limits_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_limits_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_CompletedAtUtc",
                table: "risk_history",
                column: "completed_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_CalculationType",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "calculation_type" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_CorrelationId",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_CreatedAtUtc",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_Method",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "method" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_RequestId",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_PortfolioId_Status",
                table: "risk_history",
                columns: new[] { "organization_id", "portfolio_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType",
                table: "risk_history",
                columns: new[] { "organization_id", "source_risk_calculation_id", "calculation_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_portfolio_id",
                table: "risk_history",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_history_source_risk_calculation_id",
                table: "risk_history",
                column: "source_risk_calculation_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_OrganizationId_CorrelationId",
                table: "risk_limit_breaches",
                columns: new[] { "organization_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_OrganizationId_IdempotencyKey",
                table: "risk_limit_breaches",
                columns: new[] { "organization_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_OrganizationId_PortfolioId_OccurredAtUtc",
                table: "risk_limit_breaches",
                columns: new[] { "organization_id", "portfolio_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_OrganizationId_PortfolioId_Severity",
                table: "risk_limit_breaches",
                columns: new[] { "organization_id", "portfolio_id", "severity" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_OrganizationId_RiskLimitId",
                table: "risk_limit_breaches",
                columns: new[] { "organization_id", "risk_limit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_portfolio_id",
                table: "risk_limit_breaches",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_RequestId",
                table: "risk_limit_breaches",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_RiskHistoryId",
                table: "risk_limit_breaches",
                column: "risk_history_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limit_breaches_SourceRiskCalculationId",
                table: "risk_limit_breaches",
                column: "source_risk_calculation_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_EffectiveFromUtc",
                table: "risk_limits",
                column: "effective_from_utc");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_EffectiveToUtc",
                table: "risk_limits",
                column: "effective_to_utc");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_OrganizationId",
                table: "risk_limits",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_OrganizationId_Enabled",
                table: "risk_limits",
                columns: new[] { "organization_id", "enabled" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_OrganizationId_PortfolioId",
                table: "risk_limits",
                columns: new[] { "organization_id", "portfolio_id" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_OrganizationId_PortfolioId_Name",
                table: "risk_limits",
                columns: new[] { "organization_id", "portfolio_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_risk_limits_portfolio_id",
                table: "risk_limits",
                column: "portfolio_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "risk_history");

            migrationBuilder.DropTable(
                name: "risk_limit_breaches");

            migrationBuilder.DropTable(
                name: "risk_limits");
        }
    }
}
