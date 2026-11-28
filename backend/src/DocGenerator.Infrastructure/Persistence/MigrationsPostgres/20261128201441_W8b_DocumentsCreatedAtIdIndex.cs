using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocGenerator.Infrastructure.Persistence.MigrationsPostgres
{
    /// <inheritdoc />
    public partial class W8b_DocumentsCreatedAtIdIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // W8b (expand-only): فهرس مركّب يخدم `ORDER BY CreatedAt DESC, Id DESC`
            // وحدود المؤشر (keyset) في كل قوائم المستندات. يُنشأ `CONCURRENTLY` كي لا
            // يحجب الكتابة على جدول حيّ أثناء النشر، ولهذا يُنفَّذ خارج معاملة الهجرة.
            // `IF NOT EXISTS` يجعله آمِنًا عند إعادة التشغيل الجزئي.
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_Documents_CreatedAt_Id"
                ON "Documents" ("CreatedAt", "Id");
                """,
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Documents_CreatedAt_Id",
                table: "Documents");
        }
    }
}
