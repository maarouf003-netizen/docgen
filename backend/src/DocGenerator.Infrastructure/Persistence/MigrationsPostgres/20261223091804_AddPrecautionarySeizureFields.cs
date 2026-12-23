using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class AddPrecautionarySeizureFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_ExecStatus",
                table: "Documents");

            migrationBuilder.AddColumn<DateTime>(
                name: "PrecautionaryExecutionDate",
                table: "Documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrecautionaryType",
                table: "Documents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_ExecStatus",
                table: "Documents",
                sql: "\"ExecStatus\" IN ('', 'منفذ جبريا', 'منفذ بالتسوية', 'تريث', 'منفذ إنابة', 'مسترد', 'محال الى البداية', 'منفذ', 'مشطوب')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_PrecautionaryExecutionDate_RequiresExecuted",
                table: "Documents",
                sql: "\"PrecautionaryExecutionDate\" IS NULL OR COALESCE(\"ExecStatus\", '') = 'منفذ'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_PrecautionaryExecutionDate_RequiresPrecSel",
                table: "Documents",
                sql: "\"PrecautionaryExecutionDate\" IS NULL OR (\"ContractTypeSelector\" IS NOT NULL AND btrim(\"ContractTypeSelector\") = 'احتياطي')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_PrecautionarySelector_RequiresType",
                table: "Documents",
                sql: "\"ContractTypeSelector\" IS NULL OR btrim(\"ContractTypeSelector\") <> 'احتياطي' OR \"PrecautionaryType\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_PrecautionaryType_RequiresPrecautionarySelector",
                table: "Documents",
                sql: "\"PrecautionaryType\" IS NULL OR (\"ContractTypeSelector\" IS NOT NULL AND btrim(\"ContractTypeSelector\") = 'احتياطي')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_PrecautionaryType_Valid",
                table: "Documents",
                sql: "\"PrecautionaryType\" IS NULL OR btrim(\"PrecautionaryType\") IN ('عادي','مصرفي')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_ExecStatus",
                table: "Documents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_PrecautionaryExecutionDate_RequiresExecuted",
                table: "Documents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_PrecautionaryExecutionDate_RequiresPrecSel",
                table: "Documents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_PrecautionarySelector_RequiresType",
                table: "Documents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_PrecautionaryType_RequiresPrecautionarySelector",
                table: "Documents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_PrecautionaryType_Valid",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PrecautionaryExecutionDate",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PrecautionaryType",
                table: "Documents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_ExecStatus",
                table: "Documents",
                sql: "\"ExecStatus\" IN ('', 'منفذ جبريا', 'منفذ بالتسوية', 'تريث', 'منفذ إنابة', 'مسترد', 'محال الى البداية', 'مشطوب')");
        }
    }
}
