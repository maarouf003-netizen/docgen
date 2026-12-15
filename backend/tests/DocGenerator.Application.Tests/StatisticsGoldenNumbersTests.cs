using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.TestSupport.Builders;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `W8b` — أرقام ذهبية للإحصاءات: مجموعة بيانات حتمية تغطي الحالات الحدّية
/// (مسودة بمبلغ بلا تاريخ قيد، حدود توقيت دمشق، عملات متعددة، مناب، منفذ عليه، عرض
/// وايداع، مشطوب، طرفان بلا عائلة) وتثبّت كل حقول `DashboardStatsDto`/`MonthlyStatDto`/
/// `BranchSummaryDto`/`ManagerStatsDto`. الأرقام مشتقة يدويًا من البذرة وتُقارَن
/// كسجلات كاملة؛ لا مقارنة «قبل/بعد» داخل الاختبار.
/// </summary>
public class StatisticsGoldenNumbersTests : PostgresDbTest
{
    private const int DamBranchId = 1;
    private const int AlpBranchId = 2;

    private readonly IStatisticsRepository _stats;

    public StatisticsGoldenNumbersTests()
    {
        _db.Branches.AddRange(
            new Branch { Name = "دمشق", Code = "DAM" },
            new Branch { Name = "حلب", Code = "ALP" });
        _db.SaveChanges();

        _db.Users.AddRange(
            new User { Username = "dam", FullName = "محامي دمشق", Role = UserRole.Lawyer, BranchId = DamBranchId },
            new User { Username = "alp", FullName = "محامي حلب", Role = UserRole.Lawyer, BranchId = AlpBranchId });
        _db.SaveChanges();

        var june10 = new DateTime(2026, 6, 10);
        var june20 = new DateTime(2026, 6, 20);
        var june25 = new DateTime(2026, 6, 25);
        var july5 = new DateTime(2026, 7, 5);
        var august1 = new DateTime(2026, 8, 1);
        var august2 = new DateTime(2026, 8, 2);
        var august3 = new DateTime(2026, 8, 3);
        var july15 = new DateTime(2026, 7, 15, 9, 0, 0, DateTimeKind.Utc);
        // 22:00 UTC يوم 31 تموز = 01:00 يوم 1 آب بتوقيت دمشق (اختبار احتياط التاريخ المحلي).
        var july31Late = new DateTime(2026, 7, 31, 22, 0, 0, DateTimeKind.Utc);

        var delegated = DocumentBuilder.Create()
            .WithBranch(DamBranchId).WithCreatedBy(1)
            .WithExecStatus(ExecutionStatusCatalog.DelegationExecuted)
            .Borrower("مناب", "س")
            .Amount(1000)
            .Collected(1000)
            .RegistrationDate(june25)
            .Build();

        // معرّف الإنابة المصدر يحمل مفتاحًا أجنبيًا؛ نُنشئ إنابة حقيقية من المستند الأول
        // بعد حفظ المستندات، ثم نربط الملف المناب بها (فلا نكسر القيد ولا نضيف مستندًا وهميًا).
        var firstDocument = DocumentBuilder.Create()
            .WithBranch(DamBranchId).WithCreatedBy(1)
            .Borrower("أحمد", "العلي")
            .Amount(100, "ليرة سورية")
            .RegistrationDate(june10)
            .Build();

        _db.Documents.AddRange(
            // 1) متداول مصرفي، مقيد حزيران.
            firstDocument,
            // 2) منفذ بالتسوية، عادي بمبلغ إدراج دولار ومحصّل ليرة، مقيد تموز.
            DocumentBuilder.Create()
                .WithBranch(DamBranchId).WithCreatedBy(1)
                .WithExecStatus(ExecutionStatusCatalog.ExecutedBySettlement)
                .Contract(ContractTypeCatalog.Ordinary)
                .Borrower("سامر", "حسن")
                .Collected(50, "ليرة سورية")
                .RegistrationDate(july5)
                .Build()
                .Tap(d => d.InclusionAmountNumeric = 250)
                .Tap(d => d.InclusionCurrency = "دولار أمريكي"),
            // 3) مسودة بلا تاريخ قيد، دخلت 31/7 ليلًا UTC ⇒ آب محليًا.
            DocumentBuilder.Create()
                .WithBranch(DamBranchId).WithCreatedBy(1)
                .Draft()
                .Borrower("أحمد", "العلي")
                .Amount(250, "ليرة سورية")
                .CreatedAt(july31Late)
                .Build(),
            // 4) تريث مصرفي باليورو، مقيد 1 آب.
            DocumentBuilder.Create()
                .WithBranch(DamBranchId).WithCreatedBy(1)
                .WithExecStatus(ExecutionStatusCatalog.Deferred)
                .Borrower("ليلى")
                .Amount(300, "يورو")
                .RegistrationDate(august1)
                .Build(),
            // 5) منفذ جبريًا في حلب، مقيد حزيران.
            DocumentBuilder.Create()
                .WithBranch(AlpBranchId).WithCreatedBy(2)
                .WithExecStatus(ExecutionStatusCatalog.ExecutedForcibly)
                .Borrower("بلا", "فرع")
                .Amount(400, "ليرة سورية")
                .Collected(400, "ليرة سورية")
                .RegistrationDate(june20)
                .Build(),
            // 6) «منفذ عليها» متداول للضد، فترته من تاريخ ورود الإخطار (آب).
            DocumentBuilder.Create()
                .WithBranch(AlpBranchId).WithCreatedBy(2)
                .WithSide(GeneralEntitySideCatalog.Executed)
                .WithExecutedStatus(ExecutedStatusCatalog.None)
                .Borrower("نبيل")
                .CreatedAt(july15)
                .FileReceiptDate(august2)
                .Build()
                .Tap(d => d.ExecutedRequiredAmount = 700)
                .Tap(d => d.ExecutedRequiredCurrency = "ليرة سورية"),
            // 7) «عرض وايداع» منفذ، فترته من الإخطار (آب).
            DocumentBuilder.Create()
                .WithBranch(AlpBranchId).WithCreatedBy(2)
                .WithSide(GeneralEntitySideCatalog.Deposit)
                .WithExecutedStatus(ExecutedStatusCatalog.Executed)
                .Borrower("سامي")
                .CreatedAt(july15)
                .FileReceiptDate(august3)
                .Build()
                .Tap(d => d.ExecutedPaidAmount = 900)
                .Tap(d => d.ExecutedPaidCurrency = "ليرة سورية"),
            // 8) مشطوب — مستبعد من كل الإحصاءات.
            DocumentBuilder.Create()
                .WithBranch(AlpBranchId).WithCreatedBy(2)
                .WithExecutedStatus(ExecutedStatusCatalog.StruckOff)
                .Borrower("مشطوب", "س")
                .Amount(999)
                .RegistrationDate(august1)
                .Build()
                .Tap(d => d.StruckOffDate = TestClock.UtcNow.UtcDateTime),
            delegated);

        _db.SaveChanges();

        var delegation = new DocumentDelegation
        {
            SourceDocumentId = firstDocument.Id,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ دمشق",
            Status = DelegationStatusCatalog.PendingHead,
        };
        _db.DocumentDelegations.Add(delegation);
        _db.SaveChanges();

        delegated.SourceDelegationId = delegation.Id;
        _db.SaveChanges();

        _stats = new StatisticsRepository(_db, TestClock.Provider, TestClock.TimeZone);
    }

