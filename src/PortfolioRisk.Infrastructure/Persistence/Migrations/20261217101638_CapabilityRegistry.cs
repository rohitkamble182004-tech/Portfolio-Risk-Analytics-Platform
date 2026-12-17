using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable
namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CapabilityRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "capability_registry",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExchangeRegion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    QuoteAvailable = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    HistoricalAvailable = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    FundamentalAvailable = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Frequency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EntitlementTier = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "free"),
                    LicensingNotes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    RateLimitPerSecond = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_capability_registry", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "capability_registry",
                columns: new[] { "Provider", "ExchangeRegion", "QuoteAvailable", "HistoricalAvailable", "FundamentalAvailable", "Frequency", "EntitlementTier", "LicensingNotes", "RateLimitPerSecond" },
                values: new object[,]
                {
                    { "Finnhub", "US-EQUITY", true, true, false, "1D", "free", "Free tier: quote and daily candles only", 30.0 },
                    { "Finnhub", "CRYPTO", true, false, false, "1D", "free", "Free tier: quote only, no historical candles", 30.0 },
                    { "Finnhub", "US-EQUITY-NEWS", false, false, false, "1D", "free", "Free tier: news North America only (separate endpoint)", 30.0 },
                    { "YFinance", "US-EQUITY", true, true, true, "1D", "free", "Fallback provider for unsupported Finnhub ranges", 0.0 },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "capability_registry");
        }
    }
}
