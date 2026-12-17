using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiAssetDomain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "instruments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    symbol = table.Column<string>(type: "character varying(32)", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", nullable: false),
                    asset_class = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", nullable: false),
                    exchange = table.Column<string>(type: "character varying(16)", nullable: false),
                    country = table.Column<string>(type: "character varying(2)", nullable: true),
                    isin = table.Column<string>(type: "character varying(12)", nullable: true),
                    figi = table.Column<string>(type: "character varying(12)", nullable: true),
                    trading_status = table.Column<string>(type: "character varying(32)", nullable: false),
                    data_availability = table.Column<string>(type: "character varying(32)", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_instruments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asset_holdings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(30,18)", nullable: false),
                    average_cost = table.Column<decimal>(type: "numeric(30,18)", nullable: false),
                    cost_currency = table.Column<string>(type: "character varying(3)", nullable: false),
                    opened_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fx_rate_to_base = table.Column<decimal>(type: "numeric(18,8)", nullable: true),
                    base_value = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_holdings", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_holdings_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_holdings_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_holdings_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asset_transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(30,18)", nullable: false),
                    price = table.Column<decimal>(type: "numeric(30,18)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", nullable: false),
                    fx_rate_to_base = table.Column<decimal>(type: "numeric(18,8)", nullable: true),
                    base_value = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_transactions", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_transactions_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_transactions_organizations_OrganizationId",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_transactions_portfolios_PortfolioId",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bond_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    coupon_rate = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    maturity_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    credit_rating = table.Column<string>(type: "character varying(16)", nullable: false),
                    duration = table.Column<decimal>(type: "numeric(18,8)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bond_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_bond_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "commodity_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", nullable: true),
                    contract_size = table.Column<decimal>(type: "numeric(30,8)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commodity_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_commodity_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "crypto_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network = table.Column<string>(type: "character varying(64)", nullable: true),
                    max_supply = table.Column<decimal>(type: "numeric(30,8)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_crypto_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_crypto_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "equity_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sector = table.Column<string>(type: "character varying(128)", nullable: true),
                    industry = table.Column<string>(type: "character varying(128)", nullable: true),
                    market_cap_band = table.Column<string>(type: "character varying(32)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equity_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_equity_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "etf_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    underlying_index = table.Column<string>(type: "character varying(128)", nullable: true),
                    expense_ratio = table.Column<decimal>(type: "numeric(18,8)", nullable: true),
                    replication_method = table.Column<string>(type: "character varying(32)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_etf_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_etf_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "forex_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_currency = table.Column<string>(type: "character varying(3)", nullable: false),
                    quote_currency = table.Column<string>(type: "character varying(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_forex_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_forex_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fund_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fund_family = table.Column<string>(type: "character varying(128)", nullable: true),
                    expense_ratio = table.Column<decimal>(type: "numeric(18,8)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fund_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_fund_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "provider_mappings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(64)", nullable: false),
                    provider_symbol = table.Column<string>(type: "character varying(64)", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_mappings", x => x.id);
                    table.ForeignKey(
                        name: "FK_provider_mappings_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reit_details",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_sector = table.Column<string>(type: "character varying(64)", nullable: true),
                    leverage_ratio = table.Column<decimal>(type: "numeric(18,8)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reit_details", x => x.id);
                    table.ForeignKey(
                        name: "FK_reit_details_instruments_InstrumentId",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "instruments",
                columns: new[] { "id", "asset_class", "country", "created_at_utc", "currency", "data_availability", "exchange", "figi", "isin", "name", "symbol", "trading_status", "updated_at_utc" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-000000000001"), 0, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "Apple Inc.", "AAPL", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("11111111-1111-1111-1111-000000000002"), 0, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "Microsoft Corporation", "MSFT", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("11111111-1111-1111-1111-000000000003"), 0, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "Alphabet Inc. Class A", "GOOGL", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("11111111-1111-1111-1111-000000000004"), 0, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "Amazon.com Inc.", "AMZN", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("11111111-1111-1111-1111-000000000005"), 0, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "NVIDIA Corporation", "NVDA", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("22222222-2222-2222-2222-000000000001"), 1, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "ARCX", null, null, "SPDR S&P 500 ETF Trust", "SPY", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("22222222-2222-2222-2222-000000000002"), 1, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "XNAS", null, null, "Invesco QQQ Trust", "QQQ", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("22222222-2222-2222-2222-000000000003"), 1, "US", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_AND_DAILY", "ARCX", null, null, "Vanguard Total Stock Market ETF", "VTI", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("33333333-3333-3333-3333-000000000001"), 6, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_ONLY", "NONE", null, null, "Bitcoin", "BTC/USD", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("33333333-3333-3333-3333-000000000002"), 6, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "USD", "QUOTE_ONLY", "NONE", null, null, "Ethereum", "ETH/USD", "ACTIVE", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.InsertData(
                table: "crypto_details",
                columns: new[] { "id", "instrument_id", "max_supply", "network" },
                values: new object[,]
                {
                    { new Guid("66666666-6666-6666-6666-000000000001"), new Guid("33333333-3333-3333-3333-000000000001"), 21000000m, "Bitcoin" },
                    { new Guid("66666666-6666-6666-6666-000000000002"), new Guid("33333333-3333-3333-3333-000000000002"), null, "Ethereum" }
                });

            migrationBuilder.InsertData(
                table: "equity_details",
                columns: new[] { "id", "industry", "instrument_id", "market_cap_band", "sector" },
                values: new object[,]
                {
                    { new Guid("44444444-4444-4444-4444-000000000001"), "Consumer Electronics", new Guid("11111111-1111-1111-1111-000000000001"), "MEGA", "Technology" },
                    { new Guid("44444444-4444-4444-4444-000000000002"), "Software", new Guid("11111111-1111-1111-1111-000000000002"), "MEGA", "Technology" },
                    { new Guid("44444444-4444-4444-4444-000000000003"), "Internet Services", new Guid("11111111-1111-1111-1111-000000000003"), "MEGA", "Communication Services" },
                    { new Guid("44444444-4444-4444-4444-000000000004"), "E-Commerce", new Guid("11111111-1111-1111-1111-000000000004"), "MEGA", "Consumer Discretionary" },
                    { new Guid("44444444-4444-4444-4444-000000000005"), "Semiconductors", new Guid("11111111-1111-1111-1111-000000000005"), "MEGA", "Technology" }
                });

            migrationBuilder.InsertData(
                table: "etf_details",
                columns: new[] { "id", "expense_ratio", "instrument_id", "replication_method", "underlying_index" },
                values: new object[,]
                {
                    { new Guid("55555555-5555-5555-5555-000000000001"), 0.0945m, new Guid("22222222-2222-2222-2222-000000000001"), "PHYSICAL", "S&P 500" },
                    { new Guid("55555555-5555-5555-5555-000000000002"), 0.20m, new Guid("22222222-2222-2222-2222-000000000002"), "PHYSICAL", "Nasdaq-100" },
                    { new Guid("55555555-5555-5555-5555-000000000003"), 0.03m, new Guid("22222222-2222-2222-2222-000000000003"), "PHYSICAL", "CRSP US Total Market" }
                });

            migrationBuilder.InsertData(
                table: "provider_mappings",
                columns: new[] { "id", "instrument_id", "is_primary", "provider", "provider_symbol" },
                values: new object[,]
                {
                    { new Guid("77777777-7777-7777-7777-000000000001"), new Guid("11111111-1111-1111-1111-000000000001"), true, "Finnhub", "AAPL" },
                    { new Guid("77777777-7777-7777-7777-000000000002"), new Guid("11111111-1111-1111-1111-000000000002"), true, "Finnhub", "MSFT" },
                    { new Guid("77777777-7777-7777-7777-000000000003"), new Guid("11111111-1111-1111-1111-000000000003"), true, "Finnhub", "GOOGL" },
                    { new Guid("77777777-7777-7777-7777-000000000004"), new Guid("11111111-1111-1111-1111-000000000004"), true, "Finnhub", "AMZN" },
                    { new Guid("77777777-7777-7777-7777-000000000005"), new Guid("11111111-1111-1111-1111-000000000005"), true, "Finnhub", "NVDA" },
                    { new Guid("77777777-7777-7777-7777-000000000006"), new Guid("22222222-2222-2222-2222-000000000001"), true, "Finnhub", "SPY" },
                    { new Guid("77777777-7777-7777-7777-000000000007"), new Guid("22222222-2222-2222-2222-000000000002"), true, "Finnhub", "QQQ" },
                    { new Guid("77777777-7777-7777-7777-000000000008"), new Guid("22222222-2222-2222-2222-000000000003"), true, "Finnhub", "VTI" },
                    { new Guid("77777777-7777-7777-7777-000000000009"), new Guid("33333333-3333-3333-3333-000000000001"), true, "Finnhub", "BINANCE:BTCUSDT" },
                    { new Guid("77777777-7777-7777-7777-000000000010"), new Guid("33333333-3333-3333-3333-000000000002"), true, "Finnhub", "BINANCE:ETHUSDT" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_holdings_InstrumentId",
                table: "asset_holdings",
                column: "instrument_id");

            migrationBuilder.CreateIndex(
                name: "IX_asset_holdings_OrganizationId",
                table: "asset_holdings",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_asset_holdings_OrganizationId_PortfolioId",
                table: "asset_holdings",
                columns: new[] { "organization_id", "portfolio_id" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_holdings_portfolio_id",
                table: "asset_holdings",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_asset_transactions_InstrumentId",
                table: "asset_transactions",
                column: "instrument_id");

            migrationBuilder.CreateIndex(
                name: "IX_asset_transactions_OrganizationId",
                table: "asset_transactions",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_asset_transactions_OrganizationId_PortfolioId_OccurredAtUtc",
                table: "asset_transactions",
                columns: new[] { "organization_id", "portfolio_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_transactions_portfolio_id",
                table: "asset_transactions",
                column: "portfolio_id");

            migrationBuilder.CreateIndex(
                name: "IX_bond_details_InstrumentId",
                table: "bond_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_commodity_details_InstrumentId",
                table: "commodity_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_crypto_details_InstrumentId",
                table: "crypto_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_equity_details_InstrumentId",
                table: "equity_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_etf_details_InstrumentId",
                table: "etf_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_forex_details_InstrumentId",
                table: "forex_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fund_details_InstrumentId",
                table: "fund_details",
                column: "instrument_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_instruments_Exchange_Symbol",
                table: "instruments",
                columns: new[] { "exchange", "symbol" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_provider_mappings_InstrumentId",
                table: "provider_mappings",
                column: "instrument_id");

            migrationBuilder.CreateIndex(
                name: "IX_provider_mappings_Provider_ProviderSymbol",
                table: "provider_mappings",
                columns: new[] { "provider", "provider_symbol" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reit_details_InstrumentId",
                table: "reit_details",
                column: "instrument_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_holdings");

            migrationBuilder.DropTable(
                name: "asset_transactions");

            migrationBuilder.DropTable(
                name: "bond_details");

            migrationBuilder.DropTable(
                name: "commodity_details");

            migrationBuilder.DropTable(
                name: "crypto_details");

            migrationBuilder.DropTable(
                name: "equity_details");

            migrationBuilder.DropTable(
                name: "etf_details");

            migrationBuilder.DropTable(
                name: "forex_details");

            migrationBuilder.DropTable(
                name: "fund_details");

            migrationBuilder.DropTable(
                name: "provider_mappings");

            migrationBuilder.DropTable(
                name: "reit_details");

            migrationBuilder.DropTable(
                name: "instruments");
        }
    }
}
