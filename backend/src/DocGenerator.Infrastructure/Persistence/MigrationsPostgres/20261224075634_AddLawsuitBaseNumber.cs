using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class AddLawsuitBaseNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LawsuitBaseNumber",
                table: "Documents",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_LawsuitBaseNumber_RequiresPrecSel",
                table: "Documents",
                sql: "\"LawsuitBaseNumber\" IS NULL OR (\"ContractTypeSelector\" IS NOT NULL AND btrim(\"ContractTypeSelector\") = 'احتياطي')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_LawsuitBaseNumber_RequiresPrecSel",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "LawsuitBaseNumber",
                table: "Documents");
        }
    }
}
