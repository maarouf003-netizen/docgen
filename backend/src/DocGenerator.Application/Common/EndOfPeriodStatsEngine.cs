using System.Globalization;
using System.Text.Json;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// حزمة بيانات ملف واحد لمحرك إحصاءات نهاية الفترة (خطة §1–§3): المستند + سجل حالته
/// غير المصحَّح + مجموع بدل المبيع لإناباته المنفذة (لإضافة «منفذ جبريا» كما اليوم).
/// </summary>
public sealed record HistoricalDocumentBundle(
    Document Document,
    IReadOnlyList<DocumentStatusHistory> History,
    decimal DelegationSalesAmount = 0m);

/// <summary>
/// محرك الإحصاءات التاريخية النقي (لا يتصل بقاعدة البيانات):
/// <list type="bullet">
/// <item>إحصائية نهاية الفترة: آخر صف غير مصحَّح ≤ نهاية الفترة، وإلا الحالة الابتدائية
/// (متداول/مسودة) بوسم تقديري — لا الحالة الحالية (خطة §3.4).</item>
/// <item>حركة الفترة: انتقالات السجل ذات التاريخ الفعّال داخل الفترة (خطة §2.2).</item>
/// <item>المبالغ: من لقطة <c>Details</c> للصف، وإلا القيم الحالية بوسم تقديري (خطة §2.8).</item>
/// </list>
/// </summary>
public static class EndOfPeriodStatsEngine
{
    private static readonly string[] KnownCurrencies = { "ليرة سورية", "دولار أمريكي", "يورو" };
    private const string OtherCurrencyBucket = "أخرى";

