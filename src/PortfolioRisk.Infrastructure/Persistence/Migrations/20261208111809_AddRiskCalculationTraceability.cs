using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRiskCalculationTraceability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "risk_calculations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    calculation_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    method = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    calculation_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    simulation_model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    input_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    input_snapshot_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    holdings_weights_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    market_data_source = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    market_data_as_of_reference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    market_data_is_synthetic = table.Column<bool>(type: "boolean", nullable: false),
                    confidence_level = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    time_horizon = table.Column<int>(type: "integer", nullable: false),
                    lookback_days = table.Column<int>(type: "integer", nullable: false),
                    portfolio_value = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    risk_free_rate = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    minimum_acceptable_return = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    random_seed = table.Column<int>(type: "integer", nullable: true),
                    result_json = table.Column<string>(type: "jsonb", nullable: true),
                    warnings_json = table.Column<string>(type: "jsonb", nullable: false),
                    validation_errors_json = table.Column<string>(type: "jsonb", nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    initiating_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failure_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    safe_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_calculations", x => x.id);
                    table.ForeignKey(
                        name: "FK_risk_calculations_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_calculations_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "simulation_results",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_calculation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    num_simulations = table.Column<int>(type: "integer", nullable: false),
                    time_horizon = table.Column<int>(type: "integer", nullable: false),
                    initial_value = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    final_values_json = table.Column<string>(type: "jsonb", nullable: false),
                    var_dollar = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    cvar_dollar = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    probability_of_loss = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    expected_final_value = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    paths_sample_json = table.Column<string>(type: "jsonb", nullable: false),
                    actual_random_seed = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_simulation_results", x => x.id);
                    table.ForeignKey(
                        name: "FK_simulation_results_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_simulation_results_risk_calculations_RiskCalculationId",
                        column: x => x.risk_calculation_id,
                        principalTable: "risk_calculations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_CreatedAtUtc",
                table: "risk_calculations",
                column: "created_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_InputSnapshotHash",
                table: "risk_calculations",
                column: "input_snapshot_hash");

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_OrganizationId",
                table: "risk_calculations",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_OrganizationId_CreatedAtUtc",
                table: "risk_calculations",
                columns: new[] { "organization_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_PortfolioId",
                table: "risk_calculations",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_risk_calculations_RequestId",
                table: "risk_calculations",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_simulation_results_OrganizationId",
                table: "simulation_results",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_results_OrganizationId_CreatedAtUtc",
                table: "simulation_results",
                columns: new[] { "organization_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_simulation_results_RiskCalculationId",
                table: "simulation_results",
                column: "risk_calculation_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "simulation_results");

            migrationBuilder.DropTable(
                name: "risk_calculations");
        }
    }
}
