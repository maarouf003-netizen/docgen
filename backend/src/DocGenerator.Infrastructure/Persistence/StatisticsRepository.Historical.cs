using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public partial class StatisticsRepository
{
    private async Task<List<HistoricalDocumentBundle>> LoadHistoricalBundlesAsync(
        IQueryable<Document> scopedDocuments,
        DateOnly maxEffectiveDate,
        CancellationToken ct)
    {
        var documents = await scopedDocuments
            .Include(d => d.RegistrationDate)
            .ToListAsync(ct);
        if (documents.Count == 0)
            return new List<HistoricalDocumentBundle>();

        var documentIds = documents.Select(d => d.Id).ToList();
        var rows = await _db.DocumentStatusHistories.AsNoTracking()
            .Where(h => documentIds.Contains(h.DocumentId)
                && h.SupersedesId == null
                && h.EffectiveDate <= maxEffectiveDate)
            .ToListAsync(ct);
        var historyByDoc = rows
            .GroupBy(h => h.DocumentId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DocumentStatusHistory>)g.ToList());

        var sales = await _db.DocumentDelegations.AsNoTracking()
            .Where(dl => documentIds.Contains(dl.SourceDocumentId)
                && dl.Status == DelegationStatusCatalog.Executed)
            .Select(dl => new
            {
                dl.SourceDocumentId,
                Amount = dl.Assets.Sum(a => (decimal?)a.SalePrice) ?? 0m,
            })
            .ToListAsync(ct);
        var salesByDoc = sales
            .GroupBy(s => s.SourceDocumentId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        return documents
            .Select(d => new HistoricalDocumentBundle(
                d,
                historyByDoc.GetValueOrDefault(d.Id) ?? Array.Empty<DocumentStatusHistory>(),
                salesByDoc.GetValueOrDefault(d.Id)))
            .ToList();
    }

    private async Task<ManagerStatsDto> GetHistoricalManagerStatsAsync(
        StatsPeriod period,
        int? branchId,
        int? year,
        int? month,
        int? quarter,
        int? ownerSectionId,
        bool fullAccess,
        CancellationToken ct)
    {
        var window = GetPeriodWindow(period, year, month, quarter);
        var endDate = DateOnly.FromDateTime(window.End.AddDays(-1));
        var query = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId);
        var bundles = await LoadHistoricalBundlesAsync(query, endDate, ct);
        var appealsRows = await LoadManagerAppealsAsync(branchId, ownerSectionId, fullAccess, ct);
        var appeals = appealsRows.Count == 0
            ? null
            : EndOfPeriodStatsEngine.ComputeAppeals(appealsRows, window.Start, window.End, _timeZone);
        return EndOfPeriodStatsEngine.ComputeManager(
            bundles, period, window.Start, window.End, _timeZone, ResolveActivationDate(), appeals);
    }

    private async Task<ManagerStatsDto> GetHistoricalPersonalStatsAsync(
        StatsPeriod period,
        int userId,
        int? year,
        int? month,
        int? quarter,
        CancellationToken ct)
    {
        var window = GetPeriodWindow(period, year, month, quarter);
        var endDate = DateOnly.FromDateTime(window.End.AddDays(-1));
        var query = _db.Documents.AsNoTracking().Where(d => d.CreatedById == userId);
        var bundles = await LoadHistoricalBundlesAsync(query, endDate, ct);

        var appealsRows = await _db.DocumentAppeals.AsNoTracking()
            .Where(a => a.AssignedLawyerId == userId)
            .ToListAsync(ct);
        var appeals = appealsRows.Count == 0
            ? null
            : EndOfPeriodStatsEngine.ComputeAppeals(appealsRows, window.Start, window.End, _timeZone);
        return EndOfPeriodStatsEngine.ComputeManager(
            bundles, period, window.Start, window.End, _timeZone, ResolveActivationDate(), appeals);
    }

    private async Task<List<DocumentAppeal>> LoadManagerAppealsAsync(
        int? branchId,
        int? ownerSectionId,
        bool fullAccess,
        CancellationToken ct)
    {
        var query = _db.DocumentAppeals.AsNoTracking();
        if (branchId is not null)
            query = query.Where(a => a.Document.BranchId == branchId);
        if (!fullAccess)
        {
            query = ownerSectionId.HasValue
                ? query.Where(a => a.Document.ExecutionCircuitId != null
                    && a.Document.ExecutionCircuit!.SectionId == ownerSectionId.Value)
                : query.Where(a => a.Document.ExecutionCircuitId == null
                    || a.Document.ExecutionCircuit!.SectionId == null);
        }
        return await query.ToListAsync(ct);
    }

    private async Task<List<ManagerLawyerStatDto>> GetHistoricalManagerLawyerStatsAsync(
        StatsPeriod period,
        int branchId,
        int? year,
        int? month,
        int? quarter,
        int? ownerSectionId,
        bool fullAccess,
        ManagerLawyerMetric metric,
        CancellationToken ct)
    {
        var window = GetPeriodWindow(period, year, month, quarter);
        var endDate = DateOnly.FromDateTime(window.End.AddDays(-1));
        var query = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => d.BranchId == branchId);
        var bundles = await LoadHistoricalBundlesAsync(query, endDate, ct);
        var byLawyer = bundles
            .GroupBy(b => b.Document.CreatedById)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<HistoricalDocumentBundle>)g.ToList());

        var lawyers = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Lawyer && u.BranchId == branchId && u.IsActive)
            .Select(u => new { u.Id, u.FullName, u.Username })
            .ToListAsync(ct);
        var lawyerIds = lawyers.Select(l => l.Id).ToList();
        var scopedAppeals = await LoadManagerAppealsAsync(branchId, ownerSectionId, fullAccess, ct);
        var appealRows = scopedAppeals
            .Where(a => a.AssignedLawyerId != null && lawyerIds.Contains(a.AssignedLawyerId.Value))
            .ToList();

        var points = new List<(int Year, int Month)>();
        for (var cursor = window.Start; cursor < window.End; cursor = cursor.AddMonths(1))
            points.Add((cursor.Year, cursor.Month));

        return lawyers
            .Select(lawyer =>
            {
                var lawyerBundles = byLawyer.GetValueOrDefault(lawyer.Id)
                    ?? Array.Empty<HistoricalDocumentBundle>();
                var computed = EndOfPeriodStatsEngine.ComputeManager(
                    lawyerBundles, period, window.Start, window.End, _timeZone,
                    ResolveActivationDate());
                var totalCount = metric switch
                {
                    ManagerLawyerMetric.Circulating => computed.Circulating,
                    ManagerLawyerMetric.Draft => computed.Drafts,
                    ManagerLawyerMetric.Deferred => computed.Deferred,
                    ManagerLawyerMetric.Executed => computed.ExecutedTotal,
                    ManagerLawyerMetric.Appeals => AppealsTotal(
                        EndOfPeriodStatsEngine.ComputeAppeals(
                            appealRows.Where(a => a.AssignedLawyerId == lawyer.Id).ToList(),
                            window.Start, window.End, _timeZone)),
                    _ => computed.InventoryFiles,
                };
                var lawyerPoints = metric == ManagerLawyerMetric.All
                    ? BuildEntryPoints(lawyerBundles, points)
                    : new List<ManagerPeriodPointDto>();
                return new ManagerLawyerStatDto(
                    lawyer.Id,
                    string.IsNullOrWhiteSpace(lawyer.FullName) ? lawyer.Username : lawyer.FullName,
                    totalCount,
                    lawyerPoints);
            })
            .OrderByDescending(l => l.TotalCount)
            .ThenBy(l => l.LawyerName)
            .ToList();
    }

    private List<ManagerPeriodPointDto> BuildEntryPoints(
        IReadOnlyList<HistoricalDocumentBundle> bundles,
        List<(int Year, int Month)> points)
    {
        var counts = new Dictionary<(int Year, int Month), (int Count, int Fallback)>();
        foreach (var bundle in bundles)
        {
            var document = bundle.Document;
            var entry = EndOfPeriodStatsEngine.ResolveEntryDate(document, _timeZone);
            if (points.All(p => p.Year != entry.Year || p.Month != entry.Month))
                continue;
            var fallback = document.SourceDelegationId is null && HasLegacyEntryFallback(document);
            var key = (entry.Year, entry.Month);
            var current = counts.GetValueOrDefault(key);
            counts[key] = (current.Count + 1, current.Fallback + (fallback ? 1 : 0));
        }
        return points
            .Select(p =>
            {
                var value = counts.GetValueOrDefault((p.Year, p.Month));
                return new ManagerPeriodPointDto(p.Year, p.Month, value.Count, value.Fallback);
            })
            .ToList();
    }

    private static bool HasLegacyEntryFallback(Document document)
    {
        if (GeneralEntitySideCatalog.IsExecutedLike(document.GeneralEntitySide))
            return document.FileReceiptDate is null;
        if (GeneralEntitySideCatalog.IsIntervener(document.GeneralEntitySide))
            return document.InterventionDate is null;
        return document.RegistrationDate?.DateParsed is null;
    }

    private static int AppealsTotal(AppealsStatsDto appeals)
        => appeals.PendingCount + appeals.DecidedInFavor + appeals.DecidedAgainst + appeals.StruckOffCount;

    private async Task<List<MonthlyStatDto>> GetHistoricalAvailablePeriodsAsync(
        int? branchId,
        int? userId,
        int? ownerSectionId,
        bool fullAccess,
        CancellationToken ct)
    {
        var query = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId)
            .Where(d => userId == null || d.CreatedById == userId);
        var bundles = await LoadHistoricalBundlesAsync(query, DateOnly.MaxValue, ct);
        return EndOfPeriodStatsEngine.ComputeAvailablePeriods(bundles, _timeZone, TodayLocal());
    }

    public async Task<List<MonthPointDto>> GetTrendAsync(
        StatsTrendMetric metric,
        int? year,
        int? branchId,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        bool fullAccess = true)
    {
        var targetYear = year ?? ServerClock.Now(_clock, _timeZone).Year;
        var query = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId);
        if (!HistoricalMode)
            return await GetLegacyTrendAsync(query, metric, targetYear, ct);
        var bundles = await LoadHistoricalBundlesAsync(query, new DateOnly(targetYear, 12, 31), ct);
        return EndOfPeriodStatsEngine.ComputeTrend(bundles, metric, targetYear, _timeZone);
    }

    /// <summary>
    /// رسم زمني احتياطي عندما يكون الوضع التاريخي غير مفعّل (F18): يُبقي النقطة 12 شهرًا
    /// بدل فراغ مضلل، ويشتق التاريخ من الحقول القانونية/الحالة الحالية بوسم تقديري ضمني.
    /// </summary>
    private async Task<List<MonthPointDto>> GetLegacyTrendAsync(
        IQueryable<Document> scoped,
        StatsTrendMetric metric,
        int targetYear,
        CancellationToken ct)
    {
        var documents = await scoped
            .Include(d => d.RegistrationDate)
            .ToListAsync(ct);
        var points = Enumerable.Range(1, 12)
            .Select(m => new MonthPointDto(targetYear, m, 0))
            .ToList();
        if (metric == StatsTrendMetric.Registered)
        {
            foreach (var document in documents)
            {
                if (document.IsDraft || document.SourceDelegationId is not null)
                    continue;
                var entry = EndOfPeriodStatsEngine.ResolveEntryDate(document, _timeZone);
                if (entry.Year == targetYear)
                    points[entry.Month - 1] = points[entry.Month - 1] with { Count = points[entry.Month - 1].Count + 1 };
            }
            return points;
        }

        if (metric == StatsTrendMetric.Executed)
        {
            foreach (var document in documents)
            {
                if (document.SourceDelegationId is not null)
                    continue;
                var date = ResolveLegacyExecutionDate(document);
                if (date is not null && date.Value.Year == targetYear)
                    points[date.Value.Month - 1] = points[date.Value.Month - 1] with { Count = points[date.Value.Month - 1].Count + 1 };
            }
            return points;
        }

        for (var month = 1; month <= 12; month++)
        {
            var monthEnd = new DateOnly(targetYear, month, DateTime.DaysInMonth(targetYear, month));
            var count = 0;
            foreach (var document in documents)
            {
                if (document.IsDeleted)
                    continue;
                var entry = EndOfPeriodStatsEngine.ResolveEntryDate(document, _timeZone);
                if (entry > monthEnd)
                    continue;
                var classification = DocumentStatsBucketClassifier.Classify(
                    document.IsDraft, document.ExecStatus, document.ExecSubStatus,
                    document.GeneralEntitySide, document.ExecutedStatus, document.SourceDelegationId);
                if (classification.CountsInMainStats && classification.Bucket == DocumentStatsBucket.Circulating)
                    count++;
            }
            points[month - 1] = points[month - 1] with { Count = count };
        }
        return points;
    }

    private DateOnly? ResolveLegacyExecutionDate(Document document)
    {
        var side = string.IsNullOrWhiteSpace(document.GeneralEntitySide)
            ? GeneralEntitySideCatalog.Applicant
            : document.GeneralEntitySide.Trim();
        DateTime? value;
        if (GeneralEntitySideCatalog.IsExecutedLike(side))
        {
            if (document.ExecutedStatus != ExecutedStatusCatalog.Executed)
                return null;
            value = side == GeneralEntitySideCatalog.Deposit
                ? document.ExecutedDepositDate
                : document.ExecutedExecutionDate;
        }
        else if (document.ExecStatus == ExecutionStatusCatalog.PrecautionaryExecuted)
        {
            value = document.PrecautionaryExecutionDate;
        }
        else if (document.ExecStatus == ExecutionStatusCatalog.ExecutedBySettlement)
        {
            value = DocumentTemporal.TryParseFreeDate(document.BaraetDate);
        }
        else if (document.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
            && document.ExecSubStatus != ExecutionStatusCatalog.SubPartiallyExecuted)
        {
            value = document.ForcibleTransferDate
                ?? DocumentTemporal.TryParseFreeDate(document.ForcedExecutionDate);
        }
        else
        {
            return null;
        }

        if (value is null)
            return null;
        return value.Value.Kind == DateTimeKind.Utc
            ? DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(value.Value, _timeZone))
            : DateOnly.FromDateTime(value.Value);
    }
}
