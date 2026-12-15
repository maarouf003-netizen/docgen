using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// مخطط التعبئة الرجعية (خطة §3.5): بناء خط زمني best-effort من الحقول القانونية والوقوعات
/// وسجل التدقيق، بترتيب زمني ووسم دقة مناسب، مع ضمان مطابقة آخر صف للحالة الحالية.
/// </summary>
public class DocumentStatusHistoryBackfillPlannerTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

    private static List<PlannedStatusHistoryRow> Plan(
        Document document,
        IReadOnlyList<DocumentOccurrence>? occurrences = null,
        IReadOnlyList<StatusAuditChange>? audit = null,
        DateTime? delegationReturnDate = null)
        => DocumentStatusHistoryBackfillPlanner.Plan(
            document, occurrences ?? Array.Empty<DocumentOccurrence>(),
            audit ?? Array.Empty<StatusAuditChange>(),
            delegationReturnDate, TestClock.TimeZone, NowUtc);

    private static Document Applicant(DateTime registrationUtc) => new()
    {
        Id = 1,
        GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        IsDraft = false,
        CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
        RegistrationDate = new DocumentRegistrationDate
        {
            DocumentId = 1,
            DateParsed = registrationUtc,
        },
    };

    [Fact]
    public void SettlementFromLegalField_GeneratesEntryThenExecutedAtLegalDate()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "10/8/2026";

        var rows = Plan(doc);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 1), rows[0].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[0].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 10), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, rows[1].Confidence);
    }

    [Fact]
    public void SettlementOccurrence_UsesLegalDateFromDetails_NotEventUtcNow()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        var occurrence = new DocumentOccurrence
        {
            Id = 7,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Settled,
            Source = OccurrenceSourceCatalog.System,
            EventDate = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"baraetDate\":\"1/8/2026\"}",
        };

        var rows = Plan(doc, new[] { occurrence });

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 8, 1), rows[1].EffectiveDate);
        Assert.Equal(7, rows[1].OccurrenceId);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, rows[1].Confidence);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
    }

    [Fact]
    public void ExecutedLike_ExecutedWithoutOccurrence_ExecutedAtExecutionDate()
    {
        var doc = new Document
        {
            Id = 2,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            FileReceiptDate = new DateTime(2026, 6, 5, 9, 0, 0, DateTimeKind.Utc),
            ExecutedStatus = ExecutedStatusCatalog.Executed,
            ExecutedExecutionDate = new DateTime(2026, 8, 10, 9, 0, 0, DateTimeKind.Utc),
        };

        var rows = Plan(doc);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 5), rows[0].EffectiveDate);
        Assert.Equal(new DateOnly(2026, 8, 10), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, rows[1].Confidence);
    }

    [Fact]
    public void StruckOffThenRenewal_GeneratesStruckThenCirculating()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var occurrences = new[]
        {
            new DocumentOccurrence
            {
                Id = 1, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.StruckOff,
                EventDate = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            new DocumentOccurrence
            {
                Id = 2, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.Renewal,
                EventDate = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
            },
        };

        var rows = Plan(doc, occurrences);

        Assert.Equal(3, rows.Count);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.StruckOff), rows[1].ToBucket);
        Assert.Equal(new DateOnly(2026, 7, 1), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[2].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 1), rows[2].EffectiveDate);
    }

    [Fact]
    public void DraftOnly_SingleDraftRowAtCreation()
    {
        var doc = Applicant(new DateTime(2026, 7, 15, 0, 0, 0, DateTimeKind.Utc));
        doc.IsDraft = true;

        var rows = Plan(doc);

        var row = Assert.Single(rows);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Draft), row.ToBucket);
        Assert.Equal(new DateOnly(2026, 6, 1), row.EffectiveDate);
    }

    [Fact]
    public void AuditFallback_AppendsApproximateTransition_WhenNoOccurrence()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 5,
                TimestampUtc: new DateTime(2026, 7, 1, 21, 0, 0, DateTimeKind.Utc), // 2/7 محليًا
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.Deferred,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, audit: audit);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 7, 2), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, rows[1].Confidence);
    }

    [Fact]
    public void AuditChange_MatchingOccurrenceTarget_IsDeduplicated()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        var occurrence = new DocumentOccurrence
        {
            Id = 7,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Settled,
            EventDate = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"baraetDate\":\"1/8/2026\"}",
        };
        var audit = new[]
        {
            new StatusAuditChange(
                // 31/7 21:00 UTC = 1/8 00:00 محليًا: يسبق ترتيب الوقعة (القانوني 1/8 00:00)
                // كي يظهر صف التدقيق مستقلًا فعلًا لو أُبطل الـdedupe.
                AuditLogId: 5, TimestampUtc: new DateTime(2026, 7, 31, 21, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, new[] { occurrence }, audit);

        Assert.Equal(2, rows.Count);
        Assert.Equal(7, rows[1].OccurrenceId);
        Assert.Equal(new DateOnly(2026, 8, 1), rows[1].EffectiveDate);
        Assert.DoesNotContain(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
    }

    [Fact]
    public void Dedupe_ComparesAuditDateWithOccurrenceEventDate_EvenWhenLegalDateDiffers()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "15/8/2026";
        var occurrence = new DocumentOccurrence
        {
            Id = 7,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Settled,
            // EventDate محليًا 1/8، بينما التاريخ القانوني 15/8: التدقيق يطابق EventDate فقط
            // ويسبق ترتيب الوقعة (القانوني 15/8) كي تظهر الطفرة لو أُزيلت المقارنة.
            EventDate = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"baraetDate\":\"15/8/2026\"}",
        };
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 15,
                TimestampUtc: new DateTime(2026, 8, 1, 6, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, new[] { occurrence }, audit);

        Assert.Equal(2, rows.Count);
        Assert.Equal(7, rows[1].OccurrenceId);
        Assert.Equal(new DateOnly(2026, 8, 15), rows[1].EffectiveDate);
        Assert.DoesNotContain(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
    }

    [Fact]
    public void Dedupe_MatchesOccurrenceLegalDateWithinWindow_WhenEventDateDiffers()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "2/8/2026";
        var occurrence = new DocumentOccurrence
        {
            Id = 8,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Settled,
            // EventDate بعيد (20/8)، والتاريخ القانوني 2/8 يطابق تاريخ التدقيق (1/8) ضمن
            // نافذة يوم؛ التدقيق يسبق ترتيب الوقعة (2/8 00:00) كي يظهر لو أُزيلت المقارنة.
            EventDate = new DateTime(2026, 8, 20, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"baraetDate\":\"2/8/2026\"}",
        };
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 16,
                TimestampUtc: new DateTime(2026, 8, 1, 6, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, new[] { occurrence }, audit);

        Assert.Equal(2, rows.Count);
        Assert.Equal(8, rows[1].OccurrenceId);
        Assert.Equal(new DateOnly(2026, 8, 2), rows[1].EffectiveDate);
        Assert.DoesNotContain(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
    }

    [Fact]
    public void Dedupe_EmptyExecStatus_TargetKeyDeduplicatesRevertAudit()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.None;
        var occurrences = new[]
        {
            new DocumentOccurrence
            {
                Id = 1, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.Deferred,
                EventDate = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
                Details = "{\"tarithDate\":\"1/7/2026\"}",
            },
            new DocumentOccurrence
            {
                // بلا Details: SortUtc = EventDate (2/8 09:00 UTC) بعد التدقيق (2/8 06:00 UTC)
                // كي يظهر صف التدقيق مستقلًا لو غاب مفتاح E:"".
                Id = 2, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.Revert,
                EventDate = new DateTime(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc),
            },
        };
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 21,
                TimestampUtc: new DateTime(2026, 8, 2, 6, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: null,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, occurrences, audit);

        var revertRow = Assert.Single(rows, r => r.EffectiveDate == new DateOnly(2026, 8, 2));
        Assert.Equal(2, revertRow.OccurrenceId);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), revertRow.ToBucket);
        Assert.DoesNotContain(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
    }

    [Fact]
    public void Dedupe_EmptyExecutedStatus_TargetKeyDeduplicatesRenewalAudit()
    {
        var doc = new Document
        {
            Id = 3,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            FileReceiptDate = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            ExecutedStatus = ExecutedStatusCatalog.None,
        };
        var occurrences = new[]
        {
            new DocumentOccurrence
            {
                Id = 31, DocumentId = 3, OccurrenceType = OccurrenceTypeCatalog.StruckOff,
                EventDate = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
            },
            new DocumentOccurrence
            {
                Id = 32, DocumentId = 3, OccurrenceType = OccurrenceTypeCatalog.Renewal,
                EventDate = new DateTime(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc),
            },
        };
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 22,
                TimestampUtc: new DateTime(2026, 8, 2, 6, 0, 0, DateTimeKind.Utc),
                HasExecStatus: false, ExecStatus: null,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: true, ExecutedStatus: null),
        };

        var rows = Plan(doc, occurrences, audit);

        var renewalRow = Assert.Single(rows, r => r.EffectiveDate == new DateOnly(2026, 8, 2));
        Assert.Equal(32, renewalRow.OccurrenceId);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), renewalRow.ToBucket);
        Assert.DoesNotContain(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
    }

    [Fact]
    public void DelegationTarget_Executed_BaseAtCreationThenExecutedAtReturnDate()
    {
        var doc = Applicant(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        doc.SourceDelegationId = 11;
        doc.ExecStatus = ExecutionStatusCatalog.DelegationExecuted;

        var rows = Plan(doc, delegationReturnDate: new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(2, rows.Count);
        // أساس المناب CreatedAt (6/1) لا تاريخ القيد (7/1).
        Assert.Equal(new DateOnly(2026, 6, 1), rows[0].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[0].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 15), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
    }

    [Fact]
    public void UnknownStatus_IsClassifiedUnknown_NotCirculating()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = "حالة شاذة";

        var rows = Plan(doc);

        Assert.Equal(2, rows.Count);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Unknown), rows[^1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, rows[^1].Confidence);
    }

    [Fact]
    public void EventBeforeEntry_IsClampedToEntryApproximate()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "1/5/2026";
        var occurrence = new DocumentOccurrence
        {
            Id = 3,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Settled,
            EventDate = new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"baraetDate\":\"1/5/2026\"}",
        };

        var rows = Plan(doc, new[] { occurrence });

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 1), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, rows[1].Confidence);
    }

    [Fact]
    public void ForcibleWithoutSubStatus_DoesNotAssumeFullyExecuted()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        doc.TarithDate = "1/9/2026";
        var occurrence = new DocumentOccurrence
        {
            Id = 4,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Forcible,
            EventDate = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"forcedExecutionDate\":\"1/7/2026\"}",
        };

        var rows = Plan(doc, new[] { occurrence });

        Assert.Equal(3, rows.Count);
        var forcible = Assert.Single(rows, r => r.OccurrenceId == 4);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Unknown), forcible.ToBucket);
        Assert.Equal("غير معروف", forcible.After.ExecSubStatus);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[^1].ToBucket);
    }

    [Fact]
    public void AuditExecSubStatus_IsApplied()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        doc.ExecSubStatus = ExecutionStatusCatalog.SubFullyExecuted;
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 9,
                TimestampUtc: new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.ExecutedForcibly,
                HasExecSubStatus: true, ExecSubStatus: ExecutionStatusCatalog.SubPartiallyExecuted,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, audit: audit);

        // صف التدقيق الجزئي (متداول) ثم صف الحالة الحالية الكاملة (منفذ).
        Assert.Contains(rows, r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal)
            && r.ToBucket == DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating));
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[^1].ToBucket);
    }

    [Fact]
    public void Dedupe_SameTargetFarDate_KeepsAuditEvent()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "1/9/2026";
        var occurrences = new[]
        {
            new DocumentOccurrence
            {
                Id = 1, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.Settled,
                EventDate = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
                Details = "{\"baraetDate\":\"1/7/2026\"}",
            },
            new DocumentOccurrence
            {
                Id = 2, DocumentId = 1, OccurrenceType = OccurrenceTypeCatalog.Revert,
                EventDate = new DateTime(2026, 7, 8, 9, 0, 0, DateTimeKind.Utc),
                Details = "{\"sayerDate\":\"1/8/2026\"}",
            },
        };
        var audit = new[]
        {
            new StatusAuditChange(
                AuditLogId: 11,
                TimestampUtc: new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc),
                HasExecStatus: true, ExecStatus: ExecutionStatusCatalog.ExecutedBySettlement,
                HasExecSubStatus: false, ExecSubStatus: null,
                HasExecutedStatus: false, ExecutedStatus: null),
        };

        var rows = Plan(doc, occurrences, audit);

        var auditRow = Assert.Single(rows,
            r => r.Reason.Contains("سجل التدقيق", StringComparison.Ordinal));
        Assert.Equal(new DateOnly(2026, 9, 1), auditRow.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), auditRow.ToBucket);
    }

    [Fact]
    public void NonDraftRegisteredLater_IsBestEffortSingleCirculatingAtEntry()
    {
        // ملحق أ يذكر Draft ثم Circulating، لكن التعبئة best-effort لا تعرف وجود مسودة سابقة
        // بلا أثر؛ الوثيقة الحالية غير مسودة ⇒ صف دخول واحد عند تاريخ القيد (موثّق).
        var doc = Applicant(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);

        var rows = Plan(doc);

        var row = Assert.Single(rows);
        Assert.Equal(new DateOnly(2026, 7, 1), row.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), row.ToBucket);
    }

    [Fact]
    public void CurrentStateMismatchAfterLastOccurrence_AppendsFinalRowMatchingCurrent()
    {
        var doc = Applicant(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        doc.TarithDate = "1/9/2026";
        var occurrence = new DocumentOccurrence
        {
            Id = 1,
            DocumentId = 1,
            OccurrenceType = OccurrenceTypeCatalog.Revert,
            EventDate = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc),
            Details = "{\"sayerDate\":\"1/8/2026\"}",
        };

        var rows = Plan(doc, new[] { occurrence });

        // الرجوع من متداول إلى متداول لا يغيّر السلّة (يُتجاهل)، ثم تُضاف الحالة الحالية.
        Assert.Equal(2, rows.Count);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[^1].ToBucket);
        Assert.Equal(new DateOnly(2026, 9, 1), rows[^1].EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, rows[^1].Confidence);
    }
}
