using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات محرك إحصاءات نهاية الفترة والحركة (خطة §6.1): مصفوفة السلوك الأساسية
/// (مثال حزيران/آب، نفس الشهر، الشطب/الإحالة/التريث قبل/بعد النهاية، الإنابة، الاسترداد،
/// الحالة غير المعروفة، التقديري، اللقطات، الحدود الزمنية، والملفات المسجلة).
/// </summary>
public class EndOfPeriodStatsEngineTests
{
    private static readonly TimeZoneInfo Tz = TestClock.TimeZone;
    private static int _historyId;

    private static (DateTime Start, DateTime End) Month(int year, int month)
    {
        var start = new DateTime(year, month, 1);
        return (start, start.AddMonths(1));
    }

    private static Document Doc(
        string side = GeneralEntitySideCatalog.Applicant,
        DateTime? createdAt = null,
        DateTime? regDate = null,
        bool isDraft = false,
        string? execStatus = "",
        string? execSubStatus = null,
        string? executedStatus = "",
        string contractType = ContractTypeCatalog.Banking,
        int id = 1,
        int? sourceDelegationId = null,
        bool filedReceipt = false)
    {
        var created = createdAt ?? new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        var doc = new Document
        {
            Id = id,
            BranchId = 1,
            CreatedById = 1,
            GeneralEntitySide = side,
            IsDraft = isDraft,
            CreatedAt = created,
            UpdatedAt = created,
            ExecStatus = execStatus,
            ExecSubStatus = execSubStatus,
            ExecutedStatus = executedStatus,
            ContractTypeSelector = contractType,
            SourceDelegationId = sourceDelegationId,
            FileReceiptDate = filedReceipt ? created : null,
        };
        if (regDate is not null)
        {
            doc.RegistrationDate = new DocumentRegistrationDate
            {
                DocumentId = id,
                Date = "1/1/2026",
                DateParsed = regDate,
            };
        }
        return doc;
    }

    private static DocumentStatusHistory Row(
        int documentId,
        DateOnly effective,
        string toBucket,
        string? execStatus = null,
        string? execSubStatus = null,
        string? executedStatus = null,
        string? fromBucket = null,
        string side = GeneralEntitySideCatalog.Applicant,
        string? fromExecStatus = null,
        string? details = null,
        string source = DocumentStatusHistorySourceCatalog.System,
        string confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
        int? sourceDelegationId = null,
        DateTime? recordedAt = null)
        => new()
        {
            Id = Interlocked.Increment(ref _historyId),
            DocumentId = documentId,
            EffectiveDate = effective,
            RecordedAt = recordedAt ?? new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            FromBucket = fromBucket,
            ToBucket = toBucket,
            FromExecStatus = fromExecStatus,
            ToExecStatus = execStatus,
            ToExecSubStatus = execSubStatus,
            ToExecutedStatus = executedStatus,
            Side = side,
            SourceDelegationId = sourceDelegationId,
            Source = source,
            Confidence = confidence,
            Details = details,
        };

    private static HistoricalDocumentBundle Bundle(
        Document doc, params DocumentStatusHistory[] rows)
        => new(doc, rows);

    private static ManagerStatsDto Compute(
        (DateTime Start, DateTime End) window,
        StatsPeriod period,
        params HistoricalDocumentBundle[] bundles)
        => EndOfPeriodStatsEngine.ComputeManager(
            bundles, period, window.Start, window.End, Tz);

    private static decimal AmountOf(IEnumerable<CurrencyAmountDto>? amounts, string currency)
        => amounts?.FirstOrDefault(a => a.Currency == currency)?.Amount ?? 0m;

    [Fact]
    public void JuneAugustExample_JuneCirculating_AugustExecuted()
    {
        var doc = Doc(
            createdAt: new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            regDate: new DateTime(2026, 6, 1),
            execStatus: "منفذ بالتسوية");
        doc.AmountNumeric = 1000;
        doc.Currency = "ليرة سورية";
        var rows = new[]
        {
            Row(doc.Id, new DateOnly(2026, 6, 1), "Circulating", fromBucket: null),
            Row(doc.Id, new DateOnly(2026, 8, 1), "Executed",
                fromBucket: "Circulating", execStatus: "منفذ بالتسوية",
                details: "{\"collectedAmount\":\"500\",\"collectedAmountCurrency\":\"ليرة سورية\"}"),
        };
        var bundle = Bundle(doc, rows);

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, june.TotalFiles);
        Assert.Equal(1, june.Circulating);
        Assert.Equal(1, june.RegisteredFiles);
        Assert.Equal(1000m, AmountOf(june.RegisteredAmounts, "ليرة سورية"));
        Assert.Equal(0, june.SettledCount);
        Assert.Equal(0, june.ExecutedTotal);

