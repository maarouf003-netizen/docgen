using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.TestSupport.Builders;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Application.Tests;

public class StatisticsRepositoryTests : PostgresDbTest
{
    private readonly IStatisticsRepository _stats;

    public StatisticsRepositoryTests()
    {
        var branch = new Branch { Name = "دمشق", Code = "DAM" };
        _db.Branches.Add(branch);
        _db.SaveChanges();
        _db.Users.Add(new User { Username = "u1", FullName = "مستخدم 1", Role = UserRole.Lawyer, BranchId = branch.Id });
        _db.SaveChanges();
        _db.Documents.AddRange(
            DocumentBuilder.Create().WithBranch(branch.Id).Draft().Borrower("أحمد", "العلي").Build(),
            DocumentBuilder.Create().WithBranch(branch.Id).WithExecStatus("منفذ بالتسوية")
                .Borrower("أحمد", "العلي").Amount(500).Collected(200).Build(),
            DocumentBuilder.Create().WithBranch(branch.Id).WithExecStatus("تريث")
                .Borrower("سامر", "حسن").Amount(700).Build(),
            DocumentBuilder.Create().WithBranch(null).WithExecStatus("منفذ جبريا")
                .Borrower("بلا فرع", "س").Amount(100).Collected(100).Build());
        _db.SaveChanges();
        _stats = new StatisticsRepository(_db, TestClock.Provider, TestClock.TimeZone);
    }


    [PostgresFact]
    public async Task Dashboard_WithoutBranchFilter_CountsAll()
    {
        var s = await _stats.GetDashboardStatsAsync(null);

        Assert.Equal(4, s.TotalDocuments);
        Assert.Equal(1, s.TotalDrafts);
        Assert.Equal(2, s.TotalExecuted);
        Assert.Equal(1, s.TotalDeferred);
        Assert.Equal(0, s.TotalActive);
        Assert.Equal(3, s.TotalBorrowers);
        Assert.Equal(1300, s.TotalAmount);
        Assert.Equal(300, s.TotalCollectedAmount);
    }

    [PostgresFact]
    public async Task Dashboard_WithBranchFilter_LimitsToBranch()
    {
        var branch = await _db.Branches.FirstAsync();
        var s = await _stats.GetDashboardStatsAsync(branch.Id);

        Assert.Equal(3, s.TotalDocuments);
        Assert.Equal(1, s.TotalDrafts);
        Assert.Equal(1, s.TotalExecuted);
        Assert.Equal(1, s.TotalDeferred);
        Assert.Equal(0, s.TotalActive);
        Assert.Equal(1200, s.TotalAmount);
        Assert.Equal(200, s.TotalCollectedAmount);
    }

    [PostgresFact]
    public async Task Dashboard_CountsDelegationExecutedAsExecuted()
    {
        // الملف المناب «منفذ إنابة» يُعامل منفذًا في إحصاءات لوحة القيادة
        // (لا يبقى محسوبًا في المتداول ولا يخرج من الإجمالي).
        var branch = await _db.Branches.FirstAsync();
        _db.Documents.Add(new Document
        {
            BranchId = branch.Id,
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = "مناب",
            BorrowerFamily = "س",
            AmountNumeric = 400,
            ExecStatus = ExecutionStatusCatalog.DelegationExecuted,
            RegistrationDate = new DocumentRegistrationDate { Date = "1/1/2026", DateParsed = new DateTime(2026, 1, 1) },
        });
        _db.SaveChanges();

        var s = await _stats.GetDashboardStatsAsync(branch.Id);

        Assert.Equal(4, s.TotalDocuments);
        Assert.Equal(1, s.TotalDrafts);
        Assert.Equal(2, s.TotalExecuted);
        Assert.Equal(1, s.TotalDeferred);
        Assert.Equal(0, s.TotalActive);
    }

    [PostgresFact]
    public async Task Dashboard_CountsActiveDirectly()
    {
        _db.Documents.AddRange(
            new Document { BranchId = 1, CreatedById = 1, IsDraft = false, BorrowerName = "م", BorrowerFamily = "م", AmountNumeric = 100, ExecStatus = string.Empty },
            new Document { BranchId = 1, CreatedById = 1, IsDraft = false, BorrowerName = "ن", BorrowerFamily = "ن", AmountNumeric = 200, ExecStatus = "منفذ جبريا", ExecSubStatus = "منفذ جزئيا" },
            new Document { BranchId = 1, CreatedById = 1, IsDraft = true, BorrowerName = "ح", BorrowerFamily = "ح", AmountNumeric = 0, ExecStatus = "تريث" });
        _db.SaveChanges();

        var s = await _stats.GetDashboardStatsAsync(1);

        Assert.Equal(6, s.TotalDocuments);
        Assert.Equal(1, s.TotalDrafts);
        Assert.Equal(2, s.TotalActive);
        Assert.Equal(1, s.TotalExecuted);
        Assert.Equal(2, s.TotalDeferred);
    }

    [PostgresFact]
    public async Task Dashboard_NullExecSubStatusForcibly_CountsAsExecuted()
    {
        // FR-004: مرآة القوائم (H4) — «منفذ جبريا» بلا حالة فرعية (صفوف قديمة) منفذ كامل
        // لا متداول، بصيغة صريحة لا تعتمد على منطق SQL الثلاثي المتفاوت بين المزودين.
        _db.Documents.Add(new Document
        {
            BranchId = 1,
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = "قديم",
            BorrowerFamily = "س",
            AmountNumeric = 100,
            ExecStatus = ExecutionStatusCatalog.ExecutedForcibly,
            ExecSubStatus = null,
        });
        _db.SaveChanges();

        var s = await _stats.GetDashboardStatsAsync(1);

        Assert.Equal(4, s.TotalDocuments);
        Assert.Equal(2, s.TotalExecuted);
        Assert.Equal(0, s.TotalActive);
    }

    [PostgresFact]
    public async Task Dashboard_ExcludesStruckOffExecutedFiles()
    {
        // الملفات المشطوبة (وضع «منفذ عليه») مستثناة من عدادات اللوحة مثل القوائم والتصدير:
        // سجلها الوحيد هو صفحة «الملفات المشطوبة».
        var today = TestClock.Today;
        _db.Documents.Add(new Document
        {
            BranchId = 1,
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = "مشطوب",
            BorrowerFamily = "مشطوب",
            AmountNumeric = 500,
            ExecStatus = string.Empty,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutedStatus = ExecutedStatusCatalog.StruckOff,
            StruckOffDate = DateTime.UtcNow,
            CreatedAt = new DateTime(today.Year, today.Month, 1),
        });
        _db.SaveChanges();

        var s = await _stats.GetDashboardStatsAsync(1);

        // التعداد يبقى كما كان قبل إضافة الملف المشطوب (3 ملفات في الفرع بمجموع 1200، بلا نشط).
        Assert.Equal(3, s.TotalDocuments);
        Assert.Equal(0, s.TotalActive);
        Assert.Equal(1200, s.TotalAmount);
    }

