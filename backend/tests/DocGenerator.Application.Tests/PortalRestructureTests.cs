using DocGenerator.TestSupport.Builders;
using System.Reflection;
using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// إعادة هيكلة عرض المندوب: فلتر الفرع (إجمالي/قيد)، رقم الأساس الأحدث دائمًا،
/// البطاقة الجديدة (ثلاثي + فرع + أساس/نوع/دائرة)، وتفصيل المبالغ حسب العملة.
/// </summary>
public class PortalRestructureTests : PostgresDbTest
{
    private readonly IPortalService _portal;
    private readonly PortalReadHandlers _reads;
    private readonly FakeAuditLogger _audit = new();
    private readonly int _groupAId;
    private readonly int _entryDamascusId;
    private readonly int _entryAleppoId;
    private readonly int _delegateGroupId;
    private readonly int _delegateEntryId;

    public PortalRestructureTests()
    {

        _db.Users.Add(new User { Username = "creator", FullName = "منشئ", Role = UserRole.Admin, PasswordHash = "x" });
        var groupA = new PublicEntityGroup { CanonicalName = "المصرف التجاري السوري", EntityType = PublicEntityTypeCatalog.Company };
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("دمشق").WithBranchName("الفرع الرئيسي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("اللاذقية").WithBranchName("فرع 1").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.Add(groupA);
        _db.SaveChanges();
        _groupAId = groupA.Id;
        _entryDamascusId = groupA.Entries.First(e => e.Governorate == "دمشق").Id;
        _entryAleppoId = groupA.Entries.First(e => e.Governorate == "اللاذقية").Id;

        var delegateGroup = new User { Username = "delegate_group", FullName = "مندوب المصرف", Role = UserRole.EntityManager, PortalGroupId = _groupAId, PasswordHash = "x" };
        var delegateEntry = new User { Username = "delegate_entry", FullName = "مندوب القيد", Role = UserRole.EntityManager, PortalEntryId = _entryDamascusId, PasswordHash = "x" };
        _db.Users.AddRange(delegateGroup, delegateEntry);
        _db.SaveChanges();
        _delegateGroupId = delegateGroup.Id;
        _delegateEntryId = delegateEntry.Id;

        _portal = PortalServiceFactory.Create(_db, _audit);
        _reads = PortalReadHandlerFactory.Create(_db);
    }


    private async Task<int> SeedDocAsync(
        string borrower, string? father, string? family,
        int registryId, string? execStatus, bool isDraft,
        string currency, decimal amount,
        string? fileType = null, string? court = null,
        string? fileNumber = null, string? fileYear = null,
        int? sourceDelegationId = null, string? execSubStatus = null,
        string? currency2 = null, decimal amount2 = 0,
        string? inclusionCurrency = null, decimal inclusionAmount = 0,
        DateTime? createdAt = null,
        string? currency3 = null, decimal amount3 = 0,
        string? inclusionCurrency2 = null, decimal inclusionAmount2 = 0,
        string? inclusionCurrency3 = null, decimal inclusionAmount3 = 0,
        string generalEntitySide = "applicant",
        string? executedStatus = null,
        string contractTypeSelector = "مصرفي")
    {
        var doc = new Document
        {
            CreatedById = 1,
            BorrowerName = borrower,
            BorrowerFather = father,
            BorrowerFamily = family,
            IsDraft = isDraft,
            ExecStatus = execStatus ?? string.Empty,
            ExecSubStatus = execSubStatus,
            AmountNumeric = amount,
            Currency = currency,
            ContractTypeSelector = contractTypeSelector,
            Amount2Numeric = amount2,
            Currency2 = currency2,
            Amount3Numeric = amount3,
            Currency3 = currency3,
            InclusionAmountNumeric = inclusionAmount,
            InclusionCurrency = inclusionCurrency,
            InclusionAmount2Numeric = inclusionAmount2,
            InclusionCurrency2 = inclusionCurrency2,
            InclusionAmount3Numeric = inclusionAmount3,
            InclusionCurrency3 = inclusionCurrency3,
            FileType = fileType,
            Court = court,
            FileNumber = fileNumber,
            FileYear = fileYear,
            SourceDelegationId = sourceDelegationId,
            GeneralEntitySide = generalEntitySide,
            ExecutedStatus = executedStatus ?? string.Empty,
            CreatedAt = createdAt ?? DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = borrower, Governorate = "دمشق", RegistryId = registryId });
        doc.ApplicantRegistryId = registryId;
        doc.SearchText = DocumentSearchTextBuilder.Build(doc);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc.Id;
    }

