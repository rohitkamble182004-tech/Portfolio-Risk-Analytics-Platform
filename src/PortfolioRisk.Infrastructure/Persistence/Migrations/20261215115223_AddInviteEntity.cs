using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInviteEntity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    EntityId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    TraceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ResponseSnapshotJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_records", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "organizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Slug = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organizations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "permissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    IsSystemPermission = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_permissions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    IsSystemRole = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "securities",
                columns: table => new
                {
                    ticker = table.Column<string>(type: "character varying(10)", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", nullable: true),
                    exchange = table.Column<string>(type: "character varying(32)", nullable: true),
                    currency = table.Column<string>(type: "character varying(8)", nullable: false),
                    last_synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_securities", x => x.ticker);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SecurityStamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    FailedLoginAttempts = table.Column<int>(type: "integer", nullable: false),
                    LockoutEndUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "invites",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    role = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invites", x => x.id);
                    table.ForeignKey(
                        name: "FK_invites_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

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
                name: "portfolios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    description = table.Column<string>(type: "text", nullable: true),
                    currency = table.Column<string>(type: "character varying(10)", nullable: false),
                    benchmark = table.Column<string>(type: "character varying(100)", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolios", x => x.id);
                    table.ForeignKey(
                        name: "FK_portfolios_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermissionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_permissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_role_permissions_permissions_PermissionId",
                        column: x => x.PermissionId,
                        principalTable: "permissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_role_permissions_roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "daily_prices",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ticker = table.Column<string>(type: "character varying(10)", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    open = table.Column<double>(type: "double precision", nullable: true),
                    high = table.Column<double>(type: "double precision", nullable: true),
                    low = table.Column<double>(type: "double precision", nullable: true),
                    close = table.Column<double>(type: "double precision", nullable: false),
                    volume = table.Column<double>(type: "double precision", nullable: true),
                    adj_close = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_prices", x => x.id);
                    table.ForeignKey(
                        name: "daily_prices_ticker_fkey",
                        column: x => x.ticker,
                        principalTable: "securities",
                        principalColumn: "ticker",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "organization_members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_members", x => x.Id);
                    table.ForeignKey(
                        name: "FK_organization_members_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_organization_members_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TokenFamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReplacedByTokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByIpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_tokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_refresh_tokens_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_refresh_tokens_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_roles_organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_user_roles_roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_roles_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "holdings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticker = table.Column<string>(type: "character varying(10)", nullable: false),
                    weight = table.Column<decimal>(type: "numeric(10,6)", nullable: false, defaultValue: 0m),
                    quantity = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    avg_cost = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    asset_class = table.Column<string>(type: "character varying(50)", nullable: false, defaultValue: "equity"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_holdings", x => x.id);
                    table.ForeignKey(
                        name: "FK_holdings_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "holdings_portfolio_id_fkey",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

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
                name: "IX_audit_logs_Action",
                table: "audit_logs",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_ActorUserId",
                table: "audit_logs",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_OccurredAtUtc",
                table: "audit_logs",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_OrganizationId",
                table: "audit_logs",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_OrganizationId_OccurredAtUtc",
                table: "audit_logs",
                columns: new[] { "OrganizationId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "daily_prices_ticker_date_key",
                table: "daily_prices",
                columns: new[] { "ticker", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_holdings_OrganizationId",
                table: "holdings",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_holdings_OrganizationId_PortfolioId",
                table: "holdings",
                columns: new[] { "organization_id", "portfolio_id" });

            migrationBuilder.CreateIndex(
                name: "IX_holdings_portfolio_id",
                table: "holdings",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_ExpiresAtUtc",
                table: "idempotency_records",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_OrganizationId",
                table: "idempotency_records",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_OrganizationId_Key",
                table: "idempotency_records",
                columns: new[] { "OrganizationId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invites_OrganizationId",
                table: "invites",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_invites_OrganizationId_NormalizedEmail",
                table: "invites",
                columns: new[] { "organization_id", "normalized_email" });

            migrationBuilder.CreateIndex(
                name: "IX_invites_OrganizationId1",
                table: "invites",
                column: "OrganizationId1");

            migrationBuilder.CreateIndex(
                name: "IX_invites_TokenHash",
                table: "invites",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_organization_members_OrganizationId",
                table: "organization_members",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_organization_members_OrganizationId_UserId",
                table: "organization_members",
                columns: new[] { "OrganizationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_organization_members_UserId",
                table: "organization_members",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_organizations_Slug",
                table: "organizations",
                column: "Slug",
                unique: true);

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
                name: "IX_permissions_NormalizedName",
                table: "permissions",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portfolios_OrganizationId",
                table: "portfolios",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_ExpiresAtUtc",
                table: "refresh_tokens",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_OrganizationId",
                table: "refresh_tokens",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_TokenFamilyId",
                table: "refresh_tokens",
                column: "TokenFamilyId");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_TokenHash",
                table: "refresh_tokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_UserId",
                table: "refresh_tokens",
                column: "UserId");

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

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_PermissionId",
                table: "role_permissions",
                column: "PermissionId");

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_RoleId_PermissionId",
                table: "role_permissions",
                columns: new[] { "RoleId", "PermissionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roles_NormalizedName",
                table: "roles",
                column: "NormalizedName",
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_OrganizationId",
                table: "user_roles",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_RoleId",
                table: "user_roles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_UserId",
                table: "user_roles",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_UserId_RoleId_OrganizationId",
                table: "user_roles",
                columns: new[] { "UserId", "RoleId", "OrganizationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_NormalizedEmail",
                table: "users",
                column: "NormalizedEmail",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "daily_prices");

            migrationBuilder.DropTable(
                name: "holdings");

            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropTable(
                name: "invites");

            migrationBuilder.DropTable(
                name: "organization_members");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "risk_history");

            migrationBuilder.DropTable(
                name: "risk_limit_breaches");

            migrationBuilder.DropTable(
                name: "risk_limits");

            migrationBuilder.DropTable(
                name: "role_permissions");

            migrationBuilder.DropTable(
                name: "simulation_jobs");

            migrationBuilder.DropTable(
                name: "simulation_results");

            migrationBuilder.DropTable(
                name: "user_roles");

            migrationBuilder.DropTable(
                name: "securities");

            migrationBuilder.DropTable(
                name: "permissions");

            migrationBuilder.DropTable(
                name: "risk_calculations");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "portfolios");

            migrationBuilder.DropTable(
                name: "organizations");
        }
    }
}