    [PostgresFact]
    public async Task Dashboard_SumsMoneyInDecimalWithoutPrecisionLoss()
    {
        // قاعدة معزولة: باني الصنف يبذر فرع «DAM» ومستندات مرجعية، وهذه الحالة تقيس
        // مجموع فرع جديد مستقل، فلا تصلح قاعدة الصنف المشتركة (كانت الحالة تُنشئ قاعدة
        // مستقلة عبر المساعد القديم).
        await using var pg = await PostgresTestDb.CreateAsync();
        using var db = pg.CreateContext();
        var branch = new Branch { Name = "دمشق", Code = "DAM" };
        db.Branches.Add(branch);
        db.SaveChanges();
        db.Users.Add(new User { Username = "u1", FullName = "مستخدم 1", Role = UserRole.Lawyer, BranchId = branch.Id });
        db.SaveChanges();
        db.Documents.AddRange(
            new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "أ", BorrowerFamily = "أ", AmountNumeric = 0.1m, ExecStatus = string.Empty, CollectedAmount = 0.1m },
            new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "ب", BorrowerFamily = "ب", AmountNumeric = 0.2m, ExecStatus = string.Empty, CollectedAmount = 0.2m },
            new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "ج", BorrowerFamily = "ج", AmountNumeric = 0.3m, ExecStatus = string.Empty, CollectedAmount = 0.3m });
        db.SaveChanges();

        var s = await new StatisticsRepository(db, TestClock.Provider, TestClock.TimeZone).GetDashboardStatsAsync(branch.Id);

        Assert.Equal(0.6m, s.TotalAmount);
        Assert.Equal(0.6m, s.TotalCollectedAmount);
    }

    [PostgresFact]
    public async Task Dashboard_DoesNotDoubleCountAmountAndInclusionSets()
    {
        // قاعدة معزولة: باني الصنف يبذر فرع «DAM» ومستندات مرجعية، وهذه الحالة تقيس
        // مجموع فرع جديد مستقل، فلا تصلح قاعدة الصنف المشتركة (كانت الحالة تُنشئ قاعدة
        // مستقلة عبر المساعد القديم).
        await using var pg = await PostgresTestDb.CreateAsync();
        using var db = pg.CreateContext();
        var branch = new Branch { Name = "دمشق", Code = "DAM" };
        db.Branches.Add(branch);
        db.SaveChanges();
        db.Users.Add(new User { Username = "u1", FullName = "مستخدم 1", Role = UserRole.Lawyer, BranchId = branch.Id });
        db.SaveChanges();
        db.Documents.AddRange(
            new Document
            {
                BranchId = branch.Id,
                CreatedById = 1,
                IsDraft = false,
                BorrowerName = "مصرفي",
                BorrowerFamily = "أ",
                ContractTypeSelector = "مصرفي",
                AmountNumeric = 100,
                InclusionAmountNumeric = 50,
                ExecStatus = string.Empty,
            },
            new Document
            {
                BranchId = branch.Id,
                CreatedById = 1,
                IsDraft = false,
                BorrowerName = "عادي",
                BorrowerFamily = "ب",
                ContractTypeSelector = "عادي",
                AmountNumeric = 60,
                InclusionAmountNumeric = 30,
                ExecStatus = string.Empty,
            });
        db.SaveChanges();

        var repo = new StatisticsRepository(db, TestClock.Provider, TestClock.TimeZone);
        var dashboard = await repo.GetDashboardStatsAsync(branch.Id);
        var branches = await repo.GetBranchesSummaryAsync();

        Assert.Equal(130m, dashboard.TotalAmount);
        Assert.Equal(130m, branches.Single(b => b.BranchId == branch.Id).TotalAmount);
    }

    [PostgresFact]
    public async Task Reminders_ReturnsOnlyActionsWithRemindersOrderedByDueDate()
    {
        var doc = new Document { BranchId = 1, CreatedById = 1, IsDraft = false, BorrowerName = "أحمد", BorrowerFather = "خالد", BorrowerFamily = "العلي", AmountNumeric = 100, ExecStatus = string.Empty, DocumentType = "متداول - أحمد خالد العلي" };
        _db.Documents.Add(doc);
        _db.SaveChanges();

        _db.ExecutionActions.AddRange(
            new ExecutionAction { DocumentId = doc.Id, CreatedById = 1, Type = "action", Text = "إجراء شهر", ActionDate = "1/9/2026", ReminderDuration = "شهر", ReminderColor = "أحمر", CreatedAt = new DateTime(2026, 8, 1) },
            new ExecutionAction { DocumentId = doc.Id, CreatedById = 1, Type = "note", Text = "ملاحظة أسبوع", ActionDate = "1/8/2026", ReminderDuration = "أسبوع", ReminderColor = "أصفر", CreatedAt = new DateTime(2026, 8, 2) },
            new ExecutionAction { DocumentId = doc.Id, CreatedById = 1, Type = "action", Text = "بدون تذكير", ActionDate = "1/7/2026", CreatedAt = new DateTime(2026, 8, 3) });
        _db.SaveChanges();

        var reminders = await _stats.GetRemindersAsync(1);

        Assert.Equal(2, reminders.Count);
        Assert.DoesNotContain(reminders, r => r.ActionText == "بدون تذكير");
        Assert.Equal("ملاحظة أسبوع", reminders[0].ActionText);
        Assert.Equal("إجراء شهر", reminders[1].ActionText);
        Assert.Equal(new DateTime(2026, 8, 8), reminders[0].DueDate);
        Assert.Equal(new DateTime(2026, 10, 1), reminders[1].DueDate);
        Assert.Equal(doc.Id, reminders[0].DocumentId);
        Assert.Equal("أحمد", reminders[0].BorrowerName);
        Assert.Equal("خالد", reminders[0].BorrowerFather);
        Assert.Equal("العلي", reminders[0].BorrowerFamily);
        Assert.True(reminders[0].ActionId > 0);
    }

    [PostgresFact]
    public async Task Reminders_ExecutedFile_UsesExecutedEntityNameAsDocumentLabel()
    {
        var doc = new Document
        {
            BranchId = 1,
            CreatedById = 1,
            IsDraft = false,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            AmountNumeric = 0,
            ExecStatus = string.Empty,
        };
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            DocumentId = doc.Id,
            EntityName = "شركة بركات التجارية",
            EntityNature = PartyNatureCatalog.Legal,
        });
        _db.ExecutionActions.Add(new ExecutionAction
        {
            DocumentId = doc.Id,
            CreatedById = 1,
            Type = "action",
            Text = "متابعة",
            ActionDate = "1/8/2026",
            ReminderDuration = "أسبوع",
            ReminderColor = "أحمر",
            CreatedAt = new DateTime(2026, 8, 1),
        });
        _db.SaveChanges();

        var reminder = Assert.Single(await _stats.GetRemindersAsync(1));

        Assert.Equal("شركة بركات التجارية", reminder.DocumentLabel);
    }

    [PostgresFact]
    public async Task Reminders_FiltersByUser()
    {
        var doc = new Document { BranchId = 1, CreatedById = 1, IsDraft = false, BorrowerName = "أحمد", BorrowerFamily = "العلي", AmountNumeric = 100, ExecStatus = string.Empty };
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.ExecutionActions.Add(new ExecutionAction { DocumentId = doc.Id, CreatedById = 1, Type = "action", Text = "تذكير أ", ActionDate = "1/8/2026", ReminderDuration = "3 أيام", ReminderColor = "أحمر", CreatedAt = new DateTime(2026, 8, 1) });
        _db.SaveChanges();

        Assert.Single(await _stats.GetRemindersAsync(1));
        Assert.Empty(await _stats.GetRemindersAsync(999));
    }

    [PostgresFact]
    public async Task Reminders_UsesCreatedAtWhenActionDateMissing()
    {
        var doc = new Document { BranchId = 1, CreatedById = 1, IsDraft = false, BorrowerName = "أ", BorrowerFamily = "ب", AmountNumeric = 100, ExecStatus = string.Empty };
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.ExecutionActions.Add(new ExecutionAction { DocumentId = doc.Id, CreatedById = 1, Type = "note", Text = "ملاحظة بلا تاريخ", ActionDate = null, ReminderDuration = "أسبوعين", ReminderColor = "بنفسجي", CreatedAt = new DateTime(2026, 8, 1) });
        _db.SaveChanges();

        var reminders = await _stats.GetRemindersAsync(1);

        var reminder = Assert.Single(reminders);
        Assert.Equal(new DateTime(2026, 8, 15), reminder.DueDate);
    }

    [PostgresFact]
    public async Task BranchesSummary_GroupsPerBranch()
    {
        var summary = await _stats.GetBranchesSummaryAsync();

        var dam = Assert.Single(summary);
        Assert.Equal("دمشق", dam.BranchName);
        Assert.Equal(3, dam.TotalDocuments);
        Assert.Equal(1, dam.TotalDrafts);
        Assert.Equal(1200, dam.TotalAmount);
    }

    [PostgresFact]
    public async Task UserActivity_ListsUsersWithCounts()
    {
        var activity = await _stats.GetUserActivityAsync();

        var user = Assert.Single(activity);
        Assert.Equal("u1", user.Username);
        Assert.Equal(4, user.DocumentCount);
    }

    private static string D(int year, int month, int day) => $"{day}/{month}/{year}";

    /// <summary>مبلغ سلة عملة محددة من قائمة المبالغ المجمّعة (صفر عند غيابها).</summary>
    private static decimal AmountOf(IEnumerable<CurrencyAmountDto> amounts, string currency) =>
        amounts.FirstOrDefault(a => a.Currency == currency)?.Amount ?? 0m;

    private static Document RegisteredDoc(int branchId, bool isDraft, string? execStatus, string date,
        string? execSubStatus = null, decimal? collected = null, decimal amount = 0, decimal amount2 = 0) =>
        new()
        {
            BranchId = branchId,
            CreatedById = 1,
            IsDraft = isDraft,
            ExecStatus = execStatus ?? string.Empty,
            ExecSubStatus = execSubStatus,
            CollectedAmount = collected,
            AmountNumeric = amount,
            Amount2Numeric = amount2,
            RegistrationDate = new DocumentRegistrationDate { Date = date, DateParsed = ActionDateParser.TryParse(date) },
        };

    [PostgresFact]
    public async Task ManagerStats_Monthly_CountsRegisteredFilesInCurrentMonth()
    {
        var today = TestClock.Today;
        var first = new DateTime(today.Year, today.Month, 1);
        var outside = first.AddMonths(-1);

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(first.Year, first.Month, first.Day)),
            RegisteredDoc(1, false, "تريث", D(today.Year, today.Month, 2)),
            RegisteredDoc(1, false, "منفذ بالتسوية", D(today.Year, today.Month, 3), collected: 300),
            RegisteredDoc(1, false, "منفذ جبريا", D(today.Year, today.Month, 4), collected: 700),
            RegisteredDoc(1, false, "منفذ جبريا", D(today.Year, today.Month, 5), execSubStatus: "منفذ جزئيا"),
            RegisteredDoc(1, true, null, D(today.Year, today.Month, 6)),
            RegisteredDoc(1, false, "منفذ بالتسوية", D(outside.Year, outside.Month, outside.Day), collected: 500),
            new Document { BranchId = 1, CreatedById = 1, IsDraft = true, ExecStatus = string.Empty, CreatedAt = TestClock.UtcNow.UtcDateTime });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // متداول + منفذ جزئيا = active (2)؛ مسودتان (بإحداهما تاريخ قيد) = draft (2)؛ تريث = deferred
        // المسودة الأخيرة بلا تاريخ قيد تُحسب في شهر إدخالها (الحالي). TotalFiles = active + drafts + deferred
        Assert.Equal(5, s.TotalFiles);
        Assert.Equal(2, s.Circulating);
        Assert.Equal(2, s.Drafts);
        Assert.Equal(1, s.Deferred);
        Assert.Equal(1, s.SettledCount);
        Assert.Equal(300m, s.SettledCollected);
        Assert.Equal(1, s.ForcibleCount);
        Assert.Equal(700m, s.ForcibleCollected);
        Assert.Equal(today.Year, s.PeriodYear);
        Assert.Equal(today.Month, s.PeriodMonth);
        Assert.Null(s.PeriodQuarter);
    }

    [PostgresFact]
    public async Task ManagerStats_Monthly_UsesDamascusLocalDateForCreatedAtFallback()
    {
        // 2026-09-30 22:00 UTC = 2026-10-01 01:00 بتوقيت دمشق (UTC+3): الحدود المحلية
        // يجب أن تحسبه ضمن تشرين الأول، لا أيلول (W5-F4).
        var createdAt = new DateTime(2026, 9, 30, 22, 0, 0, DateTimeKind.Utc);
        _db.Documents.Add(DocumentBuilder.Create()
            .WithBranch(1)
            .Draft()
            .Borrower("حدود", "التوقيت")
            .CreatedAt(createdAt)
            .Build());
        _db.SaveChanges();

        var october = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, 2026, 10);
        var september = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, 2026, 9);

        Assert.Equal(1, october.Drafts);
        Assert.Equal(0, september.Drafts);

        // التصنيف الشهري (لوحة التحكم/منتقي الفترات) يستخدم اليوم المحلي نفسه.
        var monthly = await _stats.GetMonthlyStatsAsync(1);
        var octoberRow = Assert.Single(monthly, m => m.Year == 2026 && m.Month == 10);
        Assert.Equal(1, octoberRow.Count);
        Assert.DoesNotContain(monthly, m => m.Year == 2026 && m.Month == 9);
    }

    [PostgresFact]
    public async Task PersonalStats_PendingAppealBoundary_UsesDamascusLocalDate()
    {
        // استئناف أُنشئ 2026-09-30 22:00 UTC = 01:00 ت1 بتوقيت دمشق.
        var doc = DocumentBuilder.Create()
            .WithBranch(1)
            .Draft()
            .Borrower("استئناف", "التوقيت")
            .Build();
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = doc.Id,
            Status = AppealStatusCatalog.Pending,
            AssignedLawyerId = 1,
            CreatedById = 1,
            CreatedAt = new DateTime(2026, 9, 30, 22, 0, 0, DateTimeKind.Utc),
        });
        _db.SaveChanges();

        var october = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, 2026, 10);
        var september = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, 2026, 9);

        Assert.Equal(1, october.Appeals?.PendingCount);
        Assert.Equal(0, september.Appeals?.PendingCount ?? 0);
    }

    [PostgresFact]
    public async Task ManagerStats_ForcibleMineebIncludesExecutedDelegationSales()
    {
        // مجموع بدل المبيع لإنابات المنيب المنفذة («منفذ إنابة») يُضاف إلى سلة «منفذ جبريا»
        // (ليرة سورية) عند اعتبار المنيب منفذًا جبريًا؛ والإنابات غير المنفذة (لم تُبع بعد)
        // وأصولها بلا بدل مبيع لا تُحتسب في المبلغ.
        var today = TestClock.Today;
        var mineeb = RegisteredDoc(1, false, "منفذ جبريا", D(today.Year, today.Month, 4), collected: 700);
        _db.Documents.Add(mineeb);
        _db.SaveChanges();

        _db.DocumentDelegations.AddRange(
            new DocumentDelegation
            {
                SourceDocumentId = mineeb.Id,
                CreatedById = 1,
                DelegatedCourt = "دائرة تنفيذ حلب",
                Status = DelegationStatusCatalog.Executed,
                Assets = new List<DelegationAsset>
                {
                    new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "عقار رقم 77 — المزة", SalePrice = 250 },
                    new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "عقار رقم 15", SalePrice = 80 },
                },
            },
            new DocumentDelegation
            {
                SourceDocumentId = mineeb.Id,
                CreatedById = 1,
                DelegatedCourt = "دائرة تنفيذ حماة",
                Status = DelegationStatusCatalog.Assigned,
                Assets = new List<DelegationAsset>
                {
                    new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "عقار لم يُبع بعد", SalePrice = null },
                },
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.ForcibleCount);
        Assert.Equal(700m + 250m + 80m, s.ForcibleCollected);
        Assert.Equal("ليرة سورية", s.ForcibleCollectedAmounts.Single().Currency);
        Assert.Equal(1030m, s.ForcibleCollectedAmounts.Single().Amount);
    }

    [PostgresFact]
    public async Task ManagerStats_DelegationExecutedTarget_CountsAsSettled()
    {
        // الملف المناب عند إتمام إنابته («منفذ إنابة») منفَّذ فعليًا: يُحتسب ضمن بطاقة
        // «منفذ بالتسوية» عددًا فقط — بلا مبالغ بيع الأموال (تُحسب في بطاقة المنيب عند
        // اعتباره منفذًا جبريًا)، ولا يبقى ضائعًا بين الفئات.
        var today = TestClock.Today;
        var source = new Document
        {
            BranchId = 1,
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = "منيب",
            BorrowerFamily = "س",
            ExecStatus = string.Empty,
            // المنيب خارج نافذة الشهر كي يقتصر الفحص على المناب المنفذ.
            CreatedAt = new DateTime(today.Year, today.Month, 1, 9, 0, 0, DateTimeKind.Utc).AddMonths(-2),
        };
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 0, ExecutionStatusCatalog.DelegationExecuted,
            D(today.Year, today.Month, 3));

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(0, s.SettledCount);
        Assert.Equal(1, s.DelegationExecutedCount);
        Assert.Equal(0m, s.SettledCollected);
        Assert.Equal(0, s.Circulating);
        Assert.Equal(0, s.TotalFiles);
    }

    [PostgresFact]
    public async Task ManagerStats_WithBranchFilter_LimitsToBranch()
    {
        var today = TestClock.Today;
        var other = new Branch { Name = "حلب", Code = "ALP" };
        _db.Branches.Add(other);
        _db.SaveChanges();

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(today.Year, today.Month, 5)),
            RegisteredDoc(other.Id, false, "تريث", D(today.Year, today.Month, 6)));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(0, s.Deferred);
    }

    [PostgresFact]
    public async Task ManagerStats_CountsExecutedSideFilesInTheirOwnCards()
    {
        // ملفات وضع «الجهة العامة منفذ عليها» تُحتسب في بطاقتي «متداول للضد»/«منفذ للضد»
        // حسب حالة الوضع، معزولة تمامًا عن عدادتي «منفذ بالتسوية»/«منفذ جبريا» الخاصتين
        // بنظام «طالبة تنفيذ»، والمشطوب مستبعد من البطاقتين.
        var today = TestClock.Today;
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(today.Year, today.Month, 2)),
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000,
                FileReceiptDate = new DateTime(today.Year, today.Month, 3),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 500,
                FileReceiptDate = new DateTime(today.Year, today.Month, 4),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.StruckOff,
                ExecutedPaidAmount = 2000,
                ExecutedRequiredAmount = 900,
                StruckOffDate = DateTime.UtcNow,
                FileReceiptDate = new DateTime(today.Year, today.Month, 5),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // ملف واحد من «طالبة تنفيذ» (متداول) + ملفان من وضع «منفذ عليها» (منفذ/متداول)
        // والمشطوب مستبعد: «منفذ للضد» يحمل المبلغ المدفوع، «متداول للضد» يحمل المبلغ المطلوب.
        Assert.Equal(2, s.Circulating); // طالبة متداولة + منفذ عليها متداول
        Assert.Equal(0, s.SettledCount);
        Assert.Equal(0, s.ForcibleCount);
        Assert.Equal(1, s.ExecutedAgainstCount);
        Assert.Equal(1000m, s.ExecutedAgainstAmount);
        Assert.Equal(1, s.TradingAgainstCount);
        Assert.Equal(500m, AmountOf(s.TradingAgainstAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task ManagerStats_ExecutedAgainstAmountSumsAllThreePaidSlots()
    {
        // المبلغ المدفوع يتبع القاعدة العامة «حتى ثلاثة مبالغ بعملات متمايزة»، فمبلغ
        // «منفذ للضد» يجمع خاناته الثلاث جميعًا ولا يكتفي بأولاها.
        var today = TestClock.Today;
        _db.Documents.Add(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000,
                ExecutedPaidAmount2 = 2000,
                ExecutedPaidAmount3 = 500,
                FileReceiptDate = new DateTime(today.Year, today.Month, 3),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.ExecutedAgainstCount);
        Assert.Equal(3500m, s.ExecutedAgainstAmount);
    }

    [PostgresFact]
    public async Task ManagerStats_ExecutedSideUsesFileReceiptDateAsPeriod()
    {
        // فترة ملف «منفذ عليها» من تاريخ ورود الاخطار لا من تاريخ قيده (المقيد من الخصم)،
        // فملف ورد في شهر مضى لا يُحتسب في نافذة الشهر الحالي مهما كان تاريخ إدخاله.
        var today = TestClock.Today;
        var lastMonth = today.AddMonths(-1);
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 700,
                FileReceiptDate = new DateTime(lastMonth.Year, lastMonth.Month, lastMonth.Day),
                CreatedAt = new DateTime(today.Year, today.Month, 1, 10, 0, 0),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 300,
                FileReceiptDate = new DateTime(today.Year, today.Month, 6),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.TradingAgainstCount);
        Assert.Equal(300m, AmountOf(s.TradingAgainstAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task ManagerStats_CountsDepositSideAsBeneficiaryRows()
    {
        // ملفات «عرض وايداع» تُحتسب «للصالح» كأسطر فرعية داخل بطاقتي متداول/منفذ:
        // المتداول بعدده فقط، والمنفذ بعدده ومجموع المبالغ المودعة، والمشطوب مستبعد،
        // ولا تماس لها ببطاقتي «منفذ للصالح» (بالتسوية/جبريا) ولا بطاقتي «للضد».
        var today = TestClock.Today;
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 900,
                FileReceiptDate = new DateTime(today.Year, today.Month, 2),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 750,
                ExecutedDepositDate = new DateTime(today.Year, today.Month, 3),
                FileReceiptDate = new DateTime(today.Year, today.Month, 3),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.StruckOff,
                ExecutedPaidAmount = 3000,
                StruckOffDate = DateTime.UtcNow,
                FileReceiptDate = new DateTime(today.Year, today.Month, 4),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.DepositTradingCount);
        Assert.Equal(1, s.DepositExecutedCount);
        Assert.Equal(750m, s.DepositExecutedAmount);
        // المشطوب مستبعد والمبالغ المطلوبة لا تُجمع للضضد في صفة العرض (متداول بالعدد فقط).
        Assert.Equal(0, s.TradingAgainstCount);
        Assert.Equal(0, s.ExecutedAgainstCount);
        Assert.Equal(0m, s.ExecutedAgainstAmount);
        Assert.Empty(s.TradingAgainstAmounts);
    }

    [PostgresFact]
    public async Task ManagerStats_DepositRevertedToTrading_StaysExecutedInStats()
    {
        // «عرض وايداع» عاد من «منفذ» إلى متداول بكتاب السير بالملف: العلامة الدائمة «سبق تنفيذه»
        // تُبقيه محسوبًا «منفذًا» عددًا ومبلغًا في الإحصاءات، ولا ينتقل عدديًا إلى المتداول.
        var today = TestClock.Today;
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.None,
                WasDepositExecuted = true,
                ExecutedPaidAmount = 1250,
                FileReceiptDate = new DateTime(today.Year, today.Month, 5),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.None,
                WasDepositExecuted = false,
                FileReceiptDate = new DateTime(today.Year, today.Month, 6),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.DepositTradingCount);
        Assert.Equal(1, s.DepositExecutedCount);
        Assert.Equal(1250m, s.DepositExecutedAmount);
    }

    [PostgresFact]
    public async Task ManagerStats_DepositSideUsesFileReceiptDateAsPeriod()
    {
        // فترة ملف «عرض وايداع» من تاريخ ورود الاخطار لا من تاريخ قيده (مثل وضع منفذ عليها)،
        // فملف ورد في شهر مضى لا يُحتسب في نافذة الشهر الحالي.
        var today = TestClock.Today;
        var lastMonth = today.AddMonths(-1);
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.None,
                FileReceiptDate = new DateTime(lastMonth.Year, lastMonth.Month, lastMonth.Day),
                CreatedAt = new DateTime(today.Year, today.Month, 1, 10, 0, 0),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 200,
                FileReceiptDate = new DateTime(today.Year, today.Month, 6),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // الملف المتداول ورده الشهر الماضي رغم إنشائه هذا الشهر — لا يُحتسب في نافذة الشهر الحالي.
        Assert.Equal(0, s.DepositTradingCount);
        Assert.Equal(1, s.DepositExecutedCount);
        Assert.Equal(200m, s.DepositExecutedAmount);
    }

    [PostgresFact]
    public async Task ManagerStats_Quarterly_CountsCurrentQuarterOnly()
    {
        var today = TestClock.Today;
        var quarterStart = new DateTime(today.Year, ((today.Month - 1) / 3) * 3 + 1, 1);
        var inQuarter = quarterStart.AddMonths(1);
        var prevQuarter = quarterStart.AddMonths(-1);
        var nextQuarter = quarterStart.AddMonths(3);

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(inQuarter.Year, inQuarter.Month, 1)),
            RegisteredDoc(1, false, null, D(prevQuarter.Year, prevQuarter.Month, 1)),
            RegisteredDoc(1, false, null, D(nextQuarter.Year, nextQuarter.Month, 1)));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Quarterly, 1);

        Assert.Equal(1, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(today.Year, s.PeriodYear);
        Assert.Equal((today.Month - 1) / 3 + 1, s.PeriodQuarter);
        Assert.Null(s.PeriodMonth);
    }

    [PostgresFact]
    public async Task ManagerStats_Yearly_CountsCurrentYearOnly()
    {
        var today = TestClock.Today;
        var inYear = today.Month == 1 ? today : new DateTime(today.Year, 1, 1);
        var prevYear = new DateTime(today.Year - 1, 12, 1);
        var nextYear = new DateTime(today.Year + 1, 1, 1);

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(inYear.Year, inYear.Month, inYear.Day)),
            RegisteredDoc(1, false, null, D(prevYear.Year, prevYear.Month, prevYear.Day)),
            RegisteredDoc(1, false, null, D(nextYear.Year, nextYear.Month, nextYear.Day)));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Yearly, 1);

        Assert.Equal(1, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(today.Year, s.PeriodYear);
        Assert.Null(s.PeriodQuarter);
        Assert.Null(s.PeriodMonth);
    }

    [PostgresFact]
    public async Task ManagerStats_TotalExcludesExecuted()
    {
        var today = TestClock.Today;

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(today.Year, today.Month, 5)),
            RegisteredDoc(1, false, "تريث", D(today.Year, today.Month, 6)),
            RegisteredDoc(1, false, "منفذ بالتسوية", D(today.Year, today.Month, 7), collected: 100),
            RegisteredDoc(1, false, "منفذ جبريا", D(today.Year, today.Month, 8), collected: 200));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(2, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(1, s.Deferred);
        Assert.Equal(1, s.SettledCount);
        Assert.Equal(1, s.ForcibleCount);
        Assert.Equal(300m, s.SettledCollected + s.ForcibleCollected);
    }

    [PostgresFact]
    public async Task ManagerStats_AmountsPerStatus_SumAmountNumeric()
    {
        var today = TestClock.Today;

        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, D(today.Year, today.Month, 5), amount: 100, amount2: 3000),
            RegisteredDoc(1, false, "منفذ جبريا", D(today.Year, today.Month, 6),
                execSubStatus: "منفذ جزئيا", amount: 200, amount2: 2000),
            RegisteredDoc(1, true, null, D(today.Year, today.Month, 7), amount: 300),
            RegisteredDoc(1, false, "تريث", D(today.Year, today.Month, 8), amount: 400),
            RegisteredDoc(1, false, "منفذ بالتسوية", D(today.Year, today.Month, 9),
                collected: 50, amount: 500));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // متداول (2 ملفات مصرفي) = 100 + 200، تحت رفع = 300، تريث = 400 — كلها بعملة ل.س.
        Assert.Equal(2, s.Circulating);
        Assert.Equal(2, s.CirculatingSplit.BankingCount);
        Assert.Equal(0, s.CirculatingSplit.OrdinaryCount);
        Assert.Equal(300m, AmountOf(s.CirculatingSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(1, s.Drafts);
        Assert.Equal(1, s.DraftsSplit.BankingCount);
        Assert.Equal(300m, AmountOf(s.DraftsSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(1, s.Deferred);
        Assert.Equal(1, s.DeferredSplit.BankingCount);
        Assert.Equal(400m, AmountOf(s.DeferredSplit.BankingAmounts, "ليرة سورية"));
        // الإجمالي (دون المنفذ) بالعملات: ل.س = 300 + 300 + 400، والدولار من المتداول فقط.
        Assert.Equal(1000m, AmountOf(s.TotalAmounts, "ليرة سورية"));
        Assert.Equal(5000m, AmountOf(s.TotalAmounts, "دولار أمريكي"));
        Assert.DoesNotContain(s.TotalAmounts, a => a.Currency == "يورو");
        // مبالغ المنفذ لا تدخل في الإجمالي (دون المنفذ).
        Assert.Equal(1, s.SettledCount);
        Assert.Equal(50m, s.SettledCollected);
    }

    [PostgresFact]
    public async Task ManagerStats_ReferredToStart_CountedWithSplitAndTotal()
    {
        // ب6 (خطة RTS): ملف «محال الى البداية» — ومنه من دخل من «منفذ جزئيا» (ExecSubStatus
        // محفوظ) — يُعدّ في الفرع الجديد بعدّه ومبالغه، ولا يبقى في «المتداول» ولا في
        // «منفذ جبريا»، ويدخل في TotalFiles (متداول + تحت رفع + تريث + محال).
        var today = TestClock.Today;
        _db.Documents.AddRange(
            RegisteredDoc(1, false, "محال الى البداية", D(today.Year, today.Month, 5),
                execSubStatus: "منفذ جزئيا", amount: 200, amount2: 2000),
            RegisteredDoc(1, false, null, D(today.Year, today.Month, 6), amount: 100));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.ReferredToStartCount);
        Assert.NotNull(s.ReferredSplit);
        Assert.Equal(1, s.ReferredSplit.BankingCount);
        Assert.Equal(0, s.ReferredSplit.OrdinaryCount);
        Assert.Equal(200m, AmountOf(s.ReferredSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(2000m, AmountOf(s.ReferredSplit.BankingAmounts, "دولار أمريكي"));
        Assert.Equal(1, s.Circulating);
        Assert.Equal(0, s.ForcibleCount);
        Assert.Equal(1, s.TotalFiles); // المحال خارج الإجمالي (خطة §1.2)
        Assert.Equal(100m, AmountOf(s.TotalAmounts, "ليرة سورية"));
        Assert.Equal(0m, AmountOf(s.TotalAmounts, "دولار أمريكي"));
    }

    [PostgresFact]
    public async Task ManagerStats_ActiveAndDeferred_SplitByContractTypeWithCurrencies()
    {
        // مبالغ «متداول للصالح» و«التريث» تُفصَّل مصرفي/عادي ويُجمَّع كل مبلغ في سلة عملته الفعلية
        // (ليرة سورية/دولار أمريكي/يورو) بدل تسميات ل.س/دولار الثابتة.
        var today = TestClock.Today;
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                ContractTypeSelector = "مصرفي",
                AmountNumeric = 100,
                Currency = "دولار أمريكي",
                Amount2Numeric = 50,
                Currency2 = "يورو",
                RegistrationDate = new DocumentRegistrationDate
                { Date = D(today.Year, today.Month, 2), DateParsed = new DateTime(today.Year, today.Month, 2) },
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                ContractTypeSelector = "عادي",
                InclusionAmountNumeric = 200,
                InclusionCurrency = "ليرة سورية",
                RegistrationDate = new DocumentRegistrationDate
                { Date = D(today.Year, today.Month, 3), DateParsed = new DateTime(today.Year, today.Month, 3) },
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = "تريث",
                ContractTypeSelector = "عادي",
                InclusionAmountNumeric = 300,
                InclusionCurrency = "يورو",
                RegistrationDate = new DocumentRegistrationDate
                { Date = D(today.Year, today.Month, 4), DateParsed = new DateTime(today.Year, today.Month, 4) },
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // متداول للصالح: مصرفي واحد وعادي واحد، ومبالغ كلٍّ بعملته الفعلية.
        Assert.Equal(2, s.Circulating);
        Assert.Equal(1, s.CirculatingSplit.BankingCount);
        Assert.Equal(1, s.CirculatingSplit.OrdinaryCount);
        Assert.Equal(100m, AmountOf(s.CirculatingSplit.BankingAmounts, "دولار أمريكي"));
        Assert.Equal(50m, AmountOf(s.CirculatingSplit.BankingAmounts, "يورو"));
        Assert.Equal(200m, AmountOf(s.CirculatingSplit.OrdinaryAmounts, "ليرة سورية"));
        // التريث: عادي واحد بمبلغ يورو.
        Assert.Equal(1, s.Deferred);
        Assert.Equal(0, s.DeferredSplit.BankingCount);
        Assert.Equal(1, s.DeferredSplit.OrdinaryCount);
        Assert.Equal(300m, AmountOf(s.DeferredSplit.OrdinaryAmounts, "يورو"));
        // الإجمالي (دون المنفذ) بالعملات: ل.س 200 + دولار 100 + يورو 350.
        Assert.Equal(200m, AmountOf(s.TotalAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.TotalAmounts, "دولار أمريكي"));
        Assert.Equal(350m, AmountOf(s.TotalAmounts, "يورو"));
    }

    [PostgresFact]
    public async Task ManagerStats_TradingAgainst_AmountsEachWithOwnCurrency()
    {
        // المبالغ المطلوبة الثلاثة في «متداول للضد» تُعرض كلٌّ بعملتها الفعلية،
        // ويُجمع كل مبلغ في سلة عملته دون دمجه مع عملة أخرى.
        var today = TestClock.Today;
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 500,
                ExecutedRequiredCurrency = "ليرة سورية",
                ExecutedRequiredAmount2 = 100,
                ExecutedRequiredCurrency2 = "دولار أمريكي",
                ExecutedRequiredAmount3 = 40,
                ExecutedRequiredCurrency3 = "يورو",
                FileReceiptDate = new DateTime(today.Year, today.Month, 2),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 300,
                ExecutedRequiredCurrency = "ليرة سورية",
                FileReceiptDate = new DateTime(today.Year, today.Month, 3),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(2, s.TradingAgainstCount);
        Assert.Equal(800m, AmountOf(s.TradingAgainstAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.TradingAgainstAmounts, "دولار أمريكي"));
        Assert.Equal(40m, AmountOf(s.TradingAgainstAmounts, "يورو"));
        Assert.DoesNotContain(s.TradingAgainstAmounts, a => a.Currency == "ليرة سورية" && a.Amount != 800m);
    }

    [PostgresFact]
    public async Task ManagerStats_Ordinary_ThreeAmountsEachWithOwnCurrency()
    {
        // المبالغ الثلاثة للملف العادي (المتضمن) تُجمع كلٌّ في سلة عملتها الفعلية ضمن سلة
        // المبالغ العادية، على غرار المبالغ الثلاثة للمصرفي وللضد.
        var today = TestClock.Today;
        _db.Documents.Add(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                ContractTypeSelector = "عادي",
                InclusionAmountNumeric = 200,
                InclusionCurrency = "ليرة سورية",
                InclusionAmount2Numeric = 100,
                InclusionCurrency2 = "دولار أمريكي",
                InclusionAmount3Numeric = 40,
                InclusionCurrency3 = "يورو",
                RegistrationDate = new DocumentRegistrationDate
                { Date = D(today.Year, today.Month, 2), DateParsed = new DateTime(today.Year, today.Month, 2) },
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.CirculatingSplit.OrdinaryCount);
        Assert.Equal(0, s.CirculatingSplit.BankingCount);
        Assert.Equal(200m, AmountOf(s.CirculatingSplit.OrdinaryAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.CirculatingSplit.OrdinaryAmounts, "دولار أمريكي"));
        Assert.Equal(40m, AmountOf(s.CirculatingSplit.OrdinaryAmounts, "يورو"));
        Assert.DoesNotContain(s.CirculatingSplit.BankingAmounts, a => a.Currency == "ليرة سورية");
        // الإجمالي (دون المنفذ) يجمع المبالغ العادية الثلاثة بعملاتها.
        Assert.Equal(200m, AmountOf(s.TotalAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.TotalAmounts, "دولار أمريكي"));
        Assert.Equal(40m, AmountOf(s.TotalAmounts, "يورو"));
    }

    [PostgresFact]
    public async Task DashboardAndBranchSummary_IncludeOrdinaryInclusionAmounts()
    {
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                BorrowerName = "م",
                BorrowerFamily = "م",
                ContractTypeSelector = "عادي",
                AmountNumeric = 0,
                InclusionAmountNumeric = 250,
                ExecStatus = string.Empty,
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                BorrowerName = "ن",
                BorrowerFamily = "ن",
                ContractTypeSelector = "مصرفي",
                AmountNumeric = 150,
                ExecStatus = string.Empty,
            });
        _db.SaveChanges();

        // أساس فرع 1 قبل الإضافة: 500 + 700 = 1200.
        var s = await _stats.GetDashboardStatsAsync(1);
        Assert.Equal(1600m, s.TotalAmount);

        var branches = await _stats.GetBranchesSummaryAsync();
        Assert.Equal(1600m, branches.Single(b => b.BranchId == 1).TotalAmount);
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_ListsBranchLawyersWithMonthlyPoints()
    {
        var today = TestClock.Today;
        var branch = await _db.Branches.FirstAsync();
        var lawyer2 = new User { Username = "u2", FullName = "مستخدم 2", Role = UserRole.Lawyer, BranchId = branch.Id };
        _db.Users.Add(lawyer2);
        _db.SaveChanges();

        _db.Documents.AddRange(
            RegisteredDoc(branch.Id, false, null, D(today.Year, today.Month, 5)),
            RegisteredDoc(branch.Id, false, null, D(today.Year, today.Month, 6)),
            RegisteredDoc(branch.Id, false, null, D(today.Year, today.Month, 7)));
        _db.SaveChanges();
        var second = await _db.Documents.OrderBy(d => d.Id).LastAsync();
        second.CreatedById = lawyer2.Id;
        _db.SaveChanges();

        var stats = await _stats.GetManagerLawyerStatsAsync(StatsPeriod.Monthly, branch.Id);

        Assert.Equal(2, stats.Count);
        Assert.Equal(2, stats[0].TotalCount);
        Assert.Single(stats[0].Points);
        Assert.Equal(today.Month, stats[0].Points[0].Month);
        Assert.Equal(2, stats[0].Points[0].Count);
        Assert.Equal(1, stats[1].TotalCount);
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_IncludesLawyersWithNoFiles()
    {
        var branch = await _db.Branches.FirstAsync();
        var lawyer2 = new User { Username = "u3", FullName = "مستخدم 3", Role = UserRole.Lawyer, BranchId = branch.Id };
        _db.Users.Add(lawyer2);
        _db.SaveChanges();

        var stats = await _stats.GetManagerLawyerStatsAsync(StatsPeriod.Monthly, branch.Id);

        Assert.Equal(2, stats.Count);
        Assert.All(stats, s => Assert.Equal(0, s.TotalCount));
    }

    [PostgresFact]
    public async Task ManagerStats_ExplicitMonth_CountsOnlyThatMonth()
    {
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, "5/5/2026"),
            RegisteredDoc(1, false, "تريث", "6/5/2026"),
            RegisteredDoc(1, false, "تريث", "7/6/2026"));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 5);

        Assert.Equal(2, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(1, s.Deferred);
        Assert.Equal(2026, s.PeriodYear);
        Assert.Equal(5, s.PeriodMonth);
        Assert.Null(s.PeriodQuarter);
    }

    [PostgresFact]
    public async Task ManagerStats_ExplicitQuarter_CountsOnlyThatQuarter()
    {
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, "10/4/2026"),
            RegisteredDoc(1, false, null, "20/5/2026"),
            RegisteredDoc(1, false, "تريث", "5/7/2026"));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Quarterly, 1, year: 2026, quarter: 2);

        Assert.Equal(2, s.TotalFiles);
        Assert.Equal(2, s.Circulating);
        Assert.Equal(0, s.Deferred);
        Assert.Equal(2026, s.PeriodYear);
        Assert.Equal(2, s.PeriodQuarter);
        Assert.Null(s.PeriodMonth);
    }

    [PostgresFact]
    public async Task ManagerStats_ExplicitYear_CountsOnlyThatYear()
    {
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, "10/1/2025"),
            RegisteredDoc(1, false, null, "20/12/2026"),
            RegisteredDoc(1, false, "تريث", "5/3/2027"));
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Yearly, 1, year: 2026);

        Assert.Equal(1, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(0, s.Deferred);
        Assert.Equal(2026, s.PeriodYear);
        Assert.Null(s.PeriodQuarter);
        Assert.Null(s.PeriodMonth);
    }

    [PostgresFact]
    public async Task PersonalStats_FiltersByUser()
    {
        var branch = await _db.Branches.FirstAsync();
        var user2 = new User { Username = "u2", FullName = "مستخدم 2", Role = UserRole.Lawyer, BranchId = branch.Id };
        _db.Users.Add(user2);
        _db.SaveChanges();

        _db.Documents.AddRange(
            RegisteredDoc(branch.Id, false, null, "5/5/2026"),
            RegisteredDoc(branch.Id, false, "تريث", "6/5/2026"));
        _db.SaveChanges();

        var last = await _db.Documents.SingleAsync(d => d.RegistrationDate != null && d.RegistrationDate.Date == "5/5/2026");
        last.CreatedById = user2.Id;
        _db.SaveChanges();

        var mine = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, user2.Id, year: 2026, month: 5);
        var other = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 5);

        Assert.Equal(1, mine.TotalFiles);
        Assert.Equal(0, mine.Deferred);
        Assert.Equal(1, other.TotalFiles);
        Assert.Equal(1, other.Deferred);
    }

    [PostgresFact]
    public async Task AvailablePeriods_ListsOnlyRegisteredMonthsWithCounts()
    {
        var branch = await _db.Branches.FirstAsync();
        _db.Documents.AddRange(
            RegisteredDoc(branch.Id, false, null, "5/5/2026"),
            RegisteredDoc(branch.Id, false, null, "6/5/2026"),
            RegisteredDoc(branch.Id, false, null, "7/6/2026"));
        _db.SaveChanges();

        var all = await _stats.GetAvailablePeriodsAsync(null, null);

        Assert.Contains(all, p => p.Year == 2026 && p.Month == 5 && p.Count == 2);
        Assert.Contains(all, p => p.Year == 2026 && p.Month == 6 && p.Count == 1);
        Assert.All(all, p => Assert.True(p.Count >= 1));
    }

    [PostgresFact]
    public async Task AvailablePeriods_ScopesByBranch()
    {
        var branch = await _db.Branches.FirstAsync();
        var other = new Branch { Name = "حلب", Code = "ALP" };
        _db.Branches.Add(other);
        _db.SaveChanges();

        _db.Documents.AddRange(
            RegisteredDoc(branch.Id, false, null, "5/5/2026"),
            RegisteredDoc(other.Id, false, null, "6/6/2026"));
        _db.SaveChanges();

        var branchOnly = await _stats.GetAvailablePeriodsAsync(branch.Id, null);

        Assert.DoesNotContain(branchOnly, p => p.Year == 2026 && p.Month == 6);
        Assert.Contains(branchOnly, p => p.Year == 2026 && p.Month == 5);
    }

    [PostgresFact]
    public async Task AvailablePeriods_IncludesCreationMonthForDraftsWithoutRegistrationDate()
    {
        var branch = await _db.Branches.FirstAsync();
        _db.Documents.Add(new Document
        {
            BranchId = branch.Id,
            CreatedById = 1,
            IsDraft = true,
            ExecStatus = string.Empty,
            CreatedAt = new DateTime(2026, 7, 31),
        });
        _db.SaveChanges();

        var all = await _stats.GetAvailablePeriodsAsync(branch.Id, null);

        Assert.Contains(all, p => p.Year == 2026 && p.Month == 7);
    }

    [PostgresFact]
    public async Task PersonalStats_CountsDraftWithoutRegistrationDateInItsCreationMonth()
    {
        var branch = await _db.Branches.FirstAsync();
        _db.Documents.Add(new Document
        {
            BranchId = branch.Id,
            CreatedById = 1,
            IsDraft = true,
            ExecStatus = string.Empty,
            CreatedAt = new DateTime(2026, 7, 31),
        });
        _db.SaveChanges();

        var july = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 7);
        var august = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 8);

        Assert.Equal(1, july.TotalFiles);
        Assert.Equal(1, july.Drafts);
        Assert.Equal(0, august.TotalFiles);
    }

    /// <summary>مناب مرتبط بإنابة حقيقية على ملف منيب (SourceDelegationId مفتاح أجنبي لزامٍ).</summary>
    private async Task<Document> AddDelegatedTargetAsync(Document source, decimal amount,
        string? execStatus = null, string? registerDate = null)
    {
        var delegation = new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.Registered,
            Assets = new List<DelegationAsset>
            {
                new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "بيت" },
            },
        };
        _db.DocumentDelegations.Add(delegation);
        _db.SaveChanges();

        var target = new Document
        {
            BranchId = source.BranchId,
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = "مناب",
            BorrowerFamily = "س",
            AmountNumeric = amount,
            Currency = "ليرة سورية",
            ExecStatus = execStatus ?? string.Empty,
            SourceDelegationId = delegation.Id,
            // ساعة الاختبار الثابتة: تاريخ الإدخال لا يتغيّر مع يوم التشغيل.
            CreatedAt = TestClock.UtcNow.UtcDateTime,
            RegistrationDate = registerDate != null
                ? new DocumentRegistrationDate { Date = registerDate, DateParsed = ActionDateParser.TryParse(registerDate) }
                : null,
        };
        _db.Documents.Add(target);
        _db.SaveChanges();
        return target;
    }

    [PostgresFact]
    public async Task Dashboard_ExcludesDelegationTargetAmountsFromTotal()
    {
        var branch = await _db.Branches.FirstAsync();
        var source = new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "منيب", BorrowerFamily = "س", AmountNumeric = 900, ExecStatus = string.Empty };
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 400);

        var s = await _stats.GetDashboardStatsAsync(branch.Id);

        // أساس 1200 + مبلغ المنيب 900 فقط = 2100؛ مبلغ المناب (400) نسخة مستثناة، وعدده محتسب.
        Assert.Equal(2100m, s.TotalAmount);
        Assert.Equal(5, s.TotalDocuments);
        Assert.Equal(2, s.TotalActive);
    }

    [PostgresFact]
    public async Task Dashboard_ExcludesDelegationTargetCollectedAmounts()
    {
        var branch = await _db.Branches.FirstAsync();
        var source = new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "منيب", BorrowerFamily = "س", AmountNumeric = 0, ExecStatus = string.Empty };
        _db.Documents.Add(source);
        _db.SaveChanges();
        var target = await AddDelegatedTargetAsync(source, 0);
        target.CollectedAmount = 250;
        target.CollectedCurrency = "ليرة سورية";
        _db.SaveChanges();

        var s = await _stats.GetDashboardStatsAsync(branch.Id);

        // محصّلات المناب نسخةٌ للمنيب: تبقى 200 (البذرة) ولا تُضاف 250.
        Assert.Equal(200m, s.TotalCollectedAmount);
    }

    [PostgresFact]
    public async Task Dashboard_CountsRecoveredDelegationAsExecutedWithoutAmount()
    {
        var branch = await _db.Branches.FirstAsync();
        var source = new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "منيب", BorrowerFamily = "س", AmountNumeric = 0, ExecStatus = string.Empty };
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 300, execStatus: ExecutionStatusCatalog.Recovered);

        var s = await _stats.GetDashboardStatsAsync(branch.Id);

        // المسترد مناب: يُطوى منفذًا بعدد فقط (المنفذ الأصلي + المسترد = 2)،
        // ومبلغه (300) لا يدخل إجمالي اللوحة (المسترد مناب مستثنى، يبقى 1200).
        Assert.Equal(2, s.TotalExecuted);
        Assert.Equal(1200m, s.TotalAmount);
    }

    [PostgresFact]
    public async Task BranchesSummary_ExcludesDelegationTargetAmounts()
    {
        var branch = await _db.Branches.FirstAsync();
        var source = new Document { BranchId = branch.Id, CreatedById = 1, IsDraft = false, BorrowerName = "منيب", BorrowerFamily = "س", AmountNumeric = 900, ExecStatus = string.Empty };
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 400);

        var summary = await _stats.GetBranchesSummaryAsync();

        var dam = summary.Single();
        Assert.Equal(5, dam.TotalDocuments);
        Assert.Equal(2100m, dam.TotalAmount);
    }

    [PostgresFact]
    public async Task ManagerStats_DelegationTarget_CountsAsActiveWithoutAmounts()
    {
        var today = TestClock.Today;
        var source = RegisteredDoc(1, false, null, D(today.Year, today.Month, 5), amount: 100);
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 200);

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // الملفان (منيب + مناب) يُعدان في المتداول بمصرفيين،
        // لكن مبلغ المناب (200) لا يدخل سلال المبالغ (يبقى 100 للمنيب فقط).
        Assert.Equal(2, s.Circulating);
        Assert.Equal(2, s.CirculatingSplit.BankingCount);
        Assert.Equal(100m, AmountOf(s.CirculatingSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.TotalAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task ManagerStats_RecoveredFoldsIntoSettledCount_AsCountOnly()
    {
        var today = TestClock.Today;
        var source = RegisteredDoc(1, false, "منفذ بالتسوية", D(today.Year, today.Month, 3), collected: 150);
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 0, execStatus: ExecutionStatusCatalog.Recovered,
            registerDate: D(today.Year, today.Month, 4));

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // المسترد (مناب) لا يضيف عدّادًا رئيسيًا ولا «إنابة منفذة» جديدة؛ يبقى المنيب فقط.
        Assert.Equal(1, s.SettledCount);
        Assert.Equal(0, s.DelegationExecutedCount);
        Assert.Equal(150m, s.SettledCollected);
        Assert.Equal(150m, AmountOf(s.SettledCollectedAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task ManagerStats_SettledTargetCollectedAmountsExcluded()
    {
        var today = TestClock.Today;
        var source = RegisteredDoc(1, false, "منفذ بالتسوية", D(today.Year, today.Month, 3), collected: 150);
        _db.Documents.Add(source);
        _db.SaveChanges();
        var target = await AddDelegatedTargetAsync(source, 0, execStatus: ExecutionStatusCatalog.ExecutedBySettlement,
            registerDate: D(today.Year, today.Month, 4));
        target.CollectedAmount = 400;
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        // المناب المسوّى (صف قديم) شاذ ولا يدخل «منفذ» الرئيسي؛ تبقى محصّلات المنيب 150.
        Assert.Equal(1, s.SettledCount);
        Assert.Equal(0, s.DelegationExecutedCount);
        Assert.Equal(150m, s.SettledCollected);
        Assert.Equal(150m, AmountOf(s.SettledCollectedAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task PersonalStats_DelegationTarget_CountsWithoutAmounts()
    {
        var branch = await _db.Branches.FirstAsync();
        var source = RegisteredDoc(branch.Id, false, null, "5/5/2026", amount: 100);
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 200, registerDate: "6/5/2026");

        var s = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 5);

        Assert.Equal(2, s.Circulating);
        Assert.Equal(100m, AmountOf(s.CirculatingSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(s.TotalAmounts, "ليرة سورية"));
        Assert.Equal(0m, AmountOf(s.CirculatingSplit.OrdinaryAmounts, "ليرة سورية"));
    }

    [PostgresFact]
    public async Task ManagerStats_MarksPeriodFallbackCount()
    {
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, "5/5/2026"),
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                CreatedAt = new DateTime(2026, 5, 20),
                RegistrationDate = new DocumentRegistrationDate { Date = "تاريخ غير صالح", DateParsed = null },
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 5);

        Assert.Equal(2, s.TotalFiles);
        Assert.Equal(1, s.PeriodDateFallbackCount);
    }

    [PostgresFact]
    public async Task ManagerStats_SplitsReceiptFallbackFromRegistrationFallback()
    {
        // غياب إخطار الورود لجهتي «منفذ عليها/إيداع» سببٌ مستقل: لا يُنسب إلى «تعذّر تحليل تاريخ
        // القيد» (تاريخ القيد ليس تاريخهما المعتمد أصلًا)، فيُفصل عدّاده وتصريحه.
        _db.Documents.AddRange(
            RegisteredDoc(1, false, null, "5/5/2026"),
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                CreatedAt = new DateTime(2026, 5, 20),
                RegistrationDate = new DocumentRegistrationDate { Date = "تاريخ غير صالح", DateParsed = null },
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 700,
                CreatedAt = new DateTime(2026, 5, 21),
                RegistrationDate = new DocumentRegistrationDate { Date = "5/5/2026", DateParsed = new DateTime(2026, 5, 5) },
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = string.Empty,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.None,
                CreatedAt = new DateTime(2026, 5, 22),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, year: 2026, month: 5);

        // الإجمالي = متداول (طالبة + منفذ عليها + إيداع) + تحت رفع + تريث.
        Assert.Equal(4, s.TotalFiles);
        Assert.Equal(4, s.Circulating);
        Assert.Equal(1, s.PeriodDateFallbackCount);
        Assert.Equal(2, s.PeriodDateFromReceiptCount);
    }

    [PostgresFact]
    public async Task ManagerStats_ExecutedAgainst_SplitsPerCurrency_NoMixedSum()
    {
        // `BQ-029`: مدفوعات «منفذ للضد» بعملات مختلفة تُفصل لكل عملة كالبقية،
        // وحقل الليرة توافقٌ فقط (لا مجموعًا مختلطًا).
        var today = TestClock.Today;
        _db.Documents.Add(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000,
                ExecutedPaidCurrency = "ليرة سورية",
                ExecutedPaidAmount2 = 200,
                ExecutedPaidCurrency2 = "دولار أمريكي",
                ExecutedPaidAmount3 = 50,
                ExecutedPaidCurrency3 = "يورو",
                FileReceiptDate = new DateTime(today.Year, today.Month, 3),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.ExecutedAgainstCount);
        Assert.Equal(1000m, s.ExecutedAgainstAmount);
        Assert.Equal(1000m, AmountOf(s.ExecutedAgainstAmounts, "ليرة سورية"));
        Assert.Equal(200m, AmountOf(s.ExecutedAgainstAmounts, "دولار أمريكي"));
        Assert.Equal(50m, AmountOf(s.ExecutedAgainstAmounts, "يورو"));
        Assert.Equal(3, s.ExecutedAgainstAmounts.Count);
    }

    [PostgresFact]
    public async Task ManagerStats_DepositExecuted_SplitsPerCurrency_NoMixedSum()
    {
        // `BQ-029`: مبالغ «عرض وايداع» المنفذة تُفصل لكل عملة، وحقل الليرة توافقٌ فقط.
        var today = TestClock.Today;
        _db.Documents.Add(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 700,
                ExecutedPaidCurrency = "ليرة سورية",
                ExecutedPaidAmount2 = 300,
                ExecutedPaidCurrency2 = "دولار أمريكي",
                FileReceiptDate = new DateTime(today.Year, today.Month, 4),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.DepositExecutedCount);
        Assert.Equal(700m, s.DepositExecutedAmount);
        Assert.Equal(700m, AmountOf(s.DepositExecutedAmounts, "ليرة سورية"));
        Assert.Equal(300m, AmountOf(s.DepositExecutedAmounts, "دولار أمريكي"));
        Assert.Equal(2, s.DepositExecutedAmounts.Count);
    }

    [PostgresFact]
    public async Task ManagerStats_UnknownCurrency_BucketsAsOther_NotDropped()
    {
        // `BQ-030`: العملات خارج الثلاث لا تُسقَط بصمت بل تُجمَّع في سلة «أخرى» للمراجعة.
        var today = TestClock.Today;
        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.None,
                ExecutedRequiredAmount = 500,
                ExecutedRequiredCurrency = "جنيه إسترليني",
                FileReceiptDate = new DateTime(today.Year, today.Month, 5),
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                GeneralEntitySide = GeneralEntitySideCatalog.Executed,
                ExecutedStatus = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 400,
                ExecutedPaidCurrency = "جنيه إسترليني",
                FileReceiptDate = new DateTime(today.Year, today.Month, 6),
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(500m, AmountOf(s.TradingAgainstAmounts, "أخرى"));
        Assert.Equal(400m, AmountOf(s.ExecutedAgainstAmounts, "أخرى"));
        Assert.Equal(0m, s.ExecutedAgainstAmount);
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_MarksPointsCountedFromCreatedAt()
    {
        var branch = await _db.Branches.FirstAsync();
        var today = TestClock.Today;
        _db.Documents.Add(new Document
        {
            BranchId = branch.Id,
            CreatedById = 1,
            IsDraft = true,
            ExecStatus = string.Empty,
            CreatedAt = new DateTime(today.Year, today.Month, 15),
        });
        _db.SaveChanges();

        var stats = await _stats.GetManagerLawyerStatsAsync(StatsPeriod.Monthly, branch.Id);

        var me = stats.Single(s => s.LawyerId == 1);
        Assert.Equal(1, me.TotalCount);
        Assert.Equal(1, me.Points.Single().FromCreatedAtCount);
    }

    [PostgresFact]
    public async Task LegacyManagerStats_ExcludesUnknownAndInheritedDeferredFromMain_KeepsStruckInRegistered()
    {
        var today = TestClock.Today;
        var source = RegisteredDoc(1, false, null, D(today.Year, today.Month, 1));
        _db.Documents.Add(source);
        _db.SaveChanges();
        await AddDelegatedTargetAsync(source, 100, ExecutionStatusCatalog.Deferred,
            D(today.Year, today.Month, 2));

        _db.Documents.AddRange(
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                ExecStatus = ExecutionStatusCatalog.StateStruckOff,
                AmountNumeric = 400,
                Currency = "ليرة سورية",
                RegistrationDate = new DocumentRegistrationDate
                {
                    Date = D(today.Year, today.Month, 3),
                    DateParsed = new DateTime(today.Year, today.Month, 3),
                },
            },
            new Document
            {
                BranchId = 1,
                CreatedById = 1,
                IsDraft = false,
                // «منفذ إنابة» على غير المناب = حالة شاذة تصنّف Unknown (قيمة مسموحة بقيد القاعدة).
                ExecStatus = ExecutionStatusCatalog.DelegationExecuted,
                AmountNumeric = 500,
                Currency = "ليرة سورية",
                RegistrationDate = new DocumentRegistrationDate
                {
                    Date = D(today.Year, today.Month, 4),
                    DateParsed = new DateTime(today.Year, today.Month, 4),
                },
            });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.Equal(1, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(0, s.Deferred); // المناب الموروث-تريث لا يُحتسب في الإحصاء الرئيسي
        Assert.Equal(1, s.UnknownStatusCount);
        // الطالبة + المشطوب + Unknown (حدثا قيد)، بلا المناب (تطابق المحرك).
        Assert.Equal(3, s.RegisteredFiles);
        Assert.Equal(1, s.CirculatingSideSplit!.Applicant.Count);
        Assert.Equal(1, s.CirculatingSideSplit.Restoration.Count + s.CirculatingSideSplit.Intervener.Count
            + s.CirculatingSideSplit.Executed.Count + s.CirculatingSideSplit.Deposit.Count);
        // المخزون: 3 صفوف قديمة في الفرع + الأصل + المناب + Unknown (المشطوب مستبعد).
        Assert.Equal(6, s.InventoryFiles);
    }

    [PostgresFact]
    public async Task LegacyPersonalAppeals_CountsStruckOffInPeriod()
    {
        var today = TestClock.Today;
        var doc = RegisteredDoc(1, false, null, D(today.Year, today.Month, 1));
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = doc.Id,
            Status = AppealStatusCatalog.StruckOff,
            AssignedLawyerId = 1,
            CreatedById = 1,
            CreatedAt = new DateTime(today.Year, today.Month, 2, 9, 0, 0, DateTimeKind.Utc),
            StruckOffDate = new DateTime(today.Year, today.Month, 5),
        });
        _db.SaveChanges();

        var s = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1);

        Assert.NotNull(s.Appeals);
        Assert.Equal(1, s.Appeals!.StruckOffCount);
    }

    [PostgresFact]
    public async Task LegacyManagerLawyerStats_HonorsMetric()
    {
        var today = TestClock.Today;
        var first = RegisteredDoc(1, false, null, D(today.Year, today.Month, 2));
        _db.Documents.AddRange(
            first,
            RegisteredDoc(1, true, null, D(today.Year, today.Month, 3)),
            RegisteredDoc(1, false, ExecutionStatusCatalog.Deferred, D(today.Year, today.Month, 4)),
            RegisteredDoc(1, false, ExecutionStatusCatalog.ExecutedBySettlement, D(today.Year, today.Month, 5)));
        _db.SaveChanges();
        _db.DocumentAppeals.AddRange(
            new DocumentAppeal
            {
                DocumentId = first.Id,
                Status = AppealStatusCatalog.Pending,
                AssignedLawyerId = 1,
                CreatedById = 1,
                CreatedAt = new DateTime(today.Year, today.Month, 3, 9, 0, 0, DateTimeKind.Utc),
            },
            new DocumentAppeal
            {
                DocumentId = first.Id,
                Status = AppealStatusCatalog.StruckOff,
                AssignedLawyerId = 1,
                CreatedById = 1,
                CreatedAt = new DateTime(today.Year, today.Month, 4, 9, 0, 0, DateTimeKind.Utc),
                StruckOffDate = new DateTime(today.Year, today.Month, 6),
            });
        _db.SaveChanges();

        var all = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.All);
        var allMe = Assert.Single(all, l => l.LawyerId == 1);
        Assert.Equal(4, allMe.TotalCount);
        Assert.NotEmpty(allMe.Points);

        var circulating = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.Circulating);
        var circMe = Assert.Single(circulating, l => l.LawyerId == 1);
        Assert.Equal(1, circMe.TotalCount);
        Assert.Empty(circMe.Points);

        var draft = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.Draft);
        Assert.Equal(1, Assert.Single(draft, l => l.LawyerId == 1).TotalCount);

        var deferred = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.Deferred);
        Assert.Equal(1, Assert.Single(deferred, l => l.LawyerId == 1).TotalCount);

        var executed = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.Executed);
        Assert.Equal(1, Assert.Single(executed, l => l.LawyerId == 1).TotalCount);

        var appeals = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, year: today.Year, month: today.Month, metric: ManagerLawyerMetric.Appeals);
        var appealsMe = Assert.Single(appeals, l => l.LawyerId == 1);
        Assert.Equal(2, appealsMe.TotalCount); // منظور + مشطوب خلال الفترة
        Assert.Empty(appealsMe.Points);
    }

    [PostgresFact]
    public async Task LegacyManagerStats_IncludesScopedAppealsWithStruckOff()
    {
        var today = TestClock.Today;
        var doc = RegisteredDoc(1, false, null, D(today.Year, today.Month, 2));
        _db.Documents.Add(doc);
        _db.SaveChanges();
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = doc.Id,
            Status = AppealStatusCatalog.StruckOff,
            AssignedLawyerId = 1,
            CreatedById = 1,
            CreatedAt = new DateTime(today.Year, today.Month, 3, 9, 0, 0, DateTimeKind.Utc),
            StruckOffDate = new DateTime(today.Year, today.Month, 6),
        });
        _db.SaveChanges();

        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1);

        Assert.NotNull(s.Appeals);
        Assert.Equal(1, s.Appeals!.StruckOffCount);
    }
}