        var august = Compute(Month(2026, 8), StatsPeriod.Monthly, bundle);
        Assert.Equal(0, august.TotalFiles);
        Assert.Equal(0, august.Circulating);
        Assert.Equal(1, august.SettledCount);
        Assert.Equal(500m, august.SettledCollected);
        Assert.Equal(1, august.ExecutedTotal);
        Assert.Equal(0, august.RegisteredFiles);
    }

    [Fact]
    public void SameMonthRegistrationAndExecution_EndStateExecuted()
    {
        var doc = Doc(
            createdAt: new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            regDate: new DateTime(2026, 6, 1),
            execStatus: "منفذ بالتسوية");
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 6, 10), "Executed",
                fromBucket: "Circulating", execStatus: "منفذ بالتسوية"));

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, bundle);

        Assert.Equal(0, june.TotalFiles);
        Assert.Equal(1, june.ExecutedTotal);
        Assert.Equal(1, june.RegisteredFiles);
        Assert.Equal(1, june.AllFilesInPeriod);
    }

    [Fact]
    public void StruckOff_BeforeAndAfterPeriodEnd()
    {
        var doc = Doc(
            regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.StateStruckOff);
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 5), "StruckOff",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.StateStruckOff));

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, june.Circulating);
        Assert.Equal(1, june.TotalFiles);
        Assert.Equal(1, june.InventoryFiles);

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);
        Assert.Equal(0, july.Circulating);
        Assert.Equal(0, july.TotalFiles);
        Assert.Equal(0, july.InventoryFiles);
        Assert.Equal(0, july.AllFilesInPeriod);
    }

    [Fact]
    public void DeferredAndRevert_BeforeAndAfterEnd()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1), execStatus: ExecutionStatusCatalog.None);
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 10), "Deferred",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.Deferred),
            Row(1, new DateOnly(2026, 8, 15), "Circulating",
                fromBucket: "Deferred", fromExecStatus: ExecutionStatusCatalog.Deferred,
                execStatus: ExecutionStatusCatalog.None));

        Assert.Equal(1, Compute(Month(2026, 6), StatsPeriod.Monthly, bundle).Circulating);
        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, july.Deferred);
        Assert.Equal(0, july.Circulating);
        var august = Compute(Month(2026, 8), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, august.Circulating);
        Assert.Equal(0, august.Deferred);
        Assert.Equal(1, august.TotalFiles);
    }

    [Fact]
    public void DelegationActive_CountsCirculatingWithoutAmounts_CompletedMovesToDelegationExecutedOnly()
    {
        var mineeb = Doc(id: 1, createdAt: new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc),
            regDate: new DateTime(2026, 5, 1), execStatus: "منفذ جبريا");
        mineeb.AmountNumeric = 1000;
        mineeb.Currency = "ليرة سورية";
        var target = Doc(id: 2, createdAt: new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            sourceDelegationId: 9);
        target.AmountNumeric = 500;
        var mineebBundle = Bundle(mineeb,
            Row(1, new DateOnly(2026, 5, 1), "Circulating",
                details: "{\"amount\":\"1000\",\"amountCurrency\":\"ليرة سورية\"}"),
            Row(1, new DateOnly(2026, 5, 15), "Executed",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedForcibly,
                execSubStatus: ExecutionStatusCatalog.SubFullyExecuted));
        var targetBundle = Bundle(target,
            Row(2, new DateOnly(2026, 6, 1), "Circulating", sourceDelegationId: 9),
            Row(2, new DateOnly(2026, 8, 1), "Executed",
                fromBucket: "Circulating", fromExecStatus: string.Empty,
                execStatus: ExecutionStatusCatalog.DelegationExecuted, sourceDelegationId: 9),
            Row(2, new DateOnly(2026, 9, 1), "Executed",
                fromBucket: "Executed", fromExecStatus: ExecutionStatusCatalog.DelegationExecuted,
                execStatus: ExecutionStatusCatalog.Recovered, sourceDelegationId: 9));

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, mineebBundle, targetBundle);
        Assert.Equal(1, june.TotalFiles); // المنيب منفذ قبل الفترة؛ المناب الجاري متداول فقط
        Assert.Equal(1, june.Circulating);
        Assert.Equal(2, june.InventoryFiles);
        Assert.Equal(0, june.RegisteredFiles); // المناب مستبعد والمنيب دخل في أيار
        Assert.Equal(0m, AmountOf(june.TotalAmounts, "ليرة سورية")); // المناب بلا مبالغ
        Assert.Equal(0, june.SettledCount);

        var august = Compute(Month(2026, 8), StatsPeriod.Monthly, mineebBundle, targetBundle);
        Assert.Equal(0, august.Circulating);
        Assert.Equal(0, august.ExecutedTotal);
        Assert.Equal(1, august.DelegationExecutedCount);
        Assert.Equal(0, august.SettledCount);
        Assert.Equal(0, august.TotalFiles);

        var september = Compute(Month(2026, 9), StatsPeriod.Monthly, mineebBundle, targetBundle);
        Assert.Equal(0, september.DelegationExecutedCount); // الاسترداد لا يضيف عدّادًا جديدًا
        Assert.Equal(0, september.ExecutedTotal);
        Assert.Equal(0, september.SettledCount);
        Assert.Equal(0, september.TotalFiles);
    }

    [Fact]
    public void SupersededRow_IsIgnored_CorrectionRowGoverns()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        var correction = Row(1, new DateOnly(2026, 7, 1), "Executed",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        var oldWrong = Row(1, new DateOnly(2026, 6, 15), "Executed",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        oldWrong.SupersedesId = correction.Id;
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            oldWrong, correction);

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, june.Circulating);
        Assert.Equal(0, june.SettledCount);

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);
        Assert.Equal(1, july.SettledCount);
        Assert.Equal(0, july.TotalFiles);
    }

    [Fact]
    public void LogicallyDeletedDocument_IsExcludedFromAllStats()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1));
        doc.IsDeleted = true;
        var bundle = Bundle(doc, Row(1, new DateOnly(2026, 6, 1), "Circulating"));

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, bundle);

        Assert.Equal(0, june.TotalFiles);
        Assert.Equal(0, june.InventoryFiles);
        Assert.Equal(0, june.RegisteredFiles);
        Assert.Empty(EndOfPeriodStatsEngine.ComputeAvailablePeriods(
            new[] { bundle }, Tz, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void DelegationInheritedDeferred_DoesNotCountInMainStats()
    {
        var target = Doc(id: 3, sourceDelegationId: 9);
        var bundle = Bundle(target,
            Row(3, new DateOnly(2026, 6, 1), "Circulating", sourceDelegationId: 9),
            Row(3, new DateOnly(2026, 7, 1), "Deferred",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.Deferred,
                sourceDelegationId: 9));

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);

        Assert.Equal(0, july.Deferred);
        Assert.Equal(0, july.Circulating);
        Assert.Equal(0, july.TotalFiles);
    }

    [Fact]
    public void UnknownStatus_CountsInUnknown_NotInCirculatingOrTotal()
    {
        var doc = Doc(execStatus: "حالة شاذة");
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 1), "Unknown",
                fromBucket: "Circulating", execStatus: "حالة شاذة"));

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);

        Assert.Equal(1, july.UnknownStatusCount);
        Assert.Equal(0, july.Circulating);
        Assert.Equal(0, july.TotalFiles);
    }

    [Fact]
    public void MissingHistory_FallsBackToInitialCirculating_NotCurrentState()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1), execStatus: "منفذ بالتسوية");

        var june = Compute(Month(2026, 6), StatsPeriod.Monthly, Bundle(doc));

        Assert.Equal(1, june.Circulating);
        Assert.Equal(1, june.TotalFiles);
        Assert.Equal(0, june.SettledCount);
        Assert.Equal(1, june.ApproximateStateCount);
        Assert.True(june.ApproximatePeriod);
    }

    [Fact]
    public void SameDayRows_UseDeterministicRecordedAtThenIdOrder()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1), execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        var sameInstant = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc);
        var first = Row(1, new DateOnly(2026, 7, 1), "Deferred",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.Deferred,
            recordedAt: sameInstant);
        first.Id = 10;
        var second = Row(1, new DateOnly(2026, 7, 1), "Executed",
            fromBucket: "Deferred", fromExecStatus: ExecutionStatusCatalog.Deferred,
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement,
            recordedAt: sameInstant);
        second.Id = 11;

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, Bundle(doc, second, first));

        Assert.Equal(1, july.SettledCount);
        Assert.Equal(0, july.TotalFiles);
    }

    [Fact]
    public void ReExecutionAfterRevert_CountsInBothPeriods_EndStateOnce()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 1), "Executed",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement),
            Row(1, new DateOnly(2026, 8, 1), "Circulating",
                fromBucket: "Executed", fromExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                execStatus: ExecutionStatusCatalog.None),
            Row(1, new DateOnly(2026, 9, 1), "Executed",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement));

        Assert.Equal(1, Compute(Month(2026, 7), StatsPeriod.Monthly, bundle).SettledCount);
        var august = Compute(Month(2026, 8), StatsPeriod.Monthly, bundle);
        Assert.Equal(0, august.SettledCount);
        Assert.Equal(1, august.Circulating);
        Assert.Equal(1, Compute(Month(2026, 9), StatsPeriod.Monthly, bundle).SettledCount);
    }

    [Fact]
    public void ExecutionMovement_CategoriesAndAmounts_WithDelegationSalesForForcible()
    {
        var settlement = Doc(id: 1, regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        settlement.CollectedAmount = 999; // القيمة الحالية لا تُستخدم إن وُجدت لقطة.
        var settlementRow = Row(1, new DateOnly(2026, 7, 1), "Executed",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement,
            details: "{\"collectedAmount\":\"50\",\"collectedAmountCurrency\":\"دولار أمريكي\"}");

        var forcible = Doc(id: 2, regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedForcibly,
            execSubStatus: ExecutionStatusCatalog.SubFullyExecuted);
        forcible.CollectedAmount = 100;
        forcible.CollectedCurrency = "ليرة سورية";
        var forcibleRow = Row(2, new DateOnly(2026, 7, 2), "Executed",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedForcibly,
            execSubStatus: ExecutionStatusCatalog.SubFullyExecuted);

        var partial = Doc(id: 3, regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedForcibly,
            execSubStatus: ExecutionStatusCatalog.SubPartiallyExecuted);
        partial.AmountNumeric = 300;
        var partialRow = Row(3, new DateOnly(2026, 7, 3), "Circulating",
            fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedForcibly,
            execSubStatus: ExecutionStatusCatalog.SubPartiallyExecuted);

        var against = Doc(id: 4, side: GeneralEntitySideCatalog.Executed,
            execStatus: string.Empty, executedStatus: ExecutedStatusCatalog.Executed);
        against.ExecutedPaidAmount = 400;
        var againstRow = Row(4, new DateOnly(2026, 7, 4), "Executed",
            fromBucket: "Circulating", executedStatus: ExecutedStatusCatalog.Executed,
            side: GeneralEntitySideCatalog.Executed,
            details: "{\"executedPaidAmount\":\"400\",\"executedPaidAmountCurrency\":\"ليرة سورية\"}");

        var deposit = Doc(id: 5, side: GeneralEntitySideCatalog.Deposit,
            execStatus: string.Empty, executedStatus: ExecutedStatusCatalog.Executed);
        deposit.ExecutedPaidAmount = 500;
        var depositRow = Row(5, new DateOnly(2026, 7, 5), "Executed",
            fromBucket: "Circulating", executedStatus: ExecutedStatusCatalog.Executed,
            side: GeneralEntitySideCatalog.Deposit);

        var bundles = new[]
        {
            new HistoricalDocumentBundle(settlement, new[] { settlementRow }),
            new HistoricalDocumentBundle(forcible, new[] { forcibleRow }, DelegationSalesAmount: 25m),
            new HistoricalDocumentBundle(partial, new[] { partialRow }),
            new HistoricalDocumentBundle(against, new[] { againstRow }),
            new HistoricalDocumentBundle(deposit, new[] { depositRow }),
        };

        var july = EndOfPeriodStatsEngine.ComputeManager(
            bundles, StatsPeriod.Monthly, Month(2026, 7).Start, Month(2026, 7).End, Tz);

        Assert.Equal(1, july.SettledCount);
        Assert.Equal(50m, AmountOf(july.SettledCollectedAmounts, "دولار أمريكي"));
        Assert.Equal(1, july.ForcibleCount);
        Assert.Equal(125m, july.ForcibleCollected);
        Assert.Equal(1, july.ExecutedAgainstCount);
        Assert.Equal(400m, july.ExecutedAgainstAmount);
        Assert.Equal(1, july.DepositExecutedCount);
        Assert.Equal(500m, july.DepositExecutedAmount);
        Assert.Equal(4, july.ExecutedTotal);
        Assert.Equal(1, july.Circulating); // المنفذ جزئيا متداول ولا يدخل «منفذ»
    }

    [Fact]
    public void ReferredMovement_CountsInMovementAndSplit_NotInTotalFiles()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ReferredToStart);
        doc.AmountNumeric = 200;
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 1), "ReferredToStart",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ReferredToStart));

        var july = Compute(Month(2026, 7), StatsPeriod.Monthly, bundle);

        Assert.Equal(1, july.ReferredToStartCount);
        Assert.Equal(1, july.ReferredSplit!.BankingCount);
        Assert.Equal(200m, AmountOf(july.ReferredSplit.BankingAmounts, "ليرة سورية"));
        Assert.Equal(0, july.TotalFiles);
        Assert.Equal(1, july.InventoryFiles); // المحال ليس مشطوبًا فهو ضمن كل الملفات عند النهاية
    }

    [Fact]
    public void EndPeriodAmounts_AllSidesIncluded_DelegationExcluded()
    {
        var applicantBanking = Doc(id: 1, contractType: ContractTypeCatalog.Banking);
        applicantBanking.AmountNumeric = 100;
        applicantBanking.Currency = "دولار أمريكي";
        var applicantOrdinary = Doc(id: 2, contractType: ContractTypeCatalog.Ordinary);
        applicantOrdinary.InclusionAmountNumeric = 200;
        applicantOrdinary.InclusionCurrency = "ليرة سورية";
        var executed = Doc(id: 3, side: GeneralEntitySideCatalog.Executed);
        executed.ExecutedRequiredAmount = 500;
        executed.ExecutedRequiredCurrency = "ليرة سورية";
        var deposit = Doc(id: 4, side: GeneralEntitySideCatalog.Deposit);
        deposit.ExecutedRequiredAmount = 600;
        deposit.ExecutedRequiredCurrency = "ليرة سورية";
        var delegated = Doc(id: 5, sourceDelegationId: 9);
        delegated.AmountNumeric = 900;
        var deferred = Doc(id: 6, execStatus: ExecutionStatusCatalog.Deferred,
            contractType: ContractTypeCatalog.Ordinary);
        deferred.InclusionAmountNumeric = 300;
        deferred.InclusionCurrency = "يورو";
        var draft = Doc(id: 7, isDraft: true, execStatus: string.Empty, contractType: ContractTypeCatalog.Banking);
        draft.AmountNumeric = 400;

        var bundles = new[]
        {
            new HistoricalDocumentBundle(applicantBanking, new[]
            {
                Row(1, new DateOnly(2026, 6, 1), "Circulating",
                    details: "{\"amount\":\"100\",\"amountCurrency\":\"دولار أمريكي\"}"),
            }),
            new HistoricalDocumentBundle(applicantOrdinary, new[]
            {
                Row(2, new DateOnly(2026, 6, 1), "Circulating",
                    details: "{\"inclusionAmount\":\"200\",\"inclusionAmountCurrency\":\"ليرة سورية\"}"),
            }),
            new HistoricalDocumentBundle(executed, new[]
            {
                Row(3, new DateOnly(2026, 6, 1), "Circulating", side: GeneralEntitySideCatalog.Executed),
            }),
            new HistoricalDocumentBundle(deposit, new[]
            {
                Row(4, new DateOnly(2026, 6, 1), "Circulating", side: GeneralEntitySideCatalog.Deposit),
            }),
            new HistoricalDocumentBundle(delegated, new[]
            {
                Row(5, new DateOnly(2026, 6, 1), "Circulating", sourceDelegationId: 9),
            }),
            new HistoricalDocumentBundle(deferred, new[]
            {
                Row(6, new DateOnly(2026, 6, 1), "Deferred",
                    execStatus: ExecutionStatusCatalog.Deferred),
            }),
            new HistoricalDocumentBundle(draft, new[]
            {
                Row(7, new DateOnly(2026, 6, 1), "Draft"),
            }),
        };

        var june = EndOfPeriodStatsEngine.ComputeManager(
            bundles, StatsPeriod.Monthly, Month(2026, 6).Start, Month(2026, 6).End, Tz);

        Assert.Equal(7, june.Circulating + june.Drafts + june.Deferred);
        Assert.Equal(5, june.Circulating); // 2 طالبة + منفذ عليها + إيداع + مناب جارٍ
        Assert.Equal(1, june.TradingAgainstCount);
        Assert.Equal(500m, AmountOf(june.TradingAgainstAmounts, "ليرة سورية"));
        Assert.Equal(1, june.DepositTradingCount);
        Assert.Equal(600m, AmountOf(june.DepositTradingAmounts, "ليرة سورية"));
        Assert.Equal(100m, AmountOf(june.TotalAmounts, "دولار أمريكي"));
        Assert.Equal(1700m, AmountOf(june.TotalAmounts, "ليرة سورية"));
        Assert.Equal(300m, AmountOf(june.TotalAmounts, "يورو"));
        Assert.Equal(2, june.CirculatingSplit.BankingCount);
        Assert.Equal(100m, AmountOf(june.CirculatingSplit.BankingAmounts, "دولار أمريكي"));
        Assert.Equal(1, june.CirculatingSplit.OrdinaryCount);
        Assert.Equal(1, june.DraftsSplit.BankingCount);
        Assert.Equal(1, june.DeferredSplit.OrdinaryCount);
    }

    [Fact]
    public void RegisteredFiles_FiveSides_AmountsAndExclusions()
    {
        var applicant = Doc(id: 1, regDate: new DateTime(2026, 6, 1));
        applicant.AmountNumeric = 100;
        applicant.Currency = "ليرة سورية";
        var restoration = Doc(id: 2, side: GeneralEntitySideCatalog.Restoration,
            regDate: new DateTime(2026, 6, 2));
        restoration.AmountNumeric = 70;
        var intervener = Doc(id: 3, side: GeneralEntitySideCatalog.Intervener,
            regDate: null, createdAt: new DateTime(2026, 6, 3, 9, 0, 0, DateTimeKind.Utc));
        intervener.InterventionDate = new DateTime(2026, 6, 3, 9, 0, 0, DateTimeKind.Utc);
        intervener.AmountNumeric = 80;
        var executed = Doc(id: 4, side: GeneralEntitySideCatalog.Executed,
            regDate: new DateTime(2026, 6, 4), executedStatus: ExecutedStatusCatalog.None);
        executed.ExecutedRequiredAmount = 200;
        var deposit = Doc(id: 5, side: GeneralEntitySideCatalog.Deposit,
            regDate: new DateTime(2026, 6, 5), executedStatus: ExecutedStatusCatalog.None);
        deposit.ExecutedRequiredAmount = 300;
        var draft = Doc(id: 6, isDraft: true, regDate: new DateTime(2026, 6, 6));
        var delegated = Doc(id: 7, regDate: new DateTime(2026, 6, 7), sourceDelegationId: 9);
        var struck = Doc(id: 8, regDate: new DateTime(2026, 6, 8),
            execStatus: ExecutionStatusCatalog.StateStruckOff);

        var bundles = new[]
        {
            new HistoricalDocumentBundle(applicant, new[] { Row(1, new DateOnly(2026, 6, 1), "Circulating", details: "{\"amount\":\"100\",\"amountCurrency\":\"ليرة سورية\"}") }),
            new HistoricalDocumentBundle(restoration, new[] { Row(2, new DateOnly(2026, 6, 2), "Circulating", side: GeneralEntitySideCatalog.Restoration) }),
            new HistoricalDocumentBundle(intervener, new[] { Row(3, new DateOnly(2026, 6, 3), "Circulating", side: GeneralEntitySideCatalog.Intervener) }),
            new HistoricalDocumentBundle(executed, new[] { Row(4, new DateOnly(2026, 6, 4), "Circulating", side: GeneralEntitySideCatalog.Executed, executedStatus: ExecutedStatusCatalog.None) }),
            new HistoricalDocumentBundle(deposit, new[] { Row(5, new DateOnly(2026, 6, 5), "Circulating", side: GeneralEntitySideCatalog.Deposit, executedStatus: ExecutedStatusCatalog.None) }),
            new HistoricalDocumentBundle(draft, new[] { Row(6, new DateOnly(2026, 6, 6), "Draft") }),
            new HistoricalDocumentBundle(delegated, new[] { Row(7, new DateOnly(2026, 6, 7), "Circulating", sourceDelegationId: 9) }),
            new HistoricalDocumentBundle(struck, new[]
            {
                Row(8, new DateOnly(2026, 6, 8), "Circulating"),
                Row(8, new DateOnly(2026, 7, 1), "StruckOff", fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.StateStruckOff),
            }),
        };

        var june = EndOfPeriodStatsEngine.ComputeManager(
            bundles, StatsPeriod.Monthly, Month(2026, 6).Start, Month(2026, 6).End, Tz);

        Assert.Equal(6, june.RegisteredFiles); // بما فيها المشطوب (حدث قيد مشمول)
        Assert.Equal(750m, AmountOf(june.RegisteredAmounts, "ليرة سورية"));
        Assert.Equal(2, june.RegisteredSplit!.Applicant.Count); // طالبة تنفيذ + المشطوب
        Assert.Equal(1, june.RegisteredSplit.Restoration.Count);
        Assert.Equal(1, june.RegisteredSplit.Intervener.Count);
        Assert.Equal(1, june.RegisteredSplit.Executed.Count);
        Assert.Equal(1, june.RegisteredSplit.Deposit.Count);
        Assert.Equal(200m, AmountOf(june.RegisteredSplit.Executed.Amounts, "ليرة سورية"));
        Assert.Equal(300m, AmountOf(june.RegisteredSplit.Deposit.Amounts, "ليرة سورية"));
    }

    [Fact]
    public void CirculatingSideSplit_FiveSides_CountsAndAmounts_ExcludeDelegatedAmounts()
    {
        var applicant = Doc(id: 1, regDate: new DateTime(2026, 6, 1));
        applicant.AmountNumeric = 100;
        applicant.Currency = "ليرة سورية";
        var restoration = Doc(id: 2, side: GeneralEntitySideCatalog.Restoration,
            regDate: new DateTime(2026, 6, 2));
        restoration.AmountNumeric = 70;
        var intervener = Doc(id: 3, side: GeneralEntitySideCatalog.Intervener,
            regDate: null, createdAt: new DateTime(2026, 6, 3, 9, 0, 0, DateTimeKind.Utc));
        intervener.InterventionDate = new DateTime(2026, 6, 3, 9, 0, 0, DateTimeKind.Utc);
        intervener.AmountNumeric = 80;
        var executed = Doc(id: 4, side: GeneralEntitySideCatalog.Executed,
            regDate: new DateTime(2026, 6, 4), executedStatus: ExecutedStatusCatalog.None);
        executed.ExecutedRequiredAmount = 200;
        executed.ExecutedRequiredCurrency = "ليرة سورية";
        var deposit = Doc(id: 5, side: GeneralEntitySideCatalog.Deposit,
            regDate: new DateTime(2026, 6, 5), executedStatus: ExecutedStatusCatalog.None);
        deposit.ExecutedRequiredAmount = 300;
        deposit.ExecutedRequiredCurrency = "ليرة سورية";
        var delegated = Doc(id: 6, regDate: new DateTime(2026, 6, 6), sourceDelegationId: 9);
        delegated.AmountNumeric = 999;
        var draft = Doc(id: 7, isDraft: true, regDate: new DateTime(2026, 6, 7));

        var bundles = new[]
        {
            new HistoricalDocumentBundle(applicant, new[] { Row(1, new DateOnly(2026, 6, 1), "Circulating") }),
            new HistoricalDocumentBundle(restoration, new[] { Row(2, new DateOnly(2026, 6, 2), "Circulating", side: GeneralEntitySideCatalog.Restoration) }),
            new HistoricalDocumentBundle(intervener, new[] { Row(3, new DateOnly(2026, 6, 3), "Circulating", side: GeneralEntitySideCatalog.Intervener) }),
            new HistoricalDocumentBundle(executed, new[] { Row(4, new DateOnly(2026, 6, 4), "Circulating", side: GeneralEntitySideCatalog.Executed, executedStatus: ExecutedStatusCatalog.None) }),
            new HistoricalDocumentBundle(deposit, new[] { Row(5, new DateOnly(2026, 6, 5), "Circulating", side: GeneralEntitySideCatalog.Deposit, executedStatus: ExecutedStatusCatalog.None) }),
            new HistoricalDocumentBundle(delegated, new[] { Row(6, new DateOnly(2026, 6, 6), "Circulating", sourceDelegationId: 9) }),
            new HistoricalDocumentBundle(draft, new[] { Row(7, new DateOnly(2026, 6, 7), "Draft") }),
        };

        var june = EndOfPeriodStatsEngine.ComputeManager(
            bundles, StatsPeriod.Monthly, Month(2026, 6).Start, Month(2026, 6).End, Tz);

        Assert.Equal(6, june.Circulating);
        var sides = june.CirculatingSideSplit!;
        Assert.Equal(2, sides.Applicant.Count); // طالبة التنفيذ + المناب الجاري (بلا مبالغ)
        Assert.Equal(1, sides.Restoration.Count);
        Assert.Equal(1, sides.Intervener.Count);
        Assert.Equal(1, sides.Executed.Count);
        Assert.Equal(1, sides.Deposit.Count);
        Assert.Equal(
            june.Circulating,
            sides.Applicant.Count + sides.Restoration.Count + sides.Intervener.Count
                + sides.Executed.Count + sides.Deposit.Count);
        Assert.Equal(100m, AmountOf(sides.Applicant.Amounts, "ليرة سورية"));
        Assert.Equal(70m, AmountOf(sides.Restoration.Amounts, "ليرة سورية"));
        Assert.Equal(80m, AmountOf(sides.Intervener.Amounts, "ليرة سورية"));
        Assert.Equal(200m, AmountOf(sides.Executed.Amounts, "ليرة سورية"));
        Assert.Equal(300m, AmountOf(sides.Deposit.Amounts, "ليرة سورية"));
        Assert.Equal(750m, AmountOf(june.TotalAmounts, "ليرة سورية"));
    }

    [Fact]
    public void AllFilesInPeriod_IsCohort_DifferentFromInventoryFiles()
    {
        var oldDoc = Doc(id: 1, regDate: new DateTime(2026, 5, 1));
        var newDoc = Doc(id: 2, regDate: new DateTime(2026, 6, 2));
        var bundles = new[]
        {
            new HistoricalDocumentBundle(oldDoc, new[] { Row(1, new DateOnly(2026, 5, 1), "Circulating") }),
            new HistoricalDocumentBundle(newDoc, new[] { Row(2, new DateOnly(2026, 6, 2), "Circulating") }),
        };

        var june = EndOfPeriodStatsEngine.ComputeManager(
            bundles, StatsPeriod.Monthly, Month(2026, 6).Start, Month(2026, 6).End, Tz);

        Assert.Equal(1, june.AllFilesInPeriod);
        Assert.Equal(2, june.InventoryFiles);
        Assert.Equal(1, june.RegisteredFiles);
    }

    [Fact]
    public void OldPeriodBeforeActivation_IsApproximate()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1));
        var bundle = Bundle(doc, Row(1, new DateOnly(2026, 6, 1), "Circulating"));

        var june = EndOfPeriodStatsEngine.ComputeManager(
            new[] { bundle }, StatsPeriod.Monthly, Month(2026, 6).Start, Month(2026, 6).End, Tz,
            activationDate: new DateOnly(2026, 8, 1));

        Assert.True(june.ApproximatePeriod);
        Assert.Equal(0, june.ApproximateStateCount);
    }

    [Fact]
    public void TrendMetrics_RegisteredExecutedCirculating()
    {
        var doc = Doc(id: 1, regDate: new DateTime(2026, 1, 10),
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 1, 10), "Circulating"),
            Row(1, new DateOnly(2026, 2, 15), "Executed",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement),
            Row(1, new DateOnly(2026, 3, 5), "Circulating",
                fromBucket: "Executed", fromExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                execStatus: ExecutionStatusCatalog.None));
        var doc2 = Doc(id: 2, regDate: new DateTime(2026, 2, 20));
        var bundle2 = Bundle(doc2, Row(2, new DateOnly(2026, 2, 20), "Circulating"));

        var registered = EndOfPeriodStatsEngine.ComputeTrend(
            new[] { bundle, bundle2 }, StatsTrendMetric.Registered, 2026, Tz);
        Assert.Equal(1, registered.Single(p => p.Month == 1).Count);
        Assert.Equal(1, registered.Single(p => p.Month == 2).Count);
        Assert.Equal(0, registered.Single(p => p.Month == 3).Count);

        var executed = EndOfPeriodStatsEngine.ComputeTrend(
            new[] { bundle, bundle2 }, StatsTrendMetric.Executed, 2026, Tz);
        Assert.Equal(1, executed.Single(p => p.Month == 2).Count);
        Assert.Equal(0, executed.Single(p => p.Month == 1).Count);

        var circulating = EndOfPeriodStatsEngine.ComputeTrend(
            new[] { bundle, bundle2 }, StatsTrendMetric.Circulating, 2026, Tz);
        Assert.Equal(1, circulating.Single(p => p.Month == 1).Count);
        Assert.Equal(1, circulating.Single(p => p.Month == 2).Count); // doc2 فقط (doc1 منفذ)
        Assert.Equal(2, circulating.Single(p => p.Month == 3).Count);
    }

    [Fact]
    public void TrendRegistered_ExcludesDraftsAndDelegatedDocuments()
    {
        var registered = Doc(id: 1, regDate: new DateTime(2026, 1, 10));
        var draft = Doc(id: 2, isDraft: true, regDate: new DateTime(2026, 1, 11), execStatus: "");
        var delegated = Doc(id: 3, regDate: new DateTime(2026, 1, 12), sourceDelegationId: 9);

        var points = EndOfPeriodStatsEngine.ComputeTrend(
            new[]
            {
                new HistoricalDocumentBundle(registered, new[] { Row(1, new DateOnly(2026, 1, 10), "Circulating") }),
                new HistoricalDocumentBundle(draft, new[] { Row(2, new DateOnly(2026, 1, 11), "Draft") }),
                new HistoricalDocumentBundle(delegated, new[] { Row(3, new DateOnly(2026, 1, 12), "Circulating", sourceDelegationId: 9) }),
            },
            StatsTrendMetric.Registered, 2026, Tz);

        Assert.Equal(1, points.Single(p => p.Month == 1).Count);
    }

    [Fact]
    public void AvailablePeriods_ReturnsFullRangeWithZeroForEmptyAndEventOnlyMonths()
    {
        var doc = Doc(regDate: new DateTime(2026, 6, 1));
        var bundle = Bundle(doc,
            Row(1, new DateOnly(2026, 6, 1), "Circulating"),
            Row(1, new DateOnly(2026, 7, 15), "Executed",
                fromBucket: "Circulating", execStatus: ExecutionStatusCatalog.ExecutedBySettlement));

        var periods = EndOfPeriodStatsEngine.ComputeAvailablePeriods(
            new[] { bundle }, Tz, new DateOnly(2026, 9, 10));

        Assert.Equal(
            new[] { (2026, 6), (2026, 7), (2026, 8), (2026, 9) },
            periods.Select(p => (p.Year, p.Month)).ToArray());
        Assert.Equal(1, periods.Single(p => p.Month == 6).Count);
        Assert.Equal(0, periods.Single(p => p.Month == 7).Count); // فيه حدث بلا قيد
        Assert.Equal(0, periods.Single(p => p.Month == 8).Count);
        Assert.Equal(0, periods.Single(p => p.Month == 9).Count);
    }

    [Fact]
    public void Appeals_NewPeriodSemantics()
    {
        var created = new DateTime(2026, 6, 10, 9, 0, 0, DateTimeKind.Utc);
        var appeals = new[]
        {
            new DocumentAppeal { Status = AppealStatusCatalog.Pending, CreatedAt = created },
            new DocumentAppeal
            {
                Status = AppealStatusCatalog.Decided, Outcome = AppealOutcomeCatalog.InFavor,
                CreatedAt = created, DecisionDate = new DateTime(2026, 7, 5),
            },
            new DocumentAppeal
            {
                Status = AppealStatusCatalog.Decided, Outcome = AppealOutcomeCatalog.Against,
                CreatedAt = created, DecisionDate = new DateTime(2026, 8, 5), // بعد نهاية تموز
            },
            new DocumentAppeal
            {
                Status = AppealStatusCatalog.StruckOff,
                CreatedAt = created, StruckOffDate = new DateTime(2026, 7, 20),
            },
        };

        var july = EndOfPeriodStatsEngine.ComputeAppeals(
            appeals, Month(2026, 7).Start, Month(2026, 7).End, Tz);

        Assert.Equal(2, july.PendingCount); // المعلّق + المحسوم في آب لم يُحسم بعد بنهاية تموز
        Assert.Equal(1, july.DecidedInFavor);
        Assert.Equal(0, july.DecidedAgainst);
        Assert.Equal(1, july.StruckOffCount);
    }
}