    [PostgresFact]
    public async Task ListFiles_BranchFilter_ReturnsOnlySelectedEntry()
    {
        await SeedDocAsync("أحمد", "خالد", "الخطيب", _entryDamascusId, null, false, "ليرة سورية", 100);
        await SeedDocAsync("سعيد", "علي", "النور", _entryAleppoId, null, false, "ليرة سورية", 200);

        var all = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Equal(2, all.TotalCount);

        var damascus = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20, default, _entryDamascusId);
        Assert.Equal(1, damascus.TotalCount);
        Assert.Equal("أحمد", damascus.Items[0].BorrowerName);
    }

    [PostgresFact]
    public async Task ListFiles_BranchOutsideScope_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20, default, 999999));
    }

    [PostgresFact]
    public async Task ListFiles_CardFields_LatestBaseNumber_FileType_Court_Triple_MatchedEntries()
    {
        var id = await SeedDocAsync("أحمد", "خالد", "الخطيب", _entryDamascusId, null, false,
            "ليرة سورية", 100, fileType: "سند مصارف", court: "دائرة تنفيذ دمشق",
            fileNumber: "99", fileYear: "2026");
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = 2025,
            BaseNumber = "900",
            CreatedById = 1,
            CreatedAt = new DateTime(2025, 5, 1),
            UpdatedAt = DateTime.UtcNow,
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = 2026,
            BaseNumber = "1500",
            CreatedById = 1,
            CreatedAt = new DateTime(2026, 6, 1),
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        var item = page.Items.Single(i => i.Id == id);

        // أحدث رقم أساس دائمًا مع السنة (غير مقيّد بسنة الفحص).
        Assert.Equal("1500", item.DisplayBaseNumber);
        Assert.Equal("2026", item.DisplayBaseYear);
        // نوع الملف والدائرة والثلاثي.
        Assert.Equal("سند مصارف", item.FileType);
        Assert.Equal("دائرة تنفيذ دمشق", item.Court);
        Assert.Equal("خالد", item.BorrowerFather);
        Assert.Equal("الخطيب", item.BorrowerFamily);
        // فرع الجهة المطابق.
        Assert.NotNull(item.MatchedEntries);
        Assert.Contains(item.MatchedEntries!, e => e.Id == _entryDamascusId);
    }

    [PostgresFact]
    public async Task ListFiles_BaseNumberFallback_ToFileNumber_WhenNoBaseRows()
    {
        var id = await SeedDocAsync("بلا أساس", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 50, fileNumber: "77", fileYear: "2024");

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        var item = page.Items.Single(i => i.Id == id);
        Assert.Equal("77", item.DisplayBaseNumber);
        Assert.Equal("2024", item.DisplayBaseYear);
    }

    [PostgresFact]
    public async Task Stats_BranchFilter_ScopesCountsAndAmounts()
    {
        await SeedDocAsync("دمشق 1", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);
        await SeedDocAsync("لاذقية 1", null, null, _entryAleppoId, ExecutionStatusCatalog.Deferred, false, "دولار أمريكي", 90);

        var all = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(2, all.TotalFiles);

        var damascus = await _reads.Stats.GetStatsAsync(_delegateGroupId, default, _entryDamascusId);
        Assert.Equal(1, damascus.TotalFiles);
        Assert.Equal(1, damascus.CirculatingFiles);
        Assert.Single(damascus.PerEntry);
        Assert.Equal(_entryDamascusId, damascus.PerEntry[0].EntryId);
    }

    [PostgresFact]
    public async Task Stats_AmountBreakdown_GroupedPerCurrency_NoCrossCurrencySum()
    {
        await SeedDocAsync("ليرة 1", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);
        await SeedDocAsync("ليرة 2", null, null, _entryDamascusId, ExecutionStatusCatalog.Deferred, false, "ليرة سورية", 250);
        await SeedDocAsync("دولار 1", null, null, _entryDamascusId, null, false, "دولار أمريكي", 90);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);

        Assert.NotNull(stats.AmountTotals);
        var lira = stats.AmountTotals!.First(c => c.Currency == "ليرة سورية");
        Assert.Equal(2, lira.Files);
        Assert.Equal(350m, lira.TotalAmount);
        var dollar = stats.AmountTotals!.First(c => c.Currency == "دولار أمريكي");
        Assert.Equal(1, dollar.Files);
        Assert.Equal(90m, dollar.TotalAmount);

        Assert.NotNull(stats.AmountByStatus);
        var deferred = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.Deferred);
        Assert.Equal(1, deferred.Files);
        Assert.Equal(250m, deferred.Totals.Single().TotalAmount);
        var circulating = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.StateCirculating);
        Assert.Equal(2, circulating.Files);
    }

    [PostgresFact]
    public async Task Stats_BranchOutsideScope_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _reads.Stats.GetStatsAsync(_delegateGroupId, default, 999999));
    }

    [PostgresFact]
    public async Task DraftWithStatus_ClassifiedByStatus_NotAsDraft_FilterMatchesCounters()
    {
        // F1: المسودة ذات الحالة تُحتسب في سلّة حالتها (مطابقة قوائم المحامين والمدير)،
        // وفلتر «تحت رفع» يشترط فراغ الحالة — فلا ازدواج بين الفلترين.
        await SeedDocAsync("مسودة متريثة", null, null, _entryDamascusId, ExecutionStatusCatalog.Deferred, true, "ليرة سورية", 100);
        await SeedDocAsync("مسودة خالصة", null, null, _entryDamascusId, null, true, "ليرة سورية", 50);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.DeferredFiles);
        Assert.Equal(1, stats.DraftFiles);

        var drafts = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.DraftFilter, 1, 20);
        Assert.Equal(1, drafts.TotalCount);
        Assert.Equal("مسودة خالصة", drafts.Items[0].BorrowerName);

        var deferred = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.Deferred, 1, 20);
        Assert.Equal(1, deferred.TotalCount);
    }

    [PostgresFact]
    public async Task UnknownStatusFilter_Rejected_NotSilentlyIgnored()
    {
        // M3: قيمة غريبة تُرفض (400) كقوائم المحامين — لا سقوط صامت بلا فلتر.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _reads.Files.ListFilesAsync(_delegateGroupId, null, "حالة غريبة", 1, 20));
    }

    [PostgresFact]
    public async Task LegacyUnknownStatus_CountedAsCirculating_BucketsReconcile()
    {
        // `PB-002` (`BQ-035`): الحالات اليتيمة مستحيلة قاعديًا — زرع صف إرثي
        // مرفوض عند الحفظ (كان يُطوى «متداولًا» قبل التجميد؛ التوفيق مغطى بغيره).
        await SeedDocAsync("متداول", null, null, _entryDamascusId, null, false, "ليرة سورية", 30);
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SeedDocAsync("إرثي", null, null, _entryDamascusId, "حالة إرثية قديمة", false, "ليرة سورية", 70));

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.TotalFiles);
        Assert.Equal(1, stats.CirculatingFiles);
    }

    /// <summary>
    /// ينشئ نسخة إنابة حقيقية: ملف منيب + ملف مناب مربوط بسجل إنابة فعلي
    /// (`SourceDelegationId` مفتاح أجنبي — لا قيمة وهمية).
    /// </summary>
    private async Task<int> SeedDelegationCopyAsync(
        string borrower, string? execStatus, bool isDraft, string currency, decimal amount)
    {
        // المنيب بلا أي رابط جهة — خارج كل النطاقات عمدًا حتى لا يلوّث العدّ.
        var source = new Document
        {
            CreatedById = 1,
            BorrowerName = "منيب " + borrower,
            IsDraft = false,
            ExecStatus = string.Empty,
            AmountNumeric = amount,
            Currency = currency,
            GeneralEntitySide = "applicant",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            SearchText = string.Empty,
        };
        _db.Documents.Add(source);
        await _db.SaveChangesAsync();
        var copyId = await SeedDocAsync(borrower, null, null,
            _entryDamascusId, execStatus, isDraft, currency, amount);
        var delegation = new DocumentDelegation { SourceDocumentId = source.Id, CreatedById = 1 };
        _db.DocumentDelegations.Add(delegation);
        await _db.SaveChangesAsync();
        var copy = await _db.Documents.FindAsync(copyId);
        copy!.SourceDelegationId = delegation.Id;
        await _db.SaveChangesAsync();
        return copyId;
    }

    [PostgresFact]
    public async Task DelegationFiles_CountedNotSummed_PerB6()
    {
        // F4 (مرآة ب6): نسخ الإنابة والحالات الانتهائية تُحتسب عددًا دون مبالغ.
        await SeedDocAsync("منيب منفذ", null, null, _entryDamascusId, ExecutionStatusCatalog.ExecutedBySettlement, false, "ليرة سورية", 1000);
        await SeedDocAsync("منفذ إنابة", null, null, _entryDamascusId, ExecutionStatusCatalog.DelegationExecuted, false, "ليرة سورية", 1000);
        await SeedDocAsync("مسترد", null, null, _entryDamascusId, ExecutionStatusCatalog.Recovered, false, "ليرة سورية", 1000);
        await SeedDelegationCopyAsync("مسوّاة منابة", ExecutionStatusCatalog.ExecutedBySettlement, false, "ليرة سورية", 1000);
        await SeedDelegationCopyAsync("منابة متداولة", null, false, "ليرة سورية", 1000);
        await SeedDocAsync("متداول أصيل", null, null, _entryDamascusId, null, false, "ليرة سورية", 500);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);

        // العدّ كامل: المنفذة 4 (منيب + إنابة + مسترد + مسوّاة منابة)، والمتداولة 2.
        Assert.Equal(6, stats.TotalFiles);
        Assert.Equal(4, stats.ExecutedFiles);
        Assert.Equal(2, stats.CirculatingFiles);

        // المجاميع فوق الحاملات فقط: 1000 (منيب) + 500 (متداول أصيل).
        var lira = stats.AmountTotals!.First(c => c.Currency == "ليرة سورية");
        Assert.Equal(2, lira.Files);
        Assert.Equal(1500m, lira.TotalAmount);

        // صف «منفذ»: ملفاته = العدّاد الكامل، ومجاميعه = الحاملات فقط (المنيب وحده).
        var executed = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.ExecutedFilter);
        Assert.Equal(4, executed.Files);
        Assert.Equal(1000m, executed.Totals.Single().TotalAmount);

        // صف «متداول»: ملفاه، ومبلغ الأصيل وحده (المنابة المتداولة مستثناة).
        var circulating = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.StateCirculating);
        Assert.Equal(2, circulating.Files);
        Assert.Equal(500m, circulating.Totals.Single().TotalAmount);
    }

    [PostgresFact]
    public async Task FilterCounts_MatchStatsBuckets_PerStatus()
    {
        // لازمة التطابق: رقم الفلتر يساوي رقم البطاقة لكل حالة.
        await SeedDocAsync("متداول", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);
        await SeedDocAsync("تريث", null, null, _entryDamascusId, ExecutionStatusCatalog.Deferred, false, "ليرة سورية", 100);
        await SeedDocAsync("منفذ", null, null, _entryDamascusId, ExecutionStatusCatalog.ExecutedBySettlement, false, "ليرة سورية", 100);
        await SeedDocAsync("محال", null, null, _entryDamascusId, ExecutionStatusCatalog.ReferredToStart, false, "ليرة سورية", 100);
        await SeedDocAsync("مسودة", null, null, _entryDamascusId, null, true, "ليرة سورية", 100);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        var cases = new[]
        {
            (ExecutionStatusCatalog.StateCirculating, stats.CirculatingFiles),
            (ExecutionStatusCatalog.Deferred, stats.DeferredFiles),
            (ExecutionStatusCatalog.ExecutedFilter, stats.ExecutedFiles),
            (ExecutionStatusCatalog.ReferredToStart, stats.ReferredToStartFiles),
            (ExecutionStatusCatalog.DraftFilter, stats.DraftFiles),
        };
        foreach (var (status, expected) in cases)
        {
            var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, status, 1, 20);
            Assert.Equal(expected, page.TotalCount);
        }
    }

    [PostgresFact]
    public async Task Export_WithBranchFilter_Succeeds_AndOutsideScope_ThrowsUnauthorized()
    {
        await SeedDocAsync("دمشق", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);

        await using var stream = await _portal.ExportWorkbookAsync(_delegateGroupId, null, null, "tester", default, _entryDamascusId);
        Assert.NotNull(stream);
        Assert.True(stream.Length > 0);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _portal.ExportWorkbookAsync(_delegateGroupId, null, null, "tester", default, 999999));
    }

    [PostgresFact]
    public async Task LatestBaseNumber_Pinned_RegardlessOfYear()
    {
        // N1: انحراف موثّق — الأحدث دائمًا حتى بسنة مستقبلية (بخلاف قوائم المحامين).
        var id = await SeedDocAsync("مستقبلي", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 100, fileNumber: "99", fileYear: "2026");
        var futureYear = TestClock.CurrentYear + 2;
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = futureYear,
            BaseNumber = "7777",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        var item = page.Items.Single(i => i.Id == id);
        Assert.Equal("7777", item.DisplayBaseNumber);
        Assert.Equal(futureYear.ToString(), item.DisplayBaseYear);
    }

    [PostgresFact]
    public async Task PartiallyExecuted_IsAlwaysCirculating_CounterMatchesFilter()
    {
        // قرار المالك: «منفذ جبريا + منفذ جزئيا» متداول دائمًا (بوابة ومحامين ومدير).
        // وصف `ExecSubStatus` الفارغ (صفوف قديمة) يُعامل منفذًا كاملًا — مطابقة C# لا SQL الثلاثي.
        await SeedDocAsync("جزئي", null, null, _entryDamascusId,
            ExecutionStatusCatalog.ExecutedForcibly, false, "ليرة سورية", 1000,
            execSubStatus: ExecutionStatusCatalog.SubPartiallyExecuted);
        await SeedDocAsync("كامل", null, null, _entryDamascusId,
            ExecutionStatusCatalog.ExecutedForcibly, false, "ليرة سورية", 2000,
            execSubStatus: ExecutionStatusCatalog.SubFullyExecuted);
        await SeedDocAsync("قديم بلا فرعي", null, null, _entryDamascusId,
            ExecutionStatusCatalog.ExecutedForcibly, false, "ليرة سورية", 3000,
            execSubStatus: null);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(3, stats.TotalFiles);
        Assert.Equal(1, stats.CirculatingFiles);
        Assert.Equal(2, stats.ExecutedFiles);

        var executed = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.ExecutedFilter, 1, 20);
        Assert.Equal(stats.ExecutedFiles, executed.TotalCount);
        var circulating = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.StateCirculating, 1, 20);
        Assert.Equal(stats.CirculatingFiles, circulating.TotalCount);
        Assert.Equal("جزئي", circulating.Items[0].BorrowerName);

        // مبلغ الجزئي في سلّة المتداول لا المنفذ.
        var circulatingRow = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.StateCirculating);
        Assert.Equal(1000m, circulatingRow.Totals.Single().TotalAmount);
        var executedRow = stats.AmountByStatus!.First(s => s.Status == ExecutionStatusCatalog.ExecutedFilter);
        Assert.Equal(5000m, executedRow.Totals.Single().TotalAmount);
    }

    [PostgresFact]
    public async Task LegacyUnknownStatus_FoldedIntoCirculating_FilterMatchesCounter()
    {
        // `PB-002` (`BQ-035`): زرع اليتيم مرفوض — والفلتر == العدّاد على الصالح.
        // (الصالح أولًا: الإدخال الفاشل يبقى متتبَّعًا فيسمم أي حفظ لاحق.)
        await SeedDocAsync("متداول", null, null, _entryDamascusId, null, false, "ليرة سورية", 30);
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SeedDocAsync("إرثي", null, null, _entryDamascusId, "قيد المعالجة", false, "ليرة سورية", 100));

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.TotalFiles);
        Assert.Equal(1, stats.CirculatingFiles);

        var circulating = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.StateCirculating, 1, 20);
        Assert.Equal(stats.CirculatingFiles, circulating.TotalCount);
    }

    [PostgresFact]
    public async Task AmountSet_GroupedByCurrency_ZeroSkipped()
    {
        // قاعدة واحدة: المصرفي يقرأ Amount* فقط، ولا يُجمع مع InclusionAmount*.
        // الصفري يُسقط فلا ملف وهمي في العملة الافتراضية — والملف الصفري كليًا
        // يُحتسب عددًا في سلّته دون أي مجموع.
        await SeedDocAsync("متعدد", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 1000, currency2: "دولار أمريكي", amount2: 50,
            inclusionCurrency: "ليرة سورية", inclusionAmount: 200);
        await SeedDocAsync("صفري", null, null, _entryDamascusId, null, false, "ليرة سورية", 0);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(2, stats.TotalFiles);
        Assert.Equal(2, stats.CirculatingFiles);

        var lira = stats.AmountTotals!.Single(c => c.Currency == "ليرة سورية");
        Assert.Equal(1000m, lira.TotalAmount);
        Assert.Equal(1, lira.Files);
        var dollar = stats.AmountTotals!.Single(c => c.Currency == "دولار أمريكي");
        Assert.Equal(50m, dollar.TotalAmount);
        Assert.Equal(1, dollar.Files);
        Assert.Equal(2, stats.AmountTotals!.Count);
    }

    [PostgresFact]
    public async Task InclusionSet_GroupedByCurrency_ZeroSkipped()
    {
        // العادي يقرأ InclusionAmount* فقط، حتى لو وُجد Amount* قديم — لا جمع.
        await SeedDocAsync("عادي", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 1000,
            inclusionCurrency: "ليرة سورية", inclusionAmount: 200,
            contractTypeSelector: "عادي");

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);

        var lira = Assert.Single(stats.AmountTotals!);
        Assert.Equal("ليرة سورية", lira.Currency);
        Assert.Equal(200m, lira.TotalAmount);
        Assert.Equal(1, lira.Files);
    }

    [PostgresFact]
    public async Task DetailResponse_ScrubsUnconsumedInternalFields_KeepsConsumedOnes()
    {
        // ق7 سلكيًا: كل حقل لا تستهلكه واجهة التفاصيل يُحجب — والحارس يفشل عند أي تسرب لاحق.
        var id = await SeedDocAsync("محجوب", "أب", "عائلة", _entryDamascusId, null, false,
            "ليرة سورية", 100, fileType: "سند مصارف", court: "دائرة تنفيذ دمشق");
        var branch = new Branch { Name = "فرع الإدارة" };
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync();
        var doc = await _db.Documents.FindAsync(id);
        doc!.PrintCount = 3;
        doc.Lawyer = "محامٍ داخلي";
        doc.Branch = branch;
        doc.Version = 9;
        await _db.SaveChangesAsync();

        var response = await _portal.GetFileAsync(_delegateGroupId, id, "tester");
        Assert.NotNull(response);
        Assert.Equal(0, response.Version);
        Assert.Null(response.Notes);
        Assert.Null(response.ImmediateActions);
        Assert.Equal(0, response.PrintCount);
        Assert.Null(response.AdministrativeBranchName);
        Assert.Null(response.BranchId);
        Assert.Equal(0, response.CreatedById);
        // نقطة 5: `Lawyer` محفوظ الآن للعرض في بطاقة «المحامي المختص» (لا يُصفَّر).
        Assert.Equal("محامٍ داخلي", response.Lawyer);
        Assert.False(response.NeedsRotation);
        Assert.False(response.HasAppeals);
        Assert.Null(response.MatchedAppealId);
        Assert.Null(response.SourceDelegationId);
        Assert.NotNull(response.Assignments);

        // لا إفراط في الحجب: المستهلك يبقى.
        Assert.Equal("محجوب", response.BorrowerName);
        Assert.Equal("سند مصارف", response.FileType);
        Assert.Equal("دائرة تنفيذ دمشق", response.Court);
    }

    [PostgresFact]
    public async Task AppealsBreakdown_ExplicitSets_UnknownIsPending()
    {
        // `PB-002` (`BQ-035`): المغلق = محسوم/مشطوب حصرًا قاعديًا — أي حالة
        // مستقبلية مرفوضة عند الزرع (كانت معلّقة ظاهرة قبل التجميد).
        var inScope = await SeedDocAsync("داخل", null, null, _entryDamascusId, null, false, "ليرة سورية", 10);
        var outScope = new Document
        {
            CreatedById = 1,
            BorrowerName = "خارج",
            IsDraft = false,
            ExecStatus = string.Empty,
            AmountNumeric = 10,
            GeneralEntitySide = "applicant",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            SearchText = "خارج",
        };
        _db.Documents.Add(outScope);
        await _db.SaveChangesAsync();
        _db.DocumentAppeals.AddRange(
            new DocumentAppeal { DocumentId = inScope, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Pending, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 },
            new DocumentAppeal { DocumentId = inScope, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Decided, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 },
            new DocumentAppeal { DocumentId = inScope, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.StruckOff, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 },
            new DocumentAppeal { DocumentId = outScope.Id, Direction = AppealDirectionCatalog.Appellants, Status = AppealStatusCatalog.Pending, AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 });
        await _db.SaveChangesAsync();

        _db.DocumentAppeals.Add(
            new DocumentAppeal { DocumentId = inScope, Direction = AppealDirectionCatalog.Appellants, Status = "حالة مستقبلية", AppellantsJson = "[]", AppelleesJson = "[]", CreatedById = 1 });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.PendingAppeals);
        Assert.Equal(2, stats.ClosedAppeals);
    }

    [PostgresFact]
    public async Task MonthlySeries_AnchoredToInjectedClock()
    {
        // السلسلة حتى الشهر الحالي بتوقيت النظام المحقون — لا `DateTime.UtcNow` مباشرة.
        var fakeClock = new FakeTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
        var reads = PortalReadHandlerFactory.Create(_db, clock: fakeClock);

        await SeedDocAsync("يونيو", null, null, _entryDamascusId, null, false, "ليرة سورية", 10,
            createdAt: new DateTime(2026, 6, 5, 0, 0, 0, DateTimeKind.Utc));
        await SeedDocAsync("أبريل", null, null, _entryDamascusId, null, false, "ليرة سورية", 10,
            createdAt: new DateTime(2026, 4, 10, 0, 0, 0, DateTimeKind.Utc));

        var stats = await reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(12, stats.Monthly.Count);
        Assert.Equal((2025, 7), (stats.Monthly[0].Year, stats.Monthly[0].Month));
        Assert.Equal((2026, 6), (stats.Monthly[11].Year, stats.Monthly[11].Month));
        Assert.Equal(1, stats.Monthly[11].Files);
        Assert.Equal(1, stats.Monthly[9].Files);
        Assert.Equal(0, stats.Monthly[10].Files);
    }

    [PostgresFact]
    public async Task ListItem_DisplayStatus_FromSingleSource()
    {
        // الشارة من `DocumentStatusResolver` — لا تصنيف في الواجهة.
        await SeedDocAsync("جبري", null, null, _entryDamascusId,
            ExecutionStatusCatalog.ExecutedForcibly, false, "ليرة سورية", 10);
        await SeedDocAsync("جزئي", null, null, _entryDamascusId,
            ExecutionStatusCatalog.ExecutedForcibly, false, "ليرة سورية", 10,
            execSubStatus: ExecutionStatusCatalog.SubPartiallyExecuted);
        await SeedDocAsync("مسترد", null, null, _entryDamascusId,
            ExecutionStatusCatalog.Recovered, false, "ليرة سورية", 10);

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        var byName = page.Items.ToDictionary(i => i.BorrowerName!);
        Assert.Equal("منفذ", byName["جبري"].DisplayStatus);
        Assert.Equal("متداول / منفذ جزئيا", byName["جزئي"].DisplayStatus);
        Assert.Equal("مسترد", byName["مسترد"].DisplayStatus);
    }

    [PostgresFact]
    public async Task EntryDelegate_SeesOnlyOwnEntry_AndRejectsOtherEntry()
    {
        await SeedDocAsync("دمشق", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);
        await SeedDocAsync("لاذقية", null, null, _entryAleppoId, null, false, "ليرة سورية", 200);

        var stats = await _reads.Stats.GetStatsAsync(_delegateEntryId);
        Assert.Equal(1, stats.TotalFiles);

        var files = await _reads.Files.ListFilesAsync(_delegateEntryId, null, null, 1, 20);
        Assert.Equal(1, files.TotalCount);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _reads.Stats.GetStatsAsync(_delegateEntryId, default, _entryAleppoId));
    }

    [PostgresFact]
    public async Task H1_StruckOffExecutedSide_ExcludedFromListStatsAndCirculating()
    {
        // عائلة «منفذ عليه» المشطوبة تسجّل شطبها في ExecutedStatus لا ExecStatus —
        // يجب استبعادها من القائمة والعدّادات والتصدير (كقائمة المحامين)، لا احتسابها «متداولًا».
        var struckId = await SeedDocAsync("مشطوب", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 100, generalEntitySide: "executed",
            executedStatus: ExecutedStatusCatalog.StruckOff);
        AttachExecutedPartyOnly(struckId, _entryDamascusId);
        var liveId = await SeedDocAsync("حي", null, null, _entryDamascusId, null, false,
            "ليرة سورية", 100, generalEntitySide: "executed",
            executedStatus: ExecutedStatusCatalog.Executed);
        AttachExecutedPartyOnly(liveId, _entryDamascusId);

        var list = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Contains(list.Items, f => f.Id == liveId); // شاهد: الرؤية عبر فرع المنفذ تعمل
        Assert.DoesNotContain(list.Items, f => f.Id == struckId);

        var circulating = await _reads.Files.ListFilesAsync(
            _delegateGroupId, null, ExecutionStatusCatalog.StateCirculating, 1, 20);
        Assert.DoesNotContain(circulating.Items, f => f.Id == struckId);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.TotalFiles);
        // الطرف المنفذ بحالة «منفذ» سلّته «منفذ» لا «متداول» (W5/B3).
        Assert.Equal(0, stats.CirculatingFiles);
        Assert.Equal(1, stats.ExecutedFiles);
    }

    /// <summary>
    /// يجرّد الملف من فرع الطالب ويعلّقه بفرع المنفذ وحده — فتأتي رؤيته في البوابة
    /// من فرع «منفذ عليه» حصرًا (أمانة الاختبار تقتضي عدم الالتفاف عبر فرع الطالب).
    /// </summary>
    private void AttachExecutedPartyOnly(int docId, int registryId)
    {
        var registry = _db.PublicEntities.Find(registryId)!;
        var doc = _db.Documents.Find(docId)!;
        doc.ApplicantPublicEntities.Clear();
        doc.ApplicantRegistryId = null;
        doc.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            EntityName = "جهة منفذ عليها",
            Governorate = "دمشق",
            RegistryId = registryId,
            Registry = registry,
        });
        _db.SaveChanges();
    }

    [PostgresFact]
    public async Task H2_DetailResponse_ScrubsRemainingUnconsumedFields()
    {
        // SoldAssetIds/ForcedExecutionDate/GeneralEntitySideLabel: لا تستهلكها أي بطاقة
        // بوابة (مُدقَّقة ضد PortalFileDetail وكل المشتركات المعروضة فيه) — فتُحجب سلكيًا.
        var id = await SeedDocAsync("متبق", null, null, _entryDamascusId, null, false, "ليرة سورية", 100);
        var doc = await _db.Documents.FindAsync(id);
        doc!.SoldAssetIds = "[7]";
        doc.ForcedExecutionDate = "1/1/2024";
        await _db.SaveChangesAsync();

        var response = await _portal.GetFileAsync(_delegateGroupId, id, "tester");
        Assert.NotNull(response);
        Assert.Empty(response.SoldAssetIds);
        Assert.Null(response.ForcedExecutionDate);
        Assert.Null(response.GeneralEntitySideLabel);
        Assert.Null(response.DeletedAt);
        Assert.Null(response.BranchName);
        // النطاق الداخلي (§5): معرف الشعبة واسمها يُحجبان سلكيًا كالدائرة.
        Assert.Null(response.SectionId);
        Assert.Null(response.SectionName);
        // بطاقة «تذكيرات الشطب» داخلية للمحامي: تاريخ آخر نشاط ومصدره محجوبان في البوابة.
        Assert.Null(response.LastActivityDate);
        Assert.Null(response.LastActivitySource);
    }

    [PostgresFact]
    public async Task AmountSet_AllAmountsGroupedPerCurrency_ZeroSkipped()
    {
        // المصرفي: Amount* فقط؛ Inclusion* لا تُجمع معها.
        await SeedDocAsync("ستة", null, null, _entryDamascusId, null, false,
            "ليرة", 100, currency2: "دولار", amount2: 50,
            inclusionCurrency: "ليرة", inclusionAmount: 200,
            currency3: "يورو", amount3: 30,
            inclusionCurrency2: "دولار", inclusionAmount2: 5,
            inclusionCurrency3: "دينار", inclusionAmount3: 7);

        var stats = await _reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(3, stats.AmountTotals!.Count);
        Assert.Equal(100m, stats.AmountTotals.Single(c => c.Currency == "ليرة").TotalAmount);
        Assert.Equal(50m, stats.AmountTotals.Single(c => c.Currency == "دولار").TotalAmount);
        Assert.Equal(30m, stats.AmountTotals.Single(c => c.Currency == "يورو").TotalAmount);
        Assert.DoesNotContain(stats.AmountTotals, c => c.Currency == "دينار");
        Assert.All(stats.AmountTotals, c => Assert.Equal(1, c.Files));
    }

    [PostgresFact]
    public async Task MonthlySeries_MonthBoundaryRespectsLocalZone()
    {
        // 2026-06-30T22:00Z هو حزيران بتوقيت UTC لكن تموز محليًا (+3):
        // يُحتسب في تموز — الحالة التي وُجد التحويل المحلي لأجلها.
        var fakeClock = new FakeTimeProvider(new DateTimeOffset(2026, 7, 1, 0, 30, 0, TimeSpan.Zero));
        var reads = PortalReadHandlerFactory.Create(_db, clock: fakeClock);
        await SeedDocAsync("حدّ", null, null, _entryDamascusId, null, false, "ليرة سورية", 10,
            createdAt: new DateTime(2026, 6, 30, 22, 0, 0, DateTimeKind.Utc));

        var stats = await reads.Stats.GetStatsAsync(_delegateGroupId);
        Assert.Equal(1, stats.Monthly.Single(m => m.Year == 2026 && m.Month == 7).Files);
        Assert.Equal(0, stats.Monthly.Single(m => m.Year == 2026 && m.Month == 6).Files);
    }

    [PostgresFact]
    public void PortalDetailResponse_EveryPropertyHasExplicitDisposition()
    {
        // الحارس الحقيقي (H2): أي حقل جديد في `DocumentResponse` بلا تصريف صريح
        // يُفشل هذا الاختبار — فيُجبَر المطوّر على قرار «يُحجب أم يُعرض» بدل التسرب الصامت.
        // - محجوب: تُصفّره `PortalService.GetFileAsync` (ويغطيه اختبار التنقية سلوكيًا).
        // - مستهلك: تثبت قراءته في `PortalFileDetail` أو مشترك معروض فيه (دُقِّق حقلًا بحقل).
        // - مقبول: غير مستهلك لكنه بلا حساسية وموثّق السبب هنا حصرًا.
        var scrubbed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Notes", "ImmediateActions", "PrintCount",
            "AdministrativeBranchName", "BranchId", "CreatedById",
            "NeedsRotation", "HasAppeals", "MatchedAppealId",
            "SourceDelegationId", "SoldAssetIds", "ForcedExecutionDate",
            "GeneralEntitySideLabel", "DeletedAt", "BranchName",
            // سجل الدوائر: المعرف المرجعي وعلم الانتظار داخليان فيُحجبان سلكيًا.
            "ExecutionCircuitId", "NeedsRegistration",
            // الشعب: معرف الشعبة واسمها داخليان للنطاق (§5) فيُحجبان سلكيًا كالدائرة.
            "SectionId", "SectionName",
            // RF-010: عدّاد التزامن يُصفَّر سلكيًا للبوابة (بلا سطح كتابة فيها).
            "Version",
            // بطاقة «تذكيرات الشطب» داخلية للمحامي: يُصفَّران سلكيًا في البوابة.
            "LastActivityDate", "LastActivitySource",
        };
        var consumed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Id", "CreatedAt", "UpdatedAt", "DocumentType", "IsDraft",
            "BorrowerName", "BorrowerFather", "BorrowerFamily", "BorrowerMother",
            "BorrowerBirth", "BorrowerRegister", "BorrowerNationalId",
            "BorrowerAddress", "BorrowerAddressType",
            "BorrowerRepresentativeName", "BorrowerRepresentativeFather",
            "BorrowerRepresentativeFamily", "BorrowerRepresentativeCapacity",
            "BorrowerRepresentativeAddressType", "BorrowerRepresentativeAddress",
            "BorrowerNature", "BorrowerRegistrationNumber", "BorrowerRepresentedBy",
            "ContractType", "ContractTypeSelector", "ContractNumber", "ContractDate",
            "AnnexType", "AnnexNumber", "AnnexDate", "Annexes", "InclusionText", "InclusionNotes",
            "AmountNumeric", "AmountWords", "Currency",
            "Amount2Numeric", "Amount2Words", "Currency2",
            "Amount3Numeric", "Amount3Words", "Currency3",
            "InclusionAmountNumeric", "InclusionAmountWords", "InclusionCurrency",
            "InclusionAmount2Numeric", "InclusionAmount2Words", "InclusionCurrency2",
            "InclusionAmount3Numeric", "InclusionAmount3Words", "InclusionCurrency3",
            "Court", "Applicant",
            "Lawyer", "ReferredFromLawyer", "ReferredAt",
            "FileNumber", "DisplayFileNumber", "DisplayFileYear",
            "FileType", "FileYear", "FileIncoming", "FileIncomingDate",
            // حقول «الملف المرمم» (صفة الترميم): بيانات الملف المصدر نفسها، يعرضها
            // `FileDataCard` المشترك في تفاصيل البوابة أيضًا — فتُحسب مستهلكة لا محجوبة.
            "RestoredFileNumber", "RestoredFileType", "RestoredFileYear",
            "UnderFilingNumber", "FileRegistrationDate",
            "DisplayStatus", "ExecStatus", "ExecSubStatus",
            "CollectedAmount", "CollectedAmount2", "CollectedAmount3",
            "CollectedCurrency", "CollectedCurrency2", "CollectedCurrency3",
            "GeneralEntitySide",
            "ExecutedStatus", "ExecutedDescription",
            "FileReceiptDate", "FileReceiptNumber",
            "ExecutedRequiredAmount", "ExecutedRequiredCurrency",
            "ExecutedRequiredAmount2", "ExecutedRequiredCurrency2",
            "ExecutedRequiredAmount3", "ExecutedRequiredCurrency3",
            "ExecutedPaidAmount", "ExecutedPaidCurrency",
            "ExecutedPaidAmount2", "ExecutedPaidCurrency2",
            "ExecutedPaidAmount3", "ExecutedPaidCurrency3",
            "ExecutedDepositDate", "ExecutedExecutionDate",
            "ForcibleTransferDate", "ForcibleTransferNoticeNumber",
            "StruckOffDate",
            "RenewalFileReceiptNumber", "RenewalFileReceiptDate",
            "RenewalFileNumber", "RenewalFileType", "RenewalDate",
            "NoFundsDemandNumber", "NoFundsDemandDate",
            "StartReferralNumber", "StartReferralDate",
            "BaraetNumber", "BaraetDate", "BaraetRegNumber", "BaraetRegDate",
            "TarithNumber", "TarithDate", "TarithRegNumber", "TarithRegDate",
            "SayerNumber", "SayerDate", "SayerRegNumber", "SayerRegDate",
            "SeizureDate",
            "Guarantors", "Assets", "BorrowerHeirs", "ExecutionActions",
            "ExecutionApplicants", "ExecutedPublicEntities", "ExecutedNaturalPersons",
            "ApplicantPublicEntities", "Assignments",
            "FileArrivalNumber", "FileArrivalDate",
            "Occurrences", "Interventions",
            // صفة «الجهة العامة متدخلة»: بيانات الملف نفسها (غير حساسة)، تُعرض في التفاصيل.
            "IntervenerPublicEntities", "IntervenerParties", "IntervenerEntityName",
            "InterventionDate", "PublicEntityLetterNumber", "PublicEntityLetterDate", "InterventionSubject",
            // نوع الحجز الاحتياطي وتاريخ التنفيذ ورقم أساس الدعوى: تعرضها `ExecutoryDocumentCard`
            // المشترك في تفاصيل البوابة، ورقم أساس الدعوى خاص بالاحتياطي.
            "PrecautionaryType", "PrecautionaryExecutionDate", "LawsuitBaseNumber",
        };
        var accepted = new HashSet<string>(StringComparer.Ordinal)
        {
            // مفتاح تسريع خلفي مشتق (لا يقرؤه العرض): معرّفات القيود مكشوفة أصلًا
            // عبر النطاق والقيود المطابقة — فلا حساسية إضافية.
            "ApplicantRegistryId",
            // تاريخ إعادة الملف للدائرة المنيبة: معلومة تشغيلية غير حساسة،
            // تُستهلك في صفحة «الملفات المنفذة» لا في تفاصيل بوابة المندوب.
            "DelegationReturnDate",
        };
        var undisposed = typeof(DocumentResponse).GetProperties(
                BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Where(n => !scrubbed.Contains(n) && !consumed.Contains(n) && !accepted.Contains(n))
            .ToList();
        Assert.Empty(undisposed);
    }

    [PostgresFact]
    public void PortalListItem_EveryPropertyHasExplicitDisposition()
    {
        // G1: عقد القائمة (`PortalFileListItemDto`) مسار مستقل عن التفاصيل —
        // أي حقل جديد فيه بلا تصريف صريح يُفشل هذا الاختبار. دُقّق الاستهلاك
        // حقلًا بحقل ضد `PortalFileCard` (المستهلك الإنتاجي الوحيد):
        // - مستهلك: يُقرأ في البطاقة (الاسم/الشارة/الأساس/النوع/الدائرة/القيود).
        // - مقبول: غير مستهلك لكنه بيانات القضية نفسها الظاهرة في التفاصيل أيضًا
        //   (القائمة عرض جزئي لملفات النطاق نفسها) — فلا حساسية إضافية، ويُوثَّق هنا حصرًا.
        var consumed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Id", "DocumentType", "IsDraft",
            "BorrowerName", "BorrowerFather", "BorrowerFamily",
            "ExecStatus", "DisplayStatus",
            "FileType", "Court", "DisplayBaseNumber", "DisplayBaseYear",
            "MatchedEntries",
            // شارة «مرمم» في بطاقة القائمة (`PortalFileCard`) — صفة الملف كما في التفاصيل.
            "GeneralEntitySide",
        };
        var accepted = new HashSet<string>(StringComparer.Ordinal)
        {
            // طالب التنفيذ وملخص المنفذ عليه والمبلغ وعملته وتاريخا القيد —
            // كلها ظاهرة في صفحة التفاصيل للملف نفسه.
            "Applicant", "ExecutedEntitiesSummary",
            "AmountNumeric", "Currency",
            "CreatedAt", "UpdatedAt",
        };
        var undisposed = typeof(PortalFileListItemDto).GetProperties(
                BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Where(n => !consumed.Contains(n) && !accepted.Contains(n))
            .ToList();
        Assert.Empty(undisposed);

        // القيود المطابقة عقد متداخل: أي حقل جديد فيه يستوجب مراجعة عرض صريحة.
        var entryProps = typeof(PortalScopeEntryDto).GetProperties(
                BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(entryProps.SetEquals(
            new HashSet<string>(StringComparer.Ordinal) { "Id", "Governorate", "BranchName", "IsActive" }),
            "حقل جديد في PortalScopeEntryDto — راجع عرضه في PortalFileCard أولًا");
    }
}
