using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public partial class StatisticsRepository
{
    private static ManagerStatsDto AggregateManagerStats(
        List<ManagerStatRow> rows, StatsPeriod period, (DateTime Start, DateTime End) window,
        int? inventoryFilesOverride = null,
        PrecautionaryStatusCounts precautionaryStatusCounts = default)
    {
        var active = 0;
        var drafts = 0;
        var deferred = 0;
        var referredToStart = 0;
        var settledCount = 0;
        var forcibleCount = 0;
        var tradingAgainstCount = 0;
        var executedAgainstCount = 0;
        var depositTradingCount = 0;
        var depositExecutedCount = 0;
        // وسم مصدر الفترة: ملفات النطاق المحسوبة بتاريخ إدخالها (تُجمَع هنا وتُعرض معلنة) —
        // مفصولة السبب: تعذّر تاريخ القيد (`periodFallbackCount`) وغياب إخطار الورود (`periodReceiptCount`).
        var periodFallbackCount = 0;
        var periodReceiptCount = 0;

        var activeBanking = 0;
        var activeOrdinary = 0;
        var draftsBanking = 0;
        var draftsOrdinary = 0;
        var deferredBanking = 0;
        var deferredOrdinary = 0;
        var referredBanking = 0;
        var referredOrdinary = 0;

        var activeBankingBuckets = new Dictionary<string, decimal>();
        var activeOrdinaryBuckets = new Dictionary<string, decimal>();
        var circSideApplicantBuckets = new Dictionary<string, decimal>();
        var circSideRestorationBuckets = new Dictionary<string, decimal>();
        var circSideIntervenerBuckets = new Dictionary<string, decimal>();
        var circSideExecutedBuckets = new Dictionary<string, decimal>();
        var circSideDepositBuckets = new Dictionary<string, decimal>();
        var circSideApplicantCount = 0;
        var circSideRestorationCount = 0;
        var circSideIntervenerCount = 0;
        var circSideExecutedCount = 0;
        var circSideDepositCount = 0;

        void AccumulateApplicantLikeCirculatingSide(ManagerStatRow row)
        {
            var side = string.IsNullOrWhiteSpace(row.GeneralEntitySide)
                ? GeneralEntitySideCatalog.Applicant
                : row.GeneralEntitySide.Trim();
            Dictionary<string, decimal> sideBuckets;
            switch (side)
            {
                case GeneralEntitySideCatalog.Restoration:
                    circSideRestorationCount++;
                    sideBuckets = circSideRestorationBuckets;
                    break;
                case GeneralEntitySideCatalog.Intervener:
                    circSideIntervenerCount++;
                    sideBuckets = circSideIntervenerBuckets;
                    break;
                default:
                    circSideApplicantCount++;
                    sideBuckets = circSideApplicantBuckets;
                    break;
            }
            if (row.SourceDelegationId != null)
                return;
            if (ContractTypeCatalog.IsBanking(row.ContractTypeSelector))
            {
                AddAmount(sideBuckets, row.Currency, row.AmountNumeric);
                AddAmount(sideBuckets, row.Currency2, row.Amount2Numeric);
                AddAmount(sideBuckets, row.Currency3, row.Amount3Numeric);
            }
            else
            {
                AddAmount(sideBuckets, row.InclusionCurrency, row.InclusionAmountNumeric);
                AddAmount(sideBuckets, row.InclusionCurrency2, row.InclusionAmount2Numeric);
                AddAmount(sideBuckets, row.InclusionCurrency3, row.InclusionAmount3Numeric);
            }
        }
        var draftsBankingBuckets = new Dictionary<string, decimal>();
        var draftsOrdinaryBuckets = new Dictionary<string, decimal>();
        var deferredBankingBuckets = new Dictionary<string, decimal>();
        var deferredOrdinaryBuckets = new Dictionary<string, decimal>();
        var referredBankingBuckets = new Dictionary<string, decimal>();
        var referredOrdinaryBuckets = new Dictionary<string, decimal>();
        var totalBuckets = new Dictionary<string, decimal>();
        var tradingAgainstBuckets = new Dictionary<string, decimal>();
        var executedAgainstBuckets = new Dictionary<string, decimal>();
        var depositExecutedBuckets = new Dictionary<string, decimal>();
        var settledCollectedBuckets = new Dictionary<string, decimal>();
        var forcibleCollectedBuckets = new Dictionary<string, decimal>();
        var depositTradingBuckets = new Dictionary<string, decimal>();
        var delegationExecutedCount = 0;
        var unknownStatusCount = 0;
        var allFilesInPeriod = 0;

        var registeredFiles = 0;
        var registeredBuckets = new Dictionary<string, decimal>();
        var registeredApplicantBuckets = new Dictionary<string, decimal>();
        var registeredRestorationBuckets = new Dictionary<string, decimal>();
        var registeredIntervenerBuckets = new Dictionary<string, decimal>();
        var registeredExecutedBuckets = new Dictionary<string, decimal>();
        var registeredDepositBuckets = new Dictionary<string, decimal>();
        var registeredApplicantCount = 0;
        var registeredRestorationCount = 0;
        var registeredIntervenerCount = 0;
        var registeredExecutedCount = 0;
        var registeredDepositCount = 0;
        var precautionaryBankingCount = 0;
        var precautionaryOrdinaryCount = 0;
        var precautionaryBankingBuckets = new Dictionary<string, decimal>();
        var precautionaryOrdinaryBuckets = new Dictionary<string, decimal>();

        foreach (var r in rows)
        {
            var rowBucket = DocumentStatsBucketClassifier.Classify(
                r.IsDraft, r.ExecStatus, r.ExecSubStatus, r.GeneralEntitySide,
                r.ExecutedStatus, r.SourceDelegationId).Bucket;
            if (rowBucket == DocumentStatsBucket.Unknown)
                unknownStatusCount++;
            if (rowBucket != DocumentStatsBucket.StruckOff)
                allFilesInPeriod++;

            // «الملفات المسجلة» (خطة §2.3): حدث قيد داخل الفترة غير المناب وغير المسودة،
            // والمشطوب مشمول؛ الحالة غير المعروفة لا تمنع احتساب حدث القيد (تطابق المحرك).
            if (!r.IsDraft && r.SourceDelegationId == null)
            {
                registeredFiles++;
                var regSide = string.IsNullOrWhiteSpace(r.GeneralEntitySide)
                    ? GeneralEntitySideCatalog.Applicant
                    : r.GeneralEntitySide.Trim();
                Dictionary<string, decimal> sideBuckets;
                switch (regSide)
                {
                    case GeneralEntitySideCatalog.Restoration:
                        registeredRestorationCount++;
                        sideBuckets = registeredRestorationBuckets;
                        break;
                    case GeneralEntitySideCatalog.Intervener:
                        registeredIntervenerCount++;
                        sideBuckets = registeredIntervenerBuckets;
                        break;
                    case GeneralEntitySideCatalog.Executed:
                        registeredExecutedCount++;
                        sideBuckets = registeredExecutedBuckets;
                        break;
                    case GeneralEntitySideCatalog.Deposit:
                        registeredDepositCount++;
                        sideBuckets = registeredDepositBuckets;
                        break;
                    default:
                        registeredApplicantCount++;
                        sideBuckets = registeredApplicantBuckets;
                        break;
                }
                if (GeneralEntitySideCatalog.IsExecutedLike(regSide))
                {
                    AddAmount(sideBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(sideBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(sideBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                    AddAmount(registeredBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(registeredBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(registeredBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                }
                else if (ContractTypeCatalog.IsBanking(r.ContractTypeSelector))
                {
                    AddAmount(sideBuckets, r.Currency, r.AmountNumeric);
                    AddAmount(sideBuckets, r.Currency2, r.Amount2Numeric);
                    AddAmount(sideBuckets, r.Currency3, r.Amount3Numeric);
                    AddAmount(registeredBuckets, r.Currency, r.AmountNumeric);
                    AddAmount(registeredBuckets, r.Currency2, r.Amount2Numeric);
                    AddAmount(registeredBuckets, r.Currency3, r.Amount3Numeric);
                }
                else
                {
                    AddAmount(sideBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                    AddAmount(sideBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                    AddAmount(sideBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
                    AddAmount(registeredBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                    AddAmount(registeredBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                    AddAmount(registeredBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
                }
                if (ContractTypeCatalog.IsPrecautionary(r.ContractTypeSelector))
                {
                    var precautionaryKind = PrecautionaryTypeCatalog.Normalize(r.PrecautionaryType);
                    if (precautionaryKind == PrecautionaryTypeCatalog.Banking)
                    {
                        precautionaryBankingCount++;
                        AddAmount(precautionaryBankingBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                        AddAmount(precautionaryBankingBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                        AddAmount(precautionaryBankingBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
                    }
                    else
                    {
                        // القيم الغائبة/القديمة تُعامل «عادي».
                        precautionaryOrdinaryCount++;
                        AddAmount(precautionaryOrdinaryBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                        AddAmount(precautionaryOrdinaryBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                        AddAmount(precautionaryOrdinaryBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
                    }
                }
            }

            if (rowBucket is DocumentStatsBucket.StruckOff or DocumentStatsBucket.Unknown)
                continue;

            // فصل السبب: غياب الإخطار لجهتي «منفذ عليها/إيداع» لا يُنسب إلى «تعذّر تحليل تاريخ القيد».
            if (r.PeriodDateReceiptMissing)
                periodReceiptCount++;
            else if (r.PeriodDateFromCreatedAt)
                periodFallbackCount++;

            // ملف «الجهة العامة منفذ عليها»: يُحتسب في «متداول للضد» (المتداول فقط)
            // أو «منفذ للضد» (المنفذ فقط)، والمشطوب مستبعد من الاثنتين (فلتُر في SQL).
            if (r.GeneralEntitySide == GeneralEntitySideCatalog.Executed)
            {
                if (r.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
                    continue;

                if (r.ExecutedStatus == ExecutedStatusCatalog.Executed)
                {
                    executedAgainstCount++;
                    AddAmount(executedAgainstBuckets, r.ExecutedPaidCurrency, r.ExecutedPaidAmount);
                    AddAmount(executedAgainstBuckets, r.ExecutedPaidCurrency2, r.ExecutedPaidAmount2);
                    AddAmount(executedAgainstBuckets, r.ExecutedPaidCurrency3, r.ExecutedPaidAmount3);
                }
                else
                {
                    tradingAgainstCount++;
                    circSideExecutedCount++;
                    AddAmount(tradingAgainstBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(tradingAgainstBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(tradingAgainstBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                    AddAmount(circSideExecutedBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(circSideExecutedBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(circSideExecutedBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                }
                continue;
            }

            // ملف «عرض وايداع»: يُحتسب «للصالح» كسطر فرعي داخل بطاقتي متداول/منفذ.
            // المتداول يظهر بعدده فقط، والمنفذ بعدده ومجموع المبالغ المودعة، والمشطوب مستبعد.
            // الملف الذي سبق تنفيذه يبقى محسوبًا «منفذًا» عددًا ومبلغًا حتى بعد عودته إلى
            // المتداول بكتاب السير بالملف (WasDepositExecuted) — فلا يخرج مبلغه من الإحصاء.
            if (r.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
            {
                if (r.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
                    continue;

                if (r.ExecutedStatus == ExecutedStatusCatalog.Executed || r.WasDepositExecuted)
                {
                    depositExecutedCount++;
                    AddAmount(depositExecutedBuckets, r.ExecutedPaidCurrency, r.ExecutedPaidAmount);
                    AddAmount(depositExecutedBuckets, r.ExecutedPaidCurrency2, r.ExecutedPaidAmount2);
                    AddAmount(depositExecutedBuckets, r.ExecutedPaidCurrency3, r.ExecutedPaidAmount3);
                }
                else
                {
                    depositTradingCount++;
                    circSideDepositCount++;
                    AddAmount(depositTradingBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(depositTradingBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(depositTradingBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(totalBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                    AddAmount(circSideDepositBuckets, r.ExecutedRequiredCurrency, r.ExecutedRequiredAmount);
                    AddAmount(circSideDepositBuckets, r.ExecutedRequiredCurrency2, r.ExecutedRequiredAmount2);
                    AddAmount(circSideDepositBuckets, r.ExecutedRequiredCurrency3, r.ExecutedRequiredAmount3);
                }
                continue;
            }

            // «منفذ بالتسوية» (الملف المنيب): يُحتسب عددًا ومبالغ محصّلة. ب6: المنفذ-الإنابة
            // «DelegationExecuted» والمسترد «Recovered» (منابان دائمًا) يُطويان عددًا فقط
            // في settledCount دون مبالغ — مبالغ البيع تُعرض في بطاقة المنيب.
            if (r.ExecStatus == ExecutionStatusCatalog.ExecutedBySettlement && r.SourceDelegationId == null)
            {
                settledCount++;
                AddAmount(settledCollectedBuckets, r.CollectedCurrency, r.CollectedAmount);
                AddAmount(settledCollectedBuckets, r.CollectedCurrency2, r.CollectedAmount2);
                AddAmount(settledCollectedBuckets, r.CollectedCurrency3, r.CollectedAmount3);
            }
            else if (r.SourceDelegationId != null
                && (r.ExecStatus == ExecutionStatusCatalog.DelegationExecuted
                    || r.ExecStatus == ExecutionStatusCatalog.Recovered
                    || r.ExecStatus == ExecutionStatusCatalog.ExecutedBySettlement))
            {
                // المناب: لا يدخل «منفذ» الرئيسي ولا «إنابة منفذة» إلا عند إتمام الإنابة.
                if (r.ExecStatus == ExecutionStatusCatalog.DelegationExecuted)
                    delegationExecutedCount++;
            }
            else if (r.SourceDelegationId != null && r.ExecStatus == ExecutionStatusCatalog.Deferred)
            {
                // المناب الموروث-تريث لا يدخل الإحصاء الرئيسي (المنيب هو المتريث).
            }
            else if (r.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                && r.ExecSubStatus != ExecutionStatusCatalog.SubPartiallyExecuted)
            {
                forcibleCount++;
                AddAmount(forcibleCollectedBuckets, r.CollectedCurrency, r.CollectedAmount);
                AddAmount(forcibleCollectedBuckets, r.CollectedCurrency2, r.CollectedAmount2);
                AddAmount(forcibleCollectedBuckets, r.CollectedCurrency3, r.CollectedAmount3);
                // مجموع بدل المبيع لإنابات الملف المنفذة (منفذ إنابة): يُضاف لسلة «منفذ جبريا»
                // (ليرة سورية) عند اعتبار المنيب منفذًا جبريًا — المبالغ المحصّلة من بيع الأموال
                // موضوع الإنابة بالمزاد العلني تتمّ بالليرة السورية دائمًا.
                AddAmount(forcibleCollectedBuckets, "ليرة سورية", r.DelegationSalesAmount);
            }
            else if (r.IsDraft && string.IsNullOrEmpty(r.ExecStatus))
            {
                drafts++;
                AccumulateContract(r,
                    ref draftsBanking, ref draftsOrdinary,
                    draftsBankingBuckets, draftsOrdinaryBuckets, totalBuckets);
            }
            else if (r.ExecStatus == ExecutionStatusCatalog.Deferred)
            {
                deferred++;
                AccumulateContract(r,
                    ref deferredBanking, ref deferredOrdinary,
                    deferredBankingBuckets, deferredOrdinaryBuckets, totalBuckets);
            }
            else if (r.ExecStatus == ExecutionStatusCatalog.ReferredToStart)
            {
                // ب6 (خطة RTS): ملف «محال الى البداية» يُعدّ في الفرع الجديد بعدّه وعدّادَي
                // نوع العقد ومالهما، ومبالغه في سلة الإجمالي — بما فيها من دخل من «منفذ جزئيا»
                // (يُفصَل عن «متداول / منفذ جزئيا» بقسم bran الخاص في آلة الحالات بهذه الحالة).
                referredToStart++;
                AccumulateContract(r,
                    ref referredBanking, ref referredOrdinary,
                    referredBankingBuckets, referredOrdinaryBuckets, totalBuckets,
                    includeInTotal: false);
            }
            else if (r.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                && r.ExecSubStatus == ExecutionStatusCatalog.SubPartiallyExecuted)
            {
                active++;
                AccumulateContract(r,
                    ref activeBanking, ref activeOrdinary,
                    activeBankingBuckets, activeOrdinaryBuckets, totalBuckets);
                AccumulateApplicantLikeCirculatingSide(r);
            }
            else if (string.IsNullOrEmpty(r.ExecStatus) && !r.IsDraft)
            {
                active++;
                AccumulateContract(r,
                    ref activeBanking, ref activeOrdinary,
                    activeBankingBuckets, activeOrdinaryBuckets, totalBuckets);
                AccumulateApplicantLikeCirculatingSide(r);
            }
        }

        var circulating = active + tradingAgainstCount + depositTradingCount;
        var approximateCount = periodFallbackCount + periodReceiptCount;
        return new ManagerStatsDto(
            TotalFiles: circulating + drafts + deferred,
            Circulating: circulating,
            Drafts: drafts,
            Deferred: deferred,
            CirculatingSplit: new ManagerContractSplitDto(
                activeBanking, activeOrdinary,
                ToCurrencyAmounts(activeBankingBuckets), ToCurrencyAmounts(activeOrdinaryBuckets)),
            DraftsSplit: new ManagerContractSplitDto(
                draftsBanking, draftsOrdinary,
                ToCurrencyAmounts(draftsBankingBuckets), ToCurrencyAmounts(draftsOrdinaryBuckets)),
            DeferredSplit: new ManagerContractSplitDto(
                deferredBanking, deferredOrdinary,
                ToCurrencyAmounts(deferredBankingBuckets), ToCurrencyAmounts(deferredOrdinaryBuckets)),
            TotalAmounts: ToCurrencyAmounts(totalBuckets),
            TradingAgainstAmounts: ToCurrencyAmounts(tradingAgainstBuckets),
            SettledCount: settledCount,
            SettledCollected: settledCollectedBuckets.TryGetValue("ليرة سورية", out var settledPrimary) ? settledPrimary : 0,
            SettledCollectedAmounts: ToCurrencyAmounts(settledCollectedBuckets),
            ForcibleCount: forcibleCount,
            ForcibleCollected: forcibleCollectedBuckets.TryGetValue("ليرة سورية", out var forciblePrimary) ? forciblePrimary : 0,
            ForcibleCollectedAmounts: ToCurrencyAmounts(forcibleCollectedBuckets),
            TradingAgainstCount: tradingAgainstCount,
            ExecutedAgainstCount: executedAgainstCount,
            ExecutedAgainstAmount: executedAgainstBuckets.TryGetValue("ليرة سورية", out var executedPrimary) ? executedPrimary : 0,
            ExecutedAgainstAmounts: ToCurrencyAmounts(executedAgainstBuckets),
            DepositTradingCount: depositTradingCount,
            DepositExecutedCount: depositExecutedCount,
            DepositExecutedAmount: depositExecutedBuckets.TryGetValue("ليرة سورية", out var depositPrimary) ? depositPrimary : 0,
            DepositExecutedAmounts: ToCurrencyAmounts(depositExecutedBuckets),
            PeriodYear: window.Start.Year,
            PeriodQuarter: period == StatsPeriod.Quarterly ? (window.Start.Month - 1) / 3 + 1 : null,
            PeriodMonth: period == StatsPeriod.Monthly ? window.Start.Month : null,
            RegisteredFiles: registeredFiles,
            RegisteredAmounts: ToCurrencyAmounts(registeredBuckets),
            RegisteredSplit: new ManagerRegisteredSplitDto(
                new ManagerRegisteredSideDto(registeredApplicantCount, ToCurrencyAmounts(registeredApplicantBuckets)),
                new ManagerRegisteredSideDto(registeredRestorationCount, ToCurrencyAmounts(registeredRestorationBuckets)),
                new ManagerRegisteredSideDto(registeredIntervenerCount, ToCurrencyAmounts(registeredIntervenerBuckets)),
                new ManagerRegisteredSideDto(registeredExecutedCount, ToCurrencyAmounts(registeredExecutedBuckets)),
                new ManagerRegisteredSideDto(registeredDepositCount, ToCurrencyAmounts(registeredDepositBuckets))),
            DelegationExecutedCount: delegationExecutedCount,
            ExecutedTotal: settledCount + forcibleCount + executedAgainstCount + depositExecutedCount,
            AllFilesInPeriod: allFilesInPeriod,
            InventoryFiles: inventoryFilesOverride ?? rows.Count,
            ApproximateStateCount: approximateCount,
            ApproximatePeriod: approximateCount > 0,
            UnknownStatusCount: unknownStatusCount,
            ReferredToStartCount: referredToStart,
            ReferredSplit: new ManagerContractSplitDto(
                referredBanking, referredOrdinary,
                ToCurrencyAmounts(referredBankingBuckets), ToCurrencyAmounts(referredOrdinaryBuckets)),
            PeriodDateFallbackCount: periodFallbackCount,
            PeriodDateFromReceiptCount: periodReceiptCount,
            DepositTradingAmounts: ToCurrencyAmounts(depositTradingBuckets),
            CirculatingSideSplit: new ManagerCirculatingSplitDto(
                new ManagerRegisteredSideDto(circSideApplicantCount, ToCurrencyAmounts(circSideApplicantBuckets)),
                new ManagerRegisteredSideDto(circSideRestorationCount, ToCurrencyAmounts(circSideRestorationBuckets)),
                new ManagerRegisteredSideDto(circSideIntervenerCount, ToCurrencyAmounts(circSideIntervenerBuckets)),
                new ManagerRegisteredSideDto(circSideExecutedCount, ToCurrencyAmounts(circSideExecutedBuckets)),
                new ManagerRegisteredSideDto(circSideDepositCount, ToCurrencyAmounts(circSideDepositBuckets))),
            Precautionary: new ManagerPrecautionaryStatsDto(
                RegisteredCount: precautionaryBankingCount + precautionaryOrdinaryCount,
                RegisteredBanking: new PrecautionaryTypeStatsDto(
                    precautionaryBankingCount, ToCurrencyAmounts(precautionaryBankingBuckets)),
                RegisteredOrdinary: new PrecautionaryTypeStatsDto(
                    precautionaryOrdinaryCount, ToCurrencyAmounts(precautionaryOrdinaryBuckets)),
                DraftCount: precautionaryStatusCounts.Draft,
                CirculatingCount: precautionaryStatusCounts.Circulating,
                ExecutedCount: precautionaryStatusCounts.Executed));
    }

    /// <summary>
    /// يوزّع المبالغ الثلاثة على سلة نوع العقد (مصرفي/عادي) بعملاتهما،
    /// مع تحديث عداد النوع وسلة الإجمالي (دون المنفذ).
    /// الملف المصرفي يحفظ مبالغه في Amount/Amount2/Amount3، والعادي في Inclusion*.
    /// ب6: الملف المناب يُعدّ في عدادي النوع فقط بلا أي مبالغ — نسخته للمنيب لا تُحسب مرتين.
    /// </summary>
    private static void AccumulateContract(
        ManagerStatRow r,
        ref int bankingCount, ref int ordinaryCount,
        Dictionary<string, decimal> bankingBuckets, Dictionary<string, decimal> ordinaryBuckets,
        Dictionary<string, decimal> totalBuckets,
        bool includeInTotal = true)
    {
        var selector = ContractTypeCatalog.Normalize(r.ContractTypeSelector);
        var banking = ContractTypeCatalog.IsBanking(selector);
        var precautionary = ContractTypeCatalog.IsPrecautionary(selector);
        // الاحتياطي يُستبعد من التفصيل الثنائي (مصرفي/عادي) ويبقى في الإجماليات العامة فقط.
        if (!precautionary)
        {
            if (banking) bankingCount++;
            else ordinaryCount++;
        }

        if (r.SourceDelegationId != null)
            return;

        if (banking)
        {
            if (!precautionary)
            {
                AddAmount(bankingBuckets, r.Currency, r.AmountNumeric);
                AddAmount(bankingBuckets, r.Currency2, r.Amount2Numeric);
                AddAmount(bankingBuckets, r.Currency3, r.Amount3Numeric);
            }
            if (includeInTotal)
            {
                AddAmount(totalBuckets, r.Currency, r.AmountNumeric);
                AddAmount(totalBuckets, r.Currency2, r.Amount2Numeric);
                AddAmount(totalBuckets, r.Currency3, r.Amount3Numeric);
            }
        }
        else
        {
            if (!precautionary)
            {
                AddAmount(ordinaryBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                AddAmount(ordinaryBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                AddAmount(ordinaryBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
            }
            if (includeInTotal)
            {
                AddAmount(totalBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
                AddAmount(totalBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
                AddAmount(totalBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
            }
        }
    }
}
