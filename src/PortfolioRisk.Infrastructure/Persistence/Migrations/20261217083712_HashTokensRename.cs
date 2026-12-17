using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioRisk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HashTokensRename : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "VerificationToken",
                table: "users",
                newName: "VerificationTokenHash");

            migrationBuilder.RenameColumn(
                name: "ResetToken",
                table: "users",
                newName: "ResetTokenHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "VerificationTokenHash",
                table: "users",
                newName: "VerificationToken");

            migrationBuilder.RenameColumn(
                name: "ResetTokenHash",
                table: "users",
                newName: "ResetToken");
        }
    }
}
