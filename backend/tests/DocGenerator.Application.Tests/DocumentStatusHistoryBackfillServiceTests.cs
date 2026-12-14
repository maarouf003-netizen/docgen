using DocGenerator.Application.Common;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Application.Tests;

/// <summary>
/// تكامل أداة التعبئة الرجعية والتحقق (خطة §3.5 — المرحلة 2): بناء الخط الزمني من الحقول
/// القانونية/الوقوعات/التدقيق، idempotency، تخطي ما له سجل حي، ورفض فروقات الفترة الجديدة.
/// </summary>
public class DocumentStatusHistoryBackfillServiceTests : PostgresDbTest
{
    private readonly DocumentStatusHistoryBackfillService _service;

    public DocumentStatusHistoryBackfillServiceTests()
    {
        _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" });
        _db.Users.Add(new User
        {
            Username = "lawyer1",
            FullName = "محامي",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        _db.SaveChanges();
        _service = new DocumentStatusHistoryBackfillService(
            _db, TestClock.Provider, TestClock.TimeZone);
    }

    private async Task<Document> SeedApplicantAsync(
        string execStatus = ExecutionStatusCatalog.ExecutedBySettlement,
        string? baraetDate = "1/7/2026",
        DateTime? createdAt = null)
    {
        var created = createdAt ?? new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            CreatedById = 1,
            BranchId = 1,
            IsDraft = false,
            FileNumber = "1001",
            FileYear = "2026",
            Court = "دمشق",
            ExecStatus = execStatus,
            BaraetDate = baraetDate,
            CreatedAt = created,
            UpdatedAt = created,
            RegistrationDate = new DocumentRegistrationDate
            {
                Date = "1/6/2026",
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    private async Task AddHistoryAsync(
        int documentId,
        string toBucket,
        string? toExecStatus,
        string? toExecSubStatus,
        string? toExecutedStatus,
        DateOnly effectiveDate,
        string source)
    {
        _db.DocumentStatusHistories.Add(new DocumentStatusHistory
        {
            DocumentId = documentId,
            EffectiveDate = effectiveDate,
            RecordedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            ToBucket = toBucket,
            ToExecStatus = toExecStatus,
            ToExecSubStatus = toExecSubStatus,
            ToExecutedStatus = toExecutedStatus,
            Side = GeneralEntitySideCatalog.Applicant,
            Source = source,
            Confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }

    private async Task AddOccurrenceAsync(
        int documentId,
        string occurrenceType,
        DateTime eventDate,
        string? details = null)
    {
        _db.DocumentOccurrences.Add(new DocumentOccurrence
        {
            DocumentId = documentId,
            OccurrenceType = occurrenceType,
            Source = OccurrenceSourceCatalog.System,
            EventDate = eventDate,
            Details = details,
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Backfill_BuildsTimeline_IsIdempotent_AndVerificationPasses()
    {
        var doc = await SeedApplicantAsync();

        var first = await _service.BackfillAsync(batchSize: 10, dryRun: false);
        Assert.Equal(1, first.DocumentsBackfilled);
        Assert.Equal(2, first.RowsInserted);
        Assert.Equal(0, first.RowsDeleted);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderBy(h => h.EffectiveDate).ThenBy(h => h.Id)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(DocumentStatusHistorySourceCatalog.Backfill, r.Source));
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[0].ToBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
        Assert.Equal(new DateOnly(2026, 7, 1), rows[1].EffectiveDate);

        var verification = await _service.VerifyAsync(new DateOnly(2026, 8, 1));
        Assert.Equal(0, verification.CheckedDocuments);
        Assert.Equal(1, verification.SkippedOldDocuments);
        Assert.Equal(0, verification.FailedDocuments);
        Assert.Empty(verification.Failures);

        var second = await _service.BackfillAsync(batchSize: 10, dryRun: false);
        Assert.Equal(2, second.RowsDeleted);
        Assert.Equal(2, second.RowsInserted);
        Assert.Equal(2, await _db.DocumentStatusHistories.CountAsync(h => h.DocumentId == doc.Id));
    }

    [PostgresFact]
    public async Task Backfill_SkipsDocumentThatAlreadyHasLiveHistory()
    {
        var doc = await SeedApplicantAsync();
        _db.DocumentStatusHistories.Add(new DocumentStatusHistory
        {
            DocumentId = doc.Id,
            EffectiveDate = new DateOnly(2026, 6, 1),
            RecordedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
            Side = GeneralEntitySideCatalog.Applicant,
            Source = DocumentStatusHistorySourceCatalog.Manual,
            Confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var result = await _service.BackfillAsync(batchSize: 10, dryRun: false);

        Assert.Equal(1, result.SkippedWithLiveHistory);
        Assert.Equal(0, result.RowsInserted);
        var rows = await _db.DocumentStatusHistories.Where(h => h.DocumentId == doc.Id).ToListAsync();
        Assert.Single(rows);
        Assert.Equal(DocumentStatusHistorySourceCatalog.Manual, rows[0].Source);
    }

    [PostgresFact]
    public async Task Backfill_DryRun_WritesNothing()
    {
        var doc = await SeedApplicantAsync();

        var result = await _service.BackfillAsync(batchSize: 10, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Equal(2, result.RowsPlanned);
        Assert.Equal(0, result.RowsInserted);
        Assert.Equal(0, await _db.DocumentStatusHistories.CountAsync(h => h.DocumentId == doc.Id));
    }

    [PostgresFact]
    public async Task Verify_FailsWhenCurrentStateDiffersFromLatestHistory()
    {
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null, new DateOnly(2026, 6, 1),
            DocumentStatusHistorySourceCatalog.Manual);

        var tracked = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        tracked.ExecStatus = ExecutionStatusCatalog.Deferred;
        tracked.TarithDate = "1/8/2026";
        await _db.SaveChangesAsync();

        var verification = await _service.VerifyAsync(new DateOnly(2026, 6, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(1, verification.FailedDocuments);
        var failure = Assert.Single(verification.Failures);
        Assert.Equal(doc.Id, failure.DocumentId);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), failure.ExpectedBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), failure.ActualBucket);
    }

    [PostgresFact]
    public async Task Verify_NewPeriod_PassesWithLiveHistory()
    {
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null, new DateOnly(2026, 6, 1),
            DocumentStatusHistorySourceCatalog.Manual);

        var verification = await _service.VerifyAsync(new DateOnly(2026, 6, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(0, verification.FailedDocuments);
    }

    [PostgresFact]
    public async Task Verify_NewPeriod_FailsWhenGoverningRowIsBackfillOnly()
    {
        await SeedApplicantAsync();
        await _service.BackfillAsync(batchSize: 10, dryRun: false);

        var verification = await _service.VerifyAsync(new DateOnly(2026, 6, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(1, verification.FailedDocuments);
        var failure = Assert.Single(verification.Failures);
        Assert.Contains("backfill", failure.Detail, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Verify_OldDocumentChangedAfterActivation_IsChecked()
    {
        // ملف دخوله قبل التفعيل لكن حالته تغيّرت بعده (صف تاريخي ≥ التفعيل): يجب أن يُفحص.
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
            null, null, null, new DateOnly(2026, 6, 1), DocumentStatusHistorySourceCatalog.Manual);
        await AddHistoryAsync(doc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null, new DateOnly(2026, 7, 5),
            DocumentStatusHistorySourceCatalog.Manual);

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(0, verification.FailedDocuments);

        // ولو كان الصف الحاكم backfill تاريخه بعد التفعيل ⇒ فشل (B2).
        var backfillDoc = await SeedApplicantAsync();
        await AddHistoryAsync(backfillDoc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null, new DateOnly(2026, 7, 5),
            DocumentStatusHistorySourceCatalog.Backfill);
        var failed = await _service.VerifyAsync(new DateOnly(2026, 7, 1));
        Assert.Equal(1, failed.FailedDocuments);
        Assert.Contains("backfill", failed.Failures[0].Detail, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Verify_FailsOnBucketOnlyMismatch()
    {
        // حالات فارغة متطابقة لكن السلّة مختلفة: الحالية مسودة والصف التاريخي «متداول».
        var doc = await SeedApplicantAsync(execStatus: string.Empty, baraetDate: null);
        var tracked = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        tracked.IsDraft = true;
        await _db.SaveChangesAsync();
        await AddHistoryAsync(doc.Id, DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
            null, null, null, new DateOnly(2026, 6, 1), DocumentStatusHistorySourceCatalog.Manual);

        var verification = await _service.VerifyAsync(new DateOnly(2026, 6, 1));

        Assert.Equal(1, verification.FailedDocuments);
        var failure = Assert.Single(verification.Failures);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Draft), failure.ExpectedBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), failure.ActualBucket);
    }

    [PostgresFact]
    public async Task Backfill_UsesAuditChange_WhenNoOccurrence()
    {
        var doc = await SeedApplicantAsync(
            execStatus: ExecutionStatusCatalog.Deferred, baraetDate: null);
        _db.AuditLogs.Add(new AuditLog
        {
            Timestamp = new DateTime(2026, 7, 1, 21, 0, 0, DateTimeKind.Utc),
            ActionType = "status",
            DocumentId = doc.Id,
        });
        await _db.SaveChangesAsync();
        var auditId = await _db.AuditLogs.Select(a => a.Id).SingleAsync();
        _db.DocumentFieldChanges.Add(new DocumentFieldChange
        {
            AuditLogId = auditId,
            DocumentId = doc.Id,
            FieldKey = nameof(Document.ExecStatus),
            FieldLabel = "الحالة التنفيذية",
            OldValue = null,
            NewValue = ExecutionStatusCatalog.Deferred,
        });
        await _db.SaveChangesAsync();

        await _service.BackfillAsync(batchSize: 10, dryRun: false);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderBy(h => h.EffectiveDate).ThenBy(h => h.Id)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 7, 2), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, rows[1].Confidence);
    }

    [PostgresTheory]
    [InlineData(OccurrenceTypeCatalog.Intervention)]
    [InlineData(OccurrenceTypeCatalog.CircuitReferred)]
    [InlineData(OccurrenceTypeCatalog.EntityChange)]
    public async Task Verify_OldDocumentWithNonStatusOccurrenceAfterActivation_IsSkipped(string occurrenceType)
    {
        // B2: ملف قديم دخوله قبل التفعيل وله وقعة غير حالة (متدخلة/دائرة/تغيير جهة) بعده
        // لا يُعدّ مرشّحًا للتحقق ولا يُرفض لكون صفه الحاكم backfill قديمًا.
        var doc = await SeedApplicantAsync(
            execStatus: ExecutionStatusCatalog.Deferred, baraetDate: null);
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred),
            ExecutionStatusCatalog.Deferred, null, null,
            new DateOnly(2026, 6, 30), DocumentStatusHistorySourceCatalog.Backfill);
        await AddOccurrenceAsync(doc.Id, occurrenceType,
            new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc));

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(0, verification.CheckedDocuments);
        Assert.Equal(1, verification.SkippedOldDocuments);
        Assert.Equal(0, verification.FailedDocuments);
        Assert.Empty(verification.Failures);
    }

    [PostgresFact]
    public async Task Verify_OldBackfillRowBeforeActivation_WithNewPeriodStatusOccurrence_Fails()
    {
        // B2/F9: رغم أن الحالة الحالية تطابق صف backfill القديم، وقعة تغيير حالة بعد
        // التفعيل تتطلب صفًا حاكمًا حيًّا بتاريخ ≥ التفعيل؛ الصف القديم لا يكفي.
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null,
            new DateOnly(2026, 6, 30), DocumentStatusHistorySourceCatalog.Backfill);
        await AddOccurrenceAsync(doc.Id, OccurrenceTypeCatalog.Settled,
            new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc),
            details: "{\"baraetDate\":\"1/7/2026\"}");

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(1, verification.FailedDocuments);
        Assert.Contains("حي", Assert.Single(verification.Failures).Detail, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Verify_OldLiveRowBeforeActivation_WithNewPeriodStatusOccurrence_Fails()
    {
        // حتى الصف الحيّ إذا كان قبل التفعيل لا يثبت تغيّر حالة وقعت بعده.
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null,
            new DateOnly(2026, 6, 30), DocumentStatusHistorySourceCatalog.Manual);
        await AddOccurrenceAsync(doc.Id, OccurrenceTypeCatalog.Settled,
            new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc),
            details: "{\"baraetDate\":\"1/7/2026\"}");

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(1, verification.FailedDocuments);
        Assert.Contains("حي", Assert.Single(verification.Failures).Detail, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Verify_OldDocumentWithLiveNewPeriodRow_AndStatusOccurrence_Passes()
    {
        // وجود صف حيّ (manual/system) بتاريخ ≥ التفعيل يثبت الفترة الجديدة حتى لملف قديم.
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null,
            new DateOnly(2026, 7, 5), DocumentStatusHistorySourceCatalog.System);
        await AddOccurrenceAsync(doc.Id, OccurrenceTypeCatalog.Settled,
            new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc),
            details: "{\"baraetDate\":\"1/7/2026\"}");

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(0, verification.FailedDocuments);
        Assert.Empty(verification.Failures);
    }

    [PostgresFact]
    public async Task Verify_OldBackfillRowWithinNewPeriod_IsRejected()
    {
        // B2: الصف الحاكم backfill وتاريخه ≥ التفعيل ⇒ رفض صريح (لا إثبات للكاتب الحيّ).
        var doc = await SeedApplicantAsync();
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null,
            new DateOnly(2026, 6, 30), DocumentStatusHistorySourceCatalog.Backfill);
        await AddHistoryAsync(doc.Id,
            DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
            ExecutionStatusCatalog.ExecutedBySettlement, null, null,
            new DateOnly(2026, 7, 5), DocumentStatusHistorySourceCatalog.Backfill);
        await AddOccurrenceAsync(doc.Id, OccurrenceTypeCatalog.Settled,
            new DateTime(2026, 7, 5, 9, 0, 0, DateTimeKind.Utc),
            details: "{\"baraetDate\":\"1/7/2026\"}");

        var verification = await _service.VerifyAsync(new DateOnly(2026, 7, 1));

        Assert.Equal(1, verification.CheckedDocuments);
        Assert.Equal(1, verification.FailedDocuments);
        Assert.Contains("backfill", Assert.Single(verification.Failures).Detail, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Backfill_DelegationTarget_SetsCompletionAtReturnDate()
    {
        var source = await SeedApplicantAsync(execStatus: string.Empty, baraetDate: null);
        var delegation = new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            ReturnDate = new DateTime(2026, 7, 15, 0, 0, 0, DateTimeKind.Utc),
            Status = DelegationStatusCatalog.Registered,
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.DocumentDelegations.Add(delegation);
        await _db.SaveChangesAsync();

        var target = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            CreatedById = 1,
            BranchId = 1,
            IsDraft = false,
            FileType = FileTypeCatalog.Delegation,
            SourceDelegationId = delegation.Id,
            ExecStatus = ExecutionStatusCatalog.DelegationExecuted,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
        };
        _db.Documents.Add(target);
        await _db.SaveChangesAsync();

        await _service.BackfillAsync(batchSize: 10, dryRun: false);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == target.Id)
            .OrderBy(h => h.EffectiveDate).ThenBy(h => h.Id)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 7, 15), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
    }
}
