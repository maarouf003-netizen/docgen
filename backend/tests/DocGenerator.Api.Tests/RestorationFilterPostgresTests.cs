using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.TestSupport.Builders;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Api.Tests;

/// <summary>
/// تحقق فلتر صفة «الجهة العامة طالبة ترميم» على PostgreSQL الحقيقي: القوائم الأربع
/// (الرئيسية/المشطوبة/المنفذة/المحال) وتذكيرات الشطب والتدوير — إدراج `restoration`
/// حيث يجب، واستثناؤها من `applicant`، ورفض قيمة الصفة غير الصالحة.
/// مُقيَّد بـ`DOCGEN_TEST_POSTGRES` كسائر اختبارات PostgreSQL (يشترط وجوده في CI).
/// </summary>
public sealed class RestorationFilterPostgresTests
{
    [Fact]
    public async Task SideFilter_And_ArchiveLists_Include_Restoration()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_restoration_filter_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            int userId;
            int circulatingRestorationId;
            int applicantId;
            int struckOffId;
            int executedId;
            int referredId;
            int reminderId;

            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
                (userId, circulatingRestorationId, applicantId, struckOffId, executedId, referredId, reminderId) =
                    await SeedAsync(seed);
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new DocumentRepository(db);
            var now = DateTime.UtcNow;

            // القائمة الرئيسية: الترميم المتداول فقط (المنفذ/المشطوب/المحال مستبعدة).
            var main = await repository.SearchListAsync(
                null, null, null, null, null, null, null, null, null,
                null, null, 1, 50, default, null, null, GeneralEntitySideCatalog.Restoration);
            Assert.Contains(main.Items, r => r.Id == circulatingRestorationId);
            Assert.DoesNotContain(main.Items, r => r.Id == executedId);
            Assert.DoesNotContain(main.Items, r => r.Id == struckOffId);
            Assert.DoesNotContain(main.Items, r => r.Id == referredId);
            Assert.DoesNotContain(main.Items, r => r.Id == applicantId);

            // فلتر «طالبة تنفيذ» يستثني الترميم.
            var applicant = await repository.SearchListAsync(
                null, null, null, null, null, null, null, null, null,
                null, null, 1, 50, default, null, null, GeneralEntitySideCatalog.Applicant);
            Assert.Contains(applicant.Items, r => r.Id == applicantId);
            Assert.DoesNotContain(applicant.Items, r => r.Id == circulatingRestorationId);

            // المشطوبة والمنفذة والمحال.
            var struck = await repository.SearchStruckOffListAsync(
                null, null, null, null, null, null, null, null, 1, 50, default, null, null,
                GeneralEntitySideCatalog.Restoration);
            Assert.Contains(struck.Items, r => r.Id == struckOffId);

            var executed = await repository.SearchExecutedListAsync(
                null, null, null, 1, 50, default, null, null, GeneralEntitySideCatalog.Restoration);
            Assert.Contains(executed.Items, r => r.Id == executedId);

            var referred = await repository.SearchReferredToStartListAsync(
                null, null, null, 1, 50, default, null, null, GeneralEntitySideCatalog.Restoration);
            Assert.Contains(referred.Items, r => r.Id == referredId);

            // تذكيرات الشطب: الترميم القديم النشط داخل، وبفلتر الصفة.
            var reminders = await repository.SearchStrikeOffReminderIdsAsync(
                now.AddMonths(-5), null, null, 1, 50, default, null, null, GeneralEntitySideCatalog.Restoration);
            Assert.Contains(reminders.Items, r => r.Id == reminderId);

            // التدوير: الترميم المؤهل (رقم أساس سنة سابقة) داخل.
            var rotation = await repository.GetRotationCandidatesAsync(
                userId, now.Year, 1, 50, allowCircuitlessLegacy: false, default,
                GeneralEntitySideCatalog.Restoration);
            Assert.Contains(rotation.Items, d => d.Id == circulatingRestorationId);
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    [Fact]
    public async Task Invalid_SideFilter_Throws()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_restoration_filter_invalid_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;
            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new DocumentRepository(db);

            await Assert.ThrowsAsync<ArgumentException>(() => repository.SearchListAsync(
                null, null, null, null, null, null, null, null, null,
                null, null, 1, 20, default, null, null, "bogus-side"));
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    [Fact]
    public async Task Portal_Scoped_List_Count_And_Export_Filter_By_Restoration()
    {
        var baseConnectionString = PostgresTestEnvironment.RequireOrSkip();
        if (baseConnectionString is null)
            return;

        var databaseName = "docgen_restoration_portal_" + Guid.NewGuid().ToString("N")[..12];
        var connectionString = await PostgresTestDatabase.CreateAsync(baseConnectionString, databaseName);
        try
        {
            var options = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            int entryId;
            int restorationId;
            int applicantId;

            await using (var seed = new DocGeneratorPostgresDbContext(options))
            {
                await seed.Database.MigrateAsync();
                (entryId, restorationId, applicantId) = await SeedPortalAsync(seed);
            }

            await using var db = new DocGeneratorPostgresDbContext(options);
            var repository = new PortalRepository(db);
            var ids = new[] { entryId };

            var (total, items) = await repository.SearchScopedAsync(
                ids, null, null, 1, 20, default, GeneralEntitySideCatalog.Restoration);
            Assert.Equal(1, total);
            Assert.Contains(items, i => i.Id == restorationId);
            Assert.DoesNotContain(items, i => i.Id == applicantId);

            var count = await repository.CountScopedAsync(
                ids, null, null, default, GeneralEntitySideCatalog.Restoration);
            Assert.Equal(1, count);

            var exported = await repository.ExportScopedAsync(
                ids, null, null, default, GeneralEntitySideCatalog.Restoration);
            var exportedRow = Assert.Single(exported);
            Assert.Equal(restorationId, exportedRow.Id);

            await Assert.ThrowsAsync<ArgumentException>(() => repository.SearchScopedAsync(
                ids, null, null, 1, 20, default, "bogus-side"));
        }
        finally
        {
            await PostgresTestDatabase.DropAsync(baseConnectionString, databaseName);
        }
    }

