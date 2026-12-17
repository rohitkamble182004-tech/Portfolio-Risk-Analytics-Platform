using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase4dAsyncProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_context = table.Column<string>(type: "jsonb", nullable: false),
                    trace_parent = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    trace_state = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    message_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    routing_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    payload_json = table.Column<string>(type: "jsonb", nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    lock_token = table.Column<Guid>(type: "uuid", nullable: true),
                    locked_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    claimed_by = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                    table.ForeignKey(
                        name: "FK_outbox_messages_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "simulation_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    initiating_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    trace_context = table.Column<string>(type: "jsonb", nullable: false),
                    trace_parent = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    trace_state = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    input_snapshot_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    request_payload = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    random_seed = table.Column<int>(type: "integer", nullable: true),
                    simulation_model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    calculation_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: true),
                    failure_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    safe_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claimed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claimed_by = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    claim_token = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_simulation_jobs", x => x.id);
                    table.ForeignKey(
                        name: "FK_simulation_jobs_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_simulation_jobs_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_AggregateId",
                table: "outbox_messages",
                column: "aggregate_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_CorrelationId",
                table: "outbox_messages",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_IdempotencyKey",
                table: "outbox_messages",
                column: "idempotency_key");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_LockedUntilUtc",
                table: "outbox_messages",
                column: "locked_until_utc");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_LockToken",
                table: "outbox_messages",
                column: "lock_token");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_OrganizationId",
                table: "outbox_messages",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_OrganizationId_CreatedAtUtc",
                table: "outbox_messages",
                columns: new[] { "organization_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_PayloadHash",
                table: "outbox_messages",
                column: "payload_hash");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_PortfolioId",
                table: "outbox_messages",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_RequestId",
                table: "outbox_messages",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status",
                table: "outbox_messages",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status_NextAttemptAtUtc",
                table: "outbox_messages",
                columns: new[] { "status", "next_attempt_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_TraceId",
                table: "outbox_messages",
                column: "trace_id");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_ClaimToken",
                table: "simulation_jobs",
                column: "claim_token");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_CorrelationId",
                table: "simulation_jobs",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_InputSnapshotHash",
                table: "simulation_jobs",
                column: "input_snapshot_hash");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_OrganizationId",
                table: "simulation_jobs",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_OrganizationId_CreatedAtUtc",
                table: "simulation_jobs",
                columns: new[] { "organization_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_OrganizationId_PortfolioId_IdempotencyKey",
                table: "simulation_jobs",
                columns: new[] { "organization_id", "portfolio_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_PortfolioId",
                table: "simulation_jobs",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_RequestId",
                table: "simulation_jobs",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_Status",
                table: "simulation_jobs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_Status_UpdatedAtUtc",
                table: "simulation_jobs",
                columns: new[] { "status", "updated_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_simulation_jobs_TraceId",
                table: "simulation_jobs",
                column: "trace_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "simulation_jobs");
        }
    }
}
