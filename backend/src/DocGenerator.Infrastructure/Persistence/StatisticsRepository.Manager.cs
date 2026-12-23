using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public partial class StatisticsRepository
{
    public async Task<ManagerStatsDto> GetManagerStatsAsync(StatsPeriod period, int? branchId,
        int? year = null, int? month = null, int? quarter = null, CancellationToken ct = default,
        int? ownerSectionId = null, bool fullAccess = true)
    {
        if (HistoricalMode)
            return await GetHistoricalManagerStatsAsync(
                period, branchId, year, month, quarter, ownerSectionId, fullAccess, ct);

        var window = GetPeriodWindow(period, year, month, quarter);
        var (utcStart, utcEnd) = ToUtcWindow(window);
        var rows = await InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId)
            .Select(d => new ManagerStatRow
            {
                IsDraft = d.IsDraft,
                SourceDelegationId = d.SourceDelegationId,
                ExecStatus = d.ExecStatus,
                ExecSubStatus = d.ExecSubStatus,
                GeneralEntitySide = d.GeneralEntitySide,
                ExecutedStatus = d.ExecutedStatus,
                WasDepositExecuted = d.WasDepositExecuted,
                ContractTypeSelector = d.ContractTypeSelector,
                PrecautionaryType = d.PrecautionaryType,
                AmountNumeric = d.AmountNumeric,
                Currency = d.Currency,
                Amount2Numeric = d.Amount2Numeric,
                Currency2 = d.Currency2,
                Amount3Numeric = d.Amount3Numeric,
                Currency3 = d.Currency3,
                InclusionAmountNumeric = d.InclusionAmountNumeric,
                InclusionCurrency = d.InclusionCurrency,
                InclusionAmount2Numeric = d.InclusionAmount2Numeric,
                InclusionCurrency2 = d.InclusionCurrency2,
                InclusionAmount3Numeric = d.InclusionAmount3Numeric,
                InclusionCurrency3 = d.InclusionCurrency3,
                CollectedAmount = d.CollectedAmount,
                CollectedAmount2 = d.CollectedAmount2,
                CollectedAmount3 = d.CollectedAmount3,
                CollectedCurrency = d.CollectedCurrency,
                CollectedCurrency2 = d.CollectedCurrency2,
                CollectedCurrency3 = d.CollectedCurrency3,
                ExecutedRequiredAmount = d.ExecutedRequiredAmount,
                ExecutedRequiredCurrency = d.ExecutedRequiredCurrency,
                ExecutedRequiredAmount2 = d.ExecutedRequiredAmount2,
                ExecutedRequiredCurrency2 = d.ExecutedRequiredCurrency2,
                ExecutedRequiredAmount3 = d.ExecutedRequiredAmount3,
                ExecutedRequiredCurrency3 = d.ExecutedRequiredCurrency3,
                ExecutedPaidAmount = d.ExecutedPaidAmount,
                ExecutedPaidCurrency = d.ExecutedPaidCurrency,
                ExecutedPaidAmount2 = d.ExecutedPaidAmount2,
                ExecutedPaidCurrency2 = d.ExecutedPaidCurrency2,
                ExecutedPaidAmount3 = d.ExecutedPaidAmount3,
                ExecutedPaidCurrency3 = d.ExecutedPaidCurrency3,
                DelegationSalesAmount = d.Delegations
                    .Where(dl => dl.Status == DelegationStatusCatalog.Executed)
                    .SelectMany(dl => dl.Assets)
                    .Sum(a => (decimal?)a.SalePrice),
                PeriodDate = d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                        ? d.FileReceiptDate ?? d.CreatedAt
                        : d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener
                            ? d.InterventionDate ?? d.CreatedAt
                            : d.RegistrationDate!.DateParsed ?? d.CreatedAt,
                // وسم المصدر بذات شرط الاحتياط أعلاه: جهات «منفذ عليها/إيداع» تسقط إلى
                // الإدخال عند غياب ورود الإخطار، وغيرها عند غياب/تعذّر تحليل تاريخ القيد.
                // السبب مفصول في علم مستقل (`PeriodDateReceiptMissing`) لأن تاريخ القيد ليس
                // التاريخ المعتمد لهاتين الجهتين أصلًا — فلا يُنسب احتياطهما إلى «تعذّر تحليله».
                PeriodDateFromCreatedAt = d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                        ? d.FileReceiptDate == null
                        : d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener
                            ? d.InterventionDate == null
                            : d.RegistrationDate == null || d.RegistrationDate.DateParsed == null,
                PeriodDateReceiptMissing = (d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
                    && d.FileReceiptDate == null,
            })
            .Where(r => r.PeriodDateFromCreatedAt
                ? r.PeriodDate >= utcStart && r.PeriodDate < utcEnd
                : r.PeriodDate >= window.Start && r.PeriodDate < window.End)
            .ToListAsync(ct);

        var inventoryFiles = await InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .CountAsync(ct);
        var precautionaryCounts = await LoadPrecautionaryStatusCountsAsync(
            branchId, createdById: null, ownerSectionId, fullAccess, ct);
        var result = AggregateManagerStats(rows, period, window, inventoryFiles, precautionaryCounts);
        var appealsRows = await LoadManagerAppealsAsync(branchId, ownerSectionId, fullAccess, ct);
        return appealsRows.Count == 0
            ? result
            : result with
            {
                Appeals = EndOfPeriodStatsEngine.ComputeAppeals(
                    appealsRows, window.Start, window.End, _timeZone),
            };
    }

    public async Task<ManagerStatsDto> GetPersonalStatsAsync(StatsPeriod period, int userId,
        int? year = null, int? month = null, int? quarter = null, CancellationToken ct = default)
    {
        if (HistoricalMode)
            return await GetHistoricalPersonalStatsAsync(period, userId, year, month, quarter, ct);

        var window = GetPeriodWindow(period, year, month, quarter);
        var (utcStart, utcEnd) = ToUtcWindow(window);
        var rows = await _db.Documents.AsNoTracking()
            .Where(d => d.CreatedById == userId)
            .Select(d => new ManagerStatRow
            {
                IsDraft = d.IsDraft,
                SourceDelegationId = d.SourceDelegationId,
                ExecStatus = d.ExecStatus,
                ExecSubStatus = d.ExecSubStatus,
                GeneralEntitySide = d.GeneralEntitySide,
                ExecutedStatus = d.ExecutedStatus,
                WasDepositExecuted = d.WasDepositExecuted,
                ContractTypeSelector = d.ContractTypeSelector,
                PrecautionaryType = d.PrecautionaryType,
                AmountNumeric = d.AmountNumeric,
                Currency = d.Currency,
                Amount2Numeric = d.Amount2Numeric,
                Currency2 = d.Currency2,
                Amount3Numeric = d.Amount3Numeric,
                Currency3 = d.Currency3,
                InclusionAmountNumeric = d.InclusionAmountNumeric,
                InclusionCurrency = d.InclusionCurrency,
                InclusionAmount2Numeric = d.InclusionAmount2Numeric,
                InclusionCurrency2 = d.InclusionCurrency2,
                InclusionAmount3Numeric = d.InclusionAmount3Numeric,
                InclusionCurrency3 = d.InclusionCurrency3,
                CollectedAmount = d.CollectedAmount,
                CollectedAmount2 = d.CollectedAmount2,
                CollectedAmount3 = d.CollectedAmount3,
                CollectedCurrency = d.CollectedCurrency,
                CollectedCurrency2 = d.CollectedCurrency2,
                CollectedCurrency3 = d.CollectedCurrency3,
                ExecutedRequiredAmount = d.ExecutedRequiredAmount,
                ExecutedRequiredCurrency = d.ExecutedRequiredCurrency,
                ExecutedRequiredAmount2 = d.ExecutedRequiredAmount2,
                ExecutedRequiredCurrency2 = d.ExecutedRequiredCurrency2,
                ExecutedRequiredAmount3 = d.ExecutedRequiredAmount3,
                ExecutedRequiredCurrency3 = d.ExecutedRequiredCurrency3,
                ExecutedPaidAmount = d.ExecutedPaidAmount,
                ExecutedPaidCurrency = d.ExecutedPaidCurrency,
                ExecutedPaidAmount2 = d.ExecutedPaidAmount2,
                ExecutedPaidCurrency2 = d.ExecutedPaidCurrency2,
                ExecutedPaidAmount3 = d.ExecutedPaidAmount3,
                ExecutedPaidCurrency3 = d.ExecutedPaidCurrency3,
                DelegationSalesAmount = d.Delegations
                    .Where(dl => dl.Status == DelegationStatusCatalog.Executed)
                    .SelectMany(dl => dl.Assets)
                    .Sum(a => (decimal?)a.SalePrice),
                PeriodDate = d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                        ? d.FileReceiptDate ?? d.CreatedAt
                        : d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener
                            ? d.InterventionDate ?? d.CreatedAt
                            : d.RegistrationDate!.DateParsed ?? d.CreatedAt,
                // وسم المصدر بذات شرط الاحتياط أعلاه (راجع مسار المدير — مع فصل سبب الإخطار).
                PeriodDateFromCreatedAt = d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                        ? d.FileReceiptDate == null
                        : d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener
                            ? d.InterventionDate == null
                            : d.RegistrationDate == null || d.RegistrationDate.DateParsed == null,
                PeriodDateReceiptMissing = (d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                    || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
                    && d.FileReceiptDate == null,
            })
            .Where(r => r.PeriodDateFromCreatedAt
                ? r.PeriodDate >= utcStart && r.PeriodDate < utcEnd
                : r.PeriodDate >= window.Start && r.PeriodDate < window.End)
            .ToListAsync(ct);

        var inventoryFiles = await _db.Documents.AsNoTracking()
            .Where(d => d.CreatedById == userId)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .CountAsync(ct);
        var precautionaryCounts = await LoadPrecautionaryStatusCountsAsync(
            branchId: null, createdById: userId, ownerSectionId: null, fullAccess: true, ct);
        return AggregateManagerStats(rows, period, window, inventoryFiles, precautionaryCounts)
            with
        { Appeals = await GetPersonalAppealsStatsAsync(userId, window.Start, window.End, ct) };
    }

    /// <summary>
    /// عدادات استئنافات المحامي في نطاق الفترة (المسندة إليه للمتابعة):
    /// المنظورة بحسب لحظة التسطير، والمحسومة للصالح/للضد بحسب تاريخ قرار الحسم
    /// (وبديلٍ لحظة التسطير إن غاب). null عند غياب أي استئناف.
    /// </summary>
    private async Task<AppealsStatsDto?> GetPersonalAppealsStatsAsync(
        int userId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await _db.DocumentAppeals.AsNoTracking()
            .Where(a => a.AssignedLawyerId == userId)
            .Select(a => new
            {
                a.Status,
                a.Outcome,
                a.CreatedAt,
                a.DecisionDate,
                a.StruckOffDate,
            })
            .ToListAsync(ct);
        if (rows.Count == 0)
            return null;

        var (utcStart, utcEnd) = ToUtcWindow((start, end));
        var pending = rows.Count(r =>
            r.Status == AppealStatusCatalog.Pending
            && r.CreatedAt >= utcStart && r.CreatedAt < utcEnd);
        var inFavor = rows.Count(r =>
            r.Status == AppealStatusCatalog.Decided && r.Outcome == AppealOutcomeCatalog.InFavor
            && InLocalPeriod(r.DecisionDate, r.CreatedAt, start, end));
        var against = rows.Count(r =>
            r.Status == AppealStatusCatalog.Decided && r.Outcome == AppealOutcomeCatalog.Against
            && InLocalPeriod(r.DecisionDate, r.CreatedAt, start, end));
        var struckOff = rows.Count(r =>
            r.Status == AppealStatusCatalog.StruckOff
            && InLocalPeriod(r.StruckOffDate, r.CreatedAt, start, end));

        return new AppealsStatsDto(pending, inFavor, against, struckOff);
    }

    /// <summary>
    /// تقع اللحظة في الفترة المحلية؟ تاريخ القرار (يومي) يُقارن بالحدود المحلية،
    /// ولحظة الإنشاء (UTC) تُحوَّل إلى توقيت دمشق قبل المقارنة.
    /// </summary>
    private bool InLocalPeriod(DateTime? decisionDate, DateTime createdAtUtc, DateTime start, DateTime end)
    {
        if (decisionDate is { } decided)
            return decided.Date >= start && decided.Date < end;

        var local = TimeZoneInfo.ConvertTimeFromUtc(AsUtc(createdAtUtc), _timeZone);
        return local >= start && local < end;
    }

    /// <summary>عدّ استئنافات الفترة في المسار التقليدي (منظور + محسوم + مشطوب) لمحامٍ واحد.</summary>
    private int CountLegacyAppealsInWindow(
        IEnumerable<DocumentAppeal> appeals, DateTime start, DateTime end)
    {
        var total = 0;
        foreach (var appeal in appeals)
        {
            if (appeal.Status == AppealStatusCatalog.Pending
                && InLocalPeriod(null, appeal.CreatedAt, start, end))
            {
                total++;
            }
            else if (appeal.Status == AppealStatusCatalog.Decided
                && (appeal.Outcome == AppealOutcomeCatalog.InFavor || appeal.Outcome == AppealOutcomeCatalog.Against)
                && InLocalPeriod(appeal.DecisionDate, appeal.CreatedAt, start, end))
            {
                total++;
            }
            else if (appeal.Status == AppealStatusCatalog.StruckOff
                && InLocalPeriod(appeal.StruckOffDate, appeal.CreatedAt, start, end))
            {
                total++;
            }
        }
        return total;
    }

    public async Task<List<ManagerLawyerStatDto>> GetManagerLawyerStatsAsync(StatsPeriod period, int branchId,
        int? year = null, int? month = null, int? quarter = null, CancellationToken ct = default,
        int? ownerSectionId = null, bool fullAccess = true,
        ManagerLawyerMetric metric = ManagerLawyerMetric.All)
    {
        if (HistoricalMode)
            return await GetHistoricalManagerLawyerStatsAsync(
                period, branchId, year, month, quarter, ownerSectionId, fullAccess, metric, ct);

        var window = GetPeriodWindow(period, year, month, quarter);
        var rows = await InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => d.BranchId == branchId)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .Select(d => new
            {
                d.CreatedById,
                RegDateParsed = d.RegistrationDate != null ? d.RegistrationDate.DateParsed : null,
                InterventionDate = d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener ? d.InterventionDate : null,
                d.CreatedAt,
                d.IsDraft,
                d.ExecStatus,
                d.ExecSubStatus,
                d.ExecutedStatus,
                d.GeneralEntitySide,
                d.SourceDelegationId,
                d.ContractTypeSelector,
            })
            .ToListAsync(ct);

        var lawyers = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Lawyer && u.BranchId == branchId && u.IsActive)
            .Select(u => new { u.Id, u.FullName, u.Username })
            .ToListAsync(ct);

        var counts = new Dictionary<int, Dictionary<(int Year, int Month), (int Count, int Fallback)>>();
        var metricCounts = new Dictionary<int, int>();
        foreach (var r in rows)
        {
            // فترة الملف: تاريخ التدخل لصفة «الجهة العامة متدخلة»، وإلا تاريخ قيده، وإن لم
            // يُقيد بعد (تحت رفع) فشهر إدخاله — مع وسم المصدر لكل شهر (راجع `MonthlyStatDto`).
            var periodDate = r.InterventionDate ?? r.RegDateParsed ?? LocalDateOf(r.CreatedAt);
            if (periodDate < window.Start || periodDate >= window.End)
                continue;

            var key = (periodDate.Year, periodDate.Month);
            if (!counts.TryGetValue(r.CreatedById, out var months))
            {
                months = new Dictionary<(int, int), (int, int)>();
                counts[r.CreatedById] = months;
            }
            var (count, fallback) = months.TryGetValue(key, out var e) ? e : (0, 0);
            months[key] = (count + 1, fallback + (r.RegDateParsed is null ? 1 : 0));

            var classification = DocumentStatsBucketClassifier.Classify(
                r.IsDraft, r.ExecStatus, r.ExecSubStatus,
                r.GeneralEntitySide, r.ExecutedStatus, r.SourceDelegationId);
            var matchesMetric = metric switch
            {
                ManagerLawyerMetric.Circulating =>
                    classification.CountsInMainStats && classification.Bucket == DocumentStatsBucket.Circulating,
                ManagerLawyerMetric.Draft =>
                    classification.CountsInMainStats && classification.Bucket == DocumentStatsBucket.Draft,
                ManagerLawyerMetric.Deferred =>
                    classification.CountsInMainStats && classification.Bucket == DocumentStatsBucket.Deferred,
                ManagerLawyerMetric.Executed =>
                    classification.Bucket == DocumentStatsBucket.Executed
                    && classification.Delegation == DelegationStatsState.NotDelegated
                    && !ContractTypeCatalog.IsPrecautionary(r.ContractTypeSelector),
                ManagerLawyerMetric.Appeals => false,
                _ => true,
            };
            if (matchesMetric)
                metricCounts[r.CreatedById] = metricCounts.GetValueOrDefault(r.CreatedById) + 1;
        }

        var appealsByLawyer = new Dictionary<int, int>();
        if (metric == ManagerLawyerMetric.Appeals)
        {
            var scopedAppeals = await LoadManagerAppealsAsync(branchId, ownerSectionId, fullAccess, ct);
            foreach (var group in scopedAppeals.Where(a => a.AssignedLawyerId != null).GroupBy(a => a.AssignedLawyerId!.Value))
                appealsByLawyer[group.Key] = CountLegacyAppealsInWindow(group, window.Start, window.End);
        }

        var points = new List<(int Year, int Month)>();
        for (var cursor = window.Start; cursor < window.End; cursor = cursor.AddMonths(1))
            points.Add((cursor.Year, cursor.Month));

        return lawyers
            .Select(l =>
            {
                var months = counts.TryGetValue(l.Id, out var m) ? m : new Dictionary<(int, int), (int, int)>();
                var lawyerPoints = metric == ManagerLawyerMetric.All
                    ? points
                        .Select(p =>
                        {
                            var (count, fallback) = months.TryGetValue((p.Year, p.Month), out var e) ? e : (0, 0);
                            return new ManagerPeriodPointDto(p.Year, p.Month, count, fallback);
                        })
                        .ToList()
                    : new List<ManagerPeriodPointDto>();
                var totalCount = metric == ManagerLawyerMetric.Appeals
                    ? appealsByLawyer.GetValueOrDefault(l.Id)
                    : metric == ManagerLawyerMetric.All
                        ? lawyerPoints.Sum(p => p.Count)
                        : metricCounts.GetValueOrDefault(l.Id);
                return new ManagerLawyerStatDto(
                    l.Id,
                    string.IsNullOrWhiteSpace(l.FullName) ? l.Username : l.FullName,
                    totalCount,
                    lawyerPoints);
            })
            .OrderByDescending(l => l.TotalCount)
            .ThenBy(l => l.LawyerName)
            .ToList();
    }

    /// <summary>
    /// حالة الرصيد الحالي لحجوز «احتياطية» في النطاق (للحي/الحالي — الوضع التاريخي الدقيق
    /// يُحسب من اللقطات في `EndOfPeriodStatsEngine`): عدّادات تحت رفع/متداول/منفذ.
    /// يُستبعد المحذوف تلقائيًا (Query Filter)؛ والتصنيف عبر مصنّف السلّات الموحد.
    /// </summary>
    private async Task<PrecautionaryStatusCounts> LoadPrecautionaryStatusCountsAsync(
        int? branchId,
        int? createdById,
        int? ownerSectionId,
        bool fullAccess,
        CancellationToken ct)
    {
        var query = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess);
        if (branchId is not null)
            query = query.Where(d => d.BranchId == branchId);
        if (createdById is not null)
            query = query.Where(d => d.CreatedById == createdById);

        var rows = await query
            .Where(d => d.ContractTypeSelector != null
                && d.ContractTypeSelector.Trim() == ContractTypeCatalog.Precautionary)
            .Select(d => new
            {
                d.IsDraft,
                d.ExecStatus,
                d.ExecSubStatus,
                d.GeneralEntitySide,
                d.ExecutedStatus,
                d.SourceDelegationId,
            })
            .ToListAsync(ct);

        int draft = 0, circulating = 0, executed = 0;
        foreach (var row in rows)
        {
            var classification = DocumentStatsBucketClassifier.Classify(
                row.IsDraft, row.ExecStatus, row.ExecSubStatus,
                row.GeneralEntitySide, row.ExecutedStatus, row.SourceDelegationId);
            switch (classification.Bucket)
            {
                case DocumentStatsBucket.Draft:
                    draft++;
                    break;
                case DocumentStatsBucket.Circulating:
                    circulating++;
                    break;
                case DocumentStatsBucket.Executed
                    when row.ExecStatus == ExecutionStatusCatalog.PrecautionaryExecuted:
                    executed++;
                    break;
            }
        }
        return new PrecautionaryStatusCounts(draft, circulating, executed);
    }
}
