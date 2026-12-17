using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPortfolioTenantOwnership : Migration
    {
        private const string BootstrapOrganizationId = "00000000-0000-0000-0000-000000000001";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                table: "portfolios",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                table: "holdings",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql($"""
                INSERT INTO organizations ("Id", "Name", "Slug", "IsActive", "CreatedAtUtc", "UpdatedAtUtc")
                SELECT '{BootstrapOrganizationId}'::uuid, 'Bootstrap Organization', 'bootstrap', TRUE, NOW(), NOW()
                WHERE NOT EXISTS (SELECT 1 FROM organizations WHERE "Slug" = 'bootstrap');

                UPDATE portfolios
                SET organization_id = (
                    SELECT "Id" FROM organizations
                    WHERE "Slug" = 'bootstrap'
                    ORDER BY "CreatedAtUtc", "Id"
                    LIMIT 1)
                WHERE organization_id IS NULL;

                UPDATE holdings holdings
                SET organization_id = portfolios.organization_id
                FROM portfolios
                WHERE holdings.portfolio_id = portfolios.id
                  AND holdings.organization_id IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "organization_id",
                table: "portfolios",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "organization_id",
                table: "holdings",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_portfolios_OrganizationId",
                table: "portfolios",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_holdings_OrganizationId",
                table: "holdings",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_holdings_OrganizationId_PortfolioId",
                table: "holdings",
                columns: new[] { "organization_id", "portfolio_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_holdings_organizations_OrganizationId",
                table: "holdings",
                column: "organization_id",
                principalTable: "organizations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_portfolios_organizations_OrganizationId",
                table: "portfolios",
                column: "organization_id",
                principalTable: "organizations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_holdings_organizations_OrganizationId",
                table: "holdings");

            migrationBuilder.DropForeignKey(
                name: "FK_portfolios_organizations_OrganizationId",
                table: "portfolios");

            migrationBuilder.DropIndex(
                name: "IX_portfolios_OrganizationId",
                table: "portfolios");

            migrationBuilder.DropIndex(
                name: "IX_holdings_OrganizationId",
                table: "holdings");

            migrationBuilder.DropIndex(
                name: "IX_holdings_OrganizationId_PortfolioId",
                table: "holdings");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "holdings");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "portfolios");
        }
    }
}
