using System.Text.Json;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات وحدة لكاتب سجل الحالات: الترتيب الزمني للخط الابتدائي (ملحق أ)، وقصّ التاريخ
/// الشاذ إلى تاريخ الدخول (approximate)، وعدم كتابة صف بلا تغيير. لا تحتاج قاعدة بيانات.
/// </summary>
public class DocumentStatusHistoryWriterTests
{
    private static DocumentStatusHistoryWriter NewWriter(out FakeHistoryRepository repository)
    {
        repository = new FakeHistoryRepository();
        return new DocumentStatusHistoryWriter(repository, TestClock.Provider, TestClock.TimeZone);
    }

    private static Document Applicant(DateTime registrationDate) => new()
    {
        Id = 10,
        GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        IsDraft = false,
        CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
        RegistrationDate = new DocumentRegistrationDate
        {
            DocumentId = 10,
            DateParsed = DateTime.SpecifyKind(registrationDate, DateTimeKind.Utc),
        },
    };

    [Fact]
    public async Task RecordTransition_WritesFromAndToBuckets_WithLegalDate()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "1/8/2026";
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 8, 1)));

        Assert.NotNull(row);
        Assert.Equal(new DateOnly(2026, 8, 1), row!.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), row.FromBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), row.ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, row.Confidence);
        Assert.Single(repository.Items);
    }

    [Fact]
    public async Task RecordTransition_ClampsDateBeforeEntry_AndMarksApproximate()
    {
        var writer = NewWriter(out _);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 5, 1)));

        Assert.NotNull(row);
        Assert.Equal(new DateOnly(2026, 6, 1), row!.EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, row.Confidence);
    }

    [Fact]
    public async Task RecordTransition_WithNoStatusChange_WritesNothing()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));

        var row = await writer.RecordTransitionAsync(
            doc, DocumentStatusSnapshot.Capture(doc),
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 8, 1)));

        Assert.Null(row);
        Assert.Empty(repository.Items);
    }

    [Fact]
    public async Task InitialTimeline_RegisteredInJuneExecutedInAugust_KeepsExecutionOutOfJune()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        doc.BaraetDate = "10/8/2026";

        await writer.RecordInitialTimelineAsync(doc);

        Assert.Equal(2, repository.Items.Count);
        var first = repository.Items.OrderBy(r => r.EffectiveDate).First();
        Assert.Equal(new DateOnly(2026, 6, 1), first.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), first.ToBucket);

        var executed = Assert.Single(repository.Items, r => r.ToBucket == DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed));
        Assert.Equal(new DateOnly(2026, 8, 10), executed.EffectiveDate);
        Assert.DoesNotContain(repository.Items, r =>
            r.ToBucket == DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed)
            && r.EffectiveDate <= new DateOnly(2026, 6, 30));
    }

    [Fact]
    public async Task RecordTransition_UtcLegalTimestamp_ConvertsToDamascusLocalDate()
    {
        var writer = NewWriter(out _);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 6, 1, 22, 0, 0, DateTimeKind.Utc)));

        Assert.NotNull(row);
        Assert.Equal(new DateOnly(2026, 6, 2), row!.EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, row.Confidence);
    }

    [Fact]
    public async Task RecordTransition_WithoutDate_UsesDamascusLocalToday_Approximate()
    {
        var repository = new FakeHistoryRepository();
        var lateClock = new FixedTimeProvider(new DateTimeOffset(2026, 6, 1, 22, 0, 0, TimeSpan.Zero));
        var writer = new DocumentStatusHistoryWriter(repository, lateClock, TestClock.TimeZone);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before, DocumentStatusHistoryWrite.Manual(null));

        Assert.NotNull(row);
        Assert.Equal(new DateOnly(2026, 6, 2), row!.EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Approximate, row.Confidence);
    }

    [Fact]
    public async Task InitialTimeline_DraftOnly_RecordsSingleDraftRowAtCreation()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 7, 15));
        doc.CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        doc.IsDraft = true;

        await writer.RecordInitialTimelineAsync(doc);

        var row = Assert.Single(repository.Items);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Draft), row.ToBucket);
        // تاريخ المسودة هو الإنشاء لا تاريخ القيد اللاحق.
        Assert.Equal(new DateOnly(2026, 6, 1), row.EffectiveDate);
    }

    [Fact]
    public async Task InitialTimeline_DelegationTargetExecuted_RecordsBaseThenCompletionAtReturnDate()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.SourceDelegationId = 7;
        doc.ExecStatus = ExecutionStatusCatalog.DelegationExecuted;
        doc.SourceDelegation = new DocumentDelegation
        {
            Id = 7,
            ReturnDate = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc),
        };

        await writer.RecordInitialTimelineAsync(doc);

        Assert.Equal(2, repository.Items.Count);
        var completion = Assert.Single(repository.Items,
            r => r.ToBucket == DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed));
        Assert.Equal(new DateOnly(2026, 8, 15), completion.EffectiveDate);
        Assert.Equal(7, completion.SourceDelegationId);
    }

    [Fact]
    public async Task DelegationTargetRegistration_RecordsRow_EvenWhenBucketsStayCirculating()
    {
        // المناب الجاري يُصنَّف «متداول» حتى قبل تسجيله (خطة §1.3 بند 2)، لكن تغيّر IsDraft
        // حدث تسجيل يجب أن يُسجَّل: From=To=Circulating مع حالات فارغة وتاريخ القيد.
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.SourceDelegationId = 7;
        doc.IsDraft = true;
        var before = DocumentStatusSnapshot.Capture(doc);
        doc.IsDraft = false;

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 6, 5)));

        Assert.NotNull(row);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), row!.FromBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), row.ToBucket);
        Assert.Equal(new DateOnly(2026, 6, 5), row.EffectiveDate);
        Assert.Equal(string.Empty, row.FromExecStatus);
        Assert.Equal(string.Empty, row.ToExecStatus);
        Assert.Single(repository.Items);
    }

    [Fact]
    public async Task Precautionary_TransitionSnapshotsClassificationKeysAndLegalDate()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ContractTypeSelector = "احتياطي";
        doc.PrecautionaryType = "مصرفي";
        doc.PrecautionaryExecutionDate = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc);
        doc.ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted;
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(
                DocumentStatusEffectiveDates.ForApplicantStatus(doc, doc.ExecStatus)));

        Assert.NotNull(row);
        Assert.Equal(new DateOnly(2026, 8, 15), row!.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), row.ToBucket);
        Assert.NotNull(row.Details);
        using var details = JsonDocument.Parse(row.Details!);
        Assert.Equal("احتياطي", details.RootElement.GetProperty("contractTypeSelector").GetString());
        Assert.Equal("مصرفي", details.RootElement.GetProperty("precautionaryType").GetString());
        Assert.Equal("2026-08-15", details.RootElement.GetProperty("precautionaryExecutionDate").GetString());
    }

    [Fact]
    public async Task NormalContract_Details_DoNotGainPrecautionaryKeys()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ContractTypeSelector = "عادي";
        doc.InclusionAmountNumeric = 100m;
        doc.ExecStatus = ExecutionStatusCatalog.Deferred;
        var before = DocumentStatusSnapshot.Capture(doc) with { ExecStatus = "" };

        var row = await writer.RecordTransitionAsync(
            doc, before,
            DocumentStatusHistoryWrite.Manual(new DateTime(2026, 8, 1)));

        Assert.NotNull(row);
        Assert.NotNull(row!.Details);
        using var details = JsonDocument.Parse(row.Details!);
        Assert.False(details.RootElement.TryGetProperty("contractTypeSelector", out _));
        Assert.False(details.RootElement.TryGetProperty("precautionaryType", out _));
        Assert.False(details.RootElement.TryGetProperty("precautionaryExecutionDate", out _));
        Assert.Equal("100", details.RootElement.GetProperty("inclusionAmount").GetString());
    }

    [Fact]
    public async Task Precautionary_InitialTimeline_ResolvesPrecautionaryExecutionDate()
    {
        var writer = NewWriter(out var repository);
        var doc = Applicant(new DateTime(2026, 6, 1));
        doc.ContractTypeSelector = "احتياطي";
        doc.PrecautionaryType = "عادي";
        doc.ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted;
        doc.PrecautionaryExecutionDate = new DateTime(2026, 8, 20, 0, 0, 0, DateTimeKind.Utc);

        await writer.RecordInitialTimelineAsync(doc);

        var row = Assert.Single(repository.Items,
            r => r.ToBucket == DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed));
        Assert.Equal(new DateOnly(2026, 8, 20), row.EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, row.Confidence);
        Assert.Contains("precautionaryExecutionDate", row.Details);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeHistoryRepository : IRepository<DocumentStatusHistory>
    {
        public List<DocumentStatusHistory> Items { get; } = new();

        public Task<DocumentStatusHistory?> GetByIdAsync(int id, CancellationToken ct = default)
            => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

        public Task<List<DocumentStatusHistory>> ListAsync(CancellationToken ct = default)
            => Task.FromResult(Items.ToList());

        public Task<List<DocumentStatusHistory>> ListNoTrackingAsync(CancellationToken ct = default)
            => Task.FromResult(Items.ToList());

        public Task AddAsync(DocumentStatusHistory entity, CancellationToken ct = default)
        {
            Items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(DocumentStatusHistory entity) { }

        public void Remove(DocumentStatusHistory entity) => Items.Remove(entity);
    }
}
