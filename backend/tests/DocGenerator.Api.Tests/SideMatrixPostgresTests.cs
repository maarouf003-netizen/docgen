using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Api.Tests;

/// <summary>
/// مصفوفة الصفات على PostgreSQL الحقيقي — الجدول الذهبي مكتوب صراحةً من السلوك الحالي،
/// ويعضّ على تعبيرَي العائلة المستخدمَين في الاستعلامات:
/// <list type="bullet">
/// <item>`ApplicantFamily` (قوائم الأرشيف/تذكيرات الشطب) — يشمل applicant/intervener/restoration.</item>
/// <item>`ApplicantOrRestoration` (قائمة «محال الى البداية») — يستثني intervener عمدًا (آلته
/// لا تصل `ReferredToStart`).</item>
/// </list>
/// مُقيَّد بـ`DOCGEN_TEST_POSTGRES` كسائر اختبارات PostgreSQL (يشترط وجوده في CI).
/// </summary>
public sealed class SideMatrixPostgresTests
{
    [Fact]
    public async Task ReferredToStart_List_Is_ApplicantOrRestoration_Only()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_side_matrix_ref_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            int applicantId, restorationId, intervenerId, executedId, depositId;
            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
                var ctx = await SeedBaseAsync(seed);
                var now = DateTime.UtcNow;

                var applicant = NewDocument(ctx, GeneralEntitySideCatalog.Applicant, "A", now);
                var restoration = NewDocument(ctx, GeneralEntitySideCatalog.Restoration, "R", now);
                var intervener = NewDocument(ctx, GeneralEntitySideCatalog.Intervener, "I", now);
                var executed = NewDocument(ctx, GeneralEntitySideCatalog.Executed, "E", now);
                var deposit = NewDocument(ctx, GeneralEntitySideCatalog.Deposit, "D", now);
                foreach (var d in new[] { applicant, restoration, intervener, executed, deposit })
                {
                    d.ExecStatus = ExecutionStatusCatalog.ReferredToStart;
                    d.StartReferralDate = now;
                    seed.Documents.Add(d);
                }

                await seed.SaveChangesAsync();
                applicantId = applicant.Id;
                restorationId = restoration.Id;
                intervenerId = intervener.Id;
                executedId = executed.Id;
                depositId = deposit.Id;
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new DocumentRepository(db);

            var referred = await repository.SearchReferredToStartListAsync(
                null, null, null, 1, 50, default, null, null, null);

            var ids = referred.Items.Select(i => i.Id).ToHashSet();
            Assert.Contains(applicantId, ids);
            Assert.Contains(restorationId, ids);
            // «محال الى البداية» يستثني التدخل — حارس خطأ تحويل ثنائية العائلة إلى ثلاثية.
            Assert.DoesNotContain(intervenerId, ids);
            Assert.DoesNotContain(executedId, ids);
            Assert.DoesNotContain(depositId, ids);
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    [Fact]
    public async Task StrikeOff_Reminders_Include_ApplicantFamily_And_Exclude_ExecutedLike()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_side_matrix_rem_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            int applicantId, restorationId, intervenerId, executedId, depositId;
            var now = DateTime.UtcNow;
            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
                var ctx = await SeedBaseAsync(seed);

                var applicant = OldDocument(ctx, GeneralEntitySideCatalog.Applicant, "A", now);
                var restoration = OldDocument(ctx, GeneralEntitySideCatalog.Restoration, "R", now);
                var intervener = OldDocument(ctx, GeneralEntitySideCatalog.Intervener, "I", now);
                var executed = OldDocument(ctx, GeneralEntitySideCatalog.Executed, "E", now);
                var deposit = OldDocument(ctx, GeneralEntitySideCatalog.Deposit, "D", now);
                seed.Documents.AddRange(applicant, restoration, intervener, executed, deposit);

                await seed.SaveChangesAsync();
                applicantId = applicant.Id;
                restorationId = restoration.Id;
                intervenerId = intervener.Id;
                executedId = executed.Id;
                depositId = deposit.Id;
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new DocumentRepository(db);

            var reminders = await repository.SearchStrikeOffReminderIdsAsync(
                now.AddMonths(-5), null, null, 1, 50, default, null, null, null);