    public static ManagerStatsDto ComputeManager(
        IReadOnlyList<HistoricalDocumentBundle> bundles,
        StatsPeriod period,
        DateTime windowStart,
        DateTime windowEndExclusive,
        TimeZoneInfo timeZone,
        DateOnly? activationDate = null,
        AppealsStatsDto? appeals = null)
    {
        var startDate = DateOnly.FromDateTime(windowStart);
        var endDate = DateOnly.FromDateTime(windowEndExclusive.AddDays(-1));

        var circulating = 0;
        var drafts = 0;
        var deferred = 0;
        var referredCount = 0;
        var settledCount = 0;
        var forcibleCount = 0;
        var tradingAgainstCount = 0;
        var depositTradingCount = 0;
        var executedAgainstCount = 0;
        var depositExecutedCount = 0;
        var delegationExecutedCount = 0;
        var registeredFiles = 0;
        var allFilesInPeriod = 0;
        var inventoryFiles = 0;
        var approximateStateCount = 0;
        var unknownStatusCount = 0;
        var periodFallbackCount = 0;
        var periodReceiptCount = 0;

        var circulatingBanking = 0;
        var circulatingOrdinary = 0;
        var draftsBanking = 0;
        var draftsOrdinary = 0;
        var deferredBanking = 0;
        var deferredOrdinary = 0;
        var referredBanking = 0;
        var referredOrdinary = 0;

        var circulatingBankingBuckets = new Dictionary<string, decimal>();
        var circulatingOrdinaryBuckets = new Dictionary<string, decimal>();
        var circSideApplicantAmounts = new Dictionary<string, decimal>();
        var circSideRestorationAmounts = new Dictionary<string, decimal>();
        var circSideIntervenerAmounts = new Dictionary<string, decimal>();
        var circSideExecutedAmounts = new Dictionary<string, decimal>();
        var circSideDepositAmounts = new Dictionary<string, decimal>();
        var circSideApplicantCount = 0;
        var circSideRestorationCount = 0;
        var circSideIntervenerCount = 0;
        var circSideExecutedCount = 0;
        var circSideDepositCount = 0;
        var draftsBankingBuckets = new Dictionary<string, decimal>();
        var draftsOrdinaryBuckets = new Dictionary<string, decimal>();
        var deferredBankingBuckets = new Dictionary<string, decimal>();
        var deferredOrdinaryBuckets = new Dictionary<string, decimal>();
        var referredBankingBuckets = new Dictionary<string, decimal>();
        var referredOrdinaryBuckets = new Dictionary<string, decimal>();
        var totalBuckets = new Dictionary<string, decimal>();
        var tradingAgainstBuckets = new Dictionary<string, decimal>();
        var depositTradingBuckets = new Dictionary<string, decimal>();
        var executedAgainstBuckets = new Dictionary<string, decimal>();
        var depositExecutedBuckets = new Dictionary<string, decimal>();
        var settledCollectedBuckets = new Dictionary<string, decimal>();
        var forcibleCollectedBuckets = new Dictionary<string, decimal>();

        var registeredTotalBuckets = new Dictionary<string, decimal>();
        var registeredApplicantAmounts = new Dictionary<string, decimal>();
        var registeredRestorationAmounts = new Dictionary<string, decimal>();
        var registeredIntervenerAmounts = new Dictionary<string, decimal>();
        var registeredExecutedAmounts = new Dictionary<string, decimal>();
        var registeredDepositAmounts = new Dictionary<string, decimal>();
        var registeredApplicantCount = 0;
        var registeredRestorationCount = 0;
        var registeredIntervenerCount = 0;
        var registeredExecutedCount = 0;
        var registeredDepositCount = 0;

        // إحصاء «حجوز احتياطية» المستقل: المسجلة خلال الفترة (نوعان ومبالغ) + الحالة عند نهاية الفترة.
        var precautionaryRegistered = 0;
        var precautionaryBankingCount = 0;
        var precautionaryOrdinaryCount = 0;
        var precautionaryBankingBuckets = new Dictionary<string, decimal>();
        var precautionaryOrdinaryBuckets = new Dictionary<string, decimal>();
        var precautionaryDraftCount = 0;
        var precautionaryCirculatingCount = 0;
        var precautionaryExecutedCount = 0;

        foreach (var bundle in bundles)
        {
            var document = bundle.Document;
            if (document.IsDeleted)
                continue;
            var rows = bundle.History
                .Where(h => h.SupersedesId == null)
                .OrderBy(h => h.EffectiveDate)
                .ThenBy(h => h.RecordedAt)
                .ThenBy(h => h.Id)
                .ToList();
            var entryDate = ResolveEntryDate(document, timeZone);
            if (entryDate > endDate)
                continue;

            var endRow = FindLastRow(rows, endDate);
            var endBucket = ResolveEndBucket(endRow, document);
            var endSelector = ReadContractTypeSelector(document, endRow);
            if (ContractTypeCatalog.IsPrecautionary(endSelector)
                && entryDate <= endDate)
            {
                switch (ResolvePrecautionaryEndBucket(endRow, document, endBucket))
                {
                    case DocumentStatsBucket.Draft:
                        precautionaryDraftCount++;
                        break;
                    case DocumentStatsBucket.Circulating:
                        precautionaryCirculatingCount++;
                        break;
                    case DocumentStatsBucket.Executed:
                        precautionaryExecutedCount++;
                        break;
                }
            }
            var endApproximate = endRow is null
                || !string.Equals(
                    endRow.Confidence, DocumentStatusHistoryConfidenceCatalog.Exact, StringComparison.Ordinal);
            var endSide = ResolveSide(endRow?.Side, document);
            var endDelegationId = endRow?.SourceDelegationId ?? document.SourceDelegationId;
            var endExecStatus = endRow?.ToExecStatus;
            var delegatedInheritedDeferred = endDelegationId is not null
                && endExecStatus == ExecutionStatusCatalog.Deferred;
            var countsMain = endBucket is DocumentStatsBucket.Circulating
                or DocumentStatsBucket.Draft
                or DocumentStatsBucket.Deferred
                && !delegatedInheritedDeferred;

            if (endApproximate)
                approximateStateCount++;
            if (endBucket == DocumentStatsBucket.Unknown)
                unknownStatusCount++;
            if (endBucket != DocumentStatsBucket.StruckOff)
                inventoryFiles++;

            if (entryDate >= startDate && entryDate < endDate.AddDays(1))
            {
                if (endBucket != DocumentStatsBucket.StruckOff)
                    allFilesInPeriod++;
                if (HasEntryFallback(document, endSide, timeZone, out var receiptMissing))
                {
                    if (receiptMissing)
                        periodReceiptCount++;
                    else
                        periodFallbackCount++;
                }
            }

            // إحصائية نهاية الفترة (bucket + amounts).
            if (countsMain)
            {
                switch (endBucket)
                {
                    case DocumentStatsBucket.Circulating:
                        circulating++;
                        if (GeneralEntitySideCatalog.IsExecutedLike(endSide))
                        {
                            var triple = ResolveEndTriple(document, endRow, endSide, AmountSource.ExecutedRequired);
                            if (endSide == GeneralEntitySideCatalog.Executed)
                            {
                                tradingAgainstCount++;
                                AddTripleToBuckets(tradingAgainstBuckets, triple);
                                AddTripleToBuckets(totalBuckets, triple);
                                circSideExecutedCount++;
                                AddTripleToBuckets(circSideExecutedAmounts, triple);
                            }
                            else
                            {
                                depositTradingCount++;
                                AddTripleToBuckets(depositTradingBuckets, triple);
                                AddTripleToBuckets(totalBuckets, triple);
                                circSideDepositCount++;
                                AddTripleToBuckets(circSideDepositAmounts, triple);
                            }
                        }
                        else
                        {
                            var delegated = endDelegationId is not null;
                            AccumulateContract(document, endRow, endSide,
                                delegated,
                                ref circulatingBanking, ref circulatingOrdinary,
                                circulatingBankingBuckets, circulatingOrdinaryBuckets, totalBuckets);
                            Dictionary<string, decimal> sideAmounts;
                            switch (endSide)
                            {
                                case GeneralEntitySideCatalog.Restoration:
                                    circSideRestorationCount++;
                                    sideAmounts = circSideRestorationAmounts;
                                    break;
                                case GeneralEntitySideCatalog.Intervener:
                                    circSideIntervenerCount++;
                                    sideAmounts = circSideIntervenerAmounts;
                                    break;
                                default:
                                    circSideApplicantCount++;
                                    sideAmounts = circSideApplicantAmounts;
                                    break;
                            }
                            if (!delegated)
                            {
                                AddTripleToBuckets(sideAmounts,
                                    ResolveEndTriple(document, endRow, endSide, AmountSource.DebtForContract));
                            }
                        }
                        break;
                    case DocumentStatsBucket.Draft:
                        drafts++;
                        AccumulateContract(document, endRow, endSide,
                            endDelegationId is not null,
                            ref draftsBanking, ref draftsOrdinary,
                            draftsBankingBuckets, draftsOrdinaryBuckets, totalBuckets);
                        break;
                    case DocumentStatsBucket.Deferred:
                        deferred++;
                        AccumulateContract(document, endRow, endSide,
                            endDelegationId is not null,
                            ref deferredBanking, ref deferredOrdinary,
                            deferredBankingBuckets, deferredOrdinaryBuckets, totalBuckets);
                        break;
                }
            }

            // حركة الفترة: انتقالات السجل ذات التاريخ الفعّال داخل النافذة.
            foreach (var row in rows.Where(r =>
                r.EffectiveDate >= startDate && r.EffectiveDate < endDate.AddDays(1)))
            {
                var rowSide = ResolveSide(row.Side, document);
                var rowDelegationId = row.SourceDelegationId ?? document.SourceDelegationId;
                if (rowDelegationId is not null)
                {
                    if (row.ToExecStatus == ExecutionStatusCatalog.DelegationExecuted
                        && row.FromExecStatus != ExecutionStatusCatalog.DelegationExecuted)
                    {
                        delegationExecutedCount++;
                    }
                    continue;
                }

                var toBucket = ParseBucket(row.ToBucket);
                var fromBucket = ParseBucket(row.FromBucket);
                if (toBucket == DocumentStatsBucket.Executed
                    && fromBucket != DocumentStatsBucket.Executed)
                {
                    if (rowSide == GeneralEntitySideCatalog.Executed)
                    {
                        executedAgainstCount++;
                        AddTripleToBuckets(executedAgainstBuckets,
                            ResolveAmountTriple(document, row, rowSide, AmountSource.ExecutedPaid));
                    }
                    else if (rowSide == GeneralEntitySideCatalog.Deposit)
                    {
                        depositExecutedCount++;
                        AddTripleToBuckets(depositExecutedBuckets,
                            ResolveAmountTriple(document, row, rowSide, AmountSource.ExecutedPaid));
                    }
                    else if (row.ToExecStatus == ExecutionStatusCatalog.ExecutedBySettlement)
                    {
                        settledCount++;
                        AddTripleToBuckets(settledCollectedBuckets,
                            ResolveAmountTriple(document, row, rowSide, AmountSource.Collected));
                    }
                    else if (row.ToExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                        && row.ToExecSubStatus != ExecutionStatusCatalog.SubPartiallyExecuted)
                    {
                        forcibleCount++;
                        AddTripleToBuckets(forcibleCollectedBuckets,
                            ResolveAmountTriple(document, row, rowSide, AmountSource.Collected));
                        AddAmount(forcibleCollectedBuckets, "ليرة سورية", bundle.DelegationSalesAmount);
                    }
                }

                if (toBucket == DocumentStatsBucket.ReferredToStart
                    && fromBucket != DocumentStatsBucket.ReferredToStart)
                {
                    referredCount++;
                    if (GeneralEntitySideCatalog.IsApplicantLike(rowSide))
                    {
                        var selector = ReadContractTypeSelector(document, row);
                        // الاحتياطي يُستبعد من التفصيل الثنائي لبطاقة «محال» (كالمسار الحي
                        // `AggregateManagerStats.AccumulateContract`) فلا يظهر في مصرفي/عادي.
                        if (!ContractTypeCatalog.IsPrecautionary(selector))
                        {
                            var banking = ContractTypeCatalog.IsBanking(selector);
                            if (banking) referredBanking++; else referredOrdinary++;
                            var triple = ResolveAmountTriple(document, row, rowSide, AmountSource.DebtForContract);
                            AddTripleToBuckets(banking ? referredBankingBuckets : referredOrdinaryBuckets, triple);
                        }
                    }
                }
            }

            // الملفات المسجلة (حدث قيد داخل الفترة): غير المناب وغير المسودة، والمشطوب مشمول.
            if (entryDate >= startDate && entryDate < endDate.AddDays(1)
                && document.SourceDelegationId is null
                && !document.IsDraft)
            {
                registeredFiles++;
                var entryRow = rows.FirstOrDefault(r => r.EffectiveDate >= entryDate) ?? rows.FirstOrDefault();
                var side = ResolveSide(entryRow?.Side, document);
                Dictionary<string, decimal> sideBuckets;
                switch (side)
                {
                    case GeneralEntitySideCatalog.Restoration:
                        registeredRestorationCount++;
                        sideBuckets = registeredRestorationAmounts;
                        break;
                    case GeneralEntitySideCatalog.Intervener:
                        registeredIntervenerCount++;
                        sideBuckets = registeredIntervenerAmounts;
                        break;
                    case GeneralEntitySideCatalog.Executed:
                        registeredExecutedCount++;
                        sideBuckets = registeredExecutedAmounts;
                        break;
                    case GeneralEntitySideCatalog.Deposit:
                        registeredDepositCount++;
                        sideBuckets = registeredDepositAmounts;
                        break;
                    default:
                        registeredApplicantCount++;
                        sideBuckets = registeredApplicantAmounts;
                        break;
                }

                var source = GeneralEntitySideCatalog.IsExecutedLike(side)
                    ? AmountSource.ExecutedRequired
                    : AmountSource.DebtForContract;
                var registeredTriple = ResolveAmountTriple(document, entryRow, side, source);
                AddTripleToBuckets(sideBuckets, registeredTriple);
                AddTripleToBuckets(registeredTotalBuckets, registeredTriple);
                if (ContractTypeCatalog.IsPrecautionary(ReadContractTypeSelector(document, entryRow)))
                {
                    precautionaryRegistered++;
                    var precautionaryKind = PrecautionaryTypeCatalog.Normalize(
                        ReadPrecautionaryType(document, entryRow));
                    if (precautionaryKind == PrecautionaryTypeCatalog.Banking)
                    {
                        precautionaryBankingCount++;
                        AddTripleToBuckets(precautionaryBankingBuckets, registeredTriple);
                    }
                    else
                    {
                        // القيم الغائبة/القديمة تُعامل «عادي» (قرار التصنيف).
                        precautionaryOrdinaryCount++;
                        AddTripleToBuckets(precautionaryOrdinaryBuckets, registeredTriple);
                    }
                }
            }
        }

        var approxPeriod = approximateStateCount > 0
            || (activationDate.HasValue && startDate < activationDate.Value);

        return new ManagerStatsDto(
            TotalFiles: circulating + drafts + deferred,
            Circulating: circulating,
            Drafts: drafts,
            Deferred: deferred,
            CirculatingSplit: new ManagerContractSplitDto(
                circulatingBanking, circulatingOrdinary,
                ToCurrencyAmounts(circulatingBankingBuckets), ToCurrencyAmounts(circulatingOrdinaryBuckets)),
            DraftsSplit: new ManagerContractSplitDto(
                draftsBanking, draftsOrdinary,
                ToCurrencyAmounts(draftsBankingBuckets), ToCurrencyAmounts(draftsOrdinaryBuckets)),
            DeferredSplit: new ManagerContractSplitDto(
                deferredBanking, deferredOrdinary,
                ToCurrencyAmounts(deferredBankingBuckets), ToCurrencyAmounts(deferredOrdinaryBuckets)),
            TotalAmounts: ToCurrencyAmounts(totalBuckets),
            TradingAgainstAmounts: ToCurrencyAmounts(tradingAgainstBuckets),
            SettledCount: settledCount,
            SettledCollected: BucketPrimary(settledCollectedBuckets),
            SettledCollectedAmounts: ToCurrencyAmounts(settledCollectedBuckets),
            ForcibleCount: forcibleCount,
            ForcibleCollected: BucketPrimary(forcibleCollectedBuckets),
            ForcibleCollectedAmounts: ToCurrencyAmounts(forcibleCollectedBuckets),
            TradingAgainstCount: tradingAgainstCount,
            ExecutedAgainstCount: executedAgainstCount,
            ExecutedAgainstAmount: BucketPrimary(executedAgainstBuckets),
            ExecutedAgainstAmounts: ToCurrencyAmounts(executedAgainstBuckets),
            DepositTradingCount: depositTradingCount,
            DepositExecutedCount: depositExecutedCount,
            DepositExecutedAmount: BucketPrimary(depositExecutedBuckets),
            DepositExecutedAmounts: ToCurrencyAmounts(depositExecutedBuckets),
            PeriodYear: windowStart.Year,
            PeriodQuarter: period == StatsPeriod.Quarterly ? (windowStart.Month - 1) / 3 + 1 : null,
            PeriodMonth: period == StatsPeriod.Monthly ? windowStart.Month : null,
            RegisteredFiles: registeredFiles,
            RegisteredAmounts: ToCurrencyAmounts(registeredTotalBuckets),
            RegisteredSplit: new ManagerRegisteredSplitDto(
                new ManagerRegisteredSideDto(registeredApplicantCount, ToCurrencyAmounts(registeredApplicantAmounts)),
                new ManagerRegisteredSideDto(registeredRestorationCount, ToCurrencyAmounts(registeredRestorationAmounts)),
                new ManagerRegisteredSideDto(registeredIntervenerCount, ToCurrencyAmounts(registeredIntervenerAmounts)),
                new ManagerRegisteredSideDto(registeredExecutedCount, ToCurrencyAmounts(registeredExecutedAmounts)),
                new ManagerRegisteredSideDto(registeredDepositCount, ToCurrencyAmounts(registeredDepositAmounts))),
            DelegationExecutedCount: delegationExecutedCount,
            ExecutedTotal: settledCount + forcibleCount + executedAgainstCount + depositExecutedCount,
            AllFilesInPeriod: allFilesInPeriod,
            InventoryFiles: inventoryFiles,
            ApproximateStateCount: approximateStateCount,
            ApproximatePeriod: approxPeriod,
            UnknownStatusCount: unknownStatusCount,
            Appeals: appeals,
            ReferredToStartCount: referredCount,
            ReferredSplit: new ManagerContractSplitDto(
                referredBanking, referredOrdinary,
                ToCurrencyAmounts(referredBankingBuckets), ToCurrencyAmounts(referredOrdinaryBuckets)),
            PeriodDateFallbackCount: periodFallbackCount,
            PeriodDateFromReceiptCount: periodReceiptCount,
            DepositTradingAmounts: ToCurrencyAmounts(depositTradingBuckets),
            CirculatingSideSplit: new ManagerCirculatingSplitDto(
                new ManagerRegisteredSideDto(circSideApplicantCount, ToCurrencyAmounts(circSideApplicantAmounts)),
                new ManagerRegisteredSideDto(circSideRestorationCount, ToCurrencyAmounts(circSideRestorationAmounts)),
                new ManagerRegisteredSideDto(circSideIntervenerCount, ToCurrencyAmounts(circSideIntervenerAmounts)),
                new ManagerRegisteredSideDto(circSideExecutedCount, ToCurrencyAmounts(circSideExecutedAmounts)),
                new ManagerRegisteredSideDto(circSideDepositCount, ToCurrencyAmounts(circSideDepositAmounts))),
            Precautionary: new ManagerPrecautionaryStatsDto(
                precautionaryRegistered,
                new PrecautionaryTypeStatsDto(precautionaryBankingCount, ToCurrencyAmounts(precautionaryBankingBuckets)),
                new PrecautionaryTypeStatsDto(precautionaryOrdinaryCount, ToCurrencyAmounts(precautionaryOrdinaryBuckets)),
                precautionaryDraftCount,
                precautionaryCirculatingCount,
                precautionaryExecutedCount));
    }

