using DocGenerator.TestSupport.Builders;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Application.UseCases.Portal;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>اختبارات إحصاءات بوابة الجهة (المرحلة 4): عزل النطاق وتطابق التصنيف مع فلاتر القائمة.</summary>
public class PortalStatsTests : PostgresDbTest
{
    private readonly IQueryHandler<GetPortalStatsQuery, PortalStatsDto> _stats;
    private readonly int _groupAId;
    private readonly int _entryAId;
    private readonly int _entryBId;
    private readonly int _delegateGroupId;

    public PortalStatsTests()
    {

        _db.Users.Add(new User { Username = "creator", FullName = "منشئ", Role = UserRole.Admin, PasswordHash = "x" });
        var groupA = new PublicEntityGroup { CanonicalName = "وزارة التعليم", EntityType = PublicEntityTypeCatalog.Ministry };
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("دمشق").WithBranchName("الفرع الرئيسي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("حلب").WithBranchName("فرع حلب").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        var groupB = new PublicEntityGroup { CanonicalName = "مديرية النقل", EntityType = PublicEntityTypeCatalog.Administration };
        groupB.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupB).WithGovernorate("دمشق").WithBranchName("فرع النقل").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.AddRange(groupA, groupB);
        _db.SaveChanges();
        _groupAId = groupA.Id;
        _entryAId = groupA.Entries.First(e => e.Governorate == "دمشق").Id;
        _entryBId = groupB.Entries.First().Id;

        var delegateGroup = new User { Username = "delegate_group", FullName = "مندوب الوزارة", Role = UserRole.EntityManager, PortalGroupId = _groupAId, PasswordHash = "x" };
        _db.Users.Add(delegateGroup);
        _db.SaveChanges();
        _delegateGroupId = delegateGroup.Id;

        _stats = PortalReadHandlerFactory.Create(_db).Stats;
    }


