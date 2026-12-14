using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.Tests.TestHelpers;
using DocGenerator.Application.UseCases.Documents;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Application.Tests;

/// <summary>
/// تكامل كتابة سجل حالات الملف داخل مسارات الأوامر (خطة إحصاءات نهاية الفترة §3.2):
/// الخط الزمني الابتدائي عند الإنشاء، وصف الانتقال عند تغيير الحالة، والالتزام بالمعاملة.
/// </summary>
public class DocumentStatusHistoryPersistenceTests : PostgresDbTest
{
    private readonly ICommandHandler<CreateDocumentCommand, DocumentResponse> _create;
    private readonly DocumentStatusHandlers _statusCommands;
    private readonly FakeAuditLogger _audit = new();

    public DocumentStatusHistoryPersistenceTests()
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

        var bundle = DocumentServiceFactory.Create(_db, _audit);
        _create = bundle.CreateDocument;
        _statusCommands = bundle.StatusCommands;
    }

    private static DocumentUpsertRequest ApplicantSample() => new()
    {
        BorrowerName = "أحمد",
        BorrowerFather = "خالد",
        BorrowerFamily = "الخطيب",
        AmountNumeric = 1250,
        Currency = "ليرة سورية",
        Applicant = "المدعي",
        Court = "دمشق",
        FileNumber = "5201",
        FileYear = "2026",
        FileRegistrationDate = "1/6/2026",
    };

    private static DocumentUpsertRequest ExecutedSample() => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Executed,
        ContractTypeSelector = ContractTypeCatalog.Ordinary,
        FileNumber = "777",
        FileYear = "2024",
        FileReceiptDate = "1/6/2026",
        Court = "دمشق",
        ExecutedRequiredAmount = 1000m,
        ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "أحمد", "خالد", "الخطيب", null, "أصالة",
                null, null, null, null, null, null, null, null),
        },
        ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف العقاري", "فرع المزة"),
        },
        ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "سامر", "حسن", "علي", "عنوان", "دمشق - المزة",
                "أصالة", null, null, null, null, null, null, null, null, null),
        },
    };

    [PostgresFact]
    public async Task Create_ThenSettlement_WritesInitialTimelineAndTransitionAtLegalDate()
    {
        var doc = await _create.CreateAsync(ApplicantSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(
            doc.Id, ExecutionStatusCatalog.ExecutedBySettlement,
            new Dictionary<string, string?>
            {
                ["baraetNumber"] = "100",
                ["baraetDate"] = "1/8/2026",
            }, "lawyer1");
        Assert.True(ok);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderBy(h => h.EffectiveDate)
            .ThenBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 1), rows[0].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[0].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 1), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[1].FromBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, rows[1].Confidence);
    }

    [PostgresFact]
    public async Task Create_ExecutedLikeAlreadyExecuted_DoesNotLeakExecutionIntoEarlierEntry()
    {
        var request = ExecutedSample();
        request.ExecutedStatus = ExecutedStatusCatalog.Executed;
        request.ExecutedExecutionDate = "10/8/2026";

        var doc = await _create.CreateAsync(request, 1, "lawyer1", 1);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderBy(h => h.EffectiveDate)
            .ThenBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 1), rows[0].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[0].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 10), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), rows[1].ToBucket);
    }

    [PostgresFact]
    public async Task Writer_InsertsInsideTransaction_AndRollsBackWithIt()
    {
        var doc = await _create.CreateAsync(ApplicantSample(), 1, "lawyer1", 1);
        var before = await _db.DocumentStatusHistories.CountAsync(h => h.DocumentId == doc.Id);
        Assert.Equal(1, before);

        var writer = new DocumentStatusHistoryWriter(
            new Repository<DocumentStatusHistory>(_db), TestClock.Provider, TestClock.TimeZone);
        var entity = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        var snapshot = writer.Capture(entity);
        entity.ExecStatus = ExecutionStatusCatalog.Deferred;
        entity.TarithNumber = "9";
        entity.TarithDate = "1/9/2026";

        await using (var transaction = await _db.Database.BeginTransactionAsync())
        {
            await writer.RecordTransitionAsync(
                entity, snapshot,
                DocumentStatusHistoryWrite.Manual(new DateTime(2026, 9, 1)));
            await _db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        _db.ChangeTracker.Clear();
        var after = await _db.DocumentStatusHistories.CountAsync(h => h.DocumentId == doc.Id);
        Assert.Equal(before, after);
    }

    [PostgresFact]
    public async Task UpdateStatus_Revert_WritesDeferredThenCirculatingAtLegalDates()
    {
        var doc = await _create.CreateAsync(ApplicantSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(
            doc.Id, ExecutionStatusCatalog.Deferred,
            new Dictionary<string, string?>
            {
                ["tarithNumber"] = "30",
                ["tarithDate"] = "1/7/2026",
            }, "lawyer1");

        var reverted = await _statusCommands.RevertStatus.RevertStatusAsync(
            doc.Id,
            new Dictionary<string, string?>
            {
                ["sayerNumber"] = "40",
                ["sayerDate"] = "1/8/2026",
                ["sayerRegNumber"] = "41",
                ["sayerRegDate"] = "2/8/2026",
            }, "lawyer1");
        Assert.True(reverted);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderBy(h => h.EffectiveDate).ThenBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(3, rows.Count);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[1].ToBucket);
        Assert.Equal(new DateOnly(2026, 7, 1), rows[1].EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Deferred), rows[2].FromBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), rows[2].ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 1), rows[2].EffectiveDate);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_WritesHistoryAtExecutionDate()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(
            doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                ExecutedExecutionDate = "10/8/2026",
                ExecutedPaidAmount = 500m,
            }, "lawyer1");
        Assert.True(ok);

        var row = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .OrderByDescending(h => h.EffectiveDate).ThenByDescending(h => h.Id)
            .FirstAsync();
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed), row.ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 10), row.EffectiveDate);
        Assert.Equal(DocumentStatusHistoryConfidenceCatalog.Exact, row.Confidence);
    }

    [PostgresFact]
    public async Task ReturnFromReferred_Partial_UsesEventDate_NotOldForcedExecutionDate()
    {
        // ملف «محال» موروث «منفذ جزئيا» بتاريخ قرار إحالة قديم (1/6) ثم يعود اليوم (TestClock=1/8):
        // يجب ألا يُكتب صف العودة بتاريخ 1/6 القديم وإلا بقي «محال» آخر صف في as-of.
        // CreatedAt قبل الحدث كي لا يُقصّ تاريخ العودة إلى تاريخ الإنشاء (وإلا صار approximate).
        var createdAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            CreatedById = 1,
            BranchId = 1,
            IsDraft = false,
            FileNumber = "9001",
            FileYear = "2025",
            Court = "دمشق",
            ExecStatus = ExecutionStatusCatalog.ReferredToStart,
            ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted,
            ForcedExecutionDate = "1/6/2026",
            NoFundsDemandNumber = "N1",
            NoFundsDemandDate = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        var ok = await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(
            doc.Id, new ReturnReferredToStartRequest(), "lawyer1");
        Assert.True(ok);

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == doc.Id)
            .ToListAsync();
        var row = Assert.Single(rows);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), row.ToBucket);
        Assert.Equal(new DateOnly(2026, 8, 1), row.EffectiveDate);
        Assert.NotEqual(new DateOnly(2026, 6, 1), row.EffectiveDate);
    }
}