    /// <summary>حالة الملف عند نهاية لحظة معيّنة (كما في إحصائية نهاية الفترة).</summary>
    public static DocumentAsOfState AsOf(
        Document document,
        IReadOnlyList<DocumentStatusHistory> history,
        DateOnly asOfDate,
        TimeZoneInfo timeZone)
    {
        if (document.IsDeleted)
            return new DocumentAsOfState(false, DocumentStatsBucket.Unknown, false, DateOnly.MinValue, false, DocumentStatsBucket.Unknown, false);
        var rows = history
            .Where(h => h.SupersedesId == null)
            .OrderBy(h => h.EffectiveDate)
            .ThenBy(h => h.RecordedAt)
            .ThenBy(h => h.Id)
            .ToList();
        var entryDate = ResolveEntryDate(document, timeZone);
        if (entryDate > asOfDate)
            return new DocumentAsOfState(false, DocumentStatsBucket.Unknown, false, entryDate, false, DocumentStatsBucket.Unknown, false);
        var endRow = FindLastRow(rows, asOfDate);
        var bucket = ResolveEndBucket(endRow, document);
        var approximate = endRow is null
            || !string.Equals(endRow.Confidence, DocumentStatusHistoryConfidenceCatalog.Exact, StringComparison.Ordinal);
        var delegationId = endRow?.SourceDelegationId ?? document.SourceDelegationId;
        var inheritedDeferred = delegationId is not null
            && endRow?.ToExecStatus == ExecutionStatusCatalog.Deferred;
        var countsMain = bucket is DocumentStatsBucket.Circulating
            or DocumentStatsBucket.Draft or DocumentStatsBucket.Deferred
            && !inheritedDeferred;
        return new DocumentAsOfState(
            true, bucket, approximate, entryDate, countsMain, bucket, endRow is null);
    }

