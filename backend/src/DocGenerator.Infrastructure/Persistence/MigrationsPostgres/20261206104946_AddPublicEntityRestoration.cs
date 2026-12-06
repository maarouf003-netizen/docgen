using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class AddPublicEntityRestoration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents",
                sql: "\"GeneralEntitySide\" IN ('applicant', 'executed', 'deposit', 'intervener', 'restoration')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents",
                sql: "\"GeneralEntitySide\" IN ('applicant', 'executed', 'deposit', 'intervener')");
        }
    }
}