            var ids = reminders.Items.Select(i => i.Id).ToHashSet();
            Assert.Contains(applicantId, ids);
            Assert.Contains(restorationId, ids);
            Assert.Contains(intervenerId, ids);
            Assert.DoesNotContain(executedId, ids);
            Assert.DoesNotContain(depositId, ids);
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    /// <summary>
    /// الأرشيف/البحث لصفة «الجهة العامة متدخلة»: تدخل القائمة الرئيسية (المتداول) وقائمتي
    /// المشطوب/المنفذ على `ApplicantFamily`، وتُستثنى من القائمة الرئيسية عند الشطب/التنفيذ/الإحالة.
    /// يغلق متابعة F3 (تغطية `intervener` في الأرشيف/البحث قبل الإنتاج).
    /// </summary>
    [Fact]
    public async Task ArchiveLists_Include_Intervener()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_side_matrix_archive_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            int circulatingId, struckId, executedId, referredId;
            var now = DateTime.UtcNow;
            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
                var ctx = await SeedBaseAsync(seed);

                var circulating = NewDocument(ctx, GeneralEntitySideCatalog.Intervener, "I1", now);

                var struck = NewDocument(ctx, GeneralEntitySideCatalog.Intervener, "I2", now);
                struck.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
                struck.StruckOffDate = now;

                var executed = NewDocument(ctx, GeneralEntitySideCatalog.Intervener, "I3", now);
                executed.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;

                var referred = NewDocument(ctx, GeneralEntitySideCatalog.Intervener, "I4", now);
                referred.ExecStatus = ExecutionStatusCatalog.ReferredToStart;
                referred.StartReferralDate = now;

                seed.Documents.AddRange(circulating, struck, executed, referred);
                await seed.SaveChangesAsync();

                circulatingId = circulating.Id;
                struckId = struck.Id;
                executedId = executed.Id;
                referredId = referred.Id;
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new DocumentRepository(db);

            // القائمة الرئيسية/البحث: المتداول فقط؛ المشطوب/المنفذ/المحال مخفيون.
            var main = await repository.SearchListAsync(
                null, null, null, null, null, null, null, null, null,
                null, null, 1, 50, default, null, null, null);
            var mainIds = main.Items.Select(i => i.Id).ToHashSet();
            Assert.Contains(circulatingId, mainIds);
            Assert.DoesNotContain(struckId, mainIds);
            Assert.DoesNotContain(executedId, mainIds);
            Assert.DoesNotContain(referredId, mainIds);

            // الأرشيف المشطوب: intervener يدخل عبر ApplicantFamily.
            var struckList = await repository.SearchStruckOffListAsync(
                null, null, null, null, null, null, null, null, 1, 50, default, null, null, null);
            Assert.Contains(struckId, struckList.Items.Select(i => i.Id));

            // الأرشيف المنفذ: intervener يدخل عبر ApplicantFamily (حالة التنفيذ بالتسوية).
            var executedList = await repository.SearchExecutedListAsync(
                null, null, null, 1, 50, default, null, null, null);
            Assert.Contains(executedId, executedList.Items.Select(i => i.Id));
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    private static async Task<SeedContext> SeedBaseAsync(DocGeneratorPostgresDbContext db)
    {
        var branch = new Branch { Name = "فرع مصفوفة الصفات", Code = "SMX" };
        db.Branches.Add(branch);
        await db.SaveChangesAsync();

        var user = new User
        {
            Username = "pg_side_matrix",
            FullName = "فاحص مصفوفة الصفات",
            Role = UserRole.Lawyer,
            BranchId = branch.Id,
            PasswordHash = "x",
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var circuit = new ExecutionCircuit
        {
            BranchId = branch.Id,
            Name = "دائرة المصفوفة",
            NameNorm = "دائرة المصفوفة",
            CreatedById = user.Id,
        };
        db.ExecutionCircuits.Add(circuit);
        await db.SaveChangesAsync();

        return new SeedContext(branch.Id, user.Id, circuit.Id);
    }

    private static Document NewDocument(SeedContext ctx, string side, string fileNumber, DateTime now) => new()
    {
        BranchId = ctx.BranchId,
        CreatedById = ctx.UserId,
        BorrowerName = "مقترض " + side,
        GeneralEntitySide = side,
        ExecutionCircuitId = ctx.CircuitId,
        FileNumber = fileNumber,
        FileYear = now.Year.ToString(),
        IsDraft = false,
        CreatedAt = now,
        UpdatedAt = now,
    };

    /// <summary>ملف «نشاطه» قديم (قبل قطع التذكير) عبر تاريخ القيد المحلول.</summary>
    private static Document OldDocument(SeedContext ctx, string side, string fileNumber, DateTime now)
    {
        var doc = NewDocument(ctx, side, fileNumber, now);
        doc.RegistrationDate = new DocumentRegistrationDate
        {
            Date = "1/1/2026",
            DateParsed = now.AddMonths(-6),
        };
        return doc;
    }

    private sealed record SeedContext(int BranchId, int UserId, int CircuitId);
}
