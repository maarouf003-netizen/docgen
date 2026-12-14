using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>ملخص تنفيذ التعبئة الرجعية (خطة §3.5).</summary>
public sealed record BackfillSummary(
    int DocumentsScanned,
    int SkippedWithLiveHistory,
    int DocumentsBackfilled,
    int RowsPlanned,
    int RowsInserted,
    int RowsDeleted,
    int ApproximateRows,
    int Batches,
    bool DryRun);

/// <summary>فشل تحقق واحد: الحالة الحالية مقابل آخر صف تاريخي.</summary>
public sealed record HistoryVerificationFailure(
    int DocumentId,
    string ExpectedBucket,
    string? ActualBucket,
    string Detail);

/// <summary>ملخص تحقق as-of للفترة الجديدة.</summary>
public sealed record HistoryVerificationSummary(
    int CheckedDocuments,
    int FailedDocuments,
    int SkippedOldDocuments,
    IReadOnlyList<HistoryVerificationFailure> Failures);

/// <summary>
/// أداة التعبئة الرجعية والتحقق لسجل حالات الملف (خطة §3.5، المرحلة 2) — ليست هجرة EF.
/// <para>
/// <b>Idempotency:</b> لكل دفعة داخل معاملة واحدة: تُحذف صفوف <c>Source = backfill</c> للملفات
/// التي لا تملك سجلًا حيًّا ثم تُبنى من جديد؛ والملفات التي تملك أي صف غير backfill
/// **تُتخطى** (تجاوز ما له سجل). لا يُكتب شيء في وضع <c>dryRun</c>.
/// </para>
/// </summary>
public sealed class DocumentStatusHistoryBackfillService
{
    private const int DefaultBatchSize = 500;

    private readonly DocGeneratorDbContext _db;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _timeZone;

    public DocumentStatusHistoryBackfillService(
        DocGeneratorDbContext db, TimeProvider clock, TimeZoneInfo timeZone)
    {
        _db = db;
        _clock = clock;
        _timeZone = timeZone;
    }

    public async Task<BackfillSummary> BackfillAsync(
        int batchSize = DefaultBatchSize,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        if (batchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(batchSize), "حجم الدفعة يجب أن يكون موجبًا");

        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var docIds = await _db.Documents.AsNoTracking()
            .OrderBy(d => d.Id)
            .Select(d => d.Id)
            .ToListAsync(ct);

        var scanned = 0;
        var skippedLive = 0;
        var backfilled = 0;
        var plannedCount = 0;
        var inserted = 0;
        var deleted = 0;
        var approximate = 0;
        var batches = 0;

        foreach (var batch in docIds.Chunk(batchSize))
        {
            batches++;
            scanned += batch.Length;

            var docs = await _db.Documents.AsNoTracking()
                .Include(d => d.RegistrationDate)
                .Include(d => d.SourceDelegation)
                .Where(d => batch.Contains(d.Id))
                .ToListAsync(ct);
            var occurrences = await _db.DocumentOccurrences.AsNoTracking()
                .Where(o => batch.Contains(o.DocumentId))
                .ToListAsync(ct);
            var occurrencesByDoc = occurrences
                .GroupBy(o => o.DocumentId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<DocumentOccurrence>)g.ToList());

            var auditByDoc = await LoadAuditChangesAsync(batch, ct);

            BatchPlan plan;
            if (dryRun)
            {
                var liveDry = await LoadLiveDocsAsync(batch, ct);
                plan = PlanBatch(docs, liveDry, occurrencesByDoc, auditByDoc, nowUtc);
                skippedLive += plan.SkippedLive;
                backfilled += plan.Backfilled;
                plannedCount += plan.Planned;
                approximate += plan.Approximate;
                continue;
            }

            // الاختيار/إعادة فحص السجل الحيّ داخل المعاملة نفسها (M3): كاتب حيّ قد يضيف
            // صفًا بين التخطيط والكتابة — إعادة الفحص تمنع إدراج backfill لملف صار له سجل.
            await using var transaction = await _db.Database.BeginTransactionAsync(ct);
            var liveDocs = await LoadLiveDocsAsync(batch, ct);
            plan = PlanBatch(docs, liveDocs, occurrencesByDoc, auditByDoc, nowUtc);

            skippedLive += plan.SkippedLive;
            backfilled += plan.Backfilled;
            plannedCount += plan.Planned;
            approximate += plan.Approximate;

            if (plan.RebuildIds.Count > 0)
            {
                deleted += await _db.DocumentStatusHistories
                    .Where(h => plan.RebuildIds.Contains(h.DocumentId)
                        && h.Source == DocumentStatusHistorySourceCatalog.Backfill)
                    .ExecuteDeleteAsync(ct);
                _db.DocumentStatusHistories.AddRange(plan.Rows);
                await _db.SaveChangesAsync(ct);
                inserted += plan.Rows.Count;
                _db.ChangeTracker.Clear();
            }
            await transaction.CommitAsync(ct);
        }