    /// <summary>ينشئ ملف طالب مرتبطًا بقيد من نطاق الوزارة بحالة ووقت إنشاء محددين.</summary>
    private async Task<int> SeedApplicantDocAsync(string name, string? execStatus, bool isDraft, DateTime createdAt,
        string currency = "ليرة سورية", decimal amount = 100m, int? registryId = null)
    {
        // الارتباط الافتراضي بقيد دمشق ضمن نطاق المندوب ما لم يُمرَّر غيره.
        var linkedEntryId = registryId ?? _entryAId;
        var doc = new Document
        {
            CreatedById = 1,
            BorrowerName = name,
            IsDraft = isDraft,
            ExecStatus = execStatus ?? string.Empty,
            AmountNumeric = amount,
            Currency = currency,
            GeneralEntitySide = "applicant",
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = name, Governorate = "دمشق", RegistryId = linkedEntryId });
        doc.ApplicantRegistryId = linkedEntryId;
        doc.SearchText = DocumentSearchTextBuilder.Build(doc);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc.Id;
    }

    [PostgresFact]
    public async Task Stats_ClassifyStatuses_ExactlyLikeListFilters_AndExcludeStruckOff()
    {
        var now = DateTime.UtcNow.AddMonths(-1);
        await SeedApplicantDocAsync("متداول أ", null, isDraft: false, now);
        await SeedApplicantDocAsync("مسودة ب", null, isDraft: true, now);
        await SeedApplicantDocAsync("منفذ ج", ExecutionStatusCatalog.ExecutedBySettlement, false, now);
        await SeedApplicantDocAsync("منفذ د", ExecutionStatusCatalog.DelegationExecuted, false, now);
        await SeedApplicantDocAsync("تريث هـ", ExecutionStatusCatalog.Deferred, false, now);
        // طرف «منفذ عليه» بحالة منفذ: سلّته «منفذ» من `ExecutedStatus` لا «متداول».
        var executedSide = new Document
        {
            CreatedById = 1,
            BorrowerName = "جهة منفذ عليها",
            IsDraft = false,
            ExecStatus = string.Empty,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutedStatus = ExecutedStatusCatalog.Executed,
            AmountNumeric = 10,
            CreatedAt = now,
            UpdatedAt = now,
        };
        executedSide.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            EntityName = "وزارة التعليم",
            EntityNature = PartyNatureCatalog.PublicEntity,
            RegistryId = _entryAId,
        });
        executedSide.SearchText = DocumentSearchTextBuilder.Build(executedSide);
        _db.Documents.Add(executedSide);
        // مشطوب لكنه مرتبط بقيد النطاق: يجب استبعاده كما تستبعدنه القائمة دائمًا.
        var struck = new Document { CreatedById = 1, BorrowerName = "مشطوب مرتبط", IsDraft = false, ExecStatus = ExecutionStatusCatalog.StateStruckOff, AmountNumeric = 10, GeneralEntitySide = "applicant" };
        struck.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "دمشق", RegistryId = _entryAId });
        _db.Documents.Add(struck);
        await _db.SaveChangesAsync();

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(6, stats.TotalFiles); // المشطوب المرتبط خارج الحساب
        Assert.Equal(1, stats.DraftFiles);
        Assert.Equal(1, stats.CirculatingFiles);
        Assert.Equal(3, stats.ExecutedFiles);
        Assert.Equal(1, stats.DeferredFiles);
        // لا يُحتسب القيد المشطوب المرتبط في توزيع الارتباطات إطلاقًا:
        // الستة كلها مرتبطة بقيد دمشق، والمشطوب السابع مستبعد قبل العدّ.
        var damascus = stats.PerEntry.Single(e => e.EntryId == _entryAId);
        Assert.Equal(6, damascus.Files);
        Assert.Equal(2, stats.PerEntry.Count);
    }

    [PostgresFact]
    public async Task Stats_RecoveredTargetFiles_CountedAsExecutedCount_NotInAmountBaskets()
    {
        // «المسترد» مناب عاد لمرجعه — يُحتسب عدًدا ضمن «منفذ» تمامًا كفلتر البوابة (PortalRepository
        // يشمله) وكإحصاء المدير (طيّ عددي بلا مبالغ ب6): لا يُسقط من كل السلال ولا يُضخّم المبالغ.
        var now = DateTime.UtcNow.AddMonths(-1);
        await SeedApplicantDocAsync("مسترد أ", ExecutionStatusCatalog.Recovered, false, now, registryId: _entryAId);
        await SeedApplicantDocAsync("مسترد ب", ExecutionStatusCatalog.Recovered, false, now, registryId: _entryAId);
        await SeedApplicantDocAsync("منفذ جبريا", ExecutionStatusCatalog.ExecutedForcibly, false, now, registryId: _entryAId);
        await SeedApplicantDocAsync("متداول د", null, false, now, registryId: _entryAId);

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(4, stats.TotalFiles);
        Assert.Equal(3, stats.ExecutedFiles); // جبريا + المستردان
        Assert.Equal(1, stats.CirculatingFiles);
        Assert.Equal(0, stats.DeferredFiles);
        Assert.Equal(0, stats.ReferredToStartFiles);
    }

    [PostgresFact]
    public async Task Stats_Isolation_OnlyScopeEntriesCounted()
    {
        var now = DateTime.UtcNow.AddMonths(-2);
        await SeedApplicantDocAsync("داخل النطاق", null, false, now, registryId: _entryAId);
        // ملف مرتبط بهوية أخرى (مديرية النقل) لا يدخل إحصاء مندوب الوزارة.
        var foreign = new Document
        {
            CreatedById = 1,
            BorrowerName = "خارج النطاق",
            IsDraft = false,
            ExecStatus = "",
            AmountNumeric = 500,
            GeneralEntitySide = "executed",
        };
        foreign.ExecutedPublicEntities.Add(new ExecutedPublicEntity { EntityName = "مديرية النقل", EntityNature = "public", RegistryId = _entryBId });
        _db.Documents.Add(foreign);
        await _db.SaveChangesAsync();

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(1, stats.TotalFiles);
        // كل قيود النطاق تظهر (حتى الصفري منها)؛ قيد الهوية الأخرى لا يظهر إطلاقًا.
        Assert.Equal(2, stats.PerEntry.Count);
        var damascus = stats.PerEntry.Single(e => e.EntryId == _entryAId);
        Assert.Equal(1, damascus.Files);
        var aleppo = stats.PerEntry.Single(e => e.Governorate == "حلب");
        Assert.Equal(0, aleppo.Files);
        Assert.DoesNotContain(stats.PerEntry, e => e.EntryId == _entryBId);
    }

    [PostgresFact]
    public async Task Stats_MonthlySeries_IsTwelveConnectedBuckets_IncludingZeroMonths_AndCountsThisMonth()
    {
        var thisMonth = new DateTime(TestClock.CurrentYear, TestClock.Today.Month, 15, 0, 0, 0, DateTimeKind.Utc);
        var elevenMonthsAgo = thisMonth.AddMonths(-11).AddDays(3);
        await SeedApplicantDocAsync("هذا الشهر", null, false, thisMonth, registryId: _entryAId);
        await SeedApplicantDocAsync("قبل أحد عشر شهرًا", null, false, elevenMonthsAgo, registryId: _entryAId);

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(12, stats.Monthly.Count);
        Assert.Equal((elevenMonthsAgo.Year, elevenMonthsAgo.Month), (stats.Monthly[0].Year, stats.Monthly[0].Month));
        Assert.Equal(1, stats.Monthly[0].Files);
        Assert.Equal(thisMonth.Month, stats.Monthly[^1].Month);
        Assert.Equal(1, stats.Monthly[^1].Files);
        Assert.All(stats.Monthly.Skip(1).Take(10), m => Assert.Equal(0, m.Files));
    }

    [PostgresFact]
    public async Task Stats_PerEntry_MayDoubleCount_FileLinkedToTwoEntries_OfSameGroup()
    {
        var secondEntryId = _db.PublicEntities.AsNoTracking().Single(e => e.Governorate == "حلب").Id;
        var doc = new Document
        {
            CreatedById = 1,
            BorrowerName = "ملف بطرفين",
            IsDraft = false,
            ExecStatus = "",
            AmountNumeric = 0,
            GeneralEntitySide = "applicant",
        };
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "دمشق", RegistryId = _entryAId });
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "حلب", RegistryId = secondEntryId });
        // صف ثالث يكرر القيد الأول نفسه على الملف نفسه: لا يجب أن يضخّم عدّاد القيد.
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "دمشق", RegistryId = _entryAId });
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        // توزيع ارتباط لا تجزئة حصرية (موثّق): الملف يُحتسب تحت كل قيد ارتبط به،
        // وتمييز الأزواج (ملف×قيد) يمنع تضخم العدّاد بتكرار صفوف نفس الارتباط.
        Assert.Equal(2, stats.PerEntry.Count);
        Assert.All(stats.PerEntry, e => Assert.Equal(1, e.Files));
        Assert.Equal(2, stats.PerEntry.Sum(e => e.Files));
        Assert.Equal(1, stats.TotalFiles);
    }

    [PostgresFact]
    public async Task Stats_TopCurrencies_GroupPerCurrency_NoCrossCurrencySum()
    {
        var now = DateTime.UtcNow.AddDays(-3);
        await SeedApplicantDocAsync("ليرة 1", null, false, now, currency: "ليرة سورية", amount: 100, registryId: _entryAId);
        await SeedApplicantDocAsync("ليرة 2", null, false, now, currency: "ليرة سورية", amount: 250, registryId: _entryAId);
        await SeedApplicantDocAsync("دولار 1", null, false, now, currency: "دولار أمريكي", amount: 90, registryId: _entryAId);
        await SeedApplicantDocAsync("بلا عملة", null, false, now, currency: "", amount: 7, registryId: _entryAId);

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(4, stats.TotalFiles);
        var lira = stats.TopCurrencies.First(c => c.Currency == "ليرة سورية");
        Assert.Equal(2, lira.Files);
        Assert.Equal(350m, lira.TotalAmount);
        Assert.Contains(stats.TopCurrencies, c => c.Currency == "غير محددة" && c.Files == 1);
        Assert.DoesNotContain(stats.TopCurrencies, c => c.Currency == "ليرة سورية" && c.TotalAmount == 357m);
    }

    [PostgresFact]
    public async Task Stats_AppealsBreakdown_PendingVsClosed_WithinScopeOnly()
    {
        var inScopeDoc = await SeedApplicantDocAsync("ملف باستئناف", null, false, DateTime.UtcNow.AddDays(-1), registryId: _entryAId);
        var outScopeDoc = new Document
        {
            CreatedById = 1,
            BorrowerName = "خارج النطاق",
            IsDraft = false,
            ExecStatus = "",
            AmountNumeric = 0,
            GeneralEntitySide = "executed",
        };
        outScopeDoc.ExecutedPublicEntities.Add(new ExecutedPublicEntity { EntityName = "مديرية النقل", EntityNature = "public", RegistryId = _entryBId });
        _db.Documents.Add(outScopeDoc);
        await _db.SaveChangesAsync();

        _db.DocumentAppeals.AddRange(
            new DocumentAppeal { DocumentId = inScopeDoc, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Pending, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 },
            new DocumentAppeal { DocumentId = inScopeDoc, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Decided, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 },
            new DocumentAppeal { DocumentId = outScopeDoc.Id, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Pending, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 });
        await _db.SaveChangesAsync();

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(1, stats.PendingAppeals);  // استئناف الخارج عن النطاق غير محسوب
        Assert.Equal(1, stats.ClosedAppeals);
    }

    [PostgresFact]
    public async Task Stats_ReferredToStartFiles_IndependentOfExecutedFilter()
    {
        // ب6 (خطة RTS): «محال الى البداية» سلّة مستقلة — لا تُبتلع في «منفذ» (لو حمل جزئية)
        // ولا في «تريث»، وتطابق فلتر البوابة المستقل تمامًا.
        var now = DateTime.UtcNow.AddMonths(-1);
        await SeedApplicantDocAsync("محال أ", ExecutionStatusCatalog.ReferredToStart, false, now, registryId: _entryAId);
        await SeedApplicantDocAsync("منفذ ب", ExecutionStatusCatalog.ExecutedBySettlement, false, now, registryId: _entryAId);
        await SeedApplicantDocAsync("محال جزئي أد", ExecutionStatusCatalog.ReferredToStart, false, now,
            registryId: _entryAId, amount: 50);

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(3, stats.TotalFiles);
        Assert.Equal(2, stats.ReferredToStartFiles);
        Assert.Equal(1, stats.ExecutedFiles);
        Assert.Equal(0, stats.DeferredFiles);
        Assert.Equal(0, stats.CirculatingFiles);
    }

    [PostgresFact]
    public async Task Stats_ExecutionApplicantRegistryId_IsIgnored()
    {
        var executedLike = new Document
        {
            CreatedById = 1,
            BorrowerName = "ملف طالب تنفيذ اعتباري",
            IsDraft = false,
            ExecStatus = "",
            AmountNumeric = 100,
            GeneralEntitySide = "executed",
        };
        // قيمة تاريخية متبقية من مرحلة الربط الملغاة: لا تدخل إحصاء أي قيد.
        executedLike.ExecutionApplicants.Add(new ExecutionApplicant
        {
            Name = "وزارة التعليم",
            ApplicantNature = PartyNatureCatalog.Legal,
            RegistryId = _entryAId,
        });
        executedLike.SearchText = DocumentSearchTextBuilder.Build(executedLike);
        _db.Documents.Add(executedLike);

        var naturalLike = new Document
        {
            CreatedById = 1,
            BorrowerName = "ملف طالب طبيعي",
            IsDraft = false,
            ExecStatus = "",
            AmountNumeric = 100,
            GeneralEntitySide = "executed",
        };
        naturalLike.ExecutionApplicants.Add(new ExecutionApplicant
        {
            Name = "محمد",
            ApplicantNature = PartyNatureCatalog.Natural,
            RegistryId = null,
        });
        naturalLike.SearchText = DocumentSearchTextBuilder.Build(naturalLike);
        _db.Documents.Add(naturalLike);
        await _db.SaveChangesAsync();

        var stats = await _stats.GetStatsAsync(_delegateGroupId);

        Assert.Equal(0, stats.TotalFiles);
    }
}
