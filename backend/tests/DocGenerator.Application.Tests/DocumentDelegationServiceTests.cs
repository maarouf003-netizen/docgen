using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Delegations;
using DocGenerator.Application.UseCases.Documents;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using DocGenerator.Application.Tests.TestHelpers;

using static DocGenerator.Application.Tests.TestHelpers.MirrorRequests;

namespace DocGenerator.Application.Tests;

public class DocumentDelegationServiceTests : PostgresDbTest
{
    private readonly IDocumentDelegationService _service;
    private readonly IQueryHandler<GetDocumentDelegationsQuery, List<DelegationDto>> _documentDelegations;
    private readonly IQueryHandler<GetPendingDelegationsQuery, List<DelegationDto>> _pendingDelegations;
    private readonly IQueryHandler<GetDocumentQuery, DocumentResponse?> _documentService;
    private readonly ICommandHandler<UpdateDocumentCommand, DocumentResponse?> _documentUpdate;
    private readonly ICommandHandler<DeleteDocumentCommand, bool> _documentDelete;
    private readonly ICommandHandler<TransferDocumentCommand, DocumentResponse> _documentTransfer;
    private readonly ICommandHandler<TransferAllDocumentsCommand, int> _documentTransferAll;
    private readonly DocumentSearchHandlers _documentSearch;
    private readonly DocumentStatusHandlers _documentStatusCommands;
    private readonly FakeAuditLogger _audit = new();
    private readonly HeadAlertService _headAlerts;
    private readonly TransactionRunner _tx;
    private readonly ICommandHandler<DeleteDocumentDelegationCommand, bool> _delegationDelete;
    private readonly ICommandHandler<CreateDocumentDelegationCommand, DelegationDto> _delegationCreate;
    private readonly ICommandHandler<UpdateDocumentDelegationCommand, DelegationDto?> _delegationUpdate;
    private readonly ICommandHandler<AssignDocumentDelegationCommand, DelegationDto?> _delegationAssign;
    private readonly ICommandHandler<RegisterDocumentDelegationCommand, DelegationDto?> _delegationRegister;
    private readonly ICommandHandler<CompleteDocumentDelegationCommand, DelegationDto?> _delegationComplete;

    private readonly Branch _branch;
    private readonly Branch _otherBranch;
    private readonly User _lawyer1;
    private readonly User _lawyer2;
    private readonly User _head1;
    private readonly User _head2;
    private readonly User _externalLawyer;

    public DocumentDelegationServiceTests()
    {

        _branch = new Branch { Name = "دمشق", Code = "DAM" };
        _otherBranch = new Branch { Name = "اللاذقية", Code = "LAT" };
        _db.Branches.AddRange(_branch, _otherBranch);
        _db.SaveChanges();

        _lawyer1 = User(_branch.Id, "lawyer1", "محامي دمشق");
        _lawyer2 = User(_branch.Id, "lawyer2", "محامي دمشق ثانٍ");
        _head1 = User(_branch.Id, "head1", "رئيس قسم دمشق", UserRole.Head);
        _head2 = User(_otherBranch.Id, "head2", "رئيس قسم اللاذقية", UserRole.Head);
        _externalLawyer = User(_otherBranch.Id, "lawyer_lat", "محامي اللاذقية");
        _db.Users.AddRange(_lawyer1, _lawyer2, _head1, _head2, _externalLawyer);
        _db.SaveChanges();

        var documents = new DocumentRepository(_db);
        var users = new UserRepository(_db);
        var branches = new Repository<Branch>(_db);
        var registrationDates = new Repository<DocumentRegistrationDate>(_db);
        var occurrences = new Repository<DocumentOccurrence>(_db);
        var uow = new UnitOfWork(_db);
        _tx = new TransactionRunner(_db);
        _headAlerts = new HeadAlertService(
            new HeadAlertRepository(_db),
            documents,
            users,
            uow,
            _tx,
            _audit);

        _service = new DocumentDelegationService(
            new DelegationRepository(_db),
            uow,
            _tx,
            _audit,
            _headAlerts,
            new HeadAlertOutbox(new HeadAlertOutboxStore(_db), _tx),
            TestClock.Provider,
            TestClock.TimeZone);
        _documentDelegations = new GetDocumentDelegationsQueryHandler(
            documents, new DelegationRepository(_db), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<GetDocumentDelegationsQuery, List<DelegationDto>>>());
        _pendingDelegations = new GetPendingDelegationsQueryHandler(
            new DelegationRepository(_db), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<GetPendingDelegationsQuery, List<DelegationDto>>>());
        _delegationDelete = new DeleteDocumentDelegationCommandHandler(
            new DelegationRepository(_db), _headAlerts, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<DeleteDocumentDelegationCommand, bool>>());
        _delegationCreate = new CreateDocumentDelegationCommandHandler(
            documents, new DelegationRepository(_db), new DelegationReservationRepository(_db),
            users, branches, new Repository<ExecutionCircuit>(_db),
            new HeadAlertOutbox(new HeadAlertOutboxStore(_db), _tx), uow, _tx, _audit,
            new DbExceptionClassifier(), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<CreateDocumentDelegationCommand, DelegationDto>>());
        _delegationUpdate = new UpdateDocumentDelegationCommandHandler(
            documents, new DelegationRepository(_db), new DelegationReservationRepository(_db),
            users, branches, new Repository<ExecutionCircuit>(_db),
            new HeadAlertOutbox(new HeadAlertOutboxStore(_db), _tx), uow, _tx, _audit,
            new DbExceptionClassifier(), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<UpdateDocumentDelegationCommand, DelegationDto?>>());
        _delegationAssign = DelegationWriteHandlerFactory.Assign(_db, _audit);
        _delegationRegister = DelegationWriteHandlerFactory.Register(_db, _audit);
        _delegationComplete = DelegationWriteHandlerFactory.Complete(_db, _audit);

        var docBundle = DocumentServiceFactory.Create(_db, _audit, documents: documents, users: users, registrationDates: registrationDates, occurrences: occurrences, uow: uow, tx: _tx, alertService: _headAlerts);
        _documentService = docBundle.Reads.GetDocument;
        _documentUpdate = docBundle.UpdateDocument;
        _documentDelete = docBundle.DeleteDocument;
        _documentTransfer = docBundle.TransferDocument;
        _documentTransferAll = docBundle.TransferAllDocuments;
        _documentSearch = docBundle.Search;
        _documentStatusCommands = docBundle.StatusCommands;
    }


    private static User User(int? branchId, string username, string fullName, UserRole role = UserRole.Lawyer) => new()
    {
        Username = username,
        FullName = fullName,
        Role = role,
        BranchId = branchId,
        PasswordHash = new Services.PasswordHasher().Hash("123456"),
    };

    private static int s_sourceSeq;

    /// <summary>ملف «طالبة تنفيذ» مقيد بأصل عقار واحد، في ملكية lawyer1.</summary>
    private async Task<Document> CreateSourceAsync(
        string? fileNumber = null, string side = GeneralEntitySideCatalog.Applicant)
    {
        // الرقم الفعلي مرة واحدة ليُستخدم في الحقول المشتقة (SearchText) كما في الإنتاج.
        var number = fileNumber ?? $"520{System.Threading.Interlocked.Increment(ref s_sourceSeq):D4}";
        var doc = new Document
        {
            CreatedById = _lawyer1.Id,
            BranchId = _branch.Id,
            BranchName = _branch.Name,
            GeneralEntitySide = side,
            IsDraft = false,
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountNumeric = 1_000_000,
            Currency = "ليرة سورية",
            ContractType = "عقد قرض",
            ContractNumber = "12/2024",
            Court = "دمشق",
            Applicant = "المدعي",
            // رقم فريد افتراضيًا (RF-009) — والمؤكِّد لقيمة يمررها صراحة.
            FileNumber = number,
            FileYear = "2024",
            DocumentType = "متداول - أحمد خالد الخطيب",
            SearchText = $"أحمد الخطيب المدعي {number}",
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = doc.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "77",
            PropertyDistrict = "المزة",
            // بذرة محجوزة: قاعدة «لا إنابة على مالٍ بلا حجز» ترفض التسطير بلا تاريخ حجز،
            // فالبذرة الافتراضية محجوزة والاختبارات السلبية تنشئ أصلًا بلا حجز صراحةً.
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        return doc;
    }

    private static UpsertDelegationRequest SampleRequest(params int[] assetIds) => new(
        DelegatedCourt: "دائرة تنفيذ حلب",
        IsExternal: false,
        ExternalBranchId: null,
        DelegationDate: "1/8/2026",
        DelegationText: "الإنابة على العقار المذكور",
        DepositBookNumber: "كتاب-1",
        DepositBookDate: "2/8/2026",
        AssetIds: assetIds.ToList());

    /// <summary>طلب تعديل يعيد بناء جميع حقول المستند بدقة من الكيان — للمرآة/الحارس بلا تشويه.</summary>
    [PostgresFact]
    public async Task Create_SourceFile_ReturnsPendingDelegationWithAssetSnapshot()
    {
        var source = await CreateSourceAsync("520");
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        Assert.True(dto.Id > 0);
        Assert.Equal(DelegationStatusCatalog.PendingHead, dto.Status);
        Assert.Equal("دائرة تنفيذ حلب", dto.DelegatedCourt);
        Assert.Equal("2026-08-01", dto.DelegationDate);
        Assert.Equal("2026-08-02", dto.DepositBookDate);
        var asset = Assert.Single(dto.Assets);
        Assert.Equal(AssetKindCatalog.RealEstate, asset.AssetKind);
        Assert.Equal("العقار 77 من المنطقة العقارية المزة", asset.AssetLabel);
        Assert.Equal("أحمد خالد الخطيب", dto.SourceDocumentLabel);
        Assert.Equal("520", dto.SourceFileNumber);
        Assert.Equal("2024", dto.SourceFileYear);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"سطّر إنابة على الملف (رقم {source.Id}) إلى دائرة تنفيذ حلب");
    }