    public static DateOnly ResolveEntryDate(Document document, TimeZoneInfo timeZone)
    {
        if (document.SourceDelegationId is not null)
            return LocalDate(document.CreatedAt, timeZone);
        return DocumentStatsEntryDate.Resolve(document, timeZone);
    }

    public static List<MonthPointDto> ComputeTrend(
        IReadOnlyList<HistoricalDocumentBundle> bundles,
        StatsTrendMetric metric,
        int year,
        TimeZoneInfo timeZone)
    {
        var points = Enumerable.Range(1, 12)
            .Select(m => new MonthPointDto(year, m, 0))
            .ToList();
        if (metric == StatsTrendMetric.Registered)
        {
            foreach (var bundle in bundles)
            {
                if (bundle.Document.IsDeleted
                    || bundle.Document.IsDraft
                    || bundle.Document.SourceDelegationId is not null)
                    continue;
                var entry = ResolveEntryDate(bundle.Document, timeZone);
                if (entry.Year == year)
                    points[entry.Month - 1] = points[entry.Month - 1] with { Count = points[entry.Month - 1].Count + 1 };
            }
            return points;
        }

        if (metric == StatsTrendMetric.Executed)
        {
            // رسم «المنفذ» يشمل انتقالات الاحتياطية المنفذة (كما في المسار الاحتياطي
            // `ResolveLegacyExecutionDate`) بينما تبقي بطاقة `ExecutedTotal` الرئيسية مستبعدة
            // وتفصيل الاحتياطية في بطاقتها المستقلة (خطة §6.3).
            foreach (var bundle in bundles)
            {
                if (bundle.Document.IsDeleted || bundle.Document.SourceDelegationId is not null)
                    continue;
                foreach (var row in bundle.History.Where(h => h.SupersedesId == null))
                {
                    if (row.EffectiveDate.Year != year)
                        continue;
                    if (ParseBucket(row.ToBucket) != DocumentStatsBucket.Executed
                        || ParseBucket(row.FromBucket) == DocumentStatsBucket.Executed)
                        continue;
                    var rowDelegation = row.SourceDelegationId ?? bundle.Document.SourceDelegationId;
                    if (rowDelegation is not null)
                        continue;
                    points[row.EffectiveDate.Month - 1] =
                        points[row.EffectiveDate.Month - 1] with { Count = points[row.EffectiveDate.Month - 1].Count + 1 };
                }
            }
            return points;
        }

        // circulating: حالة نهاية كل شهر في السنة.
        for (var month = 1; month <= 12; month++)
        {
            var monthEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            var count = 0;
            foreach (var bundle in bundles)
            {
                var state = AsOf(bundle.Document, bundle.History, monthEnd, timeZone);
                if (state.Present && state.CountsInMainStats && state.Bucket == DocumentStatsBucket.Circulating)
                    count++;
            }
            points[month - 1] = points[month - 1] with { Count = count };
        }
        return points;
    }