    private static async Task<(int EntryId, int RestorationId, int ApplicantId)> SeedPortalAsync(
        DocGeneratorPostgresDbContext db)
    {
        var branch = new Branch { Name = "فرع بوابة ترميم", Code = "RSTP" };
        db.Branches.Add(branch);
        await db.SaveChangesAsync();

        var user = new User
        {
            Username = "pg_restoration_portal",
            FullName = "فاحص بوابة ترميم",
            Role = UserRole.Lawyer,
            BranchId = branch.Id,
            PasswordHash = "x",
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var group = new PublicEntityGroup
        {
            CanonicalName = "جهة بوابة الترميم",
            EntityType = PublicEntityTypeCatalog.Ministry,
            CreatedAt = DateTime.UtcNow,
        };
        var entry = PublicEntityBuilder.Create()
            .ForGroup(group)
            .WithGovernorate("دمشق")
            .WithBranchName("الفرع الرئيسي")
            .WithStatus(EntityStatusCatalog.Final)
            .Active()
            .WithCreatedBy(user.Id)
            .CreatedAt(DateTime.UtcNow)
            .Build();
        db.PublicEntityGroups.Add(group);
        db.PublicEntities.Add(entry);
        await db.SaveChangesAsync();

        Document NewDoc(string side, string borrower) => new()
        {
            BranchId = branch.Id,
            CreatedById = user.Id,
            BorrowerName = borrower,
            GeneralEntitySide = side,
            ApplicantRegistryId = entry.Id,
            IsDraft = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        var restoration = NewDoc(GeneralEntitySideCatalog.Restoration, "مقترض ترميم بوابة");
        restoration.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "جهة بوابة الترميم",
            Governorate = "دمشق",
            RegistryId = entry.Id,
        });

        var applicant = NewDoc(GeneralEntitySideCatalog.Applicant, "مقترض عادي بوابة");
        applicant.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "جهة بوابة الترميم",
            Governorate = "دمشق",
            RegistryId = entry.Id,
        });

        db.Documents.AddRange(restoration, applicant);
        await db.SaveChangesAsync();

        return (entry.Id, restoration.Id, applicant.Id);
    }

    private static async Task<(
        int UserId, int CirculatingRestorationId, int ApplicantId, int StruckOffId,
        int ExecutedId, int ReferredId, int ReminderId)> SeedAsync(DocGeneratorPostgresDbContext db)
    {
        var branch = new Branch { Name = "فرع ترميم", Code = "RST" };
        db.Branches.Add(branch);
        await db.SaveChangesAsync();

        var user = new User
        {
            Username = "pg_restoration",
            FullName = "فاحص ترميم",
            Role = UserRole.Lawyer,
            BranchId = branch.Id,
            PasswordHash = "x",
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var circuit = new ExecutionCircuit
        {
            BranchId = branch.Id,
            Name = "دائرة ترميم",
            NameNorm = "دائرة ترميم",
            CreatedById = user.Id,
        };
        db.ExecutionCircuits.Add(circuit);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;

        Document NewDoc(string side, string fileNumber, int fileYear) => new()
        {
            BranchId = branch.Id,
            CreatedById = user.Id,
            BorrowerName = "مقترض",
            GeneralEntitySide = side,
            ExecutionCircuitId = circuit.Id,
            FileNumber = fileNumber,
            FileYear = fileYear.ToString(),
            IsDraft = false,
            CreatedAt = now,
            UpdatedAt = now,
        };

        var circulating = NewDoc(GeneralEntitySideCatalog.Restoration, "R1", now.Year - 1);
        circulating.RegistrationDate = new DocumentRegistrationDate
        {
            Date = "1/8/2026",
            DateParsed = now,
        };
        circulating.BaseNumbers.Add(new DocumentBaseNumber
        {
            Year = now.Year - 1,
            BaseNumber = "77",
            NumberKey = "77",
            ExecutionCircuitId = circuit.Id,
            CreatedById = user.Id,
        });

        var applicant = NewDoc(GeneralEntitySideCatalog.Applicant, "A1", now.Year);
        applicant.RegistrationDate = new DocumentRegistrationDate
        {
            Date = "1/8/2026",
            DateParsed = now,
        };

        var struckOff = NewDoc(GeneralEntitySideCatalog.Restoration, "R2", now.Year);
        struckOff.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        struckOff.StruckOffDate = now;

        var executed = NewDoc(GeneralEntitySideCatalog.Restoration, "R3", now.Year);
        executed.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;

        var referred = NewDoc(GeneralEntitySideCatalog.Restoration, "R4", now.Year);
        referred.ExecStatus = ExecutionStatusCatalog.ReferredToStart;
        referred.StartReferralDate = now;

        var reminder = NewDoc(GeneralEntitySideCatalog.Restoration, "R5", now.Year);
        reminder.RegistrationDate = new DocumentRegistrationDate
        {
            Date = "1/1/2026",
            DateParsed = now.AddMonths(-6),
        };

        db.Documents.AddRange(circulating, applicant, struckOff, executed, referred, reminder);
        await db.SaveChangesAsync();

        return (user.Id, circulating.Id, applicant.Id, struckOff.Id, executed.Id, referred.Id, reminder.Id);
    }
}