        return new BackfillSummary(
            DocumentsScanned: scanned,
            SkippedWithLiveHistory: skippedLive,
            DocumentsBackfilled: backfilled,
            RowsPlanned: plannedCount,
            RowsInserted: inserted,
            RowsDeleted: deleted,
            ApproximateRows: approximate,
            Batches: batches,
            DryRun: dryRun);
    }

    private async Task<HashSet<int>> LoadLiveDocsAsync(int[] batch, CancellationToken ct)
    {
        var sources = await _db.DocumentStatusHistories.AsNoTracking()
            .Where(h => batch.Contains(h.DocumentId))
            .Select(h => new { h.DocumentId, h.Source })
            .ToListAsync(ct);
        return sources
            .Where(h => h.Source != DocumentStatusHistorySourceCatalog.Backfill)
            .Select(h => h.DocumentId)
            .ToHashSet();
    }

    private BatchPlan PlanBatch(
        IReadOnlyList<Document> docs,
        HashSet<int> liveDocs,
        IReadOnlyDictionary<int, IReadOnlyList<DocumentOccurrence>> occurrencesByDoc,
        IReadOnlyDictionary<int, IReadOnlyList<StatusAuditChange>> auditByDoc,
        DateTime nowUtc)
    {
        var rebuildIds = new List<int>();
        var rows = new List<DocumentStatusHistory>();
        var skipped = 0;
        var backfilled = 0;
        var plannedCount = 0;
        var approximate = 0;

        foreach (var document in docs)
        {
            if (liveDocs.Contains(document.Id))
            {
                skipped++;
                continue;
            }

            rebuildIds.Add(document.Id);
            var planned = DocumentStatusHistoryBackfillPlanner.Plan(
                document,
                occurrencesByDoc.GetValueOrDefault(document.Id) ?? Array.Empty<DocumentOccurrence>(),
                auditByDoc.GetValueOrDefault(document.Id) ?? Array.Empty<StatusAuditChange>(),
                document.SourceDelegation?.ReturnDate,
                _timeZone,
                nowUtc);

            var details = DocumentStatusHistoryDetails.Build(
                document, DocumentStatusSnapshot.Capture(document));

            foreach (var row in planned)
            {
                plannedCount++;
                if (row.Confidence == DocumentStatusHistoryConfidenceCatalog.Approximate)
                    approximate++;

                rows.Add(new DocumentStatusHistory
                {
                    DocumentId = document.Id,
                    EffectiveDate = row.EffectiveDate,
                    RecordedAt = nowUtc,
                    FromBucket = row.FromBucket,
                    ToBucket = row.ToBucket,
                    FromExecStatus = row.Before.ExecStatus,
                    ToExecStatus = row.After.ExecStatus,
                    FromExecSubStatus = row.Before.ExecSubStatus,
                    ToExecSubStatus = row.After.ExecSubStatus,
                    FromExecutedStatus = row.Before.ExecutedStatus,
                    ToExecutedStatus = row.After.ExecutedStatus,
                    Side = row.After.Side,
                    SourceDelegationId = row.After.SourceDelegationId,
                    Source = DocumentStatusHistorySourceCatalog.Backfill,
                    Confidence = row.Confidence,
                    OccurrenceId = row.OccurrenceId,
                    Reason = row.Reason,
                    Details = details,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                });
            }

            backfilled++;
        }

        return new BatchPlan(rebuildIds, rows, skipped, backfilled, plannedCount, approximate);
    }

    private sealed record BatchPlan(
        List<int> RebuildIds,
        List<DocumentStatusHistory> Rows,
        int SkippedLive,
        int Backfilled,
        int Planned,
        int Approximate);

    private async Task<Dictionary<int, IReadOnlyList<StatusAuditChange>>> LoadAuditChangesAsync(
        int[] batch, CancellationToken ct)
    {
        var rows = await (
            from change in _db.DocumentFieldChanges.AsNoTracking()
            join audit in _db.AuditLogs.AsNoTracking() on change.AuditLogId equals audit.Id
            where batch.Contains(change.DocumentId)
                && (change.FieldKey == nameof(Document.ExecStatus)
                    || change.FieldKey == nameof(Document.ExecSubStatus)
                    || change.FieldKey == nameof(Document.ExecutedStatus))
            select new
            {
                change.DocumentId,
                change.AuditLogId,
                audit.Timestamp,
                change.FieldKey,
                change.NewValue,
            }).ToListAsync(ct);

        return rows
            .GroupBy(r => r.DocumentId)
            .ToDictionary(
                docGroup => docGroup.Key,
                docGroup => (IReadOnlyList<StatusAuditChange>)docGroup
                    .GroupBy(r => r.AuditLogId)
                    .Select(auditGroup =>
                    {
                        var hasExec = false;
                        string? exec = null;
                        var hasSub = false;
                        string? sub = null;
                        var hasExecuted = false;
                        string? executed = null;
                        foreach (var row in auditGroup)
                        {
                            switch (row.FieldKey)
                            {
                                case nameof(Document.ExecStatus):
                                    hasExec = true;
                                    exec = row.NewValue;
                                    break;
                                case nameof(Document.ExecSubStatus):
                                    hasSub = true;
                                    sub = row.NewValue;
                                    break;
                                case nameof(Document.ExecutedStatus):
                                    hasExecuted = true;
                                    executed = row.NewValue;
                                    break;
                            }
                        }
                        return new StatusAuditChange(
                            auditGroup.Key,
                            auditGroup.First().Timestamp,
                            hasExec, exec, hasSub, sub, hasExecuted, executed);
                    })
                    .OrderBy(c => c.TimestampUtc)
                    .ToList());
    }

    /// <summary>
    /// التحقق الإلزامي للفترة الجديدة (خطة §3.5/F9): لكل ملف دخل أو تغيّرت حالته بعد تاريخ
    /// التفعيل، آخر صف تاريخي (غير مُصحَّح و≤ اليوم المحلي) يجب أن يطابق الحالة الحالية
    /// في <c>Documents</c> (السلّة والحالات الخام). الملفات الأقدم تُتخطى وتُعدّ تقديرية.
    /// </summary>
    public async Task<HistoryVerificationSummary> VerifyAsync(
        DateOnly activationDate, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(
            DocumentTemporal.ToLocalDate(_clock.GetUtcNow().UtcDateTime, _timeZone));

        var documents = await _db.Documents.AsNoTracking()
            .Select(d => new VerifyDocument
            {
                Id = d.Id,
                IsDraft = d.IsDraft,
                GeneralEntitySide = d.GeneralEntitySide,
                ExecStatus = d.ExecStatus,
                ExecSubStatus = d.ExecSubStatus,
                ExecutedStatus = d.ExecutedStatus,
                SourceDelegationId = d.SourceDelegationId,
                CreatedAt = d.CreatedAt,
                FileReceiptDate = d.FileReceiptDate,
                InterventionDate = d.InterventionDate,
                RegistrationDateParsed = d.RegistrationDate != null
                    ? d.RegistrationDate.DateParsed
                    : null,
            })
            .ToListAsync(ct);

        // F9 (بعد المراجعة): كل ملف تغيّر بعد التفعيل مرشّح — بما فيه ملف قديم دخوله قبل
        // التفعيل وله صف/وقعة/تدقيق بتاريخ ≥ التفعيل. ولا يُقبل صف backfill وحده دليلًا.
        var historyAfterActivation = (await _db.DocumentStatusHistories.AsNoTracking()
                .Where(h => h.EffectiveDate >= activationDate)
                .Select(h => h.DocumentId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var occurrenceDates = await _db.DocumentOccurrences.AsNoTracking()
            .Where(o => o.EventDate != null)
            .Select(o => new { o.DocumentId, o.EventDate })
            .ToListAsync(ct);
        var occurrenceDocsAfterActivation = occurrenceDates
            .Where(o => LocalDate(o.EventDate!.Value) >= activationDate)
            .Select(o => o.DocumentId)
            .ToHashSet();

        var auditDates = await (
            from change in _db.DocumentFieldChanges.AsNoTracking()
            join audit in _db.AuditLogs.AsNoTracking() on change.AuditLogId equals audit.Id
            where change.FieldKey == nameof(Document.ExecStatus)
                || change.FieldKey == nameof(Document.ExecSubStatus)
                || change.FieldKey == nameof(Document.ExecutedStatus)
            select new { change.DocumentId, audit.Timestamp }).ToListAsync(ct);
        var auditDocsAfterActivation = auditDates
            .Where(a => LocalDate(a.Timestamp) >= activationDate)
            .Select(a => a.DocumentId)
            .ToHashSet();

        var candidates = documents
            .Where(d => d.EntryDate(_timeZone) >= activationDate
                || historyAfterActivation.Contains(d.Id)
                || occurrenceDocsAfterActivation.Contains(d.Id)
                || auditDocsAfterActivation.Contains(d.Id))
            .ToList();

        var candidateIds = candidates.Select(d => d.Id).ToList();
        var historyRows = await _db.DocumentStatusHistories.AsNoTracking()
            .Where(h => candidateIds.Contains(h.DocumentId)
                && h.SupersedesId == null
                && h.EffectiveDate <= today)
            .OrderBy(h => h.DocumentId)
            .ThenBy(h => h.EffectiveDate)
            .ThenBy(h => h.RecordedAt)
            .ThenBy(h => h.Id)
            .Select(h => new
            {
                h.DocumentId,
                h.ToBucket,
                h.ToExecStatus,
                h.ToExecSubStatus,
                h.ToExecutedStatus,
                h.Source,
                h.EffectiveDate,
            })
            .ToListAsync(ct);
        var latest = historyRows
            .GroupBy(h => h.DocumentId)
            .ToDictionary(g => g.Key, g => g.Last());

        var failures = new List<HistoryVerificationFailure>();
        foreach (var document in candidates)
        {
            var expected = document.Snapshot();
            var expectedBucket = DocumentStatsBucketCatalog.Key(expected.Classify().Bucket);

            if (!latest.TryGetValue(document.Id, out var row))
            {
                failures.Add(new HistoryVerificationFailure(
                    document.Id, expectedBucket, null, "لا يوجد صف تاريخي ضمن الفترة الجديدة"));
                continue;
            }

            if (row.Source == DocumentStatusHistorySourceCatalog.Backfill)
            {
                failures.Add(new HistoryVerificationFailure(
                    document.Id, expectedBucket, row.ToBucket,
                    $"آخر صف للفترة الجديدة مصدره backfill بتاريخ {row.EffectiveDate:yyyy-MM-dd} — "
                    + "لا إثبات أن الكاتب الحيّ يسجّل هذه الفترة"));
                continue;
            }

            var bucketMismatch = !string.Equals(row.ToBucket, expectedBucket, StringComparison.Ordinal);
            var statusMismatch =
                !string.Equals(row.ToExecStatus ?? string.Empty, expected.ExecStatus ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(row.ToExecSubStatus ?? string.Empty, expected.ExecSubStatus ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(row.ToExecutedStatus ?? string.Empty, expected.ExecutedStatus ?? string.Empty, StringComparison.Ordinal);

            if (bucketMismatch || statusMismatch)
            {
                failures.Add(new HistoryVerificationFailure(
                    document.Id,
                    expectedBucket,
                    row.ToBucket,
                    $"آخر صف {row.Source} بتاريخ {row.EffectiveDate:yyyy-MM-dd} "
                    + $"حالاته ({row.ToExecStatus}/{row.ToExecSubStatus}/{row.ToExecutedStatus}) "
                    + $"لا تطابق الحالة الحالية ({expected.ExecStatus}/{expected.ExecSubStatus}/{expected.ExecutedStatus})"));
            }
        }

        return new HistoryVerificationSummary(
            CheckedDocuments: candidates.Count,
            FailedDocuments: failures.Count,
            SkippedOldDocuments: documents.Count - candidates.Count,
            Failures: failures);
    }

    private DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(utc, _timeZone));

    private sealed class VerifyDocument
    {
        public int Id { get; init; }
        public bool IsDraft { get; init; }
        public string GeneralEntitySide { get; init; } = GeneralEntitySideCatalog.Applicant;
        public string? ExecStatus { get; init; }
        public string? ExecSubStatus { get; init; }
        public string? ExecutedStatus { get; init; }
        public int? SourceDelegationId { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? FileReceiptDate { get; init; }
        public DateTime? InterventionDate { get; init; }
        public DateTime? RegistrationDateParsed { get; init; }

        public DocumentStatusSnapshot Snapshot() => new(
            IsDraft, ExecStatus, ExecSubStatus, ExecutedStatus, GeneralEntitySide, SourceDelegationId);

        public DateOnly EntryDate(TimeZoneInfo timeZone)
        {
            if (SourceDelegationId is not null)
                return DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(CreatedAt, timeZone));

            DateTime value;
            if (GeneralEntitySideCatalog.IsExecutedLike(GeneralEntitySide))
                value = FileReceiptDate ?? CreatedAt;
            else if (GeneralEntitySideCatalog.IsIntervener(GeneralEntitySide))
                value = InterventionDate ?? CreatedAt;
            else
                value = RegistrationDateParsed ?? CreatedAt;

            return DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(value, timeZone));
        }
    }
}