    public static List<MonthlyStatDto> ComputeAvailablePeriods(
        IReadOnlyList<HistoricalDocumentBundle> bundles,
        TimeZoneInfo timeZone,
        DateOnly today)
    {
        var entryCounts = new Dictionary<(int Year, int Month), int>();
        var minDate = today;
        var maxDate = new DateOnly(today.Year, today.Month, 1);
        var hasAny = false;

        void Register(DateOnly date)
        {
            if (!hasAny || date < minDate) minDate = date;
            if (!hasAny || date > maxDate) maxDate = date;
            hasAny = true;
        }

        foreach (var bundle in bundles)
        {
            if (bundle.Document.IsDeleted)
                continue;
            var entry = ResolveEntryDate(bundle.Document, timeZone);
            Register(entry);
            var key = (entry.Year, entry.Month);
            entryCounts[key] = entryCounts.TryGetValue(key, out var count) ? count + 1 : 1;
            foreach (var row in bundle.History.Where(h => h.SupersedesId == null))
                Register(row.EffectiveDate);
        }

        if (!hasAny)
            return new List<MonthlyStatDto>();

        if (maxDate < new DateOnly(today.Year, today.Month, 1))
            maxDate = new DateOnly(today.Year, today.Month, 1);

        var result = new List<MonthlyStatDto>();
        var cursor = new DateOnly(minDate.Year, minDate.Month, 1);
        var last = new DateOnly(maxDate.Year, maxDate.Month, 1);
        while (cursor <= last)
        {
            result.Add(new MonthlyStatDto(
                cursor.Year, cursor.Month,
                entryCounts.TryGetValue((cursor.Year, cursor.Month), out var count) ? count : 0));
            cursor = cursor.AddMonths(1);
        }
        return result;
    }