    [PostgresFact]
    public async Task Create_SourceWithCurrentYearBaseNumber_ReturnsCurrentBaseAsSourceFileNumber()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = source.Id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        Assert.Equal("1500", dto.SourceFileNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), dto.SourceFileYear);
    }

    [PostgresFact]
    public async Task Create_NotOwner_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer2.Id, "lawyer2"));
        Assert.Contains("لا تملكه", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ExecutedSideFile_Throws()
    {
        var source = await CreateSourceAsync();
        source.GeneralEntitySide = GeneralEntitySideCatalog.Executed;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("طالبة التنفيذ", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ExecutedFile_Throws()
    {
        var source = await CreateSourceAsync();
        source.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        source.ExecSubStatus = ExecutionStatusCatalog.SubFullyExecuted;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("منفَّذ", ex.Message);
    }

    [PostgresFact]
    public async Task Create_MissingCourtOrDate_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var noCourt = SampleRequest(assetId) with { DelegatedCourt = null };
        var ex1 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, noCourt, _lawyer1.Id, "lawyer1"));
        Assert.Contains("الدائرة المنابة", ex1.Message);

        var noDate = SampleRequest(assetId) with { DelegationDate = null };
        var ex2 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, noDate, _lawyer1.Id, "lawyer1"));
        Assert.Contains("تاريخ الإنابة", ex2.Message);
    }

    [PostgresFact]
    public async Task Create_NoAssetsOrForeignAsset_Throws()
    {
        var source = await CreateSourceAsync();

        var ex1 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(), _lawyer1.Id, "lawyer1"));
        Assert.Contains("الأموال موضوع الإنابة", ex1.Message);

        var foreign = new Asset { DocumentId = source.Id, AssetKind = AssetKindCatalog.Vehicle, PlateNumber = "1" };
        _db.Assets.Add(foreign);
        await _db.SaveChangesAsync();

        var ex2 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(foreign.Id + 999), _lawyer1.Id, "lawyer1"));
        Assert.Contains("لا يتبع", ex2.Message);
    }

    [PostgresFact]
    public async Task Create_AssetWithoutSeizureDate_Throws()
    {
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.Vehicle,
            PlateNumber = "999",
        });
        await _db.SaveChangesAsync();
        var bareId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PlateNumber == "999")
            .Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(bareId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("يرجى ادخال تاريخ القاء الحجز لتسطير الانابة", ex.Message);
        Assert.Contains("مركبة لوحة 999", ex.Message);
    }

    [PostgresFact]
    public async Task Create_SalaryWithoutSeizureDate_ThrowsSalaryMessageFirst()
    {
        // ترتيب الرسائل: الكفالة أولًا ثم الحجز ثم الحجب.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.SalaryGuarantee,
            PublicEntity = "مؤسسة المياه",
        });
        await _db.SaveChangesAsync();
        var salaryId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.AssetKind == AssetKindCatalog.SalaryGuarantee)
            .Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(salaryId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("كفالة الرواتب لا يجري عليها إنابة", ex.Message);
    }

    [PostgresFact]
    public async Task Update_AddsAssetWithoutSeizureDate_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.Vehicle,
            PlateNumber = "999",
        });
        await _db.SaveChangesAsync();
        var bareId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PlateNumber == "999")
            .Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationUpdate.UpdateAsync(created.Id, SampleRequest(assetId, bareId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("يرجى ادخال تاريخ القاء الحجز لتسطير الانابة", ex.Message);
    }

    /// <summary>منيب بأصلين محجوزين: الأول عليه إنابة (مرجعي) والثاني حر — لاختبارات قفل «الحجز بعد التسطير».</summary>
    private async Task<(Document Source, int SeizedId, int FreeId)> CreateSourceWithDelegatedAndFreeAssetsAsync()
    {
        var source = await CreateSourceAsync();
        var seizedId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "88",
            SeizureDate = new DateTime(2026, 8, 2),
        });
        await _db.SaveChangesAsync();
        var freeId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "88")
            .Select(a => a.Id).SingleAsync();
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(seizedId), _lawyer1.Id, "lawyer1");
        return (source, seizedId, freeId);
    }

    /// <summary>طلب تعديل منيب يعيد بناء الأصول بهوياتها — كما ترسلها الواجهة عند التحميل.</summary>
    private async Task<DocumentUpsertRequest> SourceEditRequestAsync(int sourceId)
    {
        var doc = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Assets).ThenInclude(a => a.Owners)
            .SingleAsync(d => d.Id == sourceId);
        var request = MirrorRequest(doc);
        request.Assets = MirrorAssets(doc);
        return request;
    }

    [PostgresFact]
    public async Task UpdateSource_ClearsSeizureDateOnDelegatedAsset_Throws()
    {
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == seizedId ? a with { SeizureDate = "" } : a)
            .ToList();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id));
        Assert.Contains("لا يمكن حذف تاريخ القاء الحجز على مال مسطر به انابة", ex.Message);
        Assert.Contains("العقار 77 من المنطقة العقارية المزة", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_WhitespaceSeizureDateOnDelegatedAsset_Throws()
    {
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == seizedId ? a with { SeizureDate = "   " } : a)
            .ToList();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id));
        Assert.Contains("لا يمكن حذف تاريخ القاء الحجز على مال مسطر به انابة", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_ChangesSeizureDateOnDelegatedAsset_Succeeds()
    {
        // التعديل بقيمة صالحة مسموح — القفل على الحذف فقط.
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == seizedId ? a with { SeizureDate = "5/8/2026" } : a)
            .ToList();

        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        var stored = await _db.Assets.AsNoTracking().SingleAsync(a => a.PropertyNumber == "77");
        Assert.Equal(new DateTime(2026, 8, 5), stored.SeizureDate);
    }

    [PostgresFact]
    public async Task UpdateSource_LegacyNullRightType_MatchesDefault_Succeeds()
    {
        // بيانات قديمة بلا نوع حق: الطلب الجديد يُطبِّعها إلى «تمام الملكية»، فيجب ألا يرفضها
        // حارس المرآة كأنها تغيير غير مشروع.
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        Assert.Null((await _db.Assets.AsNoTracking().SingleAsync(a => a.Id == seizedId)).RightType);

        var request = await SourceEditRequestAsync(source.Id);
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        var stored = await _db.Assets.AsNoTracking().SingleAsync(a => a.PropertyNumber == "77");
        Assert.Equal(RightTypeCatalog.FullOwnership, stored.RightType);
    }

    [PostgresFact]
    public async Task UpdateSource_ClearsSeizureDateOnFreeAsset_Succeeds()
    {
        var (source, _, freeId) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == freeId ? a with { SeizureDate = "" } : a)
            .ToList();

        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        var stored = await _db.Assets.AsNoTracking().SingleAsync(a => a.PropertyNumber == "88");
        Assert.Null(stored.SeizureDate);
    }

    [PostgresFact]
    public async Task UpdateSource_DeletesDelegatedAssetRow_Throws()
    {
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets.Where(a => a.Id != seizedId).ToList();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id));
        Assert.Contains("لا يمكن حذف هذا المال لأن هناك انابة سارية", ex.Message);
        Assert.Contains("العقار 77 من المنطقة العقارية المزة", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_DeletesFreeAssetRow_Succeeds()
    {
        var (source, _, freeId) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets.Where(a => a.Id != freeId).ToList();

        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        Assert.Empty(await _db.Assets.Where(a => a.PropertyNumber == "88").ToListAsync());
    }

    [PostgresFact]
    public async Task Update_Pending_ByOwner_ChangesFields()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var updated = await _delegationUpdate.UpdateAsync(created.Id,
            SampleRequest(assetId) with { DelegatedCourt = "دائرة تنفيذ حماة", DelegationText = "عدّلت المنطوق" },
            _lawyer1.Id, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("دائرة تنفيذ حماة", updated!.DelegatedCourt);
        Assert.Equal("عدّلت المنطوق", updated.DelegationText);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"عدّل إنابة (رقم {created.Id}) إلى دائرة تنفيذ حماة");
    }

    [PostgresFact]
    public async Task Update_Pending_ByOwner_SwitchAsset_Succeeds()
    {
        // سيناريو المستخدم حرفيًا: تسطير إنابة على عقار ثم تصحيح فوري بتبديله
        // بعقار آخر من الملف المنيب نفسه.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "78",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التبديل حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var firstId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "77")
            .Select(a => a.Id).SingleAsync();
        var secondId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "78")
            .Select(a => a.Id).SingleAsync();

        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(firstId), _lawyer1.Id, "lawyer1");

        // محاكاة طلب HTTP جديد: تفريغ متعقب الكيانات فيُعاد التحميل طازجًا من القاعدة
        // (في الإنتاج سياق جديد لكل طلب — السياق المشترك وحده يخفي غياب الـ Include
        // عبر خريطة الهوية، فيبقى التعديل أخضر في الاختبار ومكسورًا في الإنتاج).
        _db.ChangeTracker.Clear();

        var updated = await _delegationUpdate.UpdateAsync(created.Id,
            SampleRequest(secondId) with { DelegationText = "تصحيح العقار" },
            _lawyer1.Id, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("تصحيح العقار", updated!.DelegationText);
        var asset = Assert.Single(updated.Assets);
        Assert.Equal(AssetKindCatalog.RealEstate, asset.AssetKind);
        Assert.Equal("العقار 78 من المنطقة العقارية المزة", asset.AssetLabel);
    }

    [PostgresFact]
    public async Task Update_NotOwner_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _delegationUpdate.UpdateAsync(created.Id, SampleRequest(assetId), _lawyer2.Id, "lawyer2"));
        Assert.Contains("لا تملكه", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_Pending_ByOwner_Removes()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        Assert.True(await _delegationDelete.DeleteAsync(created.Id, _lawyer1.Id, "lawyer1"));
        Assert.Null(await _db.DocumentDelegations.FindAsync(created.Id));
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"حذف إنابة (رقم {created.Id}) إلى دائرة تنفيذ حلب");
    }

    [PostgresFact]
    public async Task Assign_BySourceHead_CreatesTargetFile()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        Assert.NotNull(dto);
        Assert.Equal(DelegationStatusCatalog.Assigned, dto!.Status);
        Assert.Equal(_lawyer2.Id, dto.AssignedLawyerId);
        Assert.True(dto.TargetDocumentId.HasValue);

        var target = await _db.Documents.Include(d => d.SourceDelegation).FirstAsync(d => d.Id == dto.TargetDocumentId!.Value);
        Assert.Equal(source.Id, target.SourceDelegation!.SourceDocumentId);
        Assert.Equal(_lawyer2.Id, target.CreatedById);
        Assert.Equal(_branch.Id, target.BranchId);
        Assert.Equal("انابة", target.FileType);
        Assert.True(target.IsDraft);
        // لقطة مجمدة من الأطراف والسند
        Assert.Equal(source.BorrowerName, target.BorrowerName);
        Assert.Equal(source.BorrowerFamily, target.BorrowerFamily);
        Assert.Equal(source.AmountNumeric, target.AmountNumeric);
        // هوية مستقلة: دائرة المناب هي المنابة المسجَّل فيها لا دائرة المنيب.
        Assert.Equal("دائرة تنفيذ حلب", target.Court);
        Assert.NotEqual(source.Court, target.Court);
        Assert.Equal("دائرة تنفيذ حلب", dto!.DelegatedCourt);
    }

    [PostgresFact]
    public async Task SyncTargetsTransferred_UpdatesAssignedLawyer()
    {
        // بعد نقل ملكية الملف المناب: المحامي المختص المخزّن على الإنابة يتبع
        // المالك الجديد، فتعرض بطاقة التشعبات/نافذة الإتمام المتابع الحالي.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        await _service.SyncTargetsTransferredAsync(new[] { targetId }, _lawyer1.Id, "head1");
        _db.ChangeTracker.Clear();

        var stored = await _db.DocumentDelegations.AsNoTracking()
            .SingleAsync(d => d.Id == created.Id);
        Assert.Equal(_lawyer1.Id, stored.AssignedLawyerId);
    }

    [PostgresFact]
    public async Task DocumentTransfer_SyncsDelegationAssignedLawyer()
    {
        // التكامل: نقل الملف المناب عبر مسار النقل العام يقود مزامنة الإنابة
        // نفسها داخل معاملة النقل — لا استدعاء يدوي من الواجهة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        await _documentTransfer.TransferAsync(targetId, _lawyer1.Id, "head1", actorUserId: _head1.Id);
        _db.ChangeTracker.Clear();

        var stored = await _db.DocumentDelegations.AsNoTracking()
            .SingleAsync(d => d.Id == created.Id);
        Assert.Equal(_lawyer1.Id, stored.AssignedLawyerId);
        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal(_lawyer1.Id, target.CreatedById);
    }

    [PostgresFact]
    public async Task DocumentTransfer_ArchivesOldAssignmentAlert_AndNotifiesNewOwner()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await FlushAlertsAsync();

        var oldAlert = await _db.HeadAlerts.Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id
                && a.Kind == HeadAlertKindCatalog.DelegationAssignedToLawyer
                && !a.IsArchived);
        Assert.Contains(_lawyer2.Id, oldAlert.Recipients.Select(r => r.UserId));

        await _documentTransfer.TransferAsync(targetId, _lawyer1.Id, "head1", actorUserId: _head1.Id);
        // محاكاة نطاق الصادر الإنتاجي: معالج التنبيه يعمل بسياق جديد فيرى مالك الملف الجديد.
        _db.ChangeTracker.Clear();
        await FlushAlertsAsync();

        // تنبيه المحامي السابق يُؤرشف (لا يُحذف): يختفي من صندوقه ويبقى للأثر.
        var archivedOld = await _db.HeadAlerts.AsNoTracking().SingleAsync(a => a.Id == oldAlert.Id);
        Assert.True(archivedOld.IsArchived);

        var transferAlert = await _db.HeadAlerts.AsNoTracking()
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id
                && a.Kind == HeadAlertKindCatalog.DelegationTransferredToLawyer
                && !a.IsArchived);
        Assert.Contains(_lawyer1.Id, transferAlert.Recipients.Select(r => r.UserId));
        Assert.DoesNotContain(_lawyer2.Id, transferAlert.Recipients.Select(r => r.UserId));
        Assert.Contains("تم نقل ملف", transferAlert.Message);
        Assert.Contains("أحمد خالد الخطيب", transferAlert.Message);
    }

    [PostgresFact]
    public async Task DocumentTransfer_KeepsHeadPendingCompletionAlert()
    {
        var (_, created, targetId) = await RegisteredDelegationAsync();
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));

        await _documentTransfer.TransferAsync(targetId, _lawyer1.Id, "head1", actorUserId: _head1.Id);
        _db.ChangeTracker.Clear();
        await FlushAlertsAsync();

        // الأرشفة عند النقل لا تمسّ تنبيه الرئيس «بانتظار إتمام الإنابة».
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));
        Assert.Single(await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id
                && a.Kind == HeadAlertKindCatalog.DelegationTransferredToLawyer
                && !a.IsArchived)
            .ToListAsync());
    }

    [PostgresFact]
    public async Task TransferAll_SyncsEveryDelegatedTarget_AndNotifiesNewOwner()
    {
        // النقل الجماعي يمرّ بمسار المزامنة نفسه: كل إنابة على ملف منقول تتبع المالك
        // الجديد، ولكل ملف تنبيهه الخاص (لا الأول فقط ولا تنبيه عام واحد).
        for (var i = 0; i < 2; i++)
        {
            var source = await CreateSourceAsync();
            var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
            var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
            await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
                _head1.Id, _branch.Id, "head1");
        }
        _db.ChangeTracker.Clear();
        await FlushAlertsAsync();

        var moved = await _documentTransferAll.TransferAllAsync(
            _lawyer2.Id, _lawyer1.Id, _branch.Id, "head1", actorUserId: _head1.Id);
        Assert.Equal(2, moved);

        _db.ChangeTracker.Clear();
        await FlushAlertsAsync();

        var stored = await _db.DocumentDelegations.AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, d => Assert.Equal(_lawyer1.Id, d.AssignedLawyerId));

        var transferAlerts = await _db.HeadAlerts.AsNoTracking()
            .Include(a => a.Recipients)
            .Where(a => a.Kind == HeadAlertKindCatalog.DelegationTransferredToLawyer && !a.IsArchived)
            .ToListAsync();
        Assert.Equal(2, transferAlerts.Count);
        Assert.All(transferAlerts, a => Assert.Contains(_lawyer1.Id, a.Recipients.Select(r => r.UserId)));
        Assert.All(transferAlerts, a => Assert.DoesNotContain(_lawyer2.Id, a.Recipients.Select(r => r.UserId)));
    }

    [PostgresFact]
    public async Task TargetTransfer_WithoutActor_DoesNotArchiveAlertNorFakeNotification()
    {
        // الأرشفة والإشعار وحدة واحدة: بلا فاعل معروف لا يُؤرشف تنبيه المحامي السابق
        // كي لا يبقى الملف بلا أي تنبيه (الترتيب القديم كان يؤرشف ثم يتخطى الإشعار).
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await FlushAlertsAsync();
        var oldAlert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == created.Id
            && a.Kind == HeadAlertKindCatalog.DelegationAssignedToLawyer
            && !a.IsArchived);

        await _service.SyncTargetsTransferredAsync(new[] { targetId }, _lawyer1.Id, "head1", actorUserId: null);
        _db.ChangeTracker.Clear();
        await FlushAlertsAsync();

        Assert.False((await _db.HeadAlerts.AsNoTracking()
            .SingleAsync(a => a.Id == oldAlert.Id)).IsArchived);
        Assert.Empty(await _db.HeadAlerts.AsNoTracking()
            .Where(a => a.DelegationId == created.Id
                && a.Kind == HeadAlertKindCatalog.DelegationTransferredToLawyer)
            .ToListAsync());

        // المزامنة نفسها لم تتعطّل: المحامي المختص المخزَّن يتبع المالك الجديد.
        var stored = await _db.DocumentDelegations.AsNoTracking().SingleAsync(d => d.Id == created.Id);
        Assert.Equal(_lawyer1.Id, stored.AssignedLawyerId);
    }

    [PostgresFact]
    public async Task TargetCourt_IsIndependent_EditableAndNotMirrored()
    {
        // الدائرة حقيقة خاصة بالمناب: قابلة للتعديل كحقل أصيل، وتعديل المنيب لا يسري عليها،
        // وبطاقة الإنابة تعرض الحيّة منها.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // 1) تعديل دائرة المناب مقبول (لا حارس «الدائرة» بعد اليوم).
        var edit = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        edit.Court = "دائرة تنفيذ حماة";
        await _documentUpdate.UpdateAsync(targetId, edit, _lawyer2.FullName, _lawyer2.Id);
        Assert.Equal("دائرة تنفيذ حماة",
            (await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId)).Court);

        // 2) تعديل دائرة المنيب لا يُزامَن إلى المناب.
        var sourceEdit = await SourceEditRequestAsync(source.Id);
        sourceEdit.Court = "دائرة تنفيذ دمشق الجديدة";
        await _documentUpdate.UpdateAsync(source.Id, sourceEdit, _lawyer1.FullName, _lawyer1.Id);
        Assert.Equal("دائرة تنفيذ حماة",
            (await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId)).Court);

        // 3) بطاقة الإنابة (جهة المناب) تعرض الدائرة الحيّة.
        var card = await _documentDelegations.ListForDocumentAsync(targetId);
        Assert.Equal("دائرة تنفيذ حماة", card.Single(d => d.Id == created.Id).DelegatedCourt);
    }

    [PostgresFact]
    public async Task Create_OnAssetWithPendingDelegation_ThrowsActiveDelegation()
    {
        // لا إنابتان على مال واحد: المعلّقة («بانتظار رئيس القسم») تحجب مالها عن أي تسطير جديد،
        // وتُسمّى الأموال المحجوبة في رسالة الرفض.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var first = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        Assert.True(first.BlocksAssets);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("إنابة سارية", ex.Message);
        Assert.Contains("العقار 77 من المنطقة العقارية المزة", ex.Message);
    }

    [PostgresFact]
    public async Task Create_OnSalaryGuarantee_ThrowsNeverDelegated()
    {
        // كفالة الرواتب خارج الإنابة كليًا: لا تُحجب بل تُرفض صراحة إنشاءً وتعديلًا.
        var source = await CreateSourceAsync();
        var salary = new Asset { DocumentId = source.Id, AssetKind = AssetKindCatalog.SalaryGuarantee };
        _db.Assets.Add(salary);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(salary.Id), _lawyer1.Id, "lawyer1"));
        Assert.Contains("كفالة الرواتب", ex.Message);
    }

    [PostgresFact]
    public async Task Update_OwnPendingDelegation_KeepsOwnAssets()
    {
        // تعديل المعلّقة على أموالها مسموح (تُستثنى ذاتها من الحجب).
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var updated = await _delegationUpdate.UpdateAsync(created.Id,
            SampleRequest(assetId) with { DelegationText = "عدّلت المنطوق" },
            _lawyer1.Id, "lawyer1");

        Assert.NotNull(updated);
        Assert.Single(updated!.Assets);
    }

    [PostgresFact]
    public async Task Update_TakingAssetBlockedByAnother_Throws()
    {
        // D1 معلّقة على المال الأول، D2 معلّقة على الثاني؛ مدّ D2 إلى الأول مرفوض.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "78",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");
        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[1]), _lawyer1.Id, "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationUpdate.UpdateAsync(second.Id, SampleRequest(ids[0], ids[1]), _lawyer1.Id, "lawyer1"));
        Assert.Contains("إنابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task Update_RejectedByGuard_LeavesNoTrackedMutation()
    {
        // D1: الفحص قبل أي إسناد — الرفض لا يترك حالة Modified عالقة ولا يمس الحقول المخزنة.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "78",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");
        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[1]), _lawyer1.Id, "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationUpdate.UpdateAsync(second.Id,
                SampleRequest(ids[0]) with { DelegatedCourt = "دائرة تنفيذ حمص" },
                _lawyer1.Id, "lawyer1"));
        Assert.Contains("إنابة سارية", ex.Message);

        Assert.DoesNotContain(_db.ChangeTracker.Entries(), e => e.State == EntityState.Modified);
        var stored = await _db.DocumentDelegations.AsNoTracking().SingleAsync(d => d.Id == second.Id);
        Assert.Equal("دائرة تنفيذ حلب", stored.DelegatedCourt);
    }

    [PostgresFact]
    public async Task Reservations_FollowDelegationLifecycle()
    {
        // B3: صف حجز لكل أصل مختار؛ التعديل يوائم الصفوف؛ الحذف يحرر بالتتالي بلا تسمم.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "78",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();

        async Task<List<DelegationAssetReservation>> RowsAsync() => await _db.DelegationAssetReservations
            .AsNoTracking().Where(r => r.SourceDocumentId == source.Id).ToListAsync();

        var first = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");
        var row = Assert.Single(await RowsAsync());
        Assert.Equal(first.Id, row.DelegationId);
        Assert.Equal(ids[0], row.AssetId);

        await _delegationUpdate.UpdateAsync(first.Id, SampleRequest(ids[1]), _lawyer1.Id, "lawyer1");
        row = Assert.Single(await RowsAsync());
        Assert.Equal(first.Id, row.DelegationId);
        Assert.Equal(ids[1], row.AssetId);

        Assert.True(await _delegationDelete.DeleteAsync(first.Id, _lawyer1.Id, "lawyer1"));
        Assert.Empty(await RowsAsync());

        var again = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");
        Assert.NotNull(again);
    }

    [PostgresFact]
    public async Task DuplicateLabels_OneToOneBlocking_KeepsHealthyTwin()
    {
        // توأمان متطابقا التسمية («العقار 77 من المنطقة العقارية المزة» مرتين): حجب أحدهما لا يحجب الآخر.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "77",
            PropertyDistrict = "المزة",
            // توأم محجوز ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();
        Assert.Equal(2, ids.Count);
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");

        // التوأم الثاني متاح.
        var twin = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[1]), _lawyer1.Id, "lawyer1");
        Assert.NotNull(twin);

        // وبعد حجبه أيضًا: أي تسطير ثالث على أي منهما مرفوض.
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1"));
        Assert.Contains("إنابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task DuplicateLabels_AvailabilityDriven_SymmetricBlocking()
    {
        // C1/B3: التوأم المتاح دائمًا قابل للتسطير أيًا كان ترتيب الاختيار الأول —
        // واحد ينجح وواحد يُرفض، وبعد استهلاك التوأمين يُرفض كلاهما. متماثل تمامًا.
        async Task SecondSucceedsOnExactlyOneTwinAsync(int firstPick)
        {
            var source = await CreateSourceAsync();
            _db.Assets.Add(new Asset
            {
                DocumentId = source.Id,
                AssetKind = AssetKindCatalog.RealEstate,
                PropertyNumber = "77",
                PropertyDistrict = "المزة",
                // توأم محجوز ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
                SeizureDate = new DateTime(2026, 8, 1),
            });
            await _db.SaveChangesAsync();
            var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();
            Assert.Equal(2, ids.Count);

            await _delegationCreate.CreateAsync(source.Id,
                SampleRequest(firstPick == 0 ? ids[0] : ids[1]), _lawyer1.Id, "lawyer1");

            DelegationDto? second = null;
            Exception? failure = null;
            foreach (var id in ids)
            {
                try
                {
                    second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(id), _lawyer1.Id, "lawyer1");
                    break;
                }
                catch (ArgumentException ex)
                {
                    failure = ex;
                }
            }
            Assert.NotNull(second);
            Assert.NotNull(failure);
            Assert.Contains("إنابة سارية", failure!.Message);

            foreach (var id in ids)
            {
                var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
                    _delegationCreate.CreateAsync(source.Id, SampleRequest(id), _lawyer1.Id, "lawyer1"));
                Assert.Contains("إنابة سارية", ex.Message);
            }
        }

        await SecondSucceedsOnExactlyOneTwinAsync(0);
        await SecondSucceedsOnExactlyOneTwinAsync(1);
    }

    [PostgresFact]
    public async Task SpacedPropertyNumber_NormalizedLabel_EndToEnd()
    {
        // E2: رقم عقاري بمسافات محيطة يُطبَّع في اللقطة والحارس معًا —
        // فالمرآة الأمامية (المقصوصة) تطابق الحارس حرفيًا، والحجب يعمل.
        // (رقم مميز «78» لتفادي توأمة «77» المزروعة في CreateSourceAsync).
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = " 78 ",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var spacedId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == " 78 ")
            .Select(a => a.Id).SingleAsync();

        var first = await _delegationCreate.CreateAsync(source.Id, SampleRequest(spacedId), _lawyer1.Id, "lawyer1");
        Assert.Equal("العقار 78 من المنطقة العقارية المزة", Assert.Single(first.Assets).AssetLabel);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(spacedId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("إنابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task Create_AfterCompletion_AllowedAndUnblocked()
    {
        // الإتمام يُحرر الأموال: تسطير جديد على المال نفسه مسموح، وعلم الحجب ساقط عن المنفذة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();
        await _delegationComplete.CompleteAsync(created.Id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026", false),
            _lawyer2.Id, "lawyer2");

        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        Assert.NotNull(second);
        Assert.True(second.BlocksAssets);

        var card = await _documentDelegations.ListForDocumentAsync(source.Id);
        Assert.False(card.Single(d => d.Id == created.Id).BlocksAssets);
        Assert.Equal(assigned!.TargetDocumentId, card.Single(d => d.Id == created.Id).TargetDocumentId);
    }

    [PostgresFact]
    public async Task Create_AfterTargetStruckOff_Allowed()
    {
        // شطب المناب يُحرر الأموال (الحالة «مسجلة أصولًا» لا تتغير — يُفحص المناب نفسه).
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        target.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        await _db.SaveChangesAsync();

        var card = await _documentDelegations.ListForDocumentAsync(source.Id);
        Assert.False(card.Single(d => d.Id == created.Id).BlocksAssets);

        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        Assert.NotNull(second);
    }

    [PostgresTheory]
    [InlineData(ExecutionStatusCatalog.Recovered)]
    [InlineData(ExecutionStatusCatalog.DelegationExecuted)]
    public async Task Create_AfterTargetTerminalState_Allowed(string terminalStatus)
    {
        // كل حالة مناب نهائية (مسترد/منفذ إنابة) تُحرر الأموال رغم بقاء الإنابة «مسجلة أصولًا».
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        target.ExecStatus = terminalStatus;
        await _db.SaveChangesAsync();

        var card = await _documentDelegations.ListForDocumentAsync(source.Id);
        Assert.False(card.Single(d => d.Id == created.Id).BlocksAssets);

        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        Assert.NotNull(second);
    }

    [PostgresTheory]
    [InlineData(ExecutionStatusCatalog.StateStruckOff)]
    [InlineData(ExecutionStatusCatalog.Recovered)]
    [InlineData(ExecutionStatusCatalog.DelegationExecuted)]
    public async Task TargetTerminal_ReflectsTargetFinalState(string terminalStatus)
    {
        // A1: الحقل المحسوب مرآة IsTargetTerminal — مسجلة بمناب نهائي تُعلَّم نهائية وغير حاجبة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        target.ExecStatus = terminalStatus;
        await _db.SaveChangesAsync();

        var dto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id);
        Assert.True(dto.TargetTerminal);
        Assert.False(dto.BlocksAssets);
    }

    [PostgresFact]
    public async Task LifecycleVsBlocking_RegisteredWithTerminalTarget_StrikeOffRejectedButNewDelegationAllowed()
    {
        // D2: الفرق المقصود بين «سارية» الواسعة (S1) و«الحاجبة» الضيقة (C) في اختبار واحد —
        // مسجلة بمناب مشطوب: تسطير جديد على الأصل نفسه مسموح، وشطب المنيب مرفوض.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        target.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        await _db.SaveChangesAsync();

        var second = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        Assert.NotNull(second);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentStatusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.StateStruckOff,
                new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));
        Assert.Equal("لا يجوز شطب ملف فيه انابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task TargetTerminal_TrueForExecutedSideStruckOff()
    {
        // A1: الفرع الرابع من النهائية — شطب جهة «طالبة منفذة» (ExecutedStatus) يُنهي المناب أيضًا.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        target.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        await _db.SaveChangesAsync();

        var dto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id);
        Assert.True(dto.TargetTerminal);
        Assert.False(dto.BlocksAssets);
    }

    [PostgresFact]
    public async Task TargetTerminal_FalseForTradingTargetAndPendingDelegation()
    {
        // A1: مناب حي أو غائب (معلّقة قبل الاعتماد) → غير نهائي.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var pending = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id);
        Assert.False(pending.TargetTerminal);
        Assert.True(pending.BlocksAssets);

        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var registered = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id);
        Assert.False(registered.TargetTerminal);
        Assert.True(registered.BlocksAssets);
    }

    [PostgresFact]
    public async Task Assign_SetsTargetLawyerName_ForListColumnAndFilter()
    {
        // انحدار: اسم المحامي الموكول بالملف المناب هو مصدر عمود «المحامي المختص»
        // في «الملفات التنفيذية» وفلتر المحامي وقائمته — كان يُترك فارغًا فيُعرض «—».
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var targetId = dto!.TargetDocumentId!.Value;
        _db.ChangeTracker.Clear();
        var target = await _db.Documents.FirstAsync(d => d.Id == targetId);
        Assert.Equal(_lawyer2.FullName, target.Lawyer);

        // مستوى العقد: القائمة تعرض الاسم كما سيراه رئيس القسم/المدير/المشرف.
        var page = await _documentSearch.SearchAsync(null, null, null, null, null, null, null, null, null,
            1, 20, _branch.Id);
        Assert.Equal(_lawyer2.FullName, Assert.Single(page.Items, d => d.Id == targetId).Lawyer);

        // فلتر المحامي يلتقط الملف المناب باسمه.
        var filtered = await _documentSearch.SearchAsync(null, null, null, null, _lawyer2.FullName, null, null, null, null,
            1, 20, _branch.Id);
        Assert.Contains(filtered.Items, d => d.Id == targetId);
    }

    [PostgresFact]
    public async Task Assign_WithBlankLawyerFullName_FallsBackToUsername()
    {
        // حدّية: محامٍ بلا اسم كامل يُسجَّل المناب باسم دخوله — بنفس صيغة الإنشاء العادي.
        var nameless = User(_branch.Id, "lawyer_noname", "   ");
        _db.Users.Add(nameless);
        await _db.SaveChangesAsync();

        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(nameless.Id),
            _head1.Id, _branch.Id, "head1");

        _db.ChangeTracker.Clear();
        var target = await _db.Documents.FirstAsync(d => d.Id == dto!.TargetDocumentId!.Value);
        Assert.Equal("lawyer_noname", target.Lawyer);
    }

    [PostgresFact]
    public async Task ListForSource_AfterTargetRotation_ReturnsEffectiveTargetFileNumber()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var targetId = dto!.TargetDocumentId!.Value;
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = targetId,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = _lawyer2.Id,
        });
        await _db.SaveChangesAsync();

        var listed = await _documentDelegations.ListForDocumentAsync(source.Id);

        var assigned = Assert.Single(listed);
        Assert.Equal("1500", assigned.TargetFileNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), assigned.TargetFileYear);
    }

    [PostgresFact]
    public async Task ListForSource_WithoutTargetRotation_FallsBackToTargetOriginalFileNumber()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var target = await _db.Documents.FirstAsync(d => d.Id == dto!.TargetDocumentId!.Value);
        target.FileNumber = "300";
        target.FileYear = "2025";
        await _db.SaveChangesAsync();

        var listed = await _documentDelegations.ListForDocumentAsync(source.Id);

        var assigned = Assert.Single(listed);
        Assert.Equal("300", assigned.TargetFileNumber);
        Assert.Equal("2025", assigned.TargetFileYear);
    }

    [PostgresFact]
    public async Task ListForTarget_AfterTargetRotation_ReturnsEffectiveTargetFileNumber()
    {
        // مسار المناب (FindByTargetAsync): رقم المناب الفعّال يُعرض في بطاقته —
        // يتطلب جلب TargetDocument.BaseNumbers وإلا سقط العرض إلى الرقم الأصلي.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var targetId = dto!.TargetDocumentId!.Value;
        var rotatedYear = TestClock.Today.Year - 1;
        var target = await _db.Documents.FirstAsync(d => d.Id == targetId);
        target.FileNumber = "300";
        target.FileYear = "2025";
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = targetId,
            Year = rotatedYear,
            BaseNumber = "1500",
            CreatedById = _lawyer2.Id,
        });
        await _db.SaveChangesAsync();

        var listed = await _documentDelegations.ListForDocumentAsync(targetId);

        var assigned = Assert.Single(listed);
        Assert.Equal("1500", assigned.TargetFileNumber);
        Assert.Equal(rotatedYear.ToString(), assigned.TargetFileYear);
    }

    [PostgresFact]
    public async Task Assign_CopiesAllSourcePartiesAndBooksToTarget()
    {
        var source = await CreateSourceAsync();
        source.FileArrivalNumber = "ورود-7";
        source.FileArrivalDate = "5/8/2026";
        source.FileIncoming = "كتاب-الجهة-44";
        source.FileIncomingDate = "6/8/2026";
        source.UnderFilingNumber = "تحت-3";
        _db.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            DocumentId = source.Id,
            Name = "المصرف العقاري",
            Branch = "فرع دمشق",
            Governorate = "دمشق",
        });
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            HeirName = "حسن",
            HeirFather = "محمود",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();

        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var target = await _db.Documents
            .Include(d => d.ApplicantPublicEntities)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .FirstAsync(d => d.Id == dto!.TargetDocumentId!.Value);

        // أطراف الملف المنيب كلها تنتقل، فلا يظهر صف «الجهات العامة» أو «الكفلاء» فارغًا على الملف المناب.
        var entity = Assert.Single(target.ApplicantPublicEntities);
        Assert.Equal("المصرف العقاري", entity.Name);
        Assert.Equal("فرع دمشق", entity.Branch);
        var guarantor = Assert.Single(target.Guarantors);
        Assert.Equal("محمود", guarantor.GuarantorName);
        Assert.Equal("الحلبي", guarantor.GuarantorFamily);
        var heir = Assert.Single(target.Heirs);
        Assert.Equal("حسن", heir.HeirName);

        // كتب الملف المنيب الخمسة تنتقل (ورود الملف/كتاب الجهة/تحت رفع).
        // (تاريخ إلقاء الحجز — السادس في عقد المرآة — مغطّى باختبار التكافؤ.)
        Assert.Equal("ورود-7", target.FileArrivalNumber);
        Assert.Equal("5/8/2026", target.FileArrivalDate);
        Assert.Equal("كتاب-الجهة-44", target.FileIncoming);
        Assert.Equal("6/8/2026", target.FileIncomingDate);
        Assert.Equal("تحت-3", target.UnderFilingNumber);
    }

    [PostgresFact]
    public async Task Assign_DoesNotCopyFileReceiptFieldsToTarget()
    {
        // B6: حقلا «ورود الإخطار التنفيذي» (FileReceiptNumber/FileReceiptDate) خارج عقد
        // المرآة. الزرع أدناه حالة متسخة مستحيلة إنتاجيًا (ApplyRequest يصفّرهما على
        // طالبة تنفيذ) والغرض تثبيت العقد على مستوى الخدمة — CopyBooks هو الكاتب
        // الوحيد المحتمل على الهدف (يُبنى بـ new Document بقيم null افتراضيًا)، فأي
        // فشل في هذا الاختبار يشير إليه بدقة.
        var source = await CreateSourceAsync();
        source.FileReceiptNumber = "قيد-قديم";
        source.FileReceiptDate = new DateTime(2026, 8, 7);
        await _db.SaveChangesAsync();

        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var target = await _db.Documents.AsNoTracking()
            .FirstAsync(d => d.Id == dto!.TargetDocumentId!.Value);
        Assert.Null(target.FileReceiptNumber);
        Assert.Null(target.FileReceiptDate);
    }

    [PostgresFact]
    public async Task Update_SourceAfterAssignment_MirrorsChangesToPendingTarget()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = dto!.TargetDocumentId!.Value;

        // الملف المناب «مرآة» لا لقطة مجمدة: تعديل المنيب عبر مسار UpdateAsync الفعلي
        // يُحدَّث المناب المعلّق أصولًا (الاختبار القديم عدّل الكيان مباشرةً فتجاوز المرآة).
        var sourceRequest = await SourceEditRequestAsync(source.Id);
        sourceRequest.BorrowerName = "غيّر-بعد-الاعتماد";
        sourceRequest.AmountNumeric = 2_000_000;

        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("غيّر-بعد-الاعتماد", target.BorrowerName);
        Assert.Equal(2_000_000m, target.AmountNumeric);
    }

    [PostgresFact]
    public async Task Update_SourceAfterAssignment_MirrorsLockedFieldsToPendingTargetAndAlertsTargetLawyer()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        var sourceRequest = await SourceEditRequestAsync(source.Id);
        sourceRequest.BorrowerName = "أحمد مُحدَّث من المنيب";

        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("أحمد مُحدَّث من المنيب", target.BorrowerName);

        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id && a.TargetLawyerId == _lawyer2.Id);
        Assert.Equal(HeadAlertTargetType.Lawyer, alert.TargetType);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Contains(_lawyer2.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("تم تحديث نسخة الملف المناب", alert.Message);
        Assert.Contains("بيانات المقترض", alert.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsLockedFieldChange()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var targetRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        targetRequest.BorrowerName = "تغيير مقفول";

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, targetRequest, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الحقول المقفولة على الملف المناب", ex.Message);
        Assert.Contains("اسم المقترض", ex.Message);

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("أحمد", target.BorrowerName);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_WithDerivedWords_AcceptsRealFrontendPayloadAndKeepsAmountLocked()
    {
        // حمولة الواجهة الحقيقية لا تحمل حقول «كتابة» إطلاقًا (التفقيط مشتقّ خادميًا).
        // المناب ذو مبالغ يحمل نصًا مخزَّنًا مولَّدًا: الحارس كان يقارن الغائب بالمخزَّن
        // فيرفض كل تعديل مشروع برسالة «مبلغ العقد كتابة» — هذا اختبار الانحدار.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // المناب كما يخزّنه الإنتاج بعد الاشتقاق: مبلغ رقمي + تفقيط مولَّد.
        var target = await _db.Documents.SingleAsync(d => d.Id == targetId);
        target.AmountWords = "مليون ليرة سورية فقط لا غير";
        await _db.SaveChangesAsync();

        var targetRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        targetRequest.BorrowerHeirs.Add(new HeirDto(null, "مرسى", "أحمد", "الخطيب", null, null, null));

        var updated = await _documentUpdate.UpdateAsync(targetId, targetRequest, _lawyer2.FullName, _lawyer2.Id);

        Assert.NotNull(updated);
        Assert.Equal(1_000_000m, updated!.AmountNumeric);
        Assert.False(string.IsNullOrWhiteSpace(updated.AmountWords));
        Assert.Contains("ليرة سورية", updated.AmountWords!);
        Assert.Single(updated.BorrowerHeirs);

        // القفل لم يُفكّك: تغيير المبلغ الرقمي نفسه ما زال مرفوضًا.
        var flip = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        flip.AmountNumeric = 2_000_000m;
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, flip, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("المبلغ (الأول)", ex.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_AllowsLocalHeirAddition_AndNotifiesSourceLawyer()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var targetRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        targetRequest.BorrowerHeirs.Add(new HeirDto(null, "مرسى", "أحمد", "الخطيب", null, null, null));

        var updated = await _documentUpdate.UpdateAsync(targetId, targetRequest, _lawyer2.FullName, _lawyer2.Id);
        Assert.NotNull(updated);
        await FlushAlertsAsync();

        var target = await _db.Documents.Include(d => d.Heirs).AsNoTracking().SingleAsync(d => d.Id == targetId);
        var heir = Assert.Single(target.Heirs);
        Assert.Equal("مرسى", heir.HeirName);
        Assert.Equal("أحمد", heir.HeirFather);

        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id && a.TargetLawyerId == _lawyer1.Id);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Contains(_lawyer1.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("أُضيف الوريث", alert.Message);
        Assert.Contains("مرسى", alert.Message);
    }

    [PostgresFact]
    public async Task Register_TargetCarriesSourceFileType_AndDocumentResponseLinksSourceDelegation()
    {
        var source = await CreateSourceAsync();
        source.FileType = "متداول";
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var delegationDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single();
        Assert.Equal("متداول", delegationDto.SourceFileType);
        Assert.Equal("دمشق", delegationDto.SourceCourt);

        // مسار الملف المناب (FindByTargetAsync): الدائرة المنيبة حاضرة أيضًا في بطاقته.
        var targetDelegationDto = (await _documentDelegations.ListForDocumentAsync(targetId)).Single();
        Assert.Equal("دمشق", targetDelegationDto.SourceCourt);

        var response = await _documentService.GetAsync(targetId);
        Assert.NotNull(response);
        Assert.Equal(created.Id, response!.SourceDelegationId);
    }

    [PostgresFact]
    public async Task Assign_NotifiesAssignedLawyerViaHeadAlert()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await FlushAlertsAsync();

        // تنبيه بموجب نظام تنبيهات رئيس القسم: يُخبر المحامي المختص بإحالة ملف الإنابة عليه
        // (يصل محاميه)، مرتبط بالملف المناب المولّد (ينقله من لوحة التنبيهات إلى صفحة الملف).
        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DocumentId == dto!.TargetDocumentId);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Equal(_head1.Id, alert.CreatedById);
        Assert.Null(alert.TargetLawyerId);
        Assert.Contains(_lawyer2.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("أحال إليك رئيس القسم ملف إنابة لقيده أصولًا", alert.Message);
        Assert.Contains("دائرة تنفيذ حلب", alert.Message);
        Assert.EndsWith("ملف أحمد خالد الخطيب)", alert.Message);
    }

    [PostgresFact]
    public async Task Assign_External_NotifiesAssignedLawyerInExternalBranch()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");

        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_externalLawyer.Id),
            _head2.Id, _otherBranch.Id, "head2");
        await FlushAlertsAsync();

        // التنبيه في فرع اللاذقية (الفرع المناب) لرؤية محامي الفرع المناب فقط.
        var alert = await _db.HeadAlerts.SingleAsync(a => a.DocumentId == dto!.TargetDocumentId);
        Assert.Equal(_otherBranch.Id, alert.BranchId);
        Assert.Contains(_externalLawyer.Id, alert.Recipients.Select(r => r.UserId));
    }

    [PostgresFact]
    public async Task Assign_WrongHeadBranch_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        // رئيس قسم فرع آخر لا يملك اعتماد إنابة فرع دمشق.
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
                _head2.Id, _otherBranch.Id, "head2"));
        Assert.Contains("ضمن فرعك", ex.Message);
    }

    [PostgresFact]
    public async Task Assign_ToNonLawyer_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        // رئيس القسم نفسه ليس محاميًا مختصًا (لا يمكن أن يُكلَّف بمتابعة الإنابة).
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_head1.Id), _head1.Id, _branch.Id, "head1"));
        Assert.Contains("المحامي المختص", ex.Message);
    }

    [PostgresFact]
    public async Task Register_ByTargetLawyer_MarksRegisteredAndFillsFileData()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        var dto = await _delegationRegister.RegisterAsync(created.Id,
            new RegisterDelegationRequest("890", "2026", "5/8/2026"), _lawyer2.Id, "lawyer2");

        Assert.NotNull(dto);
        Assert.Equal(DelegationStatusCatalog.Registered, dto!.Status);
        var target = await _db.Documents.Include(d => d.RegistrationDate).FirstAsync(d => d.Id == targetId);
        Assert.Equal("890", target.FileNumber);
        Assert.Equal("2026", target.FileYear);
        Assert.False(target.IsDraft);
        Assert.Equal("2026-08-05", target.RegistrationDate!.Date);
        Assert.Equal(new DateTime(2026, 8, 5), target.RegistrationDate.DateParsed);
    }

    [PostgresFact]
    public async Task Register_ByWrongLawyer_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
                _lawyer1.Id, "lawyer1"));
        Assert.Contains("لا يمكنك تسجيل", ex.Message);
    }

    [PostgresFact]
    public async Task Register_RaisesDelegation_AroundRegisteredTarget_AndEditPageShowsSameIdentity()
    {
        // عقد «نافذة تسجيل الإنابة أصولًا»: رقم أساس الإنابة وسنة قيدها وتاريخ قيدها تُكتب
        // على اللوحة نفسها لحقول الملف المناب (FileNumber/FileYear/DocumentRegistrationDate)
        // التي تعرضها «صفحة تعديل الملف» — هي عينُها لا نسخٌ متوازية.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        // محاكاة طلب جديد تمامًا: تفريغ متعقب الكيانات — خريطة هوية السياق الواحد تُخفي
        // انفصال النافذتين بجعل القراءة اللاحقة تلتقط المثيل المتتبع نفسه دون الرجوع للقاعدة،
        // فتبقى الاختبارات خضراء بينما يتكسر الربط في الإنتاج (سياق جديد لكل طلب).
        _db.ChangeTracker.Clear();

        await _delegationRegister.RegisterAsync(created.Id,
            new RegisterDelegationRequest("890", "2026", "5/8/2026"), _lawyer2.Id, "lawyer2");

        // إعادة تحميل الملف المناب من قاعدة البيانات فعليًا (بلا تتبع) مع قناة تاريخ القيد (1:1).
        var target = await _db.Documents
            .AsNoTracking()
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId);

        Assert.Equal("890", target.FileNumber);
        Assert.Equal("2026", target.FileYear);
        Assert.False(target.IsDraft);
        Assert.Equal("2026-08-05", target.RegistrationDate!.Date);
        Assert.Equal(new DateTime(2026, 8, 5), target.RegistrationDate.DateParsed);
    }

    [PostgresFact]
    public async Task Complete_ByTargetLawyer_MarksExecutedAndPrices()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();
        var dto = await _delegationComplete.CompleteAsync(created.Id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto>
            {
                new(assetDto.Id, 750_000m),
            }, "12/8/2026", true), _lawyer2.Id, "lawyer2");

        Assert.NotNull(dto);
        Assert.Equal(DelegationStatusCatalog.Executed, dto!.Status);
        Assert.Equal("2026-08-10", dto.ReturnDate);
        Assert.Equal("12/8/2026", dto.ForcedExecutionDate);
        Assert.Equal(750_000m, dto.Assets.Single().SalePrice);

        // دائرة كاملة لتغطية البدل: يُرسَل → يُخزّن → يُعاد قراءةً ويظهر في الاستجابة.
        Assert.Equal(true, dto.SaleCoversFullDebt);
        var stored = await _db.DocumentDelegations.SingleAsync(d => d.Id == created.Id);
        Assert.Equal(true, stored.SaleCoversFullDebt);

        var target = await _db.Documents.FirstAsync(d => d.Id == targetId);
        Assert.Equal(ExecutionStatusCatalog.DelegationExecuted, target.ExecStatus);
    }

    [PostgresFact]
    public async Task Complete_NotifiesSourceLawyerViaHeadAlert()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();

        await _delegationComplete.CompleteAsync(created.Id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026", true),
            _lawyer2.Id, "lawyer2");
        await FlushAlertsAsync();

        // إشعار محامي المنيب بإتمام الإنابة: تنبيه مرتبط بالملف المنيب في فرعه،
        // يصل صاحبه (lawyer1) ويراه رئيس قسمه.
        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DocumentId == source.Id && a.ArchivedAt == null);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Equal(_lawyer2.Id, alert.CreatedById);
        Assert.Null(alert.TargetLawyerId);
        Assert.Contains(_lawyer1.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("أُعيدت الإنابة المسطرة إلى دائرة تنفيذ حلب", alert.Message);
        Assert.Contains("غطى كامل المديونية", alert.Message);
        Assert.Contains("يرجى تحديث حالة الملف", alert.Message);
        Assert.Contains("المناب: ملف 890/2026", alert.Message);
        Assert.Contains("العقار 77 من المنطقة العقارية المزة", alert.Message);
    }

    [PostgresFact]
    public async Task Complete_External_NotifiesSourceLawyerInSourceBranch()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_externalLawyer.Id),
            _head2.Id, _otherBranch.Id, "head2");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _externalLawyer.Id, "externalLawyer");
        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();

        await _delegationComplete.CompleteAsync(created.Id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026", false),
            _externalLawyer.Id, "externalLawyer");
        await FlushAlertsAsync();

        // على الرغم من أن التنفيذ جرى في فرع اللاذقية، يُنشأ تنبيه الإتمام في فرع الملف المنيب
        // (دمشق) ليكون مرئيًا لمحاميه المختص ورئيس قسمه.
        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DocumentId == source.Id && a.ArchivedAt == null);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Contains(_lawyer1.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("أُعيدت الإنابة المسطرة إلى دائرة تنفيذ حلب", alert.Message);
        Assert.Contains("لم يغطِ كامل المديونية", alert.Message);
        Assert.Contains("للتنفيذ على العقار 77 من المنطقة العقارية المزة", alert.Message);
    }

    [PostgresFact]
    public async Task Complete_MissingSalePriceOrReturnDate_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();

        var noDate = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(created.Id,
                new CompleteDelegationRequest(null, new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026"),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("تاريخ إعادة", noDate.Message);

        var noPrice = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(created.Id,
                new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto>(), "12/8/2026"),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("بدل المبيع", noPrice.Message);

        var noForcedDate = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(created.Id,
                new CompleteDelegationRequest("10/8/2026",
                    new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("تاريخ قرار الإحالة القطعية", noForcedDate.Message);

        var noCoverage = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(created.Id,
                new CompleteDelegationRequest("10/8/2026",
                    new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026"),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("غطى كامل المديونية", noCoverage.Message);
    }

    /// <summary>إنابة مسجلة أصولًا على منيب متداول (الملف المناب في ملكية lawyer2).</summary>
    private async Task<(int Id, Document Source, Document Target)> CreateRegisteredDelegationAsync()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var target = await _db.Documents.SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        return (created.Id, source, target);
    }

    [PostgresFact]
    public async Task Register_WritesStatusHistoryRowAtRegistrationDate()
    {
        // سجل حالات الملف: تسجيل الإنابة يكتب صف الحدث (المناب يُعدّ «متداولًا» حتى قبل التسجيل
        // وفق §1.3، لكن تغيّر IsDraft حدث تسجيل يجب ألا يمر بلا سجل).
        var (_, _, target) = await CreateRegisteredDelegationAsync();

        var rows = await _db.DocumentStatusHistories
            .Where(h => h.DocumentId == target.Id)
            .OrderBy(h => h.EffectiveDate).ThenBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        // تحديد صف التسجيل بالمصدر (يدوي) لا بترتيب التاريخ: الصف الابتدائي للمناب
        // يُسجَّل بـCreatedAt (لحظة الإنشاء) وقد يكون بعد تاريخ القيد المدخل.
        var registration = Assert.Single(rows,
            h => h.Source == DocumentStatusHistorySourceCatalog.Manual);
        Assert.Equal(new DateOnly(2026, 8, 5), registration.EffectiveDate);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), registration.FromBucket);
        Assert.Equal(DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating), registration.ToBucket);
    }

    [PostgresTheory]
    [InlineData(ExecutionStatusCatalog.Deferred)]
    [InlineData(ExecutionStatusCatalog.DelegationExecuted)]
    [InlineData(ExecutionStatusCatalog.StateStruckOff)]
    [InlineData(ExecutionStatusCatalog.Recovered)]
    [InlineData(ExecutionStatusCatalog.ExecutedBySettlement)]
    public async Task Complete_OnNonTradingTarget_RejectsWithE3(string targetStatus)
    {
        // C2 (E3): إتمام الإنابة «لمتداول فقط» — المناب الموروث (تريث)/المنفذ-إنابة/المشطوب/
        // المسترد/المنفذ (تسوية/جبريا) لا يُتمَّم، والرفض قبل أي تحقق آخر من بيانات الطلب.
        var (id, _, target) = await CreateRegisteredDelegationAsync();
        target.ExecStatus = targetStatus;
        if (targetStatus == ExecutionStatusCatalog.ExecutedBySettlement)
            target.ExecSubStatus = null;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(id, new CompleteDelegationRequest(null, null), _lawyer2.Id, "lawyer2"));

        Assert.Contains("لا يمكن تنفيذ انابة في ملف غير متداول", ex.Message);
    }

    [PostgresTheory]
    [InlineData(ExecutionStatusCatalog.Deferred, null)]
    [InlineData(ExecutionStatusCatalog.ExecutedBySettlement, null)]
    [InlineData(ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubFullyExecuted)]
    [InlineData(ExecutionStatusCatalog.Recovered, null)]
    [InlineData(ExecutionStatusCatalog.StateStruckOff, null)]
    [InlineData(ExecutionStatusCatalog.DelegationExecuted, null)]
    public async Task Complete_OnNonTradingSource_RejectsWithE3(string sourceStatus, string? sourceSubStatus)
    {
        // توسيع B (F10): إنابة متداخلة على مناب منتهٍ لا تُتمَّم — المصدر يجب أن يكون
        // «متداولًا أو منفذًا جزئيًا» وإلا رُفض الإتمام بإعادة E3 ذاتها.
        var (id, source, _) = await CreateRegisteredDelegationAsync();
        source.ExecStatus = sourceStatus;
        source.ExecSubStatus = sourceSubStatus;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationComplete.CompleteAsync(id, new CompleteDelegationRequest(null, null), _lawyer2.Id, "lawyer2"));

        Assert.Contains("لا يمكن تنفيذ انابة في ملف غير متداول", ex.Message);
    }

    [PostgresFact]
    public async Task Complete_OnTradingTarget_WithPartiallyExecutedSource_Succeeds()
    {
        // المنيب «منفذ جبريا / منفذ جزئيا» (N1) والمناب ما زال متداولًا — الإتمام جائز.
        var (id, source, target) = await CreateRegisteredDelegationAsync();
        source.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        source.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        await _db.SaveChangesAsync();

        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();
        var dto = await _delegationComplete.CompleteAsync(id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026", true),
            _lawyer2.Id, "lawyer2");

        Assert.Equal(DelegationStatusCatalog.Executed, dto!.Status);
        Assert.Equal(ExecutionStatusCatalog.DelegationExecuted, target.ExecStatus);
    }

    [PostgresFact]
    public async Task Create_OnDeferredSource_RejectsWithE4()
    {
        // C3 (E4): لا تُسطَّر إنابة على ملف تريث.
        var source = await CreateSourceAsync();
        source.ExecStatus = ExecutionStatusCatalog.Deferred;
        source.TarithNumber = "كتاب-تريث";
        source.TarithDate = "1/9/2026";
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));

        Assert.Contains("لا يمكن تسطير انابة في ملف تريث", ex.Message);
    }

    [PostgresFact]
    public async Task Register_OnDeferredSource_RejectsWithE5()
    {
        // N5 (E5): لا تُسجَّل إنابة بعد وصول كتاب تريث في الملف المنيب — الحالة تُفحص لحظة التسجيل.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        source.ExecStatus = ExecutionStatusCatalog.Deferred;
        source.TarithNumber = "كتاب-تريث";
        source.TarithDate = "1/9/2026";
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
                _lawyer2.Id, "lawyer2"));

        Assert.Contains("لا يمكن تسجيل الانابة لورود كتاب تريث في الملف المنيب", ex.Message);
    }

    [PostgresFact]
    public async Task Register_OnSettledSource_RejectsWithValidateSourceMessage()
    {
        // N5: لو أصبح المنيب منفَّذًا (تسوية) بعد الاعتماد تُرفض التسجيل برسالة ValidateSource القائمة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        source.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement;
        source.CollectedAmount = 500;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
                _lawyer2.Id, "lawyer2"));

        Assert.Contains("لا يمكن تسطير إنابة على ملف منفَّذ أو مشطوب", ex.Message);
        // التسجيل لم يقع: إنابة لم تُنقل إلى «مسجلة أصولًا».
        Assert.Equal(DelegationStatusCatalog.Assigned,
            (await _db.DocumentDelegations.SingleAsync(d => d.Id == created.Id)).Status);
    }

    [PostgresFact]
    public async Task Create_OnReferredToStartSource_Rejects()
    {
        // B5: لا تُسطَّر إنابة على ملف «محال الى البداية» (الحالة إحالة معلقة بلا تنفيذ).
        var source = await CreateSourceAsync();
        source.ExecStatus = ExecutionStatusCatalog.ReferredToStart;
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));

        Assert.Contains("لا يمكن تسطير انابة في ملف «محال الى البداية»", ex.Message);
    }

    [PostgresFact]
    public async Task Register_OnReferredToStartSource_Rejects()
    {
        // B5 (نمط E5): لو أصبح المنيب «محال الى البداية» بعد الاعتماد تُرفض التسجيل برسالة مخصصة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        source.ExecStatus = ExecutionStatusCatalog.ReferredToStart;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
                _lawyer2.Id, "lawyer2"));

        Assert.Contains("لا يمكن تسجيل الانابة لكون الملف المنيب «محال الى البداية»", ex.Message);
        Assert.Equal(DelegationStatusCatalog.Assigned,
            (await _db.DocumentDelegations.SingleAsync(d => d.Id == created.Id)).Status);
    }

    [PostgresFact]
    public async Task Settlement_RecoversTarget_KeepsDelegationRegisteredAndUnblocked()
    {
        // A3: تسوية المنيب بدورة واقعية (لا ضبط مباشر) — المناب «مسترد»، والإنابة تبقى
        // «مسجلة أصولًا» غير حاجبة (TargetTerminal=true) — بدل الطفرة المباشرة السابقة.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        Assert.True(await _documentStatusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement,
            new Dictionary<string, string?> { ["baraetNumber"] = "7", ["baraetDate"] = "3/7/2026" }, "lawyer1"));

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == assigned!.TargetDocumentId!.Value);
        Assert.Equal(ExecutionStatusCatalog.Recovered, target.ExecStatus);

        var dto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id);
        Assert.Equal(DelegationStatusCatalog.Registered, dto.Status);
        Assert.True(dto.TargetTerminal);
        Assert.False(dto.BlocksAssets);
    }

    private Task FlushAlertsAsync()
        => HeadAlertOutboxFlush.AllAsync(_db, _headAlerts, _tx);

    private Task<List<HeadAlert>> PendingCompletionAlertsAsync(int delegationId) =>
        _db.HeadAlerts
            .Where(a => a.DelegationId == delegationId
                && a.Kind == HeadAlertKindCatalog.DelegationPendingCompletion
                && !a.IsArchived)
            .ToListAsync();

    private Task<List<HeadAlert>> ArchivedPendingCompletionAlertsAsync(int delegationId) =>
        _db.HeadAlerts
            .Where(a => a.DelegationId == delegationId
                && a.Kind == HeadAlertKindCatalog.DelegationPendingCompletion
                && a.IsArchived)
            .ToListAsync();

    private async Task<(Document Source, DelegationDto Created, int TargetId)> RegisteredDelegationAsync()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        await FlushAlertsAsync();
        return (source, created, assigned!.TargetDocumentId!.Value);
    }

    [PostgresFact]
    public async Task AlertCleaned_AfterSettlementRecovery()
    {
        // D3: تسوية المنيب تسترد المناب (نهائي) — تنبيه «بانتظار الإتمام» يُنظَّف (كان عالقًا).
        var (source, created, _) = await RegisteredDelegationAsync();
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));

        Assert.True(await _documentStatusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement,
            new Dictionary<string, string?> { ["baraetNumber"] = "7", ["baraetDate"] = "3/7/2026" }, "lawyer1"));

        Assert.Empty(await PendingCompletionAlertsAsync(created.Id));
        var archivedAlert = Assert.Single(await ArchivedPendingCompletionAlertsAsync(created.Id));
        Assert.NotNull(archivedAlert.ArchivedAt);
    }

    [PostgresFact]
    public async Task AlertCleaned_AfterFullForcibleRecovery()
    {
        // D3: الجبرية الكاملة تسترد المناب — التنبيه يُنظَّف.
        var (source, created, _) = await RegisteredDelegationAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));

        Assert.True(await _documentStatusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedForcibly,
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = ExecutionStatusCatalog.SubFullyExecuted,
                ["forcedExecutionDate"] = "1/8/2026",
                ["soldAssetIds"] = assetId.ToString(),
            }, "lawyer1"));

        Assert.Empty(await PendingCompletionAlertsAsync(created.Id));
        var archivedAlert = Assert.Single(await ArchivedPendingCompletionAlertsAsync(created.Id));
        Assert.NotNull(archivedAlert.ArchivedAt);
    }

    [PostgresFact]
    public async Task AlertCleaned_AfterManualTargetStrikeOff()
    {
        // D3: الشطب اليدوي للمناب (نهائي) — التنبيه يُنظَّف.
        var (_, created, targetId) = await RegisteredDelegationAsync();
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));

        Assert.True(await _documentStatusCommands.UpdateStatus.UpdateStatusAsync(targetId, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer2"));

        Assert.Empty(await PendingCompletionAlertsAsync(created.Id));
        var archivedAlert = Assert.Single(await ArchivedPendingCompletionAlertsAsync(created.Id));
        Assert.NotNull(archivedAlert.ArchivedAt);
    }

    [PostgresFact]
    public async Task AlertCleaned_WhenTargetTerminalViaExecutedSide()
    {
        // D3: النهائية بكل فروع IsTargetTerminal (هنا شطب جهة المنفذ عليها) — التنبيه يُنظَّف
        // عند أول تغيير حالة لاحق للمنيب (الخطاف لا يعيد تعريف النهائية جزئيًا).
        var (source, created, targetId) = await RegisteredDelegationAsync();
        var target = await _db.Documents.SingleAsync(d => d.Id == targetId);
        target.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        await _db.SaveChangesAsync();
        Assert.Single(await PendingCompletionAlertsAsync(created.Id));

        Assert.True(await _documentStatusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement,
            new Dictionary<string, string?> { ["baraetNumber"] = "7", ["baraetDate"] = "3/7/2026" }, "lawyer1"));

        Assert.Empty(await PendingCompletionAlertsAsync(created.Id));
        var archivedAlert = Assert.Single(await ArchivedPendingCompletionAlertsAsync(created.Id));
        Assert.NotNull(archivedAlert.ArchivedAt);
    }

    [PostgresFact]
    public async Task SyncSnapshots_CountChanged_FrozenAsOrphan()
    {
        // C2: حذف الأصل + إضافة أصلين من النوع نفسه (1 لقطة مقابل 2) — اللقطة تُجمَّد
        // يتيمة كما سُطّرت (لا نقل تلقائي)، فيتحرر الجديد فعليًا مع بقاء السجل التاريخي.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var template = (await _documentService.GetAsync(source.Id))!.Assets.Single();
        var request = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == source.Id));
        request.Assets = new List<AssetDto>
        {
            template with { PropertyNumber = "99" },
            template with { PropertyNumber = "100" },
        };
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        var snap = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id).Assets.Single();
        Assert.Equal("العقار 77 من المنطقة العقارية المزة", snap.AssetLabel);
        Assert.False(snap.SnapshotAdjusted);

        // الأثر الوظيفي المقرّ: الأصل الجديد حرّ فعليًا (لا يطابقه شيء).
        var newAssetId = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "99")
            .Select(a => a.Id).SingleAsync();
        var fresh = await _delegationCreate.CreateAsync(source.Id, SampleRequest(newAssetId), _lawyer1.Id, "lawyer1");
        Assert.NotNull(fresh);
    }

    [PostgresFact]
    public async Task SyncSnapshots_SameCount_RelabelsEditedAsset()
    {
        // C2: تعديل وصف بحت مع ثبات العدد (1 مقابل 1) — يُعاد التسمية ويُعلَّم التعديل
        // (يحفظ حجب الأصل المعدّل من التحرر الصامت).
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var template = (await _documentService.GetAsync(source.Id))!.Assets.Single();
        var request = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == source.Id));
        request.Assets = new List<AssetDto> { template with { PropertyNumber = "771" } };
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);

        var snap = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == created.Id).Assets.Single();
        Assert.Equal("العقار 771 من المنطقة العقارية المزة", snap.AssetLabel);
        Assert.True(snap.SnapshotAdjusted);
    }

    [PostgresFact]
    public async Task Create_OnRealEstateWithoutDistrict_ThrowsIdentityRequired()
    {
        // هوية العقار إلزامية في أي إنابة: رقم العقار وحده بلا منطقة عقارية مرفوض —
        // المنطقة هوية للعقار إذ يتشابه رقمه بين مناطق عقارية عدة.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "200",
            // حجز مُبذَّر ليتجاوز حارس الحجز ويصل إلى حارس الهوية.
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var id = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "200")
            .Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(id), _lawyer1.Id, "lawyer1"));
        Assert.Contains("رقم العقار والمنطقة العقارية", ex.Message);
        Assert.Contains("العقار 200", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_ClearsDelegatedAssetDistrict_ThrowsIdentityLocked()
    {
        // هوية العقار المسطَّر به إنابة لا تُفرَّغ: إفراغ المنطقة العقارية مرفوض
        // (التعديل بتغيير القيمة مسموح كما في الهجرة/التصحيح).
        var (source, seizedId, _) = await CreateSourceWithDelegatedAndFreeAssetsAsync();
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == seizedId ? a with { PropertyDistrict = "" } : a)
            .ToList();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id));
        Assert.Contains("لا يمكن حذف رقم العقار أو المنطقة العقارية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_ChangesDelegatedAssetIdentity_NotifiesTargetLawyer()
    {
        // تصحيح هوية الأصل بعد الاعتماد يبقى مسموحًا، ويُخطر محامي الملف المناب وحده.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var template = (await _documentService.GetAsync(source.Id))!.Assets.Single();
        var request = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == source.Id));
        request.Assets = new List<AssetDto> { template with { PropertyNumber = "500" } };
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts
            .Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id
                && a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted);
        Assert.Contains(_lawyer2.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("العقار 500 من المنطقة العقارية المزة", alert.Message);

        var snap = (await _documentDelegations.ListForDocumentAsync(source.Id))
            .Single(d => d.Id == created.Id).Assets.Single();
        Assert.Equal("العقار 500 من المنطقة العقارية المزة", snap.AssetLabel);
        Assert.True(snap.SnapshotAdjusted);
    }

    [PostgresFact]
    public async Task UpdateSource_UnchangedDelegatedAssetIdentity_SendsNoAssetAlert()
    {
        // تعديل لا يمسّ هوية الأصل (اسم المقترض فقط) لا يُطلق إشعار «تعديل أصل».
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var request = await SourceEditRequestAsync(source.Id);
        request.BorrowerName = "اسم معدّل";
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        Assert.Empty(await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id && a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted)
            .ToListAsync());
    }

    [PostgresFact]
    public async Task UpdateSource_AssetIdentityChanged_PendingWithoutTarget_SendsNoAssetAlert()
    {
        // الإنابة المعلّقة بلا مناب (لم تُعتمد) لا محامي مناب لإخطاره — تُحدَّث اللقطة بلا إشعار.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == assetId ? a with { PropertyNumber = "555" } : a)
            .ToList();
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        Assert.Empty(await _db.HeadAlerts
            .Where(a => a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted)
            .ToListAsync());
    }

    [PostgresFact]
    public async Task UpdateSource_BorrowerAndAssetIdentity_SendsBothAlerts()
    {
        // تعديل واحد يمسّ المرآة وهوية الأصل معًا: يصل الإخطاران (عائلتان مستقلتان، مفتاحان مستقلان).
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var request = await SourceEditRequestAsync(source.Id);
        request.BorrowerName = "اسم جديد";
        request.Assets = request.Assets
            .Select(a => a.Id == assetId ? a with { PropertyNumber = "777" } : a)
            .ToList();
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var kinds = await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id && !a.IsArchived)
            .Select(a => a.Kind)
            .ToListAsync();
        Assert.Contains(HeadAlertKindCatalog.DelegationAssetAdjusted, kinds);
        Assert.Contains(HeadAlertKindCatalog.DelegationMirrorUpdated, kinds);
    }

    [PostgresFact]
    public async Task Create_OnVehicleWithoutPropertyIdentity_Succeeds()
    {
        // الإلزام يخص أصول العقار فقط — المركبة تُسطَّر بلا رقم عقار/منطقة.
        var source = await CreateSourceAsync();
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.Vehicle,
            PlateNumber = "123",
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var id = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PlateNumber == "123")
            .Select(a => a.Id).SingleAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id, SampleRequest(id), _lawyer1.Id, "lawyer1");
        Assert.Equal(AssetKindCatalog.Vehicle, Assert.Single(dto.Assets).AssetKind);
    }

    [PostgresFact]
    public async Task UpdateSource_TerminalTarget_SnapshotUpdatedButNoAssetAlert()
    {
        // R6: ملف المناب نهائي (مسترد) ⇒ اللقطة تُحدَّث لكن لا يُخطَر محاميه.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var target = await _db.Documents.SingleAsync(d => d.SourceDelegationId == created.Id);
        target.ExecStatus = ExecutionStatusCatalog.Recovered;
        await _db.SaveChangesAsync();

        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == assetId ? a with { PropertyNumber = "909" } : a)
            .ToList();
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        Assert.Empty(await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id && a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted)
            .ToListAsync());
        var snap = (await _documentDelegations.ListForDocumentAsync(source.Id))
            .Single(d => d.Id == created.Id).Assets.Single();
        Assert.Equal("العقار 909 من المنطقة العقارية المزة", snap.AssetLabel);
        Assert.True(snap.SnapshotAdjusted);
    }

    [PostgresFact]
    public async Task UpdateSource_ChangedAssetAmongTwo_NoLabelSwap_NotifiesOnlyItsDelegation()
    {
        // أصلان عقاريان + إنابتان: تغيير هوية أصلٍ واحد يجب ألّا يتبادل تسميات اللقطتين
        // ولا يُخطِر صاحب الأصل غير المتغيّر (مطابقة تامّة أولًا ثم المرشّح الوحيد).
        var source = await CreateSourceAsync(); // "77" (ثابت، id أصغر)
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "88", // المتغيّر (id أكبر)
            PropertyDistrict = "المزة",
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var unchangedB = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "77").Select(a => a.Id).SingleAsync();
        var changedA = await _db.Assets
            .Where(a => a.DocumentId == source.Id && a.PropertyNumber == "88").Select(a => a.Id).SingleAsync();

        // إنابة المتغيّر A أولًا (لقطتها أولًا)، ثم إنابة الثابت B — لتفعيل سيناريو التبادل.
        var dA = await _delegationCreate.CreateAsync(source.Id, SampleRequest(changedA), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(dA.Id, new AssignDelegationRequest(_lawyer2.Id), _head1.Id, _branch.Id, "head1");
        var dB = await _delegationCreate.CreateAsync(source.Id, SampleRequest(unchangedB), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(dB.Id, new AssignDelegationRequest(_lawyer2.Id), _head1.Id, _branch.Id, "head1");

        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == changedA ? a with { PropertyNumber = "888" } : a)
            .ToList();
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var cardA = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == dA.Id);
        var cardB = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single(d => d.Id == dB.Id);
        Assert.Equal("العقار 888 من المنطقة العقارية المزة", cardA.Assets.Single().AssetLabel);
        Assert.Equal("العقار 77 من المنطقة العقارية المزة", cardB.Assets.Single().AssetLabel);

        var alert = Assert.Single(await _db.HeadAlerts
            .Where(a => a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted)
            .ToListAsync());
        Assert.Equal(dA.Id, alert.DelegationId);
        Assert.Contains("888", alert.Message);
        Assert.DoesNotContain("العقار 77", alert.Message);
    }

    [PostgresFact]
    public async Task UpdateSource_CountChanged_FrozenKind_NoAssetAlert()
    {
        // تغيير عدد أصول النوع في التعديل نفسه يُجمّد إعادة التسمية (سلامة اللقطات اليتيمة)
        // فلا يُبنى إخطار تعديل أصل — سلوك متحفظ موثّق.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        // إضافة أصل عقاري ثانٍ (تغيّر العدد 1→2) مع تعديل هوية الأول.
        var request = await SourceEditRequestAsync(source.Id);
        request.Assets = request.Assets
            .Select(a => a.Id == assetId ? a with { PropertyNumber = "444" } : a)
            .Append(new AssetDto(null, AssetKindCatalog.RealEstate, new List<string> { "مالك" }, "تمام العقار",
                null, "555", "المزة", null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                null, "1/8/2026"))
            .ToList();
        await _documentUpdate.UpdateAsync(source.Id, request, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        // اللقطة المجمّدة تبقى كما سُطّرت (بلا إعادة تسمية ولا علامة تعديل).
        var frozen = (await _documentDelegations.ListForDocumentAsync(source.Id))
            .Single(d => d.Id == created.Id).Assets.Single();
        Assert.Equal("العقار 77 من المنطقة العقارية المزة", frozen.AssetLabel);
        Assert.False(frozen.SnapshotAdjusted);

        Assert.Empty(await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id && a.Kind == HeadAlertKindCatalog.DelegationAssetAdjusted)
            .ToListAsync());
    }

    [PostgresFact]
    public async Task Create_External_PersistsBranchAndDepositBook()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");

        Assert.True(dto.IsExternal);
        Assert.Equal(_otherBranch.Id, dto.ExternalBranchId);
        Assert.Equal("اللاذقية", dto.ExternalBranchName);
        Assert.Equal("كتاب-1", dto.DepositBookNumber);
        Assert.Equal("2026-08-02", dto.DepositBookDate);
    }

    [PostgresFact]
    public async Task Create_External_WithoutOrUnknownBranch_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var noBranch = SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = null };
        var ex1 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, noBranch, _lawyer1.Id, "lawyer1"));
        Assert.Contains("تتطلب تحديد الفرع المناب", ex1.Message);

        var unknownBranch = SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = 999_999 };
        var ex2 = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, unknownBranch, _lawyer1.Id, "lawyer1"));
        Assert.Contains("الفرع المناب غير موجود", ex2.Message);
    }

    [PostgresFact]
    public async Task Create_External_ToSourceBranch_Throws()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        // الفرع المناب = الفرع المنيب نفسه ⇒ ليست إنابة خارجية.
        var sameBranch = SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _branch.Id };
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, sameBranch, _lawyer1.Id, "lawyer1"));
        Assert.Contains("فرع الملف المنيب نفسه", ex.Message);
    }

    [PostgresFact]
    public async Task Create_Internal_SameCircuit_Throws()
    {
        var circuit = new ExecutionCircuit
        {
            BranchId = _branch.Id,
            Name = "دائرة دمشق الأولى",
            NameNorm = "دائرة دمشق الأولى",
            IsActive = true,
            CreatedById = _head1.Id,
        };
        _db.ExecutionCircuits.Add(circuit);
        await _db.SaveChangesAsync();

        var source = await CreateSourceAsync();
        source.ExecutionCircuitId = circuit.Id;
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        // الدائرة المنابة = دائرة الملف المصدر نفسه ⇒ مرفوضة.
        var sameCircuit = SampleRequest(assetId) with { IsExternal = false, DelegatedCircuitId = circuit.Id };
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, sameCircuit, _lawyer1.Id, "lawyer1"));
        Assert.Contains("دائرة التنفيذ المختصة بالملف نفسه", ex.Message);
    }

    [PostgresFact]
    public async Task Update_Pending_ToExternal_PersistsBranchAndDepositBook()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var updated = await _delegationUpdate.UpdateAsync(created.Id,
            SampleRequest(assetId) with
            {
                IsExternal = true,
                ExternalBranchId = _otherBranch.Id,
                DepositBookNumber = "كتاب-2",
                DepositBookDate = "4/8/2026",
            }, _lawyer1.Id, "lawyer1");

        Assert.NotNull(updated);
        Assert.True(updated!.IsExternal);
        Assert.Equal(_otherBranch.Id, updated.ExternalBranchId);
        Assert.Equal("كتاب-2", updated.DepositBookNumber);
        Assert.Equal("2026-08-04", updated.DepositBookDate);
    }

    [PostgresFact]
    public async Task Assign_External_ByDelegatedBranchHead_CreatesTargetInExternalBranch()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");

        // العكس: رئيس قسم الفرع المنيب لا يملك اعتماد إنابة خارجية.
        var wrongHead = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_externalLawyer.Id),
                _head1.Id, _branch.Id, "head1"));
        Assert.Contains("ضمن فرعك", wrongHead.Message);

        // رئيس قسم الفرع المناب (اللاذقية) يعتمدها ويكلف محاميًا ضمن فرعه.
        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_externalLawyer.Id),
            _head2.Id, _otherBranch.Id, "head2");

        Assert.NotNull(dto);
        Assert.Equal(DelegationStatusCatalog.Assigned, dto!.Status);
        Assert.Equal(_externalLawyer.Id, dto.AssignedLawyerId);
        var target = await _db.Documents.Include(d => d.SourceDelegation).FirstAsync(d => d.Id == dto.TargetDocumentId!.Value);
        Assert.Equal(_otherBranch.Id, target.BranchId);
        Assert.Equal("اللاذقية", target.BranchName);
        Assert.Equal(source.Id, target.SourceDelegation!.SourceDocumentId);
    }

    [PostgresFact]
    public async Task ListPendingForHead_ShowsInternalAndExternalOfHisBranchOnly()
    {
        var source = await CreateSourceAsync();
        // أصلان منفصلان: لا إنابتان على مال واحد (حارس الحجب) — نيّة الاختبار ترشيح الفروع فقط.
        _db.Assets.Add(new Asset
        {
            DocumentId = source.Id,
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "78",
            PropertyDistrict = "المزة",
            // بذرة محجوزة ليتجاوز التسطير حارس «لا إنابة على مالٍ بلا حجز».
            SeizureDate = new DateTime(2026, 8, 1),
        });
        await _db.SaveChangesAsync();
        var ids = await _db.Assets.Where(a => a.DocumentId == source.Id).OrderBy(a => a.Id).Select(a => a.Id).ToListAsync();

        var internalDelegation = await _delegationCreate.CreateAsync(source.Id, SampleRequest(ids[0]), _lawyer1.Id, "lawyer1");
        var externalDelegation = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(ids[1]) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");

        var damPending = await _pendingDelegations.ListPendingForHeadAsync(_branch.Id);
        Assert.Contains(damPending, d => d.Id == internalDelegation.Id);
        Assert.DoesNotContain(damPending, d => d.Id == externalDelegation.Id);

        var latPending = await _pendingDelegations.ListPendingForHeadAsync(_otherBranch.Id);
        Assert.Contains(latPending, d => d.Id == externalDelegation.Id);
        Assert.DoesNotContain(latPending, d => d.Id == internalDelegation.Id);
    }

    // ── دورة حياة تنبيهات الإنابة للنظام (نطاق «head») ─────────────────────────

    [PostgresFact]
    public async Task Create_Pending_NotifiesApprovalBranchHead()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await FlushAlertsAsync();

        // تنبيه نظامي لرئيس القسم: «بانتظار اعتماد الإنابة» في فرع الاعتماد (فرع المنيب
        // للداخلية)، مرتبط بالإنابة نفسها (DelegationId) لتصفيته/تحديثه آليًا.
        var alert = await _db.HeadAlerts.Include(a => a.Recipients).SingleAsync(a => a.DelegationId == created.Id);
        Assert.Equal(HeadAlertTargetType.Head, alert.TargetType);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Equal(source.Id, alert.DocumentId);
        Assert.Null(alert.TargetLawyerId);
        Assert.Contains(_head1.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Contains("بانتظار اعتماد الإنابة", alert.Message);
        Assert.Contains("دائرة تنفيذ حلب", alert.Message);
    }

    [PostgresFact]
    public async Task Create_External_Pending_NotifiesReceivingBranchHead()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var created = await _delegationCreate.CreateAsync(source.Id,
            SampleRequest(assetId) with { IsExternal = true, ExternalBranchId = _otherBranch.Id },
            _lawyer1.Id, "lawyer1");
        await FlushAlertsAsync();

        // الإنابة الخارجية: تنبيه الاعتماد في فرع الجهة المعنية بالاعتماد (الفرع المناب).
        var alert = await _db.HeadAlerts.Include(a => a.Recipients).SingleAsync(a => a.DelegationId == created.Id);
        Assert.Equal(_otherBranch.Id, alert.BranchId);
        Assert.Contains(_head2.Id, alert.Recipients.Select(r => r.UserId));
    }

    [PostgresFact]
    public async Task Update_Pending_RefreshesPendingApprovalMessage()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        await _delegationUpdate.UpdateAsync(created.Id,
            SampleRequest(assetId) with { DelegatedCourt = "دائرة تنفيذ حماة" },
            _lawyer1.Id, "lawyer1");
        await FlushAlertsAsync();

        // رسالة التنبيه تتحدث بلا تكرار (تبقى واحدة وللمستلم نفسه).
        var alert = await _db.HeadAlerts.Include(a => a.Recipients).SingleAsync(a => a.DelegationId == created.Id);
        Assert.Contains("دائرة تنفيذ حماة", alert.Message);
        Assert.DoesNotContain("دائرة تنفيذ حلب", alert.Message);
        Assert.Contains(_head1.Id, alert.Recipients.Select(r => r.UserId));
    }

    [PostgresFact]
    public async Task Delete_Pending_RemovesLinkedHeadAlerts()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        await FlushAlertsAsync();

        Assert.True(await _delegationDelete.DeleteAsync(created.Id, _lawyer1.Id, "lawyer1"));

        Assert.Empty(_db.HeadAlerts.Where(a => a.DelegationId == created.Id && a.ArchivedAt == null));
    }

    [PostgresFact]
    public async Task Assign_RemovesPendingApprovalAlert()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var dto = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await FlushAlertsAsync();

        // بعد الاعتماد: لا تنبيه معلّق لرئيس القسم، ويبقى تنبيه الملف المناب للمحامي المختص.
        Assert.DoesNotContain(
            _db.HeadAlerts,
            a => a.DelegationId == created.Id
                && a.ArchivedAt == null
                && a.Kind == HeadAlertKindCatalog.DelegationPendingApproval);
        var targetAlert = await _db.HeadAlerts.Include(a => a.Recipients)
            .SingleAsync(a => a.DocumentId == dto!.TargetDocumentId);
        Assert.Contains(_lawyer2.Id, targetAlert.Recipients.Select(r => r.UserId));
    }

    [PostgresFact]
    public async Task Register_CreatesPendingCompletionAlertForTargetBranchHead()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        await _delegationRegister.RegisterAsync(created.Id,
            new RegisterDelegationRequest("890", "2026", "5/8/2026"), _lawyer2.Id, "lawyer2");
        await FlushAlertsAsync();

        // «بانتظار الإتمام» في فرع الملف المناب (فرع متابعة الإتمام)، مرتبط بالملف المناب.
        var alert = await _db.HeadAlerts.Include(a => a.Recipients)
            .SingleAsync(a => a.DelegationId == created.Id && a.ArchivedAt == null);
        Assert.Equal(HeadAlertTargetType.Head, alert.TargetType);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Equal(targetId, alert.DocumentId);
        Assert.Contains(_head1.Id, alert.Recipients.Select(r => r.UserId));
        Assert.Equal(HeadAlertKindCatalog.DelegationPendingCompletion, alert.Kind);
        Assert.Contains("بانتظار", alert.Message);
    }

    [PostgresFact]
    public async Task Complete_RemovesPendingCompletionAlert()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");
        var assetDto = (await _documentDelegations.ListForDocumentAsync(source.Id)).Single().Assets.Single();

        await _delegationComplete.CompleteAsync(created.Id,
            new CompleteDelegationRequest("10/8/2026", new List<DelegationSaleDto> { new(assetDto.Id, 750_000m) }, "12/8/2026", true),
            _lawyer2.Id, "lawyer2");
        await FlushAlertsAsync();

        // بعد الإتمام: لا تنبيهات مرحلية للإنابة، ويبقى إشعار «أُعيدت الإنابة… منفذة» لمحامي المنيب.
        Assert.DoesNotContain(
            _db.HeadAlerts,
            a => a.DelegationId == created.Id
                && a.ArchivedAt == null
                && a.Kind == HeadAlertKindCatalog.DelegationPendingCompletion);
        var done = await _db.HeadAlerts.SingleAsync(a => a.DocumentId == source.Id && a.ArchivedAt == null);
        Assert.Contains("أُعيدت الإنابة المسطرة", done.Message);
    }

    [PostgresFact]
    public async Task SoftDeletedSource_HidesDelegationFromAllOperations()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        source.IsDeleted = true;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();

        // الفلتر العام (Configurations) يخفي الإنابة مع حذف مصدرها منطقيًا — لا عمليات ولا NRE.
        var exAssign = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id), _head1.Id, _branch.Id, "head1"));
        Assert.Contains("غير موجودة", exAssign.Message);

        var exUpdate = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _delegationUpdate.UpdateAsync(created.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("غير موجودة", exUpdate.Message);

        Assert.DoesNotContain(await _pendingDelegations.ListPendingForHeadAsync(_branch.Id), d => d.Id == created.Id);
    }

    [PostgresFact]
    public async Task SoftDeletedSource_TargetView_ReturnsEmptyWithoutCrash()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        source.IsDeleted = true;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();

        // الملف المناب النشط لا يرى إنابة مصدرها محذوف (بطاقة «تشعبات الملف» فارغة دون انهيار).
        var delegations = await _documentDelegations.ListForDocumentAsync(targetId);
        Assert.Empty(delegations);
    }

    [PostgresFact]
    public async Task Create_SourceWithOlderBaseNumber_SourceFileNumberShowsEffectiveNotOriginal()
    {
        var source = await CreateSourceAsync();
        source.FileNumber = "520";
        _db.Documents.Update(source);
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = source.Id,
            Year = 2024,
            BaseNumber = "520",
            CreatedById = _lawyer1.Id,
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = source.Id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        Assert.Equal("1500", dto.SourceFileNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), dto.SourceFileYear);
    }

    [PostgresFact]
    public async Task ListForSource_SourceRotatedAfterDelegation_SourceFileNumberUpdates()
    {
        var source = await CreateSourceAsync("520");
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        var listed1 = await _documentDelegations.ListForDocumentAsync(source.Id);
        Assert.Equal("520", Assert.Single(listed1).SourceFileNumber);

        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = source.Id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();

        var listed2 = await _documentDelegations.ListForDocumentAsync(source.Id);
        Assert.Equal("1500", Assert.Single(listed2).SourceFileNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), Assert.Single(listed2).SourceFileYear);
    }

    // ── حزمة §10: حارس المرآة (B1-B7) + قواعد النظافة (T1-T4) ────────────────

    [PostgresFact]
    public async Task Create_AfterSeizure_TargetCarriesSeizureDate()
    {
        // B5: تاريخ إلقاء الحجز المستندي ينتقل مع الكتب عند إنشاء الإنابة (سطر CopyBooks).
        var source = await CreateSourceAsync();
        source.SeizureDate = "10/8/2026";
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == assigned!.TargetDocumentId);
        Assert.Equal("10/8/2026", target.SeizureDate);
    }

    [PostgresFact]
    public async Task Create_DraftSource_RejectsDelegation()
    {
        // T2: رفض التسطير على ملف تحت رفع (بلا رقم قيد) — الرقم ضروري لرابطة المصدر/الهدف.
        var source = await CreateSourceAsync();
        source.IsDraft = true;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1"));
        Assert.Contains("تحت رفع", ex.Message);
    }

    [PostgresFact]
    public async Task Create_PartiallyExecutedSource_AllowsDelegation()
    {
        // T2: «منفذ جبريا/منفذ جزئيا» ما زال متداولًا — الإنابة ترخّص لها (IsExecuted خاطئة).
        var source = await CreateSourceAsync();
        source.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        source.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();

        var dto = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");

        Assert.True(dto.Id > 0);
        Assert.Equal(DelegationStatusCatalog.PendingHead, dto.Status);
    }

    [PostgresFact]
    public async Task Update_SourceDeletesMiddleGuarantor_MirrorRemovesItAndNamesDeletedHeirs()
    {
        // T3 + B7 + قرار 8: حذف كفيل أوسط من المنيب يمرر إلى المناب مع ورثته المرتبطين برقمه،
        // ويُسمَّى الورثة المحذوفون مع الكفيل المحذوف في التنبيه الموحّد.
        var source = await CreateSourceAsync();
        _db.Guarantors.AddRange(
            new Guarantor
            {
                DocumentId = source.Id,
                GuarantorNumber = 2,
                GuarantorName = "محمود",
                GuarantorFather = "سامي",
                GuarantorFamily = "الحلبي",
                GuarantorNature = PartyNatureCatalog.Natural,
            },
            new Guarantor
            {
                DocumentId = source.Id,
                GuarantorNumber = 3,
                GuarantorName = "علي",
                GuarantorFather = "حسن",
                GuarantorFamily = "الأمين",
                GuarantorNature = PartyNatureCatalog.Natural,
            });
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            HeirName = "حسن",
            HeirFather = "محمود",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        // مصدر يحذف الكفيل رقم 2 (مارت بين 2 و3) مع ورثته — يبقى رقم 3 فقط.
        // الأصول تُعاد بهوياتها (قفل «الحجز بعد التسطير» يمنع إسقاط صف مرجعي).
        var sourceDoc = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .Include(d => d.Assets).ThenInclude(a => a.Owners)
            .SingleAsync(d => d.Id == source.Id);
        var sourceRequest = MirrorRequestWithParties(sourceDoc);
        sourceRequest.Assets = MirrorAssets(sourceDoc);
        sourceRequest.Guarantors = sourceRequest.Guarantors.Where(g => g.GuarantorNumber != 2).ToList();

        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var target = await _db.Documents
            .Include(d => d.Guarantors).Include(d => d.Heirs)
            .AsNoTracking().SingleAsync(d => d.Id == targetId);
        var remaining = Assert.Single(target.Guarantors);
        Assert.Equal(3, remaining.GuarantorNumber);
        Assert.Empty(target.Heirs);

        var alert = await _db.HeadAlerts
            .SingleAsync(a => a.DelegationId == created.Id && a.TargetLawyerId == _lawyer2.Id);
        Assert.Contains("حُذف من المنيب", alert.Message);
        Assert.Contains("محمود سامي الحلبي", alert.Message);
        Assert.Contains("وورثته (حسن محمود الحلبي)", alert.Message);
    }

    [PostgresFact]
    public async Task Update_Source_WithLocalRepresentativeOnTarget_MirrorSkipsAddressWithoutNoise()
    {
        // B7/قرار 17: عند وجود ممثل محلي على المناب تترك المرآة عنوانه/نوعه كما هو (المتفرغ محليًا)
        // ولا تطلق تنبيه «بيانات المقترض» ضجيجًا.
        var source = await CreateSourceAsync();
        source.BorrowerAddress = "عنوان-المصدر";
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // ممثل محلي على المناب مع عنوان مخزَّن قبله (الممثل إضافة محلية مسموحة).
        var addRep = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        addRep.BorrowerRepresentativeName = "ممثل";
        addRep.BorrowerRepresentativeFather = "المقترض";
        addRep.BorrowerRepresentativeFamily = "المحلي";
        addRep.BorrowerRepresentativeCapacity = "ولي";
        addRep.BorrowerRepresentativeAddressType = "عنوان";
        addRep.BorrowerRepresentativeAddress = "عنوان-الممثل";
        await _documentUpdate.UpdateAsync(targetId, addRep, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var before = await _db.HeadAlerts.CountAsync(a => a.DelegationId == created.Id);

        // تغيير عنوان المنيب: المرآة تتجاوز الكتابة فوق عنوان المناب (بلا تنبيه ضجيج).
        var sourceRequest = await SourceEditRequestAsync(source.Id);
        sourceRequest.BorrowerAddress = "عنوان-المصدر-الجديد";
        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var target = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("عنوان-المصدر", target.BorrowerAddress);
        Assert.Equal(before, await _db.HeadAlerts.CountAsync(a => a.DelegationId == created.Id));
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsGuarantorHeirRemoveOrEdit()
    {
        // B2/قرار 12: ورثة الكفيل إضافة-فقط بالمفتاح الهوياتي — حذف أو تعديل قائم مرفوض.
        var source = await CreateSourceAsync();
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            HeirName = "حسن",
            HeirFather = "محمود",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "عنوان-كفيل",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var baseRequest = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var guarantor = baseRequest.Guarantors.Single();

        // حذف الوريث القائم: مرفوض.
        var removeHeir = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        removeHeir.Guarantors = new List<GuarantorDto> { guarantor with { Heirs = new List<HeirDto>() } };
        var exRemove = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, removeHeir, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن حذف ورثة الكفيل", exRemove.Message);
        Assert.Contains("محمود سامي الحلبي", exRemove.Message);

        // تعديل عنوان وريث قائم (نفس الهوية بقيمة مختلفة): مرفوض.
        var editHeir = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        editHeir.Guarantors = new List<GuarantorDto>
        {
            guarantor with
            {
                Heirs = new List<HeirDto> { new(null, "حسن", "محمود", "الحلبي", "أصالة", "عنوان", "عنوان-معدل") },
            },
        };
        var exEdit = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, editHeir, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل ورثة الكفيل", exEdit.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_AllowsFirstHeirRepresentativeAndReportsAddition()
    {
        // ممثل الوريث على الملف المناب: تعبئة أول مرة مسموحة، وتُبلَّغ كإضافة محلية
        // تظهر في بطاقة «تشعبات الملف» عند المنيب.
        var source = await CreateSourceAsync();
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = null,
            HeirName = "محمود",
            HeirFather = "سامي",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "المزة",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var request = MirrorRequestWithParties(target);
        request.BorrowerHeirs = new List<HeirDto>
        {
            request.BorrowerHeirs.Single() with
            {
                AddressType = "",
                Address = "",
                RepresentativeName = "سمير",
                RepresentativeFather = "حسن",
                RepresentativeFamily = "علي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "موطن مختار",
                RepresentativeAddress = "المزة",
            },
        };

        await _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var stored = await _db.Documents
            .AsNoTracking()
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var heir = Assert.Single(stored.Heirs);
        Assert.Equal("سمير", heir.RepresentativeName);
        Assert.Equal("ولي", heir.RepresentativeCapacity);
        Assert.Null(heir.HeirAddress);
        Assert.Null(heir.AddressType);

        var alert = await _db.HeadAlerts.SingleAsync(a =>
            a.DelegationId == created.Id && a.Kind == HeadAlertKindCatalog.DelegationMirrorLocalAddition);
        Assert.Contains("أُضيف الممثل الشرعي للوريث محمود سامي الحلبي", alert.Message);

        var sourceDtos = await _documentDelegations.ListForDocumentAsync(source.Id);
        var dto = Assert.Single(sourceDtos);
        Assert.NotNull(dto.LocalAddition);
        Assert.Equal(1, dto.LocalAddition!.Count);
        Assert.Contains("الممثل الشرعي للوريث", dto.LocalAddition.LastMessage);
        Assert.NotNull(dto.LocalAddition.LastAt);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_LocalAdditionSurvivesAlertArchiving()
    {
        // سجل الإضافة المحلية محفوظ على صف الإنابة لا على التنبيه: أرشفة تنبيه المرآة
        // (أو تنظيفه لاحقًا) لا تمحو الملاحظة من بطاقة «تشعبات الملف».
        var source = await CreateSourceAsync();
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = null,
            HeirName = "محمود",
            HeirFather = "سامي",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "المزة",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var request = MirrorRequestWithParties(target);
        request.BorrowerHeirs = new List<HeirDto>
        {
            request.BorrowerHeirs.Single() with
            {
                AddressType = "",
                Address = "",
                RepresentativeName = "سمير",
                RepresentativeFather = "حسن",
                RepresentativeFamily = "علي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "موطن مختار",
                RepresentativeAddress = "المزة",
            },
        };

        await _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var archived = await _headAlerts.ArchiveByDelegationAsync(
            created.Id,
            new HashSet<string> { HeadAlertKindCatalog.DelegationMirrorLocalAddition },
            "أرشفة تنبيه الإضافة المحلية في الاختبار");
        await _db.SaveChangesAsync();
        await FlushAlertsAsync();
        Assert.Equal(1, archived);

        var activeAlerts = await _db.HeadAlerts.CountAsync(a =>
            a.DelegationId == created.Id
            && a.Kind == HeadAlertKindCatalog.DelegationMirrorLocalAddition
            && !a.IsArchived);
        Assert.Equal(0, activeAlerts);

        var dto = Assert.Single(await _documentDelegations.ListForDocumentAsync(source.Id));
        Assert.NotNull(dto.LocalAddition);
        Assert.Equal(1, dto.LocalAddition!.Count);
        Assert.Contains("الممثل الشرعي للوريث", dto.LocalAddition.LastMessage);
        Assert.NotNull(dto.LocalAddition.LastAt);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_LocalAdditionCountAccumulatesAcrossSaves()
    {
        // العدّاد تراكمي بعدد العناصر المضافة (وريث/ممثل) لا بعدد عمليات الحفظ.
        var source = await CreateSourceAsync();
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = null,
            HeirName = "محمود",
            HeirFather = "سامي",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "المزة",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // (1) ممثل شرعي للوريث القائم ⇒ إضافة واحدة.
        var target = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var first = MirrorRequestWithParties(target);
        first.BorrowerHeirs = new List<HeirDto>
        {
            first.BorrowerHeirs.Single() with
            {
                AddressType = "",
                Address = "",
                RepresentativeName = "سمير",
                RepresentativeFather = "حسن",
                RepresentativeFamily = "علي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "موطن مختار",
                RepresentativeAddress = "المزة",
            },
        };
        await _documentUpdate.UpdateAsync(targetId, first, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        // (2) وريث جديد ⇒ إضافة ثانية (الحفظ نفسه لا يحتسب مرة أخرى).
        var refreshed = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var second = MirrorRequestWithParties(refreshed);
        second.BorrowerHeirs = second.BorrowerHeirs
            .Append(new HeirDto(null, "سامر", "حسن", "العلي", "أصالة", "عنوان", "الحريقة"))
            .ToList();
        await _documentUpdate.UpdateAsync(targetId, second, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var dto = Assert.Single(await _documentDelegations.ListForDocumentAsync(source.Id));
        Assert.NotNull(dto.LocalAddition);
        Assert.Equal(2, dto.LocalAddition!.Count);
        Assert.Contains("أُضيف الوريث سامر حسن العلي", dto.LocalAddition.LastMessage);
        Assert.DoesNotContain("محمود", dto.LocalAddition.LastMessage);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_LocalAdditionSummaryKeepsNewestWithinColumnLimit()
    {
        // الدفعة الكبيرة تُلخَّص بأحدث الإضافات داخل سقف العمود (1000) بعلامة قص في البداية،
        // والعدّاد يبقى صحيحًا بعدد العناصر كلها.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var request = MirrorRequestWithParties(target);
        var longName = new string('م', 80);
        request.BorrowerHeirs = Enumerable.Range(1, 12)
            .Select(i => new HeirDto(
                null, $"{longName}{i:00}", "والد", "عائلة", "أصالة", "عنوان", "دمشق"))
            .ToList();

        await _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var dto = Assert.Single(await _documentDelegations.ListForDocumentAsync(source.Id));
        Assert.NotNull(dto.LocalAddition);
        Assert.Equal(12, dto.LocalAddition!.Count);
        Assert.True(dto.LocalAddition.LastMessage.Length <= 1000);
        Assert.StartsWith("… ", dto.LocalAddition.LastMessage);
        // أحدث وريث يبقى ظاهرًا في الملخص، وأقدمهم يُقصّ.
        Assert.Contains($"{longName}12", dto.LocalAddition.LastMessage);
        Assert.DoesNotContain($"{longName}01", dto.LocalAddition.LastMessage);
        // العلاقة الملزمة بين العدّاد والملخص: الملخص يعرض أحدث ما اتّسع له العمود فقط،
        // بينما العدّاد يحصي **كل** الإضافات. الواجهة تفصل الدلالتين بتسمية «آخر إضافة»،
        // فهذا الفرق مقصود ولا يعني نقصًا في العدّاد (أي «إصلاح» يجعله يعدّ الظاهر يخالف العقد).
        var visible = dto.LocalAddition.LastMessage.Split("أُضيف الوريث").Length - 1;
        Assert.InRange(visible, 1, 11);
        Assert.True(visible < dto.LocalAddition.Count);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsHeirRepresentativeEditOrRemoval()
    {
        // الممثل المخزَّن للوريث على المناب مقفول: لا يُعدَّل ولا يُزال (كالمقترض/الكفيل).
        var source = await CreateSourceAsync();
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = null,
            HeirName = "محمود",
            HeirFather = "سامي",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "المزة",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var target = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var addRep = MirrorRequestWithParties(target);
        addRep.BorrowerHeirs = new List<HeirDto>
        {
            addRep.BorrowerHeirs.Single() with
            {
                AddressType = "",
                Address = "",
                RepresentativeName = "سمير",
                RepresentativeFather = "حسن",
                RepresentativeFamily = "علي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "عنوان",
                RepresentativeAddress = "المزة",
            },
        };
        await _documentUpdate.UpdateAsync(targetId, addRep, _lawyer2.FullName, _lawyer2.Id);

        var stored = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId);
        var baseRequest = MirrorRequestWithParties(stored);

        var edit = baseRequest;
        edit.BorrowerHeirs = new List<HeirDto>
        {
            edit.BorrowerHeirs.Single() with { RepresentativeName = "ممثل آخر" },
        };
        var exEdit = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, edit, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الممثل الشرعي للوريث", exEdit.Message);

        var remove = baseRequest;
        remove.BorrowerHeirs = new List<HeirDto>
        {
            remove.BorrowerHeirs.Single() with
            {
                RepresentativeName = null,
                RepresentativeFather = null,
                RepresentativeFamily = null,
                RepresentativeCapacity = null,
                RepresentativeAddressType = null,
                RepresentativeAddress = null,
            },
        };
        var exRemove = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, remove, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن إزالة الممثل الشرعي للوريث", exRemove.Message);
    }


    [PostgresFact]
    public async Task Update_Source_AddsBorrowerRepresentative_TargetHasLocalHeirs_DoesNotCopyRepresentative()
    {
        // تعارض المرآة: المناب أضاف ورثة محليين، ثم أضاف المنيب ممثلًا للمقترض.
        // لا يُنسخ الممثل إلى المناب (لا يجتمعان)، ويبقى الوريث المحلي سليمًا.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var addHeirs = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        addHeirs.BorrowerHeirs.Add(new HeirDto(null, "وريث", "أب", "عائلة", "أصالة", "عنوان", "المزة"));
        await _documentUpdate.UpdateAsync(targetId, addHeirs, _lawyer2.FullName, _lawyer2.Id);

        var sourceRequest = await SourceEditRequestAsync(source.Id);
        sourceRequest.BorrowerRepresentativeName = "ممثل";
        sourceRequest.BorrowerRepresentativeFather = "أب";
        sourceRequest.BorrowerRepresentativeFamily = "عائلة";
        sourceRequest.BorrowerRepresentativeCapacity = "ولي";
        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);

        var target = await _db.Documents
            .Include(d => d.Heirs)
            .AsNoTracking()
            .SingleAsync(d => d.Id == targetId);
        Assert.Null(target.BorrowerRepresentativeName);
        Assert.Single(target.Heirs);
    }


    [PostgresFact]
    public async Task Update_TargetMirror_RejectsDuplicateGuarantorNumbersWithValidationError()
    {
        // متانة: رقم الكفيل مفتاح هوية للدمج والمقارنة (لا قيد فريد على (DocumentId, GuarantorNumber)
        // في القاعدة). تكراره يجب أن يُرفض برسالة تحقق صريحة، لا بانهيار ToDictionary الداخلي (500).
        var source = await CreateSourceAsync();
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var duplicated = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var guarantor = duplicated.Guarantors.Single();
        duplicated.Guarantors = new List<GuarantorDto> { guarantor, guarantor with { Id = null } };

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, duplicated, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("أرقام الكفلاء مكررة", ex.Message);

        // الحالة المخزَّنة لم تُمسّ (الرفض قبل أي كتابة).
        var stored = await _db.Documents.AsNoTracking().Include(d => d.Guarantors).SingleAsync(d => d.Id == targetId);
        Assert.Equal(2, stored.Guarantors.Single().GuarantorNumber);
    }

    [PostgresFact]
    public async Task MirrorSync_MassGuarantorRemoval_KeepsFullAlertMessage()
    {
        // مع 49 كفيلًا بأسماء طويلة: حذفهم دفعة من المنيب يُزامَن للمناب، ورسالة
        // التنبيه المدمجة تحتفظ بكل الأسماء المحذوفة (لا قصّ عند حد العمود القديم).
        var source = await CreateSourceAsync();
        for (var n = 1; n <= PartyLimitsCatalog.MaxGuarantors; n++)
        {
            _db.Guarantors.Add(new Guarantor
            {
                DocumentId = source.Id,
                GuarantorNumber = n,
                GuarantorName = new string('ك', 60),
                GuarantorFather = new string('ف', 10),
                GuarantorFamily = new string('ع', 10),
                GuarantorNature = PartyNatureCatalog.Natural,
            });
        }
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // حذف الكفلاء الـ49 من المنيب دفعة واحدة (0 كفلاء حد أدنى مسموح).
        var loaded = await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .Include(d => d.Assets).ThenInclude(a => a.Owners)
            .SingleAsync(d => d.Id == source.Id);
        var edit = MirrorRequestWithParties(loaded);
        edit.Assets = MirrorAssets(loaded);
        edit.Guarantors = new List<GuarantorDto>();
        // المزامنة للمناب وإطلاق التنبيه يتمّان داخل UpdateAsync نفسه.
        await _documentUpdate.UpdateAsync(source.Id, edit, _lawyer1.FullName, _lawyer1.Id);
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts
            .Where(a => a.DelegationId == created.Id)
            .OrderByDescending(a => a.Id)
            .FirstAsync();
        Assert.Contains("الكفلاء", alert.Message);
        Assert.True(alert.Message.Length > 2000);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsHeirsOrRepresentativeOnLegalEntity()
    {
        // B3/قرار 12 و16: لا ورثة ولا ممثل على طرف اعتباري (ApplyRequest يُسقطها بصمت فتُرفض صراحةً).
        var source = await CreateSourceAsync();
        source.BorrowerNature = PartyNatureCatalog.Legal;
        source.BorrowerRegistrationNumber = "1234";
        source.BorrowerRepresentedBy = "مديرها";
        // كفيل اعتباري قائم على المنيب: تُنسَخ منه نسخة اعتبارية إلى المناب، ولا يصح عليها
        // لا ورثة ولا ممثل (الحارس يفحص الكفلاء القائمين لا الجدد — يُمنع إضافة كفيل أصلًا).
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "شركة الكفل",
            GuarantorNature = PartyNatureCatalog.Legal,
            GuarantorRegistrationNumber = "99",
            GuarantorRepresentedBy = "مديرها",
        });
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var withBorrowerHeir = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        withBorrowerHeir.BorrowerHeirs.Add(new HeirDto(null, "غريب", "عن", "المقترض", null, null, null));
        var exHeir = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, withBorrowerHeir, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن إضافة ورثة أو ممثل شرعي على المقترض الاعتباري", exHeir.Message);

        var withBorrowerRep = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        withBorrowerRep.BorrowerRepresentativeName = "ممثل";
        withBorrowerRep.BorrowerRepresentativeFather = "على";
        withBorrowerRep.BorrowerRepresentativeFamily = "المقترض";
        var exRep = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, withBorrowerRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن إضافة ورثة أو ممثل شرعي على المقترض الاعتباري", exRep.Message);

        // كفيل اعتباري قائم بممثل مرسَل معه: مرفوض صراحةً (رقمه القائم + حقول تمثيل).
        var withGuarantorRep = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var legal = withGuarantorRep.Guarantors.Single(g => g.GuarantorNumber == 2);
        withGuarantorRep.Guarantors = new List<GuarantorDto>
        {
            legal with
            {
                RepresentativeName = "ممثل",
                RepresentativeFather = "الشركة",
                RepresentativeFamily = "المحلي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "عنوان",
                RepresentativeAddress = "عنوان-الممثل",
            },
        };
        var exGuarantor = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, withGuarantorRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("على الكفيل الاعتباري", exGuarantor.Message);
        Assert.Contains("شركة الكفل", exGuarantor.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsExistingRepresentativeEditOrRemoval()
    {
        // B3/قرار 16: تعديل ممثل قائم كإزالته مرفوض — لا صمت.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var addRep = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        addRep.BorrowerRepresentativeName = "ممثل";
        addRep.BorrowerRepresentativeFather = "المقترض";
        addRep.BorrowerRepresentativeFamily = "المحلي";
        addRep.BorrowerRepresentativeCapacity = "ولي";
        addRep.BorrowerRepresentativeAddressType = "عنوان";
        addRep.BorrowerRepresentativeAddress = "عنوان-الممثل";
        await _documentUpdate.UpdateAsync(targetId, addRep, _lawyer2.FullName, _lawyer2.Id);

        // إزالة الممثل القائم (الطلب بلا ممثل): مرفوض.
        var removeRep = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        removeRep.BorrowerRepresentativeName = null;
        removeRep.BorrowerRepresentativeFather = null;
        removeRep.BorrowerRepresentativeFamily = null;
        removeRep.BorrowerRepresentativeCapacity = null;
        removeRep.BorrowerRepresentativeAddressType = null;
        removeRep.BorrowerRepresentativeAddress = null;
        var exRemove = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, removeRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن إزالة الممثل الشرعي للمقترض", exRemove.Message);

        // تعديل اسم الممثل القائم: مرفوض.
        var editRep = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        editRep.BorrowerRepresentativeName = "اسم-معدل";
        var exEdit = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, editRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الممثل الشرعي للمقترض", exEdit.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RejectsExistingGuarantorRepresentativeEditOrRemoval()
    {
        // B3/قرار 16: ممثل الكفيل القائم كممثل المقترض — تعديله أو إزالته مرفوض.
        var source = await CreateSourceAsync();
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var addRep = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var existing = addRep.Guarantors.Single();
        addRep.Guarantors = new List<GuarantorDto>
        {
            existing with
            {
                RepresentativeName = "ولي",
                RepresentativeFather = "الكفيل",
                RepresentativeFamily = "المحلي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "عنوان",
                RepresentativeAddress = "عنوان-الممثل",
            },
        };
        await _documentUpdate.UpdateAsync(targetId, addRep, _lawyer2.FullName, _lawyer2.Id);

        var removeRep = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var stored = removeRep.Guarantors.Single();
        removeRep.Guarantors = new List<GuarantorDto>
        {
            stored with
            {
                RepresentativeName = null, RepresentativeFather = null, RepresentativeFamily = null,
                RepresentativeCapacity = null, RepresentativeAddressType = null, RepresentativeAddress = null,
            },
        };
        var exRemove = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, removeRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن إزالة الممثل الشرعي للكفيل", exRemove.Message);

        var editRep = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var withRep = editRep.Guarantors.Single();
        editRep.Guarantors = new List<GuarantorDto> { withRep with { RepresentativeName = "اسم-معدل" } };
        var exEdit = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, editRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الممثل الشرعي للكفيل", exEdit.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_ReverseAlertNamesTheGuarantorOfAddedHeir()
    {
        // B2/قرار 12: التنبيه العكسي للمنيب يُسمّي الكفيل عند إضافة وريث له («لكفيل-N»).
        var source = await CreateSourceAsync();
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            HeirName = "حسن",
            HeirFather = "محمود",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var request = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var existing = request.Guarantors.Single();
        request.Guarantors = new List<GuarantorDto>
        {
            existing with
            {
                Heirs = new List<HeirDto>
                {
                    new(null, "حسن", "محمود", "الحلبي", "أصالة", "عنوان", null),
                    new(null, "قاسم", "محمود", "الحلبي", "أصالة", "عنوان", null),
                },
            },
        };

        await _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id);
        await FlushAlertsAsync();

        var target = await _db.Documents.Include(d => d.Heirs).AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal(2, target.Heirs.Count);

        var alert = await _db.HeadAlerts
            .SingleAsync(a => a.DelegationId == created.Id && a.TargetLawyerId == _lawyer1.Id);
        Assert.Contains("أُضيف الوريث قاسم محمود الحلبي", alert.Message);
        Assert.Contains("لكفيل-2", alert.Message);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_NotifiesPendingTargetsWithStatusChangeAlert()
    {
        // B4: التراجع عن الشطب يُنبه المنابات المعلقة بالنص الموحد كالشطب ذاته.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");

        source.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();

        var restored = await _documentStatusCommands.RestoreStruckOff.RestoreStruckOffAsync(source.Id,
            new RenewalRequest { RenewalFileNumber = "899", RenewalYear = 2026 }, "lawyer1");
        Assert.True(restored);
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts
            .SingleAsync(a => a.DelegationId == created.Id && a.TargetLawyerId == _lawyer2.Id);
        Assert.Equal(_branch.Id, alert.BranchId);
        Assert.Contains("تغيّرت حالة الملف المنيب", alert.Message);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_RepeatSaveWithHeirs_AcceptedWithEmptyAddress()
    {
        // T4/قرار 13: حفظ متكرر بلا إضافة (مع ورثة) لا يُرفض ويُخزَّن العنوان فارغًا باطراد.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var addHeir = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        addHeir.BorrowerHeirs.Add(new HeirDto(null, "مرسى", "أحمد", "الخطيب", "أصالة", "عنوان", null));
        await _documentUpdate.UpdateAsync(targetId, addHeir, _lawyer2.FullName, _lawyer2.Id);

        var repeated = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));

        var updated = await _documentUpdate.UpdateAsync(targetId, repeated, _lawyer2.FullName, _lawyer2.Id);
        Assert.NotNull(updated);

        var stored = await _db.Documents.Include(d => d.Heirs).AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Single(stored.Heirs);
        // العنوان فارغ (ثابت «ورثة/ممثل ⟺ عنوان فارغ» — قرار 13-ب)؛ نوع العنوان يبقى قيمةً
        // تزيينية منسوخة لا تُعرض بلا عنوان (الواجهة تحتفظ به أيضًا — لا يُفحص هنا).
        Assert.Null(stored.BorrowerAddress);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_AddRepresentativeOverHeirs_Rejected()
    {
        // القاعدة الصارمة: لا يجتمع ممثل الطرف مع ورثته — حتى على المناب.
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var addHeirs = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        addHeirs.BorrowerHeirs.AddRange(new List<HeirDto>
        {
            new(null, "مرسى", "أحمد", "الخطيب", "أصالة", "عنوان", "عنوان-وريث-1"),
            new(null, "سلمى", "أحمد", "الخطيب", "أصالة", "عنوان", "عنوان-وريث-2"),
        });
        await _documentUpdate.UpdateAsync(targetId, addHeirs, _lawyer2.FullName, _lawyer2.Id);

        var addRep = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        addRep.BorrowerRepresentativeName = "ممثل";
        addRep.BorrowerRepresentativeFather = "لها";
        addRep.BorrowerRepresentativeFamily = "المحلي";
        addRep.BorrowerRepresentativeCapacity = "ولي";
        addRep.BorrowerRepresentativeAddressType = "عنوان";
        addRep.BorrowerRepresentativeAddress = "عنوان-الممثل";

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, addRep, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يجتمع الممثل الشرعي مع الورثة — المقترض", ex.Message);

        var stored = await _db.Documents.Include(d => d.Heirs).AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal(2, stored.Heirs.Count);
        Assert.Null(stored.BorrowerRepresentativeName);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_GuarantorRepresentativeOverHeirs_Rejected()
    {
        // القاعدة نفسها للكفيل: لا ممثل مع ورثة على الطرف نفسه.
        var source = await CreateSourceAsync();
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            GuarantorName = "محمود",
            GuarantorFather = "سامي",
            GuarantorFamily = "الحلبي",
            GuarantorAddress = "عنوان-كفيل",
            AddressType = "عنوان",
            GuarantorNature = PartyNatureCatalog.Natural,
        });
        _db.Heirs.Add(new Heir
        {
            DocumentId = source.Id,
            GuarantorNumber = 2,
            HeirName = "حسن",
            HeirFather = "محمود",
            HeirFamily = "الحلبي",
            AddressType = "عنوان",
            HeirAddress = "عنوان-وريث",
        });
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var request = MirrorRequestWithParties(await _db.Documents
            .Include(d => d.RegistrationDate)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .SingleAsync(d => d.Id == targetId));
        var existing = request.Guarantors.Single();
        request.Guarantors = new List<GuarantorDto>
        {
            existing with
            {
                RepresentativeName = "ولي",
                RepresentativeFather = "الكفيل",
                RepresentativeFamily = "المحلي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "عنوان",
                RepresentativeAddress = "عنوان-الممثل",
            },
        };

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يجتمع الممثل الشرعي مع الورثة — الكفيل 2", ex.Message);

        var stored = await _db.Documents
            .Include(d => d.Guarantors).Include(d => d.Heirs)
            .AsNoTracking().SingleAsync(d => d.Id == targetId);
        var guarantor = Assert.Single(stored.Guarantors);
        Assert.Null(guarantor.RepresentativeName);
        Assert.Single(stored.Heirs);
    }

    [PostgresFact]
    public async Task Update_TargetMirror_EmptyingAddressWithoutFamily_StillRejected()
    {
        // T4/قرار 13: تفريغ العنوان بلا ورثة/ممثل في الطلب يبقى فرقًا مقفولًا (لا إعفاء حضور).
        var source = await CreateSourceAsync();
        source.BorrowerAddress = "عنوان-محفوظ";
        source.BorrowerAddressType = "عنوان";
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("890", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        var request = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        request.BorrowerAddress = null;
        request.BorrowerAddressType = null;

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, request, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الحقول المقفولة على الملف المناب", ex.Message);
        Assert.Contains("عنوان المقترض", ex.Message);

        var stored = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("عنوان-محفوظ", stored.BorrowerAddress);
    }

    /// <summary>حالة اختبار تكافؤ قوائم الحقول: نسخ الإنشاء ↔ دمج المرآة ↔ فحوص الحارس.</summary>
    private sealed record FieldEquivalenceCase(
        string Label,
        Func<Document, object?> EntityGet,
        Action<Document, object?> EntitySet,
        Action<DocumentUpsertRequest, object?> RequestSet,
        object? V1,
        object? V2,
        object? Flip);

    private async Task AssertFieldEquivalenceAsync(FieldEquivalenceCase c, int seq)
    {
        // 1) نسخ الإنشاء: الهدف يحمل قيمة المصدر عند الاعتماد.
        var source = await CreateSourceAsync();
        c.EntitySet(source, c.V1);
        await _db.SaveChangesAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;
        var copied = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal(c.V1, c.EntityGet(copied));

        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest($"890{seq:D4}", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // 2) دمج المرآة: تعديل المنيب يُحدث المناب بنفس الحقل.
        var sourceRequest = await SourceEditRequestAsync(source.Id);
        c.RequestSet(sourceRequest, c.V2);
        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);
        var mirrored = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal(c.V2, c.EntityGet(mirrored));

        // 3) فحص الحارس: إعادة إرسال ما يُخزَّن بعد المرآة مقبولة (ائتلاف بدل انحراف القوائم).
        var roundTrip = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        await _documentUpdate.UpdateAsync(targetId, roundTrip, _lawyer2.FullName, _lawyer2.Id);

        // 4) فحص الحارس: قلب نفس الحقل يبقى مرفوضًا (مقفولًا ومُزامنًا).
        var flipRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        c.RequestSet(flipRequest, c.Flip);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, flipRequest, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الحقول المقفولة على الملف المناب", ex.Message);
    }

    [PostgresFact]
    public void MirrorGuard_LocksAnnexList()
    {
        var doc = new Document
        {
            SourceDelegationId = 1,
            GeneralEntitySide = "applicant",
            ContractTypeSelector = "مصرفي",
        };
        doc.Annexes.Add(new DocumentAnnex
        {
            Sequence = 1,
            AnnexType = "تعديل",
            AnnexNumber = "A-1",
            AnnexDate = "1/1/2026",
        });

        var request = MirrorRequests.MirrorRequest(doc);
        _service.ValidateTargetEdit(doc, request); // إعادة إرسال القائمة نفسها مقبولة.

        request.Annexes = new List<DocumentAnnexDto>
        {
            new(null, "تعديل", "A-2", "1/1/2026", 1),
        };
        var ex = Assert.Throws<ArgumentException>(() => _service.ValidateTargetEdit(doc, request));
        Assert.Contains("ملاحق السند التنفيذي", ex.Message);
    }

    [PostgresFact]
    public async Task MirrorAndGuard_FieldLists_AreEquivalentAcrossCreateMirrorGuard()
    {
        // B6: قائمة الحقول المشتركة بين (نسخ الإنشاء ↔ دمج المرآة ↔ فحوص الحارس)
        // للسند/الكتب/المقترض — أي انحرافٍ بين المسارات يوقف الاختبار على الحقل المشتبه.
        var textCase = (string label, Func<Document, string?> get, Action<Document, string?> set,
            Action<DocumentUpsertRequest, string?> requestSet) => new FieldEquivalenceCase(
            label, d => get(d), (d, v) => set(d, (string?)v), (r, v) => requestSet(r, (string?)v),
            $"{label}-ق1", $"{label}-ق2", $"{label}-مخالف");

        var cases = new List<FieldEquivalenceCase>();

        // السند التنفيذي (النصوص).
        cases.AddRange(new[]
        {
            textCase("نوع العقد", d => d.ContractType, (d, v) => d.ContractType = v, (r, v) => r.ContractType = v),
            textCase("نوع العقد (المفصل)", d => d.ContractTypeSelector, (d, v) => d.ContractTypeSelector = v, (r, v) => r.ContractTypeSelector = v),
            textCase("رقم العقد", d => d.ContractNumber, (d, v) => d.ContractNumber = v, (r, v) => r.ContractNumber = v),
            textCase("تاريخ العقد", d => d.ContractDate, (d, v) => d.ContractDate = v, (r, v) => r.ContractDate = v),
            // الملاحق قائمة مستقلة: يقفلها فحص القائمة المخصص أدناه لا حالات الحقل المفرد.
            textCase("نص الإدراج", d => d.InclusionText, (d, v) => d.InclusionText = v, (r, v) => r.InclusionText = v),
            textCase("ملاحظات السند (القرارات الأخرى)", d => d.InclusionNotes, (d, v) => d.InclusionNotes = v, (r, v) => r.InclusionNotes = v),
            // «المبلغ كتابة» خارج القائمة قصدًا: مشتقّ خادميًا من الرقم والعملة، وغير موجود
            // في عقد الطلب؛ قفله يتحقق عبر حالات المبالغ الرقمية والعملات أدناه.
            textCase("عملة المبلغ الأول", d => d.Currency, (d, v) => d.Currency = v, (r, v) => r.Currency = v),
            textCase("عملة المبلغ الثاني", d => d.Currency2, (d, v) => d.Currency2 = v, (r, v) => r.Currency2 = v),
            textCase("عملة المبلغ الثالث", d => d.Currency3, (d, v) => d.Currency3 = v, (r, v) => r.Currency3 = v),
            textCase("عملة المبلغ المدرج", d => d.InclusionCurrency, (d, v) => d.InclusionCurrency = v, (r, v) => r.InclusionCurrency = v),
            textCase("عملة المبلغ المدرج الثاني", d => d.InclusionCurrency2, (d, v) => d.InclusionCurrency2 = v, (r, v) => r.InclusionCurrency2 = v),
            textCase("عملة المبلغ المدرج الثالث", d => d.InclusionCurrency3, (d, v) => d.InclusionCurrency3 = v, (r, v) => r.InclusionCurrency3 = v),
            // الدائرة خارج عقد المرآة: حقيقة مستقلة للمناب (المنابة المسجَّل فيها) —
            // لا تُنسخ عند الاعتماد ولا تُزامَن ولا يُفحص تكافؤها (يغطيها TargetCourt_IsIndependent).
        });

        // السند التنفيذي (المبالغ).
        var numericCase = (string label, Func<Document, decimal> get, Action<Document, decimal> set,
            Action<DocumentUpsertRequest, decimal> requestSet) => new FieldEquivalenceCase(
            label, d => get(d), (d, v) => set(d, (decimal)v!), (r, v) => requestSet(r, (decimal)v!),
            1000.25m, 2000.25m, 3333m);
        cases.AddRange(new[]
        {
            numericCase("المبلغ (الأول)", d => d.AmountNumeric, (d, v) => d.AmountNumeric = v, (r, v) => r.AmountNumeric = v),
            numericCase("المبلغ (الثاني)", d => d.Amount2Numeric, (d, v) => d.Amount2Numeric = v, (r, v) => r.Amount2Numeric = v),
            numericCase("المبلغ (الثالث)", d => d.Amount3Numeric, (d, v) => d.Amount3Numeric = v, (r, v) => r.Amount3Numeric = v),
            numericCase("المبلغ المدرج (الأول)", d => d.InclusionAmountNumeric, (d, v) => d.InclusionAmountNumeric = v, (r, v) => r.InclusionAmountNumeric = v),
            numericCase("المبلغ المدرج (الثاني)", d => d.InclusionAmount2Numeric, (d, v) => d.InclusionAmount2Numeric = v, (r, v) => r.InclusionAmount2Numeric = v),
            numericCase("المبلغ المدرج (الثالث)", d => d.InclusionAmount3Numeric, (d, v) => d.InclusionAmount3Numeric = v, (r, v) => r.InclusionAmount3Numeric = v),
        });

        // الكتب (النصوص) + تاريخ القاء الحجز. حقلّا «ورود الإخطار التنفيذي» (FileReceiptNumber/
        // FileReceiptDate) خاصان بوضع «منفذ عليه» ويُصفَّران على طالبة تنفيذ — خارج عقد المرآة.
        cases.AddRange(new[]
        {
            textCase("رقم ورود الملف", d => d.FileArrivalNumber, (d, v) => d.FileArrivalNumber = v, (r, v) => r.FileArrivalNumber = v),
            textCase("تاريخ ورود الملف", d => d.FileArrivalDate, (d, v) => d.FileArrivalDate = v, (r, v) => r.FileArrivalDate = v),
            textCase("رقم كتاب الجهة العامة", d => d.FileIncoming, (d, v) => d.FileIncoming = v, (r, v) => r.FileIncoming = v),
            textCase("تاريخ كتاب الجهة العامة", d => d.FileIncomingDate, (d, v) => d.FileIncomingDate = v, (r, v) => r.FileIncomingDate = v),
            textCase("رقم تحت رفع", d => d.UnderFilingNumber, (d, v) => d.UnderFilingNumber = v, (r, v) => r.UnderFilingNumber = v),
            textCase("تاريخ القاء الحجز", d => d.SeizureDate, (d, v) => d.SeizureDate = v, (r, v) => r.SeizureDate = v),
        });

        // نواة المقترض (عدا حقول الممثل المحلية وقيم طبيعة/رقم تسجيل الاعتباري التي تُصهر في الحفظ).
        cases.AddRange(new[]
        {
            textCase("اسم المقترض", d => d.BorrowerName, (d, v) => d.BorrowerName = v, (r, v) => r.BorrowerName = v),
            textCase("اسم والد المقترض", d => d.BorrowerFather, (d, v) => d.BorrowerFather = v, (r, v) => r.BorrowerFather = v),
            textCase("اسم عائلة المقترض", d => d.BorrowerFamily, (d, v) => d.BorrowerFamily = v, (r, v) => r.BorrowerFamily = v),
            textCase("اسم أم المقترض", d => d.BorrowerMother, (d, v) => d.BorrowerMother = v, (r, v) => r.BorrowerMother = v),
            textCase("تاريخ ولادة المقترض", d => d.BorrowerBirth, (d, v) => d.BorrowerBirth = v, (r, v) => r.BorrowerBirth = v),
            textCase("سجل المقترض", d => d.BorrowerRegister, (d, v) => d.BorrowerRegister = v, (r, v) => r.BorrowerRegister = v),
            textCase("الرقم الوطني للمقترض", d => d.BorrowerNationalId, (d, v) => d.BorrowerNationalId = v, (r, v) => r.BorrowerNationalId = v),
            textCase("عنوان المقترض", d => d.BorrowerAddress, (d, v) => d.BorrowerAddress = v, (r, v) => r.BorrowerAddress = v),
            textCase("نوع عنوان المقترض", d => d.BorrowerAddressType, (d, v) => d.BorrowerAddressType = v, (r, v) => r.BorrowerAddressType = v),
            new FieldEquivalenceCase("طبيعة المقترض",
                d => d.BorrowerNature, (d, v) => d.BorrowerNature = (string)v!, (r, v) => r.BorrowerNature = (string)v!,
                PartyNatureCatalog.Natural, PartyNatureCatalog.Legal, PartyNatureCatalog.Natural),
        });

        var seq = 0;
        foreach (var c in cases)
            await AssertFieldEquivalenceAsync(c, seq++);
    }

    [PostgresFact]
    public async Task RestorationMirror_CopiesSyncsAndLocks_RestoredFileFields()
    {
        // حقول «الملف المرمم» إلزامية على صفة الترميم: لو لم تنتقل للمناب لامتنع تعديله
        // بـ400 بلا وسيلة تعبئة (مقفولة للمرآة)، ولو لم تُزامَن لتفرّعت نسخ القضية.
        var source = await CreateSourceAsync(side: GeneralEntitySideCatalog.Restoration);
        source.RestoredFileNumber = "900";
        source.RestoredFileType = "صلح";
        source.RestoredFileYear = "2020";
        await _db.SaveChangesAsync();

        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        var created = await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        var assigned = await _delegationAssign.AssignAsync(created.Id, new AssignDelegationRequest(_lawyer2.Id),
            _head1.Id, _branch.Id, "head1");
        var targetId = assigned!.TargetDocumentId!.Value;

        // 1) نسخ الاعتماد: الحقول الثلاثة على المناب.
        var copied = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("900", copied.RestoredFileNumber);
        Assert.Equal("صلح", copied.RestoredFileType);
        Assert.Equal("2020", copied.RestoredFileYear);

        await _delegationRegister.RegisterAsync(created.Id, new RegisterDelegationRequest("8909001", "2026", "5/8/2026"),
            _lawyer2.Id, "lawyer2");

        // 2) مزامنة تعديل المنيب: الرقم الجديد يصل المناب.
        var sourceRequest = await SourceEditRequestAsync(source.Id);
        sourceRequest.RestoredFileNumber = "901";
        await _documentUpdate.UpdateAsync(source.Id, sourceRequest, _lawyer1.FullName, _lawyer1.Id);
        var mirrored = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("901", mirrored.RestoredFileNumber);

        // 3) قفل الحارس: قلب الرقم على المناب مرفوض برسالة الحقل.
        var flipRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        flipRequest.RestoredFileNumber = "999";
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, flipRequest, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("لا يمكن تعديل الحقول المقفولة على الملف المناب", ex.Message);
        Assert.Contains("رقم الملف المرمم", ex.Message);

        // 4) مناب قديم (سُجّل قبل إضافة الحقول): المخزَّن فارغ ⇒ أول تعبئة مسموحة مرة
        // واحدة (المزامنة لا تصل للمناب المكتمل)، ثم تُقفل كباقي الكتب.
        var legacy = await _db.Documents.SingleAsync(d => d.Id == targetId);
        legacy.RestoredFileNumber = null;
        legacy.RestoredFileType = null;
        legacy.RestoredFileYear = null;
        await _db.SaveChangesAsync();

        var fillRequest = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        fillRequest.RestoredFileNumber = "777";
        fillRequest.RestoredFileType = "صلح";
        fillRequest.RestoredFileYear = "2019";
        await _documentUpdate.UpdateAsync(targetId, fillRequest, _lawyer2.FullName, _lawyer2.Id);

        var filled = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == targetId);
        Assert.Equal("777", filled.RestoredFileNumber);
        Assert.Equal("2019", filled.RestoredFileYear);

        var flipAfterFill = MirrorRequest(await _db.Documents
            .Include(d => d.RegistrationDate)
            .SingleAsync(d => d.Id == targetId));
        flipAfterFill.RestoredFileNumber = "888";
        var exAfterFill = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentUpdate.UpdateAsync(targetId, flipAfterFill, _lawyer2.FullName, _lawyer2.Id));
        Assert.Contains("رقم الملف المرمم", exAfterFill.Message);
    }

    // ── منع حذف ملفٍ فيه إنابة أو استئناف (أي حالة) ──────────────────────────
    // الحارس في DeleteDocumentCommand: إنابة صادرة (أي حالة) ← الرسالة 1،
    // ملف مناب ← الرسالة 2، أي استئناف (منظور/محسوم/مشطوب) ← الرسالة 3.

    private async Task<Document> CreateSourceWithDelegationAsync()
    {
        var source = await CreateSourceAsync();
        var assetId = await _db.Assets.Where(a => a.DocumentId == source.Id).Select(a => a.Id).SingleAsync();
        await _delegationCreate.CreateAsync(source.Id, SampleRequest(assetId), _lawyer1.Id, "lawyer1");
        return source;
    }

    private async Task SeedAppealAsync(int documentId, string status)
    {
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = documentId,
            Direction = AppealDirectionCatalog.Appellants,
            Status = status,
            AppellantsJson = "[]",
            AppelleesJson = "[]",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Delete_SourceWithPendingDelegation_Throws()
    {
        var source = await CreateSourceWithDelegationAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("لا يمكن حذف الملف المنيب لوجود إنابة صادرة عنه", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_SourceWithExecutedDelegation_Throws()
    {
        // «حتى لو لم تكن سارية»: إنابة منفذة تمنع الحذف أيضًا.
        var source = await CreateSourceWithDelegationAsync();
        var delegation = await _db.DocumentDelegations.SingleAsync(d => d.SourceDocumentId == source.Id);
        delegation.Status = DelegationStatusCatalog.Executed;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("لا يمكن حذف الملف المنيب لوجود إنابة صادرة عنه", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_MirrorFile_Throws()
    {
        var source = await CreateSourceWithDelegationAsync();
        var delegation = await _db.DocumentDelegations
            .AsNoTracking().SingleAsync(d => d.SourceDocumentId == source.Id);
        var mirror = new Document
        {
            CreatedById = _lawyer2.Id,
            BranchId = _branch.Id,
            BranchName = _branch.Name,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            IsDraft = false,
            BorrowerName = "مناب",
            BorrowerFather = "أب",
            BorrowerFamily = "العائلة",
            DocumentType = "متداول - مناب العائلة",
            SearchText = "مناب العائلة",
            SourceDelegationId = delegation.Id,
        };
        _db.Documents.Add(mirror);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(mirror.Id, "lawyer2"));
        Assert.Contains("لا يمكن حذف الملف المناب لوجود إنابة مرتبطة به", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_FileWithPendingAppeal_Throws()
    {
        var source = await CreateSourceAsync();
        await SeedAppealAsync(source.Id, AppealStatusCatalog.Pending);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("لا يمكن حذف الملف لوجود استئناف مرتبط به", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_FileWithDecidedAppeal_Throws()
    {
        // «حتى لو كان محسوم»: الاستئناف المحسوم يمنع الحذف أيضًا.
        var source = await CreateSourceAsync();
        await SeedAppealAsync(source.Id, AppealStatusCatalog.Decided);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("لا يمكن حذف الملف لوجود استئناف مرتبط به", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_FileWithStruckOffAppeal_Throws()
    {
        var source = await CreateSourceAsync();
        await SeedAppealAsync(source.Id, AppealStatusCatalog.StruckOff);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("لا يمكن حذف الملف لوجود استئناف مرتبط به", ex.Message);
    }

    [PostgresFact]
    public async Task Delete_CleanFile_SucceedsAndAudits()
    {
        var source = await CreateSourceAsync();

        Assert.True(await _documentDelete.DeleteAsync(source.Id, "lawyer1"));
        Assert.Contains("delete", _audit.Actions);
        Assert.True((await _db.Documents.FindAsync(source.Id))!.IsDeleted);
    }
}
