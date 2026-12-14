using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class AddDocumentStatusHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentStatusHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FromBucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ToBucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FromExecStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ToExecStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    FromExecSubStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ToExecSubStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    FromExecutedStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ToExecutedStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Side = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SourceDelegationId = table.Column<int>(type: "integer", nullable: true),
                    Source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "system"),
                    Confidence = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "exact"),
                    OccurrenceId = table.Column<int>(type: "integer", nullable: true),
                    SupersedesId = table.Column<int>(type: "integer", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Details = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentStatusHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentStatusHistory_DocumentOccurrences_OccurrenceId",
                        column: x => x.OccurrenceId,
                        principalTable: "DocumentOccurrences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DocumentStatusHistory_DocumentStatusHistory_SupersedesId",
                        column: x => x.SupersedesId,
                        principalTable: "DocumentStatusHistory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentStatusHistory_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentStatusHistory_DocumentId_EffectiveDate_Id",
                table: "DocumentStatusHistory",
                columns: new[] { "DocumentId", "EffectiveDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentStatusHistory_EffectiveDate_ToBucket",
                table: "DocumentStatusHistory",
                columns: new[] { "EffectiveDate", "ToBucket" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentStatusHistory_OccurrenceId",
                table: "DocumentStatusHistory",
                column: "OccurrenceId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentStatusHistory_SourceDelegationId",
                table: "DocumentStatusHistory",
                column: "SourceDelegationId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentStatusHistory_SupersedesId",
                table: "DocumentStatusHistory",
                column: "SupersedesId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentStatusHistory");
        }
    }
}