    public static AppealsStatsDto ComputeAppeals(
        IReadOnlyList<DocumentAppeal> appeals,
        DateTime windowStart,
        DateTime windowEndExclusive,
        TimeZoneInfo timeZone)
    {
        var startDate = DateOnly.FromDateTime(windowStart);
        var endDate = DateOnly.FromDateTime(windowEndExclusive.AddDays(-1));

        int pending = 0, inFavor = 0, against = 0, struckOff = 0;
        foreach (var appeal in appeals)
        {
            var created = LocalDate(appeal.CreatedAt, timeZone);
            var decision = ToLocalDate(appeal.DecisionDate, timeZone) ?? created;
            var struck = ToLocalDate(appeal.StruckOffDate, timeZone) ?? decision;
            var decidedByEnd = appeal.Status == AppealStatusCatalog.Decided && decision <= endDate;
            var struckByEnd = appeal.Status == AppealStatusCatalog.StruckOff && struck <= endDate;
            if (created <= endDate && !decidedByEnd && !struckByEnd)
                pending++;

            if (appeal.Status == AppealStatusCatalog.Decided
                && decision >= startDate && decision < endDate.AddDays(1))
            {
                if (appeal.Outcome == AppealOutcomeCatalog.InFavor) inFavor++;
                else if (appeal.Outcome == AppealOutcomeCatalog.Against) against++;
            }
            else if (appeal.Status == AppealStatusCatalog.StruckOff
                && struck >= startDate && struck < endDate.AddDays(1))
            {
                struckOff++;
            }
        }

        return new AppealsStatsDto(pending, inFavor, against, struckOff);
    }

    private static DateOnly? ToLocalDate(DateTime? value, TimeZoneInfo timeZone)
        => value is null ? null : LocalDate(value.Value, timeZone);