    [PostgresFact]
    public async Task Dashboard_GoldenNumbers()
    {
        var all = await _stats.GetDashboardStatsAsync(branchId: null);
        Assert.Equal(new DashboardStatsDto(
            TotalDocuments: 8,
            TotalDrafts: 1,
            TotalExecuted: 3,
            TotalDeferred: 1,
            TotalActive: 3,
            TotalBorrowers: 7,
            TotalAmount: 1050m,
            TotalCollectedAmount: 450m), all);

        var dam = await _stats.GetDashboardStatsAsync(DamBranchId);
        Assert.Equal(new DashboardStatsDto(5, 1, 2, 1, 1, 4, 650m, 50m), dam);

        var alp = await _stats.GetDashboardStatsAsync(AlpBranchId);
        Assert.Equal(new DashboardStatsDto(3, 0, 1, 0, 2, 3, 400m, 400m), alp);
    }

    [PostgresFact]
    public async Task MonthlyAndAvailablePeriods_GoldenNumbers()
    {
        var expected = new List<MonthlyStatDto>
        {
            new(2026, 6, 3), // مستندات 1 و5 والمناب
            new(2026, 7, 3), // مستند 2 و«منفذ عليها» و«عرض وايداع» (تاريخ إدخال)
            new(2026, 8, 2), // مستند 4 والمسودة (31/7 22:00 UTC ⇒ 1/8 محليًا)
        };

        Assert.Equal(expected, await _stats.GetMonthlyStatsAsync(branchId: null));
        Assert.Equal(expected, await _stats.GetAvailablePeriodsAsync(branchId: null, userId: null));

        Assert.Equal(
            new List<MonthlyStatDto> { new(2026, 6, 2), new(2026, 7, 1), new(2026, 8, 2) },
            await _stats.GetMonthlyStatsAsync(DamBranchId));
        Assert.Equal(
            new List<MonthlyStatDto> { new(2026, 6, 1), new(2026, 7, 2) },
            await _stats.GetMonthlyStatsAsync(AlpBranchId));
    }

