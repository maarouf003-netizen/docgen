using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class RemoveExecutedHeirsTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExecutedHeirs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExecutedHeirs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    ExecutedNaturalPersonId = table.Column<int>(type: "integer", nullable: true),
                    ExecutionApplicantId = table.Column<int>(type: "integer", nullable: true),
                    AddressType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    HeirAddress = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    HeirFamily = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HeirFather = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HeirName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RepresentativeAddress = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RepresentativeAddressType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    RepresentativeCapacity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    RepresentativeFamily = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeFather = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutedHeirs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecutedHeirs_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecutedHeirs_ExecutedNaturalPersons_ExecutedNaturalPersonId",
                        column: x => x.ExecutedNaturalPersonId,
                        principalTable: "ExecutedNaturalPersons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecutedHeirs_ExecutionApplicants_ExecutionApplicantId",
                        column: x => x.ExecutionApplicantId,
                        principalTable: "ExecutionApplicants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExecutedHeirs_DocumentId",
                table: "ExecutedHeirs",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecutedHeirs_ExecutedNaturalPersonId",
                table: "ExecutedHeirs",
                column: "ExecutedNaturalPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecutedHeirs_ExecutionApplicantId",
                table: "ExecutedHeirs",
                column: "ExecutionApplicantId");
        }
    }
}