    private static DateOnly LocalDate(DateTime value, TimeZoneInfo timeZone)
        => DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(value, timeZone));

    private static DocumentStatusHistory? FindLastRow(
        IReadOnlyList<DocumentStatusHistory> rows, DateOnly asOfDate)
    {
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            if (rows[i].EffectiveDate <= asOfDate)
                return rows[i];
        }
        return null;
    }

    private static DocumentStatsBucket ResolveEndBucket(
        DocumentStatusHistory? endRow, Document document)
    {
        if (endRow is not null && Enum.TryParse<DocumentStatsBucket>(endRow.ToBucket, out var bucket))
            return bucket;
        if (document.ExecStatus == ExecutionStatusCatalog.PrecautionaryExecuted)
            return DocumentStatsBucket.Executed;
        return document.IsDraft ? DocumentStatsBucket.Draft : DocumentStatsBucket.Circulating;
    }

    /// <summary>
    /// سلّة نهاية الفترة للاحتياطي: «منفذ» تعني الحالة المخزَّنة `منفذ` فقط (لا تسوية/جبري)؛
    /// سواها خارج الثلاث المعتمدة يُستبعد.
    /// </summary>
    private static DocumentStatsBucket ResolvePrecautionaryEndBucket(
        DocumentStatusHistory? endRow, Document document, DocumentStatsBucket bucket)
    {
        if (bucket == DocumentStatsBucket.Executed)
        {
            var execStatus = endRow is not null ? endRow.ToExecStatus : document.ExecStatus;
            return execStatus == ExecutionStatusCatalog.PrecautionaryExecuted
                ? DocumentStatsBucket.Executed
                : DocumentStatsBucket.Unknown;
        }
        return bucket is DocumentStatsBucket.Draft or DocumentStatsBucket.Circulating
            ? bucket
            : DocumentStatsBucket.Unknown;
    }

    /// <summary>
    /// نوع السند الفعّال لصف/ملف من لقطة التفاصيل (للقطات الجديدة) مع رجوع للمستند للقطات القديمة.
    /// </summary>
    internal static string? ReadContractTypeSelector(Document document, DocumentStatusHistory? row)
    {
        if (row is not null
            && TryParseDetails(row.Details, out var details)
            && details.TryGetValue("contractTypeSelector", out var raw)
            && !string.IsNullOrWhiteSpace(raw))
            return ContractTypeCatalog.Normalize(raw);
        return ContractTypeCatalog.Normalize(document.ContractTypeSelector);
    }

    /// <summary>
    /// نوع الحجز الاحتياطي من لقطة التفاصيل مع رجوع للمستند (قد يكون null للقديم).
    /// قيد موثّق (خطة §12.2-6): تعديل نوع الحجز لاحقًا لا يُنشئ صف لقطة جديدًا، فالقراءة
    /// التاريخية تعتمد آخر قيمة وقت الحدث/القيد المحفوظة في اللقطة.
    /// </summary>
    internal static string? ReadPrecautionaryType(Document document, DocumentStatusHistory? row)
    {
        if (row is not null
            && TryParseDetails(row.Details, out var details)
            && details.TryGetValue("precautionaryType", out var raw)
            && !string.IsNullOrWhiteSpace(raw))
            return PrecautionaryTypeCatalog.Normalize(raw);
        return PrecautionaryTypeCatalog.Normalize(document.PrecautionaryType);
    }

    private static DocumentStatsBucket? ParseBucket(string? value)
        => value is not null && Enum.TryParse<DocumentStatsBucket>(value, out var bucket)
            ? bucket
            : null;

    private static string ResolveSide(string? side, Document document)
    {
        if (!string.IsNullOrWhiteSpace(side))
            return side.Trim();
        return string.IsNullOrWhiteSpace(document.GeneralEntitySide)
            ? GeneralEntitySideCatalog.Applicant
            : document.GeneralEntitySide.Trim();
    }

    private static bool HasEntryFallback(
        Document document,
        string side,
        TimeZoneInfo timeZone,
        out bool receiptMissing)
    {
        _ = timeZone;
        receiptMissing = GeneralEntitySideCatalog.IsExecutedLike(side) && document.FileReceiptDate is null;
        if (receiptMissing)
            return true;
        if (GeneralEntitySideCatalog.IsIntervener(side))
            return document.InterventionDate is null;
        if (!GeneralEntitySideCatalog.IsExecutedLike(side))
            return document.RegistrationDate?.DateParsed is null;
        return false;
    }

    private enum AmountSource
    {
        DebtForContract,
        ExecutedRequired,
        Collected,
        ExecutedPaid,
    }

    private readonly record struct AmountTriple(
        decimal? First, string? FirstCurrency,
        decimal? Second, string? SecondCurrency,
        decimal? Third, string? ThirdCurrency);

    private static AmountTriple ResolveEndTriple(
        Document document,
        DocumentStatusHistory? row,
        string side,
        AmountSource source)
        => ResolveAmountTriple(document, row, side, source);

    private static AmountTriple ResolveAmountTriple(
        Document document,
        DocumentStatusHistory? row,
        string side,
        AmountSource source)
    {
        var selector = ReadContractTypeSelector(document, row);
        if (row is not null && TryParseDetails(row.Details, out var details))
        {
            var fromSnapshot = source switch
            {
                AmountSource.DebtForContract => SnapshotDebt(details, selector),
                AmountSource.ExecutedRequired => SnapshotTriple(
                    details, "executedRequiredAmount", "executedRequiredAmount2", "executedRequiredAmount3"),
                AmountSource.Collected => SnapshotTriple(details, "collectedAmount", "collectedAmount2", "collectedAmount3"),
                AmountSource.ExecutedPaid => SnapshotTriple(details, "executedPaidAmount", "executedPaidAmount2", "executedPaidAmount3"),
                _ => default,
            };
            if (fromSnapshot is not null)
                return fromSnapshot.Value;
        }

        _ = side;
        return source switch
        {
            AmountSource.DebtForContract => ContractTypeCatalog.IsBanking(selector)
                ? new AmountTriple(
                    document.AmountNumeric, document.Currency,
                    document.Amount2Numeric, document.Currency2,
                    document.Amount3Numeric, document.Currency3)
                : new AmountTriple(
                    document.InclusionAmountNumeric, document.InclusionCurrency,
                    document.InclusionAmount2Numeric, document.InclusionCurrency2,
                    document.InclusionAmount3Numeric, document.InclusionCurrency3),
            AmountSource.ExecutedRequired => new AmountTriple(
                document.ExecutedRequiredAmount, document.ExecutedRequiredCurrency,
                document.ExecutedRequiredAmount2, document.ExecutedRequiredCurrency2,
                document.ExecutedRequiredAmount3, document.ExecutedRequiredCurrency3),
            AmountSource.Collected => new AmountTriple(
                document.CollectedAmount, document.CollectedCurrency,
                document.CollectedAmount2, document.CollectedCurrency2,
                document.CollectedAmount3, document.CollectedCurrency3),
            AmountSource.ExecutedPaid => new AmountTriple(
                document.ExecutedPaidAmount, document.ExecutedPaidCurrency,
                document.ExecutedPaidAmount2, document.ExecutedPaidCurrency2,
                document.ExecutedPaidAmount3, document.ExecutedPaidCurrency3),
            _ => default,
        };
    }

    private static AmountTriple? SnapshotDebt(
        Dictionary<string, string> details, string? selector)
    {
        return ContractTypeCatalog.IsBanking(selector)
            ? SnapshotTriple(details, "amount", "amount2", "amount3")
            : SnapshotTriple(details, "inclusionAmount", "inclusionAmount2", "inclusionAmount3");
    }

    private static AmountTriple? SnapshotTriple(
        Dictionary<string, string> details,
        string firstKey, string secondKey, string thirdKey)
    {
        var hasAny = details.ContainsKey(firstKey) || details.ContainsKey(secondKey)
            || details.ContainsKey(thirdKey)
            || details.ContainsKey($"{firstKey}Currency")
            || details.ContainsKey($"{secondKey}Currency")
            || details.ContainsKey($"{thirdKey}Currency");
        if (!hasAny)
            return null;
        return new AmountTriple(
            SnapshotAmount(details, firstKey), SnapshotCurrency(details, firstKey),
            SnapshotAmount(details, secondKey), SnapshotCurrency(details, secondKey),
            SnapshotAmount(details, thirdKey), SnapshotCurrency(details, thirdKey));
    }

    private static decimal? SnapshotAmount(Dictionary<string, string> details, string key)
    {
        if (!details.TryGetValue(key, out var raw))
            return null;
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static string SnapshotCurrency(Dictionary<string, string> details, string key)
    {
        return details.TryGetValue($"{key}Currency", out var currency)
            && !string.IsNullOrWhiteSpace(currency)
            ? currency.Trim()
            : "ليرة سورية";
    }

    private static bool TryParseDetails(
        string? json, out Dictionary<string, string> details)
    {
        details = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(json))
            return false;
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (parsed is null || parsed.Count == 0)
                return false;
            details = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void AccumulateContract(
        Document document,
        DocumentStatusHistory? row,
        string side,
        bool delegated,
        ref int bankingCount,
        ref int ordinaryCount,
        Dictionary<string, decimal> bankingBuckets,
        Dictionary<string, decimal> ordinaryBuckets,
        Dictionary<string, decimal> totalBuckets)
    {
        _ = side;
        var selector = ReadContractTypeSelector(document, row);
        var banking = ContractTypeCatalog.IsBanking(selector);
        var precautionary = ContractTypeCatalog.IsPrecautionary(selector);
        // الاحتياطي يُستبعد من التفصيل الثنائي (مصرفي/عادي) ويبقى في الإجماليات العامة فقط.
        if (!precautionary)
        {
            if (banking) bankingCount++;
            else ordinaryCount++;
        }

        if (delegated)
            return;

        var triple = ResolveAmountTriple(document, row, side, AmountSource.DebtForContract);
        if (precautionary)
        {
            AddTripleToBuckets(totalBuckets, triple);
            return;
        }
        AddTripleToBuckets(banking ? bankingBuckets : ordinaryBuckets, triple);
        AddTripleToBuckets(totalBuckets, triple);
    }

    private static void AddTripleToBuckets(
        Dictionary<string, decimal> buckets, AmountTriple triple)
    {
        AddAmount(buckets, triple.FirstCurrency, triple.First);
        AddAmount(buckets, triple.SecondCurrency, triple.Second);
        AddAmount(buckets, triple.ThirdCurrency, triple.Third);
    }

    private static void AddAmount(
        Dictionary<string, decimal> buckets, string? currency, decimal? amount)
    {
        if (amount is null || amount.Value == 0)
            return;
        var key = string.IsNullOrWhiteSpace(currency) ? "ليرة سورية" : currency!.Trim();
        if (!KnownCurrencies.Contains(key))
            key = OtherCurrencyBucket;
        buckets[key] = buckets.TryGetValue(key, out var current) ? current + amount.Value : amount.Value;
    }

    private static decimal BucketPrimary(Dictionary<string, decimal> buckets)
        => buckets.TryGetValue("ليرة سورية", out var primary) ? primary : 0m;

    private static List<CurrencyAmountDto> ToCurrencyAmounts(Dictionary<string, decimal> buckets) =>
        KnownCurrencies
            .Where(buckets.ContainsKey)
            .Select(c => new CurrencyAmountDto(c, buckets[c]))
            .Concat(buckets.ContainsKey(OtherCurrencyBucket)
                ? new[] { new CurrencyAmountDto(OtherCurrencyBucket, buckets[OtherCurrencyBucket]) }
                : Array.Empty<CurrencyAmountDto>())
            .ToList();
}

/// <summary>حالة ملف عند نهاية لحظة (as-of) — تُستخدم في الرسم الزمني وجدول المحامين.</summary>
public sealed record DocumentAsOfState(
    bool Present,
    DocumentStatsBucket Bucket,
    bool Approximate,
    DateOnly EntryDate,
    bool CountsInMainStats,
    DocumentStatsBucket EffectiveBucket,
    bool MissingHistory);