    [PostgresFact]
    public async Task BranchesSummary_GoldenNumbers()
    {
        var summary = await _stats.GetBranchesSummaryAsync();

        var dam = Assert.Single(summary, b => b.BranchId == DamBranchId);
        Assert.Equal(new BranchSummaryDto(DamBranchId, "دمشق", 5, 1, 650m), dam);

        var alp = Assert.Single(summary, b => b.BranchId == AlpBranchId);
        Assert.Equal(new BranchSummaryDto(AlpBranchId, "حلب", 3, 0, 400m), alp);
    }

    [PostgresFact]
    public async Task ManagerStats_CurrentMonth_GoldenNumbers()
    {
        var s = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, branchId: null);

        Assert.Equal(3, s.TotalFiles);
        Assert.Equal(1, s.Circulating);
        Assert.Equal(1, s.Drafts);
        Assert.Equal(1, s.Deferred);
        Assert.Equal(0, s.SettledCount);
        Assert.Equal(0, s.ForcibleCount);
        Assert.Equal(1, s.TradingAgainstCount);
        Assert.Equal(700m, s.TradingAgainstAmounts.Single(a => a.Currency == "ليرة سورية").Amount);
        Assert.Equal(0, s.ExecutedAgainstCount);
        Assert.Equal(0, s.DepositTradingCount);
        Assert.Equal(1, s.DepositExecutedCount);
        Assert.Equal(900m, s.DepositExecutedAmount);
        Assert.Equal(0, s.ReferredToStartCount);
        Assert.Equal(1, s.PeriodDateFallbackCount);
        Assert.Equal(0, s.PeriodDateFromReceiptCount);
        Assert.Equal(2026, s.PeriodYear);
        Assert.Equal(8, s.PeriodMonth);
        Assert.Null(s.PeriodQuarter);

        Assert.Equal(0, s.CirculatingSplit.BankingCount);
        Assert.Equal(0, s.CirculatingSplit.OrdinaryCount);
        Assert.Equal(1, s.DraftsSplit.BankingCount);
        Assert.Equal(0, s.DraftsSplit.OrdinaryCount);
        Assert.Equal(new[] { new CurrencyAmountDto("ليرة سورية", 250m) }, s.DraftsSplit.BankingAmounts);
        Assert.Equal(1, s.DeferredSplit.BankingCount);
        Assert.Equal(0, s.DeferredSplit.OrdinaryCount);
        Assert.Equal(new[] { new CurrencyAmountDto("يورو", 300m) }, s.DeferredSplit.BankingAmounts);
        Assert.Equal(
            new[]
            {
                new CurrencyAmountDto("ليرة سورية", 950m),
                new CurrencyAmountDto("يورو", 300m),
            },
            s.TotalAmounts);
    }
}

/// <summary>تعديل كيان مبني دون كسر تسلسل الباني (للحقول التي لا يغطيها بعد).</summary>
internal static class GoldenDocumentExtensions
{
    public static Document Tap(this Document document, Action<Document> apply)
    {
        apply(document);
        return document;
    }
}
