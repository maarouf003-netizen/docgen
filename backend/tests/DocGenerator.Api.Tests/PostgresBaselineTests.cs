using DocGenerator.Api.Tests.TestHelpers;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Api.Tests;

/// <summary>
/// حراسة سلسلة هجرات PostgreSQL بعد P0-02: تطبّق Baseline ثم الهجرات التراكمية
/// على قاعدة فارغة معزولة، وتتحقق من السجل ومن بقاء القيود/الفهارس الحرجة
/// ومن نظافة النموذج.
/// يعمل فقط عند تعريف <c>DOCGEN_TEST_POSTGRES</c> (وفي CI مع
/// <c>DOCGEN_REQUIRE_POSTGRES=1</c> يفشل صراحةً عند غيابه).
/// </summary>
public sealed class PostgresBaselineTests
{
    [PostgresFact]
    public async Task Migrations_ApplyToEmptyDatabase_AndCreateFinalSchema()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_baseline_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;
            await using var db = new DocGeneratorPostgresDbContext(options);

            await db.Database.MigrateAsync();

            Assert.False(db.Database.HasPendingModelChanges());

            var migrations = await db.Database
                .SqlQueryRaw<string>("SELECT \"MigrationId\" AS \"Value\" FROM \"__EFMigrationsHistory\"")
                .ToListAsync();
            Assert.Equal(18, migrations.Count);
            Assert.Contains(migrations, m => m.Contains("InitialPostgresBaseline", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddIdempotencyResponseMetadata", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("P0_06_OptimisticConcurrency", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("P0_07_SafeConstraints", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("P0_07b_AmountConstraints", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("P3_02_PortalSearchIndexes", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("P3_02_PortalSearchIndex", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddDataProtectionKeys", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("W1_DepositExecutedBackfill", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("W8b_DocumentsCreatedAtIdIndex", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("RemoveExecutedHeirsTable", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddPublicEntityIntervener", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddPublicEntityRestoration", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddRestorationSourceFields", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddDocumentStatusHistory", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddPrecautionarySeizureFields", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddLawsuitBaseNumber", StringComparison.Ordinal));
            Assert.Contains(migrations, m => m.Contains("AddAssetMovableDescription", StringComparison.Ordinal));

            // سجل حالات الملف (إحصاءات نهاية الفترة): الجدول وفهارسه موجودة بعد الهجرة.
            var statusHistoryTables = await db.Database
                .SqlQueryRaw<long>(
                    """SELECT COUNT(*)::bigint AS "Value" FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'DocumentStatusHistory'""")
                .SingleAsync();
            Assert.Equal(1, statusHistoryTables);

            var statusHistoryIndexes = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_indexes
                    WHERE tablename = 'DocumentStatusHistory'
                      AND indexname IN (
                        'IX_DocumentStatusHistory_DocumentId_EffectiveDate_Id',
                        'IX_DocumentStatusHistory_EffectiveDate_ToBucket',
                        'IX_DocumentStatusHistory_SourceDelegationId')
                    """)
                .SingleAsync();
            Assert.Equal(3, statusHistoryIndexes);

            // P6-01b: جدول مفاتيح Data Protection موجود بعد الهجرة.
            var dataProtectionTables = await db.Database
                .SqlQueryRaw<long>(
                    """SELECT COUNT(*)::bigint AS "Value" FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'DataProtectionKeys'""")
                .SingleAsync();
            Assert.Equal(1, dataProtectionTables);

            // P3-02: الإضافة والفهرس موجودان بعد الهجرة (وإلا فشل البحث الانتقائي صامتًا).
            var trigramExtension = await db.Database
                .SqlQueryRaw<long>(
                    """SELECT COUNT(*)::bigint AS "Value" FROM pg_extension WHERE extname = 'pg_trgm'""")
                .SingleAsync();
            Assert.Equal(1, trigramExtension);

            var trigramIndex = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_indexes
                    WHERE indexname = 'IX_Documents_SearchText_Trgm'
                    """)
                .SingleAsync();
            Assert.Equal(1, trigramIndex);

            // W8b: الفهرس المركّب (CreatedAt, Id) موجود بعد الهجرة (تخدمه حدود keyset).
            var createdAtIdIndex = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_indexes
                    WHERE indexname = 'IX_Documents_CreatedAt_Id'
                    """)
                .SingleAsync();
            Assert.Equal(1, createdAtIdIndex);

            // W8b/F4: الفهرس المركّب صالح وجاهز، لا أثر INVALID من CREATE INDEX CONCURRENTLY.
            var createdAtIdIndexValid = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_index
                    WHERE indexrelid = '"IX_Documents_CreatedAt_Id"'::regclass
                      AND indisvalid AND indisready
                    """)
                .SingleAsync();
            Assert.Equal(1, createdAtIdIndexValid);

            // P0-06: عمود Version على الكيانات الاثني عشر القابلة للتحرير.
            var versionColumns = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM information_schema.columns
                    WHERE table_schema = 'public' AND column_name = 'Version'
                      AND table_name IN (
                        'Users', 'PublicEntityGroups', 'PublicEntities', 'Correspondences',
                        'Sections', 'Branches', 'ReviewLetters', 'ReviewLetterMessages',
                        'PersonalReminders', 'ForumMessages', 'ExecutionActions', 'DocumentInterventions')
                    """)
                .SingleAsync();
            Assert.Equal(12L, versionColumns);

            // P0-07: قيد Version >= 0 على الكيانات الستة عشر كافة.
            var versionChecks = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_constraint
                    WHERE contype = 'c' AND conname LIKE 'CK_%_VersionNonNegative'
                    """)
                .SingleAsync();
            Assert.Equal(16L, versionChecks);

