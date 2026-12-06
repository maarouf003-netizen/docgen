using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class AddPublicEntityIntervener : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents");

            migrationBuilder.AddColumn<DateTime>(
                name: "InterventionDate",
                table: "Documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterventionSubject",
                table: "Documents",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PublicEntityLetterDate",
                table: "Documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicEntityLetterNumber",
                table: "Documents",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IntervenerParties",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "applicant"),
                    PartyNature = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "natural"),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Father = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Family = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Mother = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Birth = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Register = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NationalId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    AddressType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RepresentationType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    DeceasedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DeceasedFather = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DeceasedFamily = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeFather = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeFamily = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentativeCapacity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    RepresentativeAddressType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    RepresentativeAddress = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    EntityBranch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Governorate = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RegistrationNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RepresentedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegistryId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntervenerParties", x => x.Id);
                    table.CheckConstraint("CK_IntervenerParties_PartyNature", "\"PartyNature\" IN ('natural', 'legal', 'public')");
                    table.CheckConstraint("CK_IntervenerParties_Role", "\"Role\" IN ('applicant', 'executed')");
                    table.ForeignKey(
                        name: "FK_IntervenerParties_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntervenerParties_PublicEntities_RegistryId",
                        column: x => x.RegistryId,
                        principalTable: "PublicEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "IntervenerPublicEntities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Governorate = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RegistryId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntervenerPublicEntities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IntervenerPublicEntities_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntervenerPublicEntities_PublicEntities_RegistryId",
                        column: x => x.RegistryId,
                        principalTable: "PublicEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents",
                sql: "\"GeneralEntitySide\" IN ('applicant', 'executed', 'deposit', 'intervener')");

            migrationBuilder.CreateIndex(
                name: "IX_IntervenerParties_DocumentId",
                table: "IntervenerParties",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_IntervenerParties_RegistryId",
                table: "IntervenerParties",
                column: "RegistryId");

            migrationBuilder.CreateIndex(
                name: "IX_IntervenerPublicEntities_DocumentId",
                table: "IntervenerPublicEntities",
                column: "DocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntervenerPublicEntities_RegistryId",
                table: "IntervenerPublicEntities",
                column: "RegistryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IntervenerParties");

            migrationBuilder.DropTable(
                name: "IntervenerPublicEntities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "InterventionDate",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "InterventionSubject",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PublicEntityLetterDate",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PublicEntityLetterNumber",
                table: "Documents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Documents_GeneralEntitySide",
                table: "Documents",
                sql: "\"GeneralEntitySide\" IN ('applicant', 'executed', 'deposit')");
        }
    }
}