            // P0-07b: قيد عدم السلبية على الأعمدة الرقمية الخمسة عشر في Documents.
            var amountChecks = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_constraint
                    WHERE contype = 'c' AND conname LIKE 'CK_Documents_%Amount%_NonNegative'
                    """)
                .SingleAsync();
            Assert.Equal(15L, amountChecks);

            var statusColumn = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'IdempotencyKeys'
                      AND column_name = 'StatusCode'
                    """)
                .SingleAsync();
            Assert.Equal(1L, statusColumn);

            foreach (var table in new[] { "Users", "Documents", "HeadAlerts", "DocumentInterventions" })
            {
                var count = await db.Database
                    .SqlQueryRaw<long>(
                        """
                        SELECT COUNT(*)::bigint AS "Value"
                        FROM information_schema.tables
                        WHERE table_schema = 'public' AND table_name = {0}
                        """,
                        table)
                    .SingleAsync();
                Assert.Equal(1L, count);
            }

            var indexDefinition = await db.Database
                .SqlQueryRaw<string>(
                    "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE indexname = 'UX_HeadAlerts_DedupeKey_Active'")
                .SingleAsync();
            Assert.Contains("DedupeKey", indexDefinition, StringComparison.Ordinal);
            Assert.Contains("IsArchived", indexDefinition, StringComparison.Ordinal);
            Assert.Contains("false", indexDefinition, StringComparison.OrdinalIgnoreCase);

            var constraintCount = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_constraint
                    WHERE conname IN ('CK_HeadAlerts_Kind_NotEmpty', 'CK_Documents_FileNumberRequiresCircuit')
                    """)
                .SingleAsync();
            Assert.Equal(2L, constraintCount);

            var triggerCount = await db.Database
                .SqlQueryRaw<long>(
                    """
                    SELECT COUNT(*)::bigint AS "Value"
                    FROM pg_trigger
                    WHERE tgname IN (
                        'trg_auditlogs_no_update', 'trg_auditlogs_no_delete',
                        'trg_documentfieldchanges_no_update', 'trg_documentfieldchanges_no_delete')
                    """)
                .SingleAsync();
            Assert.Equal(4L, triggerCount);
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }
}
