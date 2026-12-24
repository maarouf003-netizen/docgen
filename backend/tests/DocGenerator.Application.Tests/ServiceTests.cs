using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Auth;
using DocGenerator.Application.UseCases.Documents;
using DocGenerator.Application.UseCases.ExecutionActions;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

public class DocumentUseCaseTests : PostgresDbTest
{
    private readonly IQueryHandler<GetDocumentQuery, DocumentResponse?> _service;
    private readonly IQueryHandler<GetDeletedDocumentQuery, DocumentResponse?> _getDeleted;
    private readonly IQueryHandler<CountFilesByOwnerQuery, int> _countFilesByOwner;
    private readonly IQueryHandler<GetDocumentRotationListQuery, PagedResult<RotationDocumentDto>> _rotationList;
    private readonly IQueryHandler<GetDocumentBaseNumberHistoryQuery, List<BaseNumberHistoryDto>> _baseNumberHistory;
    private readonly ICommandHandler<CreateDocumentCommand, DocumentResponse> _create;
    private readonly ICommandHandler<UpdateDocumentCommand, DocumentResponse?> _update;
    private readonly ICommandHandler<DeleteDocumentCommand, bool> _delete;
    private readonly ICommandHandler<TransferDocumentCommand, DocumentResponse> _transfer;
    private readonly ICommandHandler<TransferAllDocumentsCommand, int> _transferAll;
    private readonly ICommandHandler<SaveDocumentBaseNumbersCommand, bool> _saveBaseNumbers;
    private readonly ExecutionActionHandlers _actions;
    private readonly DocumentSearchHandlers _search;
    private readonly DocumentStatusHandlers _statusCommands;
    private readonly ICommandHandler<DeleteExecutionActionCommand, bool> _deleteAction;
    private readonly ICommandHandler<AddExecutionActionCommand, ExecutionActionDto> _addAction;
    private readonly ICommandHandler<UpdateExecutionActionCommand, ExecutionActionDto?> _updateAction;
    private readonly ICommandHandler<ClearActionReminderCommand, bool> _clearReminder;
    private readonly ICommandHandler<SetActionReminderCommand, ExecutionActionDto> _setReminder;
    private readonly ICommandHandler<RestoreDocumentCommand, bool> _restore;
    private readonly FakeAuditLogger _audit = new();

    public DocumentUseCaseTests()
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
        var documents = new DocumentRepository(_db);
        var users = new UserRepository(_db);
        var actions = new Repository<ExecutionAction>(_db);
        var baseNumbers = new Repository<DocumentBaseNumber>(_db);
        var registrationDates = new Repository<DocumentRegistrationDate>(_db);
        var occurrences = new Repository<DocumentOccurrence>(_db);
        var uow = new UnitOfWork(_db);
        var tx = new TransactionRunner(_db);
        var bundle = DocumentServiceFactory.Create(_db, _audit, documents: documents, users: users, actions: actions, baseNumbers: baseNumbers, registrationDates: registrationDates, occurrences: occurrences, uow: uow, tx: tx);
        _service = bundle.Reads.GetDocument;
        _getDeleted = bundle.Reads.GetDeletedDocument;
        _countFilesByOwner = bundle.Reads.CountFilesByOwner;
        _rotationList = bundle.Reads.RotationList;
        _baseNumberHistory = bundle.Reads.BaseNumberHistory;
        _create = bundle.CreateDocument;
        _update = bundle.UpdateDocument;
        _delete = bundle.DeleteDocument;
        _transfer = bundle.TransferDocument;
        _transferAll = bundle.TransferAllDocuments;
        _saveBaseNumbers = bundle.SaveBaseNumbers;
        _actions = bundle.Actions;
        _search = bundle.Search;
        _statusCommands = bundle.StatusCommands;
        _deleteAction = new DeleteExecutionActionCommandHandler(
            actions,
            documents,
            uow,
            _audit,
            new IPipelineBehavior<DeleteExecutionActionCommand, bool>[]
            {
                new TransactionBehavior<DeleteExecutionActionCommand, bool>(tx),
            });
        _addAction = new AddExecutionActionCommandHandler(
            actions,
            documents,
            uow,
            _audit,
            TestClock.Provider,
            TestClock.TimeZone,
            new IPipelineBehavior<AddExecutionActionCommand, ExecutionActionDto>[]
            {
                new TransactionBehavior<AddExecutionActionCommand, ExecutionActionDto>(tx),
            });
        _updateAction = new UpdateExecutionActionCommandHandler(
            actions,
            documents,
            uow,
            _audit,
            TestClock.Provider,
            TestClock.TimeZone,
            new IPipelineBehavior<UpdateExecutionActionCommand, ExecutionActionDto?>[]
            {
                new TransactionBehavior<UpdateExecutionActionCommand, ExecutionActionDto?>(tx),
            });
        _clearReminder = new ClearActionReminderCommandHandler(
            actions,
            documents,
            uow,
            _audit,
            new IPipelineBehavior<ClearActionReminderCommand, bool>[]
            {
                new TransactionBehavior<ClearActionReminderCommand, bool>(tx),
            });
        _setReminder = new SetActionReminderCommandHandler(
            actions,
            documents,
            uow,
            _audit,
            new IPipelineBehavior<SetActionReminderCommand, ExecutionActionDto>[]
            {
                new TransactionBehavior<SetActionReminderCommand, ExecutionActionDto>(tx),
            });
        _restore = new RestoreDocumentCommandHandler(
            documents,
            new Repository<ExecutionCircuit>(_db),
            new DocumentWriteGuard(
                documents,
                new DbExceptionClassifier(),
                _audit,
                occurrences,
                uow),
            uow,
            _audit,
            new IPipelineBehavior<RestoreDocumentCommand, bool>[]
            {
                new TransactionBehavior<RestoreDocumentCommand, bool>(tx),
            });
    }

    private Task<ExecutionActionDto> AddExecutionActionAsync(
        int documentId, AddExecutionActionRequest request, int userId, string? actorName)
        => _addAction.HandleAsync(
            new AddExecutionActionCommand(documentId, request, userId, actorName));

    private Task<ExecutionActionDto?> UpdateExecutionActionAsync(
        int documentId, int actionId, UpdateExecutionActionRequest request, string? actorName)
        => _updateAction.HandleAsync(
            new UpdateExecutionActionCommand(documentId, actionId, request, actorName));

    private Task<bool> ClearReminderAsync(int documentId, int actionId, string? actorName)
        => _clearReminder.HandleAsync(
            new ClearActionReminderCommand(documentId, actionId, actorName));

    private Task<ExecutionActionDto> SetReminderAsync(
        int documentId, int actionId, SetActionReminderRequest request, string? actorName)
        => _setReminder.HandleAsync(new SetActionReminderCommand(documentId, actionId, request, actorName));

    private Task<bool> RestoreAsync(int documentId, string? actorName)
        => _restore.HandleAsync(new RestoreDocumentCommand(documentId, actorName));

    private Task<bool> DeleteExecutionActionAsync(int documentId, int actionId, string? actorName)
        => _deleteAction.HandleAsync(new DeleteExecutionActionCommand(documentId, actionId, actorName));

    private static int s_sampleSeq;

    private static DocumentUpsertRequest Sample(string? fileNumber = null) => new()
    {
        BorrowerName = "أحمد",
        BorrowerFather = "خالد",
        BorrowerFamily = "الخطيب",
        AmountNumeric = 1250,
        Currency = "ليرة سورية",
        ContractNumber = "12/2024",
        Court = "دمشق",
        Applicant = "المدعي",
        // رقم فريد افتراضيًا (RF-009): القيد الفريد الجزئي يمنع تكرار المفتاح
        // (الدائرة + الرقم + النوع + السنة) — والاختبارات المؤكِّدة لقيمة تمررها صراحة.
        FileNumber = fileNumber ?? $"520{System.Threading.Interlocked.Increment(ref s_sampleSeq):D4}",
        FileYear = "2024",
        FileRegistrationDate = "1/1/2024",
        Guarantors = new()
        {
            new GuarantorDto(null, 1, "سمير", "حسن", "علي", null, null, null, null, "حلب", "موطن مختار", null, null, null, null, null, null, new()),
        },
        Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.RealEstate, new List<string> { "المدعى عليه" }, "تمام العقار",
                "بيت", "12345", "المزة", "الصالحية",
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        },
    };

    private static Dictionary<string, string?> ReferredToStartFields() => new()
    {
        ["noFundsDemandNumber"] = "55",
        ["noFundsDemandDate"] = "1/5/2026",
        ["startReferralNumber"] = "66",
        ["startReferralDate"] = "2/5/2026",
    };

    [PostgresFact]
    public async Task Create_FillsDerivedFields()
    {
        var doc = await _create.CreateAsync(Sample(), userId: 1, actorName: "lawyer1", branchId: 1);

        Assert.True(doc.Id > 0);
        Assert.False(doc.IsDraft);
        Assert.False(string.IsNullOrWhiteSpace(doc.AmountWords));
        Assert.Contains("ليرة سورية", doc.AmountWords!);
        Assert.False(string.IsNullOrWhiteSpace(doc.DocumentType));
        Assert.Contains("أحمد", doc.DocumentType!);
        Assert.Single(doc.Guarantors);
        Assert.Single(doc.Assets);
        Assert.Contains("create", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_WithThirdBankingAndInclusionAmounts_PersistsAndFillsWords()
    {
        // المصرفي يملك حتى ثلاثة مبالغ (Amount/Amount2/Amount3) والعادي كذلك
        // (InclusionAmount/InclusionAmount2/InclusionAmount3)، وكلماتها تُولَّد تلقائيًا.
        var req = Sample();
        req.Amount2Numeric = 2000m;
        req.Currency2 = "دولار أمريكي";
        req.Amount3Numeric = 300m;
        req.Currency3 = "يورو";
        req.InclusionAmountNumeric = 400m;
        req.InclusionCurrency = "ليرة سورية";
        req.InclusionAmount2Numeric = 500m;
        req.InclusionCurrency2 = "دولار أمريكي";
        req.InclusionAmount3Numeric = 60m;
        req.InclusionCurrency3 = "يورو";

        var doc = await _create.CreateAsync(req, userId: 1, actorName: "lawyer1", branchId: 1);
        var loaded = await _service.GetAsync(doc.Id);

        Assert.NotNull(loaded);
        Assert.Equal(2000m, loaded!.Amount2Numeric);
        Assert.Equal(300m, loaded.Amount3Numeric);
        Assert.Equal("يورو", loaded.Currency3);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Amount3Words));
        Assert.Contains("يورو", loaded.Amount3Words!);
        Assert.Equal(400m, loaded.InclusionAmountNumeric);
        Assert.Equal(500m, loaded.InclusionAmount2Numeric);
        Assert.Equal("دولار أمريكي", loaded.InclusionCurrency2);
        Assert.Equal(60m, loaded.InclusionAmount3Numeric);
        Assert.Equal("يورو", loaded.InclusionCurrency3);
        Assert.False(string.IsNullOrWhiteSpace(loaded.InclusionAmount2Words));
        Assert.False(string.IsNullOrWhiteSpace(loaded.InclusionAmount3Words));
    }

    [PostgresFact]
    public async Task Update_NewAmountNumericWithoutClientWords_RegeneratesWords()
    {
        // عقد الواجهة: المبالغ رقمًا فقط، والتفقيط مشتق خادميًا. تعديل الرقم مع
        // إغفال النص يجب أن يعيد توليده بدل الإبقاء على نص المبلغ السابق.
        var created = await _create.CreateAsync(Sample(), userId: 1, actorName: "lawyer1", branchId: 1);
        Assert.False(string.IsNullOrWhiteSpace(created.AmountWords));

        var update = Sample(created.FileNumber);
        update.AmountNumeric = 5000m;

        var updated = await _update.UpdateAsync(created.Id, update, "lawyer1");

        Assert.NotNull(updated);
        var words = updated!.AmountWords;
        Assert.False(string.IsNullOrWhiteSpace(words));
        Assert.NotEqual(created.AmountWords, words);
        Assert.Contains("ليرة سورية", words!);
    }

    [PostgresFact]
    public async Task Update_LegacyWordsWithoutNumeric_ArePreservedOnOrdinaryEdit()
    {
        // إرث قديم: مبلغ مكتوب نصًا بلا رقم (كُتب قبل اشتراط المبلغ الرقمي). حفظٌ عادي
        // بعد إزالة التفقيط من عقد الطلب يجب ألا يمحو هذا النص — وإلا فُقد مبلغ الملف.
        var created = await _create.CreateAsync(Sample(), userId: 1, actorName: "lawyer1", branchId: 1);
        var stored = await _db.Documents.SingleAsync(d => d.Id == created.Id);
        stored.AmountNumeric = 0;
        stored.AmountWords = "خمسة ملايين ليرة سورية فقط لا غير";
        await _db.SaveChangesAsync();

        var update = Sample(created.FileNumber);
        update.AmountNumeric = 0;
        var updated = await _update.UpdateAsync(created.Id, update, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("خمسة ملايين ليرة سورية فقط لا غير", updated!.AmountWords);
    }

    [PostgresFact]
    public async Task Update_ClearingPositiveNumeric_ClearsDerivedWords()
    {
        // إفراغ رقمٍ كان موجبًا نية صريحة بإزالة المبلغ: لا يبقى تفقيط مبلغٍ محذوف.
        var created = await _create.CreateAsync(Sample(), userId: 1, actorName: "lawyer1", branchId: 1);
        Assert.False(string.IsNullOrWhiteSpace(created.AmountWords));

        var update = Sample(created.FileNumber);
        update.AmountNumeric = 0;
        var updated = await _update.UpdateAsync(created.Id, update, "lawyer1");

        Assert.NotNull(updated);
        Assert.Null(updated!.AmountWords);
    }

    [PostgresFact]
    public async Task Create_WithoutFileNumber_IsDraft()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var doc = await _create.CreateAsync(req, userId: 1, actorName: "lawyer1", branchId: 1);

        Assert.True(doc.IsDraft);
        Assert.Contains("تحت رفع", doc.DocumentType!);
    }

    [PostgresFact]
    public async Task Create_WithVeryLongFields_TruncatesSearchTextToMaxLength()
    {
        // القيم كلها داخل حدود أعمدتها (`BorrowerName` 100، `Applicant`/`Court` 200):
        // PostgreSQL يفرض `character varying` بينما SQLite كان يتجاهل الطول. المجموع
        // (أسماء + عشرة ورثة) يتجاوز 1000 فيُقتطع نص البحث إلى الحد.
        var req = Sample();
        req.BorrowerName = new string('أ', 100);
        req.BorrowerFamily = new string('ب', 100);
        req.Court = new string('ب', 200);
        req.Applicant = new string('ج', 200);
        for (var i = 0; i < 10; i++)
        {
            req.BorrowerHeirs.Add(new HeirDto(
                null, $"وريث {i}", new string('د', 100), new string('ه', 100), "أصالة", "عنوان", "دمشق"));
        }
        var created = await _create.CreateAsync(req, userId: 1, actorName: "lawyer1", branchId: 1);

        var stored = await _db.Documents.AsNoTracking().FirstAsync(d => d.Id == created.Id);
        Assert.True(stored.SearchText!.Length <= 1000);
        Assert.False(string.IsNullOrWhiteSpace(stored.SearchText));
        // ما بعد الحد منصوع فعلًا (يبدأ بحقول المقترض) لا تفريغ كامل.
        // `PB-001`: البلوب مطبَّع (`أ` ← `ا`).
        Assert.Contains("ا", stored.SearchText);
    }

    [PostgresFact]
    public async Task Update_AddingFileNumberAndYear_BecomesMutadawal()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var draft = await _create.CreateAsync(req, userId: 1, actorName: "lawyer1", branchId: 1);
        Assert.True(draft.IsDraft);
        Assert.Contains("تحت رفع", draft.DocumentType!);

        var update = Sample();
        update.DocumentType = draft.DocumentType;
        var doc = await _update.UpdateAsync(draft.Id, update, actorName: "lawyer1");

        Assert.False(doc!.IsDraft);
        Assert.StartsWith("متداول", doc.DocumentType!);
        Assert.DoesNotContain("تحت رفع", doc.DocumentType!);
    }

    [PostgresFact]
    public async Task Create_RegisteredWithoutRegistrationDate_Throws()
    {
        var req = Sample();
        req.FileRegistrationDate = null;

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ قيد الملف مطلوب", ex.Message);
    }

    [PostgresFact]
    public async Task Create_RegisteredWithInvalidRegistrationDate_Throws()
    {
        var req = Sample();
        req.FileRegistrationDate = "ليس تاريخاً";

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("غير صالح", ex.Message);
    }

    [PostgresFact]
    public async Task Create_DraftWithoutRegistrationDate_IsAllowed()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        req.FileRegistrationDate = null;

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.True(doc.IsDraft);
    }

    [PostgresFact]
    public async Task Update_BecomingRegisteredWithoutRegistrationDate_Throws()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var draft = await _create.CreateAsync(req, 1, "lawyer1", 1);
        Assert.True(draft.IsDraft);

        var update = Sample();
        update.FileRegistrationDate = null;

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _update.UpdateAsync(draft.Id, update, "lawyer1"));
        Assert.Contains("تاريخ قيد الملف مطلوب", ex.Message);
    }

    [PostgresFact]
    public async Task Search_ByQuery_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req2 = Sample();
        req2.BorrowerName = "سعاد";
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var result = await _search.SearchAsync("أحمد", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("أحمد", result.Items[0].BorrowerName);
    }

    [PostgresFact]
    public async Task Search_ByGuarantorName_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync("سمير", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task SearchList_ProjectsCardFieldsAndReusesDerivedRules()
    {
        var request = Sample();
        request.InitialActions = new List<AddExecutionActionRequest>
        {
            new() { Type = "action", Text = "إجراء قائمة", ActionDate = "1/8/2026" },
        };
        await _create.CreateAsync(request, 1, "lawyer1", 1);

        var result = await _search.SearchListAsync(
            null, null, null, null, null, null, null, null, null, 1, 20);

        Assert.Equal(1, result.TotalCount);
        var item = Assert.Single(result.Items);
        Assert.Equal("أحمد", item.BorrowerName);
        Assert.False(item.IsDraft);
        Assert.Equal("متداول", item.DisplayStatus);
        Assert.Equal(request.FileNumber, item.DisplayFileNumber);
        Assert.Equal("دمشق", item.AdministrativeBranchName);
        Assert.False(item.NeedsRotation);
        Assert.Equal("إجراء قائمة", Assert.Single(item.ExecutionActions).Text);
        Assert.Empty(item.ExecutedNaturalPersons);
    }

    [PostgresFact]
    public async Task SearchDeletedList_ProjectsDeletedCardFields()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(doc.Id, "head1");

        var legacy = await _search.SearchDeletedAsync(null, 1, 20);
        var projected = await _search.SearchDeletedListAsync(null, 1, 20);

        var oldItem = Assert.Single(legacy.Items);
        var item = Assert.Single(projected.Items);
        Assert.Equal(doc.Id, item.Id);
        Assert.NotNull(item.DeletedAt);
        Assert.False(item.IsDraft);
        // الأبناء (الأطراف/أرقام الأساس/آخر نشاط) تبقى ظاهرة للمحذوف كما في المسار القديم
        // رغم أن لكل جدول ابن فلترًا يستثني أبناء المحذوف.
        Assert.Equal(oldItem.DisplayFileNumber, item.DisplayFileNumber);
        Assert.Equal(oldItem.LastActivitySource, item.LastActivitySource);
        Assert.Equal(oldItem.LastActivityDate, item.LastActivityDate);
        Assert.Equal(
            oldItem.ExecutedNaturalPersons.Select(p => p.Name),
            item.ExecutedNaturalPersons.Select(p => p.Name));
        Assert.Equal(
            oldItem.ExecutionApplicants.Select(p => p.Name),
            item.ExecutionApplicants.Select(p => p.Name));
    }

    [PostgresFact]
    public async Task SearchStruckOffList_ProjectsStruckOffCardFields()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var result = await _search.SearchStruckOffListAsync(null, 1, 20);

        var item = Assert.Single(result.Items);
        Assert.Equal(doc.Id, item.Id);
        Assert.Equal("مشطوب", item.DisplayStatus);
        Assert.Equal(ExecutedStatusCatalog.StruckOff, item.ExecutedStatus);
        Assert.NotNull(item.StruckOffDate);
        Assert.Equal(doc.FileNumber, item.DisplayFileNumber);
    }

    [PostgresFact]
    public async Task SearchExecutedList_ProjectsExecutedCardFields()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed, "lawyer1");

        var result = await _search.SearchExecutedListAsync(null, 1, 20);

        var item = Assert.Single(result.Items);
        Assert.Equal(doc.Id, item.Id);
        Assert.Equal("منفذ", item.DisplayStatus);
        Assert.Equal(ExecutedStatusCatalog.Executed, item.ExecutedStatus);
        Assert.Equal(doc.FileNumber, item.DisplayFileNumber);
        // ملخصات الأطراف تصل من القراءات الدفعية كما في الشجرة الكاملة.
        Assert.Single(item.ExecutedNaturalPersons);
        Assert.Single(item.ExecutedPublicEntities);
    }

    [PostgresFact]
    public async Task SearchReferredToStartList_ProjectsReferralCardFields()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var result = await _search.SearchReferredToStartListAsync(null, 1, 20);

        var item = Assert.Single(result.Items);
        Assert.Equal(doc.Id, item.Id);
        Assert.Equal("محال الى البداية", item.DisplayStatus);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, item.ExecStatus);
        Assert.Equal("2026-05-02", item.StartReferralDate);
        Assert.Equal(doc.FileNumber, item.DisplayFileNumber);
    }

    [PostgresFact]
    public async Task Search_ByBorrowerHeirName_FiltersResults()
    {
        var req = Sample();
        req.BorrowerHeirs = new List<HeirDto>
        {
            new(null, "محمود الحلبي", null, null, "أصالة", "عنوان", "المزة"),
        };
        await _create.CreateAsync(req, 1, "lawyer1", 1);

        var result = await _search.SearchAsync("محمود الحلبي", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("أحمد", result.Items[0].BorrowerName);
    }

    [PostgresFact]
    public async Task Search_ByGuarantorHeirName_FiltersResults()
    {
        var req = Sample();
        req.Guarantors[0] = req.Guarantors[0] with
        {
            Heirs = new List<HeirDto>
            {
                new(null, "فارس الخالد", null, null, "أصالة", null, "حلب الجديدة"),
            },
        };
        await _create.CreateAsync(req, 1, "lawyer1", 1);

        var result = await _search.SearchAsync("فارس الخالد", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("أحمد", result.Items[0].BorrowerName);
    }

    [PostgresFact]
    public async Task Search_ByExecutedPartyName_FiltersResults()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants[0] = req.ExecutionApplicants[0] with
        {
            Name = "وريث أول",
            Father = "والد1",
            Family = "عائلة1",
            RepresentationType = "إضافة لتركة",
            DeceasedName = "المورث",
        };
        await _create.CreateAsync(req, 1, "lawyer1", 1);

        var result = await _search.SearchAsync("وريث أول", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(GeneralEntitySideCatalog.Executed, result.Items[0].GeneralEntitySide);
    }

    [PostgresFact]
    public async Task Search_ByExecutedPartyTripleName_FiltersResults()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants[0] = req.ExecutionApplicants[0] with
        {
            Name = "وريث أول",
            Father = "والد1",
            Family = "عائلة1",
            RepresentationType = "إضافة لتركة",
            DeceasedName = "المورث",
        };
        await _create.CreateAsync(req, 1, "lawyer1", 1);

        var result = await _search.SearchAsync("وريث أول والد1 عائلة1", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_RespectsPagination()
    {
        for (int i = 0; i < 5; i++)
        {
            var req = Sample();
            req.BorrowerName = $"شخص {i}";
            await _create.CreateAsync(req, 1, "lawyer1", 1);
        }

        var page = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 2, 2);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
    }

    [PostgresFact]
    public async Task Search_ByBinaryDebtorName_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync("أحمد الخطيب", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByTripleDebtorName_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync("أحمد خالد الخطيب", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByContractNumber_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync("12/2024", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByCourt_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync("دمشق", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByApplicantFilter_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req2 = Sample();
        req2.Applicant = "مدعي آخر";
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, "المدعي", null, null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByCourtFilter_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req2 = Sample();
        req2.Court = "حلب";
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, "حلب", null, null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ByLawyerFilter_FiltersResults()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        _db.Users.Add(new User
        {
            Username = "lawyer2",
            FullName = "محامي آخر",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();
        await _create.CreateAsync(Sample(), 2, "lawyer2", 1);

        var result = await _search.SearchAsync(null, null, null, null, "محامي آخر", null, null, null, null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("محامي آخر", result.Items[0].Lawyer);
    }

    [PostgresFact]
    public async Task Create_SetsLawyerFromActorFullName()
    {
        var doc = await _create.CreateAsync(Sample(), userId: 1, actorName: "lawyer1", branchId: 1);

        Assert.Equal("محامي", doc.Lawyer);
    }

    [PostgresFact]
    public async Task Update_PreservesLawyer()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.Equal("محامي", created.Lawyer);

        var req = Sample();
        req.Notes = "تعديل لاحق على بيانات الملف";
        var updated = await _update.UpdateAsync(created.Id, req, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("محامي", updated!.Lawyer);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsDistinctApplicantsAndCourts()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req2 = Sample();
        req2.Applicant = "مدعي آخر";
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var options = await _search.GetFilterOptionsAsync(null, null, null, null, null, null, null, null);
        Assert.Contains("المدعي", options.Applicants);
        Assert.Contains("مدعي آخر", options.Applicants);
        Assert.Contains("دمشق", options.Courts);
        Assert.Contains("محامي", options.Lawyers);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsExecutedEntities()
    {
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var req2 = ExecutedSample();
        req2.ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف التجاري", "فرع الشام"),
        };
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var options = await _search.GetFilterOptionsAsync(null, null, null, null, null, null, null, null);
        Assert.Contains("المصرف العقاري", options.ExecutedEntities);
        Assert.Contains("المصرف التجاري", options.ExecutedEntities);
    }

    [PostgresFact]
    public async Task Search_ByExecutedEntity_FiltersOnlyPublicEntities()
    {
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var req2 = ExecutedSample();
        req2.ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف التجاري", "فرع الشام"),
        };
        await _create.CreateAsync(req2, 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, "المصرف العقاري", null, 1, 20);
        Assert.Equal(1, result.TotalCount);
        var doc = Assert.Single(result.Items);
        Assert.Equal("المصرف العقاري", doc.ExecutedPublicEntities[0].EntityName);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsPublicEntityBranches_FromBothSides()
    {
        // جهة عامة منفذ عليها بطبيعة public في عائلة «منفذ عليه».
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        // شخص اعتباري (legal) لا يُدرج فرعه في خيارات «الفرع».
        var req2 = ExecutedSample();
        req2.ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "شركة الهدى", "فرع الشام", PartyNatureCatalog.Legal),
        };
        await _create.CreateAsync(req2, 1, "lawyer1", 1);
        // جهة عامة طالبة للتنفيذ في نظام «طالبة تنفيذ».
        var req3 = Sample();
        req3.ApplicantPublicEntities = new()
        {
            new ApplicantPublicEntityDto(null, "المصرف التجاري السوري", "فرع حلب"),
        };
        await _create.CreateAsync(req3, 1, "lawyer1", 1);

        var options = await _search.GetFilterOptionsAsync(null, null, null, null, null, null, null, null);
        Assert.Contains("فرع المزة", options.PublicEntityBranches);
        Assert.Contains("فرع حلب", options.PublicEntityBranches);
        Assert.DoesNotContain("فرع الشام", options.PublicEntityBranches);
    }

    [PostgresFact]
    public async Task Search_ByPublicEntityBranch_FiltersApplicantAndExecutedBranches()
    {
        // ملف عائلة «منفذ عليه» بفرع «فرع المزة».
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        // ملف «طالبة تنفيذ» بفرع جهة طالبة «فرع حلب».
        var req2 = Sample();
        req2.ApplicantPublicEntities = new()
        {
            new ApplicantPublicEntityDto(null, "المصرف التجاري السوري", "فرع حلب"),
        };
        await _create.CreateAsync(req2, 1, "lawyer1", 1);
        // ملف آخر بفرع مختلف لا يُطابق.
        var req3 = Sample();
        req3.ApplicantPublicEntities = new()
        {
            new ApplicantPublicEntityDto(null, "مصرف التوفير", "فرع حمص"),
        };
        await _create.CreateAsync(req3, 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, null, "فرع المزة", 1, 20);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(GeneralEntitySideCatalog.Executed, Assert.Single(result.Items).GeneralEntitySide);

        var result2 = await _search.SearchAsync(null, null, null, null, null, null, null, null, "فرع حلب", 1, 20);
        Assert.Equal(1, result2.TotalCount);
        Assert.Equal(GeneralEntitySideCatalog.Applicant, Assert.Single(result2.Items).GeneralEntitySide);
    }

    [PostgresFact]
    public async Task Search_ByPublicEntityBranch_IgnoresLegalNatureBranch()
    {
        // شخص اعتباري (legal) بفرع «فرع الشام» — فرعه لا يُحتسب في فلتر «الفرع».
        var req = ExecutedSample();
        req.ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "شركة الهدى", "فرع الشام", PartyNatureCatalog.Legal),
        };
        await _create.CreateAsync(req, 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, null, "فرع الشام", 1, 20);
        Assert.Equal(0, result.TotalCount);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsFilteredByOtherFilters_NotByOwnFilter()
    {
        // تأكيد أسلوب إكسل: كل قائمة تقيّد بباقي الفلاتر النشطة ما عدا فلتر الحقل نفسه.
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        // فلترة الباقي بدائرة معينة لا تحذف الفرع المطابق في «المصرف العقاري» (دمشق).
        var options = await _search.GetFilterOptionsAsync(null, null, "دمشق", null, null, null, null, "فرع المزة");
        Assert.Contains("فرع المزة", options.PublicEntityBranches);
    }

    [PostgresFact]
    public async Task Search_ReturnsAdministrativeBranchName()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        var doc = Assert.Single(result.Items);
        Assert.Equal("دمشق", doc.AdministrativeBranchName);
    }

    [PostgresFact]
    public async Task Transfer_MovesDocumentToTargetLawyer()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        _db.Users.Add(new User
        {
            Username = "lawyer2",
            FullName = "محامي ثانٍ",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();

        var transferred = await _transfer.TransferAsync(created.Id, 2, "head1");

        Assert.Equal(2, transferred.CreatedById);
        Assert.Equal("محامي ثانٍ", transferred.Lawyer);
        Assert.Equal("محامي", transferred.ReferredFromLawyer);
        Assert.NotNull(transferred.ReferredAt);
        Assert.Contains("transfer", _audit.Actions);
        // تثبيت نص التدقيق حرفيًا (الهدف + المنفذ عليه).
        Assert.Contains(_audit.Details,
            d => d == "نقل الملف إلى المحامي: محامي ثانٍ — المنفذ عليه: أحمد خالد الخطيب");
    }

    [PostgresFact]
    public async Task Transfer_ToLawyerInAnotherBranch_Throws()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        _db.Branches.Add(new Branch { Name = "حلب", Code = "ALP" });
        _db.Users.Add(new User
        {
            Username = "lawyer3",
            FullName = "محامي حلب",
            Role = UserRole.Lawyer,
            BranchId = 2,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _transfer.TransferAsync(created.Id, 2, "head1"));
    }

    [PostgresFact]
    public async Task Transfer_ToInactiveLawyer_Throws()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        _db.Users.Add(new User
        {
            Username = "lawyer4",
            FullName = "محامي موقوف",
            Role = UserRole.Lawyer,
            BranchId = 1,
            IsActive = false,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _transfer.TransferAsync(created.Id, 2, "head1"));
    }

    [PostgresFact]
    public async Task Transfer_ToCurrentOwner_Throws()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() => _transfer.TransferAsync(created.Id, 1, "head1"));
    }

    private async Task<int> AddLawyerInBranch1Async(string username, string fullName, bool isActive = true)
    {
        _db.Users.Add(new User
        {
            Username = username,
            FullName = fullName,
            Role = UserRole.Lawyer,
            BranchId = 1,
            IsActive = isActive,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();
        return _db.Users.Single(u => u.Username == username).Id;
    }

    [PostgresFact]
    public async Task TransferAll_MovesAllFilesOfSourceToTarget()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req2 = Sample();
        req2.BorrowerName = "سامي";
        await _create.CreateAsync(req2, 1, "lawyer1", 1);
        var targetId = await AddLawyerInBranch1Async("lawyer2", "محامي ثانٍ");

        var transferred = await _transferAll.TransferAllAsync(1, targetId, scopeBranchId: 1, "head1");

        Assert.Equal(2, transferred);
        var docs = await _db.Documents.AsNoTracking().ToListAsync();
        Assert.Equal(2, docs.Count);
        Assert.All(docs, d => Assert.Equal(targetId, d.CreatedById));
        Assert.All(docs, d => Assert.Equal("محامي ثانٍ", d.Lawyer));
        Assert.All(docs, d => Assert.Equal("محامي", d.ReferredFromLawyer));
        Assert.All(docs, d => Assert.NotNull(d.ReferredAt));
        Assert.Equal(2, _audit.Actions.Count(a => a == "transfer"));
        // تثبيت نص التدقيق لكل ملف (الهدف + المنفذ عليه) بلا اعتماد على صيغة التاريخ.
        Assert.Contains(_audit.Details, d => d != null
            && d.StartsWith("تم إحالة هذا الملف إلى المحامي: محامي ثانٍ بتاريخ ")
            && d.EndsWith(" — المنفذ عليه: أحمد خالد الخطيب"));
        Assert.Contains(_audit.Details, d => d != null
            && d.StartsWith("تم إحالة هذا الملف إلى المحامي: محامي ثانٍ بتاريخ ")
            && d.EndsWith(" — المنفذ عليه: سامي خالد الخطيب"));
    }

    [PostgresFact]
    public async Task TransferAll_ToLawyerInAnotherBranch_Throws()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        _db.Branches.Add(new Branch { Name = "حلب", Code = "ALP" });
        _db.Users.Add(new User
        {
            Username = "lawyer3",
            FullName = "محامي حلب",
            Role = UserRole.Lawyer,
            BranchId = 2,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _transferAll.TransferAllAsync(1, 2, scopeBranchId: 1, "head1"));
    }

    [PostgresFact]
    public async Task TransferAll_ToInactiveLawyer_Throws()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await AddLawyerInBranch1Async("lawyer4", "محامي موقوف", isActive: false);

        await Assert.ThrowsAsync<ArgumentException>(() => _transferAll.TransferAllAsync(1, 2, scopeBranchId: 1, "head1"));
    }

    [PostgresFact]
    public async Task TransferAll_SourceInAnotherBranch_Throws()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await AddLawyerInBranch1Async("lawyer2", "محامي ثانٍ");

        // نطاق رئيس القسم فرع 2 بينما المحامي المصدر في فرع 1.
        await Assert.ThrowsAsync<ArgumentException>(() => _transferAll.TransferAllAsync(1, 2, scopeBranchId: 2, "head1"));
    }

    [PostgresFact]
    public async Task TransferAll_SourceIsTarget_Throws()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() => _transferAll.TransferAllAsync(1, 1, scopeBranchId: 1, "head1"));
    }

    [PostgresFact]
    public async Task TransferAll_NoFiles_ReturnsZero()
    {
        var targetId = await AddLawyerInBranch1Async("lawyer2", "محامي ثانٍ");

        var transferred = await _transferAll.TransferAllAsync(1, targetId, scopeBranchId: 1, "head1");

        Assert.Equal(0, transferred);
        Assert.DoesNotContain("transfer", _audit.Actions);
    }

    [PostgresFact]
    public async Task TransferAll_ExcludesDeletedFiles()
    {
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(created.Id, "lawyer1");
        var targetId = await AddLawyerInBranch1Async("lawyer2", "محامي ثانٍ");

        var transferred = await _transferAll.TransferAllAsync(1, targetId, scopeBranchId: 1, "head1");

        Assert.Equal(0, transferred);
        var doc = await _db.Documents.IgnoreQueryFilters().SingleAsync(d => d.Id == created.Id);
        Assert.Equal(1, doc.CreatedById);
        Assert.True(doc.IsDeleted);
    }

    [PostgresFact]
    public async Task CountFilesByOwner_ReturnsOnlyActiveFiles()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(doc.Id, "lawyer1");

        var count = await _countFilesByOwner.CountFilesByOwnerAsync(1, scopeBranchId: 1);

        Assert.Equal(1, count);
    }

    [PostgresFact]
    public async Task CountFilesByOwner_FromAnotherBranch_Throws()
    {
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() => _countFilesByOwner.CountFilesByOwnerAsync(1, scopeBranchId: 2));
    }

    [PostgresFact]
    public async Task Update_ChangesBorrower()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var req = Sample();
        req.BorrowerName = "محمود";

        var updated = await _update.UpdateAsync(doc.Id, req, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("محمود", updated!.BorrowerName);
        Assert.Contains("update", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_WithBorrowerAndGuarantorHeirs_PersistsBoth()
    {
        var req = Sample();
        req.BorrowerHeirs = new List<HeirDto>
        {
            new(null, "محمود الحلبي", null, null, "أصالة", "عنوان", "المزة"),
            new(null, "نور الدين", null, null, "أصالة", "وكيل", "المحامي سامر"),
        };
        req.Guarantors[0] = req.Guarantors[0] with
        {
            Heirs = new List<HeirDto>
            {
                new(null, "فارس الخالد", null, null, "أصالة", null, "حلب الجديدة"),
            },
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded!.BorrowerHeirs.Count);
        Assert.Contains(reloaded.BorrowerHeirs, h => h.Name == "محمود الحلبي" && h.Address == "المزة" && h.AddressType == "عنوان");
        Assert.Contains(reloaded.BorrowerHeirs, h => h.Name == "نور الدين" && h.AddressType == "وكيل");
        var guarantor = Assert.Single(reloaded.Guarantors);
        var heir = Assert.Single(guarantor.Heirs ?? new List<HeirDto>());
        Assert.Equal("فارس الخالد", heir.Name);
        Assert.Equal("حلب الجديدة", heir.Address);
        Assert.Equal(3, _db.Heirs.Count());
    }

    [PostgresFact]
    public async Task Create_IgnoresHeirsWithBlankNames()
    {
        var req = Sample();
        req.BorrowerHeirs = new List<HeirDto>
        {
            new(null, "   ", null, null, "أصالة", "عنوان", "المزة"),
            new(null, "أحمد العلي", null, null, "أصالة", "وكيل", "وكيل قانوني"),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var heir = Assert.Single(reloaded!.BorrowerHeirs);
        Assert.Equal("أحمد العلي", heir.Name);
        Assert.Equal(1, _db.Heirs.Count());
    }

    [PostgresFact]
    public async Task Update_ReplacesHeirsAndNormalizesAddressType()
    {
        var req = Sample();
        req.BorrowerHeirs = new List<HeirDto> { new(null, "الوريث الأول", null, null, "أصالة", "عنوان", "المزة") };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var update = Sample();
        update.BorrowerHeirs = new List<HeirDto>
        {
            new(null, "الوريث الجديد", null, null, "أصالة", "", null),
            new(null, "الممثل", null, null, "أصالة", "غريب", "وكيل فريد"),
        };

        var updated = await _update.UpdateAsync(doc.Id, update, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal(2, updated!.BorrowerHeirs.Count);
        Assert.All(updated.BorrowerHeirs, h => Assert.Equal("عنوان", h.AddressType));
        Assert.DoesNotContain(updated.BorrowerHeirs, h => h.Name == "الوريث الأول");
        Assert.Equal(2, _db.Heirs.Count());
    }

    [PostgresFact]
    public async Task Create_PersistsMultipleOwnersInSelectionOrder()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with
        {
            Owners = new List<string> { "سمير حسن علي", "أحمد خالد الخطيب" },
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal(new List<string> { "سمير حسن علي", "أحمد خالد الخطيب" }, estate.Owners);
    }

    [PostgresFact]
    public async Task Create_IgnoresBlankAndDuplicateOwnerNames()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with
        {
            Owners = new List<string> { "   ", "أحمد العلي", "أحمد العلي", null!, "محمد خالد" },
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal(new List<string> { "أحمد العلي", "محمد خالد" }, estate.Owners);
    }

    [PostgresFact]
    public async Task Update_ReplacesOwnersWithNormalizedList()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with { Owners = new List<string> { "المالك الأول" } };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var update = Sample();
        update.Assets[0] = update.Assets[0] with
        {
            Owners = new List<string> { "المالك الجديد", "المالك المشارك" },
        };

        var updated = await _update.UpdateAsync(doc.Id, update, "lawyer1");

        Assert.NotNull(updated);
        var estate = Assert.Single(updated!.Assets);
        Assert.Equal(new List<string> { "المالك الجديد", "المالك المشارك" }, estate.Owners);
    }

    [PostgresFact]
    public async Task Create_WithMultipleOwners_ForcesShareTypeToShareOfShares()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with
        {
            Owners = new List<string> { "سمير حسن علي", "أحمد خالد الخطيب" },
            ShareType = "تمام العقار",
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal("حصة سهمية", estate.ShareType);
    }

    [PostgresFact]
    public async Task Create_WithSingleOwner_KeepsChosenShareType()
    {
        var req = Sample();
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal("تمام العقار", estate.ShareType);
    }

    [PostgresFact]
    public async Task Create_WithSingleOwnerAndExplicitShare_KeepsIt()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with { ShareType = "حصة سهمية" };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var reloaded = await _service.GetAsync(doc.Id);
        Assert.NotNull(reloaded);
        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal("حصة سهمية", estate.ShareType);
    }

    [PostgresFact]
    public async Task Create_PersistsEstateCaseNumberAndRightType()
    {
        var req = Sample();
        req.Assets[0] = req.Assets[0] with
        {
            CaseNumber = "45/2026",
            RightType = RightTypeCatalog.Usufruct,
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var estate = Assert.Single(reloaded!.Assets);
        Assert.Equal("45/2026", estate.CaseNumber);
        Assert.Equal("حق انتفاع", estate.RightType);
    }

    [PostgresFact]
    public async Task Create_DefaultsEstateAndVehicleRightTypeToFullOwnership()
    {
        var estateReq = Sample();
        estateReq.Assets[0] = estateReq.Assets[0] with { RightType = null };
        var estateDoc = await _create.CreateAsync(estateReq, 1, "lawyer1", 1);
        var estate = Assert.Single((await _service.GetAsync(estateDoc.Id))!.Assets);
        Assert.Equal("تمام الملكية", estate.RightType);

        var vehicleReq = Sample();
        vehicleReq.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Vehicle, new List<string> { "المدعى عليه" }, "تمام المركبة",
                null, null, null, null,
                "سيارة", "خاصة", "12345", "دمشق",
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        };
        var vehicleDoc = await _create.CreateAsync(vehicleReq, 1, "lawyer1", 1);
        var vehicle = Assert.Single((await _service.GetAsync(vehicleDoc.Id))!.Assets);
        Assert.Equal("تمام الملكية", vehicle.RightType);
        Assert.Null(vehicle.CaseNumber);
    }

    [PostgresFact]
    public async Task Create_DropsUnsupportedAssetCaseNumberAndRightType()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Shop, new List<string> { "المدعى عليه" }, "تمام المتجر",
                null, null, null, null,
                null, null, null, null,
                "888", null, "دمشق", "متجر", "المزة",
                null,
                null, null, null,
                null, null,
                CaseNumber: "45/2026",
                RightType: RightTypeCatalog.Usufruct),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var shop = Assert.Single((await _service.GetAsync(doc.Id))!.Assets);

        Assert.Null(shop.CaseNumber);
        Assert.Null(shop.RightType);
    }

    [PostgresFact]
    public async Task Create_PersistsVehicleFields()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Vehicle, new List<string> { "المدعى عليه" }, "تمام المركبة",
                null, null, null, null,
                "سيارة", "خاصة", "12345", "دمشق",
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(AssetKindCatalog.Vehicle, asset.AssetKind);
        Assert.Equal("سيارة", asset.VehicleType);
        Assert.Equal("خاصة", asset.VehicleClass);
        Assert.Equal("12345", asset.PlateNumber);
        Assert.Equal("دمشق", asset.VehicleGovernorate);
        Assert.Equal("تمام المركبة", asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_PersistsShopFields()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Shop, new List<string> { "المدعى عليه" }, "تمام المتجر",
                null, null, null, null,
                null, null, null, null,
                "888", "10/5/2024", "حلب", "متجر أقمشة", "شارع الجمهورية",
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(AssetKindCatalog.Shop, asset.AssetKind);
        Assert.Equal("888", asset.RegisterNumber);
        Assert.Equal("2024-05-10", asset.RegistrationDate);
        Assert.Equal("حلب", asset.ShopGovernorate);
        Assert.Equal("متجر أقمشة", asset.ShopDescription);
        Assert.Equal("شارع الجمهورية", asset.ShopLocation);
        Assert.Equal("تمام المتجر", asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_SalaryGuarantee_HasSingleOwnerAndNoShare()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.SalaryGuarantee, new List<string> { "المدعى عليه" }, "تمام العقار",
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                "المصرف العقاري - دمشق",
                null, null, null,
                "ملاحظات الكفالة", null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(AssetKindCatalog.SalaryGuarantee, asset.AssetKind);
        Assert.Equal("المصرف العقاري - دمشق", asset.PublicEntity);
        Assert.Equal("ملاحظات الكفالة", asset.Notes);
        // كفالة الرواتب لا تحمل مقدار حصة حتى لو أُرسل نوع حصة.
        Assert.Null(asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_OtherMovables_PersistsDescriptionNotesSeizureDateAndOwners()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.OtherMovables, new List<string> { "المدعى عليه", "شريك ثانٍ" }, "تمام العقار",
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                "ملاحظات المنقولات", "1/8/2026",
                MovableDescription: "  ثلاجة كهربائية  "),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(AssetKindCatalog.OtherMovables, asset.AssetKind);
        Assert.Equal("ثلاجة كهربائية", asset.MovableDescription);
        Assert.Equal("ملاحظات المنقولات", asset.Notes);
        Assert.Equal("2026-08-01", asset.SeizureDate);
        Assert.Equal(new[] { "المدعى عليه", "شريك ثانٍ" }, asset.Owners);
        Assert.Null(asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_UnregisteredShop_HasOwnersAndNoShare()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.UnregisteredShop, new List<string> { "المدعى عليه", "شريك ثانٍ" }, "تمام العقار",
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                "456", "15/1/2023", "مديرية التجارة الداخلية",
                "ملاحظات المتجر", null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(AssetKindCatalog.UnregisteredShop, asset.AssetKind);
        Assert.Equal("456", asset.LicenseNumber);
        Assert.Equal("2023-01-15", asset.LicenseDate);
        Assert.Equal("مديرية التجارة الداخلية", asset.LicenseIssuer);
        Assert.Equal("ملاحظات المتجر", asset.Notes);
        Assert.Null(asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_ShopWithDashAndArabicDigitDates_ParsesFreeText()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Shop, new List<string> { "المدعى عليه" }, "تمام المتجر",
                null, null, null, null,
                null, null, null, null,
                "888", "10-5-2024", "حلب", "متجر أقمشة", "شارع الجمهورية",
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal("2024-05-10", asset.RegistrationDate);
    }

    [PostgresFact]
    public async Task Create_UnregisteredShopWithArabicDigitDate_ParsesFreeText()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.UnregisteredShop, new List<string> { "المدعى عليه" }, null,
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                "456", "٢٩/٢/٢٠٢٤", "مديرية التجارة الداخلية",
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal("2024-02-29", asset.LicenseDate);
    }

    [PostgresFact]
    public async Task Create_ShopWithInvalidRegistrationDate_Throws()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Shop, new List<string> { "المدعى عليه" }, "تمام المتجر",
                null, null, null, null,
                null, null, null, null,
                "888", "ليس تاريخاً", "حلب", "متجر أقمشة", "شارع الجمهورية",
                null,
                null, null, null,
                null, null),
        };

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ تسجيل المتجر", ex.Message);
    }

    [PostgresFact]
    public async Task Create_UnregisteredShopWithInvalidLicenseDate_Throws()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.UnregisteredShop, new List<string> { "المدعى عليه" }, null,
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                "456", "غير صحيح", "مديرية التجارة الداخلية",
                null, null),
        };

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ الترخيص", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ShopWithEmptyDates_StoresNull()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Shop, new List<string> { "المدعى عليه" }, "تمام المتجر",
                null, null, null, null,
                null, null, null, null,
                "888", "", "حلب", "متجر أقمشة", "شارع الجمهورية",
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Null(asset.RegistrationDate);
    }

    [PostgresFact]
    public async Task Create_UnregisteredShopWithEmptyLicenseDate_StoresNull()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.UnregisteredShop, new List<string> { "المدعى عليه" }, null,
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                "456", null, "مديرية التجارة الداخلية",
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Null(asset.LicenseDate);
    }

    [PostgresFact]
    public async Task Create_VehicleWithMultipleOwners_ForcesShareOfShares()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.Vehicle, new List<string> { "سمير حسن علي", "أحمد خالد الخطيب" }, "تمام المركبة",
                null, null, null, null,
                "شاحنة", "تجارية", "77", "حلب",
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var reloaded = await _service.GetAsync(doc.Id);

        var asset = Assert.Single(reloaded!.Assets);
        Assert.Equal(new List<string> { "سمير حسن علي", "أحمد خالد الخطيب" }, asset.Owners);
        Assert.Equal("حصة سهمية", asset.ShareType);
    }

    [PostgresFact]
    public async Task Create_WithInvalidAssetKind_Throws()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, "أصل-غير-معروف", new List<string> { "المدعى عليه" }, null,
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        };

        await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task UpdateStatus_Forced_RejectsAssetIdFromAnotherFile()
    {
        var first = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var other = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var otherAssetId = (await _service.GetAsync(other.Id))!.Assets[0].Id;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(first.Id, "منفذ جبريا",
                new Dictionary<string, string?>
                {
                    ["execSubStatus"] = "منفذ جزئيا",
                    ["soldAssetIds"] = otherAssetId.ToString(),
                    ["forcedExecutionDate"] = "1/1/2024",
                }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_Forced_SellsAuctionableKindsAndExcludesSalaryGuarantee()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.RealEstate, new List<string> { "المدعى عليه" }, "تمام العقار",
                "بيت", "12345", "المزة", "الصالحية",
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
            new AssetDto(null, AssetKindCatalog.Vehicle, new List<string> { "المدعى عليه" }, "تمام المركبة",
                null, null, null, null,
                "سيارة", "خاصة", "99", "دمشق",
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
            new AssetDto(null, AssetKindCatalog.SalaryGuarantee, new List<string> { "المدعى عليه" }, null,
                null, null, null, null,
                null, null, null, null,
                null, null, null, null, null,
                "المصرف",
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var loaded = await _service.GetAsync(doc.Id);
        var estateId = loaded!.Assets[0].Id;
        var vehicleId = loaded.Assets[1].Id;
        var salaryId = loaded.Assets[2].Id;

        // بيع العقار والمركبة مقبول (معرّفا أموال قابلة للمزاد).
        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = "منفذ كاملا",
                ["soldAssetIds"] = $"{estateId},{vehicleId}",
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");
        Assert.True(ok);

        // كفالة الرواتب لا تُقبل في «منفذ جبريا» لأنها ليست من الأموال القابلة للمزاد.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
                new Dictionary<string, string?>
                {
                    ["execSubStatus"] = "منفذ كاملا",
                    ["soldAssetIds"] = $"{estateId},{salaryId}",
                    ["forcedExecutionDate"] = "1/1/2024",
                }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_Forced_StoresSoldAssetNamesPerKind()
    {
        var req = Sample();
        req.Assets = new()
        {
            new AssetDto(null, AssetKindCatalog.RealEstate, new List<string> { "المدعى عليه" }, "تمام العقار",
                "بيت", "12345", "المزة", "الصالحية",
                null, null, null, null,
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
            new AssetDto(null, AssetKindCatalog.Vehicle, new List<string> { "المدعى عليه" }, "تمام المركبة",
                null, null, null, null,
                "سيارة", "خاصة", "99", "دمشق",
                null, null, null, null, null,
                null,
                null, null, null,
                null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var loaded = await _service.GetAsync(doc.Id);
        var ids = string.Join(",", loaded!.Assets.Select(a => a.Id));

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = "منفذ كاملا",
                ["soldAssetIds"] = ids,
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(2, updated!.SoldAssetIds.Count);
        // تسمية الأصل صارت هوية (رقم العقار + المنطقة) — يُتحقق من الاسم المخزَّن بها.
        Assert.Contains("12345", updated.Occurrences
            .Where(o => o.Details != null)
            .Select(o => string.Join(' ', o.Details!.Values))
            .FirstOrDefault(v => v.Contains("12345")) ?? "");
    }

    [PostgresFact]
    public async Task Create_SavesFileRegistrationDate()
    {
        var req = Sample();
        req.FileRegistrationDate = "1/8/2026";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.NotNull(doc);
        Assert.Equal("1/8/2026", doc!.FileRegistrationDate);
        var reloaded = await _service.GetAsync(doc.Id);
        Assert.Equal("1/8/2026", reloaded!.FileRegistrationDate);
    }

    [PostgresFact]
    public async Task Update_ChangesFileRegistrationDate()
    {
        var req = Sample();
        req.FileRegistrationDate = "1/8/2026";
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var update = Sample();
        update.FileRegistrationDate = "2/8/2026";

        var updated = await _update.UpdateAsync(doc.Id, update, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("2/8/2026", updated!.FileRegistrationDate);
        var reloaded = await _service.GetAsync(doc.Id);
        Assert.Equal("2/8/2026", reloaded!.FileRegistrationDate);
    }

    [PostgresFact]
    public async Task Update_ClearingFileRegistrationDateRemovesRow()
    {
        var req = Sample();
        req.FileRegistrationDate = "1/8/2026";
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var update = Sample();
        update.FileNumber = "";
        update.FileYear = "";
        update.FileRegistrationDate = "";

        var updated = await _update.UpdateAsync(doc.Id, update, "lawyer1");

        Assert.NotNull(updated);
        Assert.Null(updated!.FileRegistrationDate);
        Assert.Equal(0, _db.DocumentRegistrationDates.Count());
    }

    [PostgresFact]
    public async Task UpdateStatus_Settlement_SetsBaraetFields()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
            new Dictionary<string, string?>
            {
                ["baraetNumber"] = "77",
                ["baraetDate"] = "1/1/2024",
                ["collectedAmount"] = "500.50",
            }, "lawyer1");

        Assert.True(ok);
        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal("منفذ بالتسوية", updated!.ExecStatus);
        Assert.Equal("77", updated.BaraetNumber);
        Assert.Equal(500.50m, updated.CollectedAmount);
        Assert.Contains("status", _audit.Actions);
    }

    [PostgresFact]
    public async Task UpdateStatus_ForcedPartial_SetsSubStatusAndCollectedAmount()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var created = await _service.GetAsync(doc.Id);
        var estateId = created!.Assets[0].Id;

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = "منفذ جزئيا",
                ["collectedAmount"] = "1000",
                ["soldAssetIds"] = estateId.ToString(),
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");

        Assert.True(ok);
        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal("منفذ جبريا", updated!.ExecStatus);
        Assert.Equal("منفذ جزئيا", updated.ExecSubStatus);
        Assert.Equal(1000m, updated.CollectedAmount);
        Assert.Null(updated.BaraetNumber);
    }

    [PostgresFact]
    public async Task UpdateStatus_InvalidCollectedAmount_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
                new Dictionary<string, string?> { ["collectedAmount"] = "abc" }, "lawyer1"));
    }

    [PostgresTheory]
    [InlineData("١٬٠٠٠", 1000d)]
    [InlineData("٥٠٠٫٥٠", 500.50d)]
    public async Task UpdateStatus_ArabicDigitCollectedAmount_Normalized(string raw, double expected)
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
            new Dictionary<string, string?>
            {
                ["baraetNumber"] = "77",
                ["baraetDate"] = "١/١/٢٠٢٤",
                ["collectedAmount"] = raw,
            }, "lawyer1");

        Assert.True(ok);
        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal((decimal)expected, updated!.CollectedAmount);
        Assert.Equal("١/١/٢٠٢٤", updated.BaraetDate);
    }

    [PostgresFact]
    public async Task UpdateStatus_NegativeCollectedAmount_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
                new Dictionary<string, string?> { ["collectedAmount"] = "-100" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_InvalidExecSubStatus_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
                new Dictionary<string, string?> { ["execSubStatus"] = "غير معروف" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_Deferred_MissingTarithNumberDate_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "تريث",
                new Dictionary<string, string?> { ["tarithNumber"] = "5" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_Settlement_MissingBaraetNumberDate_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
                new Dictionary<string, string?> { ["baraetNumber"] = "77" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_ForcedComplete_SetsCollectedAmountOnly()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var created = await _service.GetAsync(doc.Id);
        var estateId = created!.Assets[0].Id;

        var ok = await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = "منفذ كاملا",
                ["collectedAmount"] = "1000",
                ["soldAssetIds"] = estateId.ToString(),
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");

        Assert.True(ok);
        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal("منفذ كاملا", updated!.ExecSubStatus);
        Assert.Equal(1000m, updated.CollectedAmount);
        Assert.Null(updated.BaraetNumber);
        Assert.Null(updated.BaraetDate);
    }

    [PostgresFact]
    public async Task UpdateStatus_InvalidStatus_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "حالة-غير-صالحة", new Dictionary<string, string?>(), "lawyer1"));
    }

    [PostgresFact]
    public async Task RevertStatus_ClearsFieldsAndRecordsOccurrence()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
            new Dictionary<string, string?> { ["baraetNumber"] = "77", ["baraetDate"] = "1/1/2024" }, "lawyer1");

        await _statusCommands.RevertStatus.RevertStatusAsync(doc.Id, new Dictionary<string, string?>
        {
            ["sayerNumber"] = "8",
            ["sayerDate"] = "2/2/2024",
            ["sayerRegNumber"] = "9",
            ["sayerRegDate"] = "3/3/2024",
        }, "lawyer1");

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(string.Empty, updated!.ExecStatus);
        Assert.Null(updated.BaraetNumber);
    }

    [PostgresFact]
    public async Task UpdateStatus_FromDraft_ForbidsForcibleExecution()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
                new Dictionary<string, string?> { ["execSubStatus"] = "منفذ كاملا" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_FromDraft_AllowsDeferred()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "تريث",
            new Dictionary<string, string?> { ["tarithNumber"] = "5", ["tarithDate"] = "1/1/2024" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_FromCirculating_ToStruckOff_SetsDateAndHidesFromSearch()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "مشطوب",
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1"));

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal("مشطوب", updated!.ExecStatus);
        Assert.NotNull(updated.StruckOffDate);

        // يختفي من البحث العام ويظهر في صفحة «الملفات المشطوبة».
        var search = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        Assert.DoesNotContain(doc.Id, search.Items.Select(d => d.Id));

        var struckOff = await _search.SearchStruckOffAsync(null, 1, 20);
        Assert.Contains(doc.Id, struckOff.Items.Select(d => d.Id));
    }

    /// <summary>
    /// عينة «منفذ عليه» للأرشيف: طالب تنفيذ + جهة عامة + شخص طبيعي (نفس أشكال
    /// OccurrenceTests المثبتة) — تُخصَّب حقول المتوفى عبر _db مباشرة لتغطية فرع السلسلة.
    /// </summary>
    private static DocumentUpsertRequest ExecutedArchiveSample() => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Executed,
        FileNumber = "777",
        FileYear = "2024",
        ContractTypeSelector = "عادي",
        Court = "دمشق",
        FileReceiptDate = "5/1/2024",
        ExecutedRequiredAmount = 1000m,
        ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "أحمد", "خالد", "الخطيب", null, "أصالة", null, null, null, null, null, null, null, null),
        },
        ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف العقاري", "فرع المزة"),
        },
        ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "سامر", "حسن", "علي", "عنوان", "دمشق - المزة", "أصالة", null, null, null, null, null, null, null, null, null),
        },
    };

    private async Task AddAppealSnapshotAsync(int documentId, string appellantsJson, string appelleesJson)
    {
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = documentId,
            Direction = AppealDirectionCatalog.Appellants,
            Status = AppealStatusCatalog.Pending,
            AppellantsJson = appellantsJson,
            AppelleesJson = appelleesJson,
            CreatedById = 1,
        });
        await _db.SaveChangesAsync();
    }

    private static HashSet<int> PageIds(PagedResult<DocumentResponse> page) =>
        page.Items.Select(d => d.Id).ToHashSet();

    [PostgresFact]
    public async Task ArchiveSearch_StruckOffPage_MatchesGuarantorHeirAndAppeal()
    {
        // طالبة تنفيذ مشطوبة: الكفيل/الوريث/لقطة الاستئناف — وتكافؤ المجموعات مع القائمة.
        var req = Sample();
        req.BorrowerHeirs = new() { new HeirDto(null, "غريب", "عن", "المقترض", null, null, null) };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        await AddAppealSnapshotAsync(doc.Id, "مستأنف مشطوب فريد", "مستأنف عليه مشطوب");
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "مشطوب",
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1"));

        foreach (var term in new[] { "سمير حسن علي", "غريب عن المقترض", "مستأنف مشطوب فريد" })
        {
            var pageIds = PageIds(await _search.SearchStruckOffAsync(term, 1, 20));
            Assert.Contains(doc.Id, pageIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.True(pageIds.SetEquals(mainIds), $"تكافؤ المجموعات مكسور للعبارة: {term}");
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_StruckOffPage_MatchesExecutedFamilyTables()
    {
        // عائلة «منفذ عليه» المشطوبة: الجهة/الطبيعي/طالب التنفيذ/سلسلة المتوفى/اللقطة.
        var doc = await _create.CreateAsync(ExecutedArchiveSample(), 1, "lawyer1", 1);
        var applicantRow = _db.ExecutionApplicants.Single(a => a.DocumentId == doc.Id);
        applicantRow.DeceasedName = "سالم";
        applicantRow.DeceasedFamily = "الغائب";
        await _db.SaveChangesAsync();
        await AddAppealSnapshotAsync(doc.Id, "مستأنف منفذ مشطوب", "ضد مشطوب");
        Assert.True(await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1"));
        // تثبيت حدث تدقيق انتقال «منفذ عليه» (P4-01bd).
        Assert.Contains(_audit.ChangeLogs,
            c => c.ActionType == "executed-status" && c.DocumentId == doc.Id);

        foreach (var term in new[] { "المصرف العقاري", "سامر حسن علي", "أحمد خالد الخطيب", "سالم الغائب", "مستأنف منفذ مشطوب" })
        {
            var pageIds = PageIds(await _search.SearchStruckOffAsync(term, 1, 20));
            Assert.Contains(doc.Id, pageIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.True(pageIds.SetEquals(mainIds), $"تكافؤ المجموعات مكسور للعبارة: {term}");
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_ExecutedPage_MatchesExecutedFamilyTables()
    {
        // عائلة «منفذ عليه» المنفذة: نفس الجداول الخمسة على صفحة المنفذة + التكافؤ.
        var doc = await _create.CreateAsync(ExecutedArchiveSample(), 1, "lawyer1", 1);
        var applicantRow = _db.ExecutionApplicants.Single(a => a.DocumentId == doc.Id);
        applicantRow.DeceasedName = "سالم";
        applicantRow.DeceasedFamily = "الغائب";
        await _db.SaveChangesAsync();
        await AddAppealSnapshotAsync(doc.Id, "مستأنف منفذ فريد", "ضد منفذ");
        Assert.True(await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed, "lawyer1"));

        foreach (var term in new[] { "المصرف العقاري", "سامر حسن علي", "أحمد خالد الخطيب", "سالم الغائب", "مستأنف منفذ فريد" })
        {
            var pageIds = PageIds(await _search.SearchExecutedAsync(term, 1, 20));
            Assert.Contains(doc.Id, pageIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.True(pageIds.SetEquals(mainIds), $"تكافؤ المجموعات مكسور للعبارة: {term}");
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_ExecutedPage_MatchesApplicantSideBorrowerHeirAndAppeal()
    {
        // طالبة تنفيذ منفذة بالتسوية: المقترض الثلاثي/الوريث/اللقطة على صفحة المنفذة + التكافؤ.
        var req = Sample();
        req.BorrowerHeirs = new() { new HeirDto(null, "غريب", "عن", "المقترض", null, null, null) };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        await AddAppealSnapshotAsync(doc.Id, "مستأنف تسوية فريد", "ضد تسوية");
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
            new Dictionary<string, string?> { ["baraetNumber"] = "77", ["baraetDate"] = "1/1/2024" }, "lawyer1"));

        foreach (var term in new[] { "أحمد خالد الخطيب", "غريب عن المقترض", "مستأنف تسوية فريد" })
        {
            var pageIds = PageIds(await _search.SearchExecutedAsync(term, 1, 20));
            Assert.Contains(doc.Id, pageIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.True(pageIds.SetEquals(mainIds), $"تكافؤ المجموعات مكسور للعبارة: {term}");
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_DeletedPage_MatchesAllBranches_AndStaysOutOfMainSearch()
    {
        // المحذوفة: كل الفروع الستة تُرجع الملف المحذوف، والقائمة لا تعيده أبدًا (عزل لا تكافؤ).
        var req = Sample();
        req.BorrowerHeirs = new() { new HeirDto(null, "غريب", "عن", "المقترض", null, null, null) };
        var first = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var second = await _create.CreateAsync(ExecutedArchiveSample(), 1, "lawyer1", 1);
        Assert.True(await _delete.DeleteAsync(first.Id, "lawyer1"));
        Assert.True(await _delete.DeleteAsync(second.Id, "lawyer1"));
        // اللقطة بعد الحذف مباشرة عبر _db: الحارس يمنع الحذف فوق استئناف، فالتجهيز
        // اصطناعي عمدًا لتغطية فرع اللقطات في الكتلة الموحدة على هذه الصفحة.
        await AddAppealSnapshotAsync(first.Id, "مستأنف محذوف فريد", "ضد محذوف");

        foreach (var (term, expectedId) in new[]
        {
            ("سمير حسن علي", first.Id), ("غريب عن المقترض", first.Id), ("مستأنف محذوف فريد", first.Id),
            ("المصرف العقاري", second.Id), ("سامر حسن علي", second.Id), ("أحمد خالد الخطيب", second.Id),
        })
        {
            var deletedIds = PageIds(await _search.SearchDeletedAsync(term, 1, 20));
            Assert.Contains(expectedId, deletedIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.DoesNotContain(expectedId, mainIds);
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_MainListWithoutQuery_HidesArchivedDocs()
    {
        // ثبات سلبي: القائمة بلا نص بحث تخفي المنفذة/المشطوبة/المحالة/المحذوفة
        // رغم توسيع الكتلة الموحدة (العقد القائم لا يُكسر).
        var struck = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(struck.Id, "مشطوب",
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1"));

        var executed = await _create.CreateAsync(ExecutedArchiveSample(), 1, "lawyer1", 1);
        Assert.True(await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(executed.Id, ExecutedStatusCatalog.Executed, "lawyer1"));

        var referred = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(referred.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var deleted = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.True(await _delete.DeleteAsync(deleted.Id, "lawyer1"));

        var plain = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        var ids = plain.Items.Select(d => d.Id).ToHashSet();
        Assert.DoesNotContain(struck.Id, ids);
        Assert.DoesNotContain(executed.Id, ids);
        Assert.DoesNotContain(referred.Id, ids);
        Assert.DoesNotContain(deleted.Id, ids);
    }

    [PostgresFact]
    public async Task ArchiveSearch_ReferredPage_MatchesApplicantSideBranches()
    {
        // المحالة (كتلة مخصصة): الكفيل/الوريث/لقطة الاستئناف على بيانات «طالبة تنفيذ»
        // واقعية — وتكافؤ المجموعات مع القائمة (التضييق لا يُسقط شيئًا واقعيًا).
        var req = Sample();
        req.BorrowerHeirs = new() { new HeirDto(null, "غريب", "عن", "المقترض", null, null, null) };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        await AddAppealSnapshotAsync(doc.Id, "مستأنف محال فريد", "ضد محال");
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        foreach (var term in new[] { "سمير حسن علي", "غريب عن المقترض", "مستأنف محال فريد" })
        {
            var pageIds = PageIds(await _search.SearchReferredToStartAsync(term, 1, 20));
            Assert.Contains(doc.Id, pageIds);
            var mainIds = PageIds(await _search.SearchAsync(term, null, null, null, null, null, null, null, null, 1, 20));
            Assert.True(pageIds.SetEquals(mainIds), $"تكافؤ المجموعات مكسور للعبارة: {term}");
        }
    }

    [PostgresFact]
    public async Task ArchiveSearch_ReferredPage_IgnoresExecutedFamilyTables()
    {
        // تثبيت التضييق: صف «منفذ عليه» دخيل على ملف محال (لا تُعبَّأ هذه الصفوف
        // لملفات «طالبة تنفيذ» عبر الواجهة — حقن مباشر عبر _db كتجهيز صندوق-أبيض
        // منضبط كما في لقطة المحذوفة) تجده القائمة ولا تجده صفحة المحالة، والصفحة
        // ما زالت تجد الملف نفسه بفرع أصيل (الكفيل) — فالتضييق جراحي لا كسر.
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));
        _db.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            DocumentId = doc.Id,
            EntityName = "جهة دخيلة فريدة",
        });
        await _db.SaveChangesAsync();

        var mainIds = PageIds(await _search.SearchAsync("جهة دخيلة فريدة", null, null, null, null, null, null, null, null, 1, 20));
        Assert.Contains(doc.Id, mainIds);
        var pageIds = PageIds(await _search.SearchReferredToStartAsync("جهة دخيلة فريدة", 1, 20));
        Assert.DoesNotContain(doc.Id, pageIds);
        var saneIds = PageIds(await _search.SearchReferredToStartAsync("سمير حسن علي", 1, 20));
        Assert.Contains(doc.Id, saneIds);
    }

    [PostgresFact]
    public async Task RevertStatus_FromDeferred_RequiresSayerFields()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "تريث",
            new Dictionary<string, string?> { ["tarithNumber"] = "5", ["tarithDate"] = "1/1/2024" }, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.RevertStatus.RevertStatusAsync(doc.Id, new Dictionary<string, string?>(), "lawyer1"));

        Assert.True(await _statusCommands.RevertStatus.RevertStatusAsync(doc.Id, new Dictionary<string, string?>
        {
            ["sayerNumber"] = "8",
            ["sayerDate"] = "2/2/2024",
            ["sayerRegNumber"] = "9",
            ["sayerRegDate"] = "3/3/2024",
        }, "lawyer1"));

        // تثبيت حدث تدقيق «التراجع» (P4-01bd).
        Assert.Contains(_audit.ChangeLogs,
            c => c.ActionType == "status" && c.DocumentId == doc.Id);
        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(string.Empty, updated!.ExecStatus);
        Assert.Equal("8", updated.SayerNumber);
    }

    [PostgresFact]
    public async Task UpdateStatus_Settlement_StoresThreeCollectedAmounts()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ بالتسوية",
            new Dictionary<string, string?>
            {
                ["baraetNumber"] = "77",
                ["baraetDate"] = "1/1/2024",
                ["collectedAmount"] = "100",
                ["collectedCurrency"] = "ليرة سورية",
                ["collectedAmount2"] = "50",
                ["collectedCurrency2"] = "دولار أمريكي",
                ["collectedAmount3"] = "20",
                ["collectedCurrency3"] = "يورو",
            }, "lawyer1"));

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(100m, updated!.CollectedAmount);
        Assert.Equal("ليرة سورية", updated.CollectedCurrency);
        Assert.Equal(50m, updated.CollectedAmount2);
        Assert.Equal("دولار أمريكي", updated.CollectedCurrency2);
        Assert.Equal(20m, updated.CollectedAmount3);
        Assert.Equal("يورو", updated.CollectedCurrency3);
    }

    [PostgresFact]
    public async Task UpdateStatus_Forcible_RejectsEstateNotOwnedByFile()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "منفذ جبريا",
                new Dictionary<string, string?>
                {
                    ["execSubStatus"] = "منفذ كاملا",
                    ["soldAssetIds"] = "999999",
                }, "lawyer1"));
    }

    [PostgresFact]
    public async Task StatusChange_RecordsOccurrenceWithDetails()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "تريث",
            new Dictionary<string, string?>
            {
                ["tarithNumber"] = "5",
                ["tarithDate"] = "1/1/2024",
                ["tarithRegNumber"] = "6",
                ["tarithRegDate"] = "2/1/2024",
            }, "lawyer1");

        var updated = await _service.GetAsync(doc.Id);
        var occurrence = Assert.Single(updated!.Occurrences);
        Assert.Equal(OccurrenceTypeCatalog.Deferred, occurrence.OccurrenceType);
        Assert.Equal("5", occurrence.Details!["tarithNumber"]);
        Assert.Equal("2/1/2024", occurrence.Details["tarithRegDate"]);
    }

    // ── الإحالة إلى البداية: مسار الدخول «محال الى البداية» ──────────────────────────────

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromCirculating_SucceedsAndStoresFields()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, loaded.ExecStatus);
        Assert.Equal("55", loaded.NoFundsDemandNumber);
        Assert.Equal(new DateTime(2026, 5, 1), loaded.NoFundsDemandDate);
        Assert.Equal("66", loaded.StartReferralNumber);
        Assert.Equal(new DateTime(2026, 5, 2), loaded.StartReferralDate);
        Assert.Null(loaded.ExecSubStatus);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_OptionalFields_BlankBecomesNull()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            new Dictionary<string, string?>
            {
                ["noFundsDemandNumber"] = "55",
                ["noFundsDemandDate"] = "1/5/2026",
                ["startReferralNumber"] = "   ",
                ["startReferralDate"] = "",
            }, "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Null(loaded.StartReferralNumber);
        Assert.Null(loaded.StartReferralDate);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_ArabicDigitsDate_StoredParsed()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            new Dictionary<string, string?>
            {
                ["noFundsDemandNumber"] = "55",
                ["noFundsDemandDate"] = "١٥/٨/٢٠٢٦",
            }, "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(new DateTime(2026, 8, 15), loaded.NoFundsDemandDate);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromDeferred_ClearsOtherFamilies()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.Deferred,
            new Dictionary<string, string?>
            {
                ["tarithNumber"] = "5",
                ["tarithDate"] = "1/6/2026",
            }, "lawyer1");

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, loaded.ExecStatus);
        Assert.Null(loaded.TarithNumber);
        Assert.Null(loaded.TarithDate);
        Assert.Null(loaded.ExecSubStatus);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromPartialForcible_KeepsForceFamilyVisible()
    {
        var source = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var persisted = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        persisted.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        persisted.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        persisted.CollectedAmount = 1000m;
        persisted.CollectedCurrency = "ليرة سورية";
        persisted.ForcedExecutionDate = "1/1/2024";
        _db.Documents.Update(persisted);
        await _db.SaveChangesAsync();

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, loaded.ExecStatus);
        Assert.Equal(ExecutionStatusCatalog.SubPartiallyExecuted, loaded.ExecSubStatus);
        Assert.Equal(1000m, loaded.CollectedAmount);
        Assert.Equal("1/1/2024", loaded.ForcedExecutionDate);
        Assert.Equal(new DateTime(2026, 5, 1), loaded.NoFundsDemandDate);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromFullyForcible_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var created = await _service.GetAsync(doc.Id);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ExecutedForcibly,
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = ExecutionStatusCatalog.SubFullyExecuted,
                ["collectedAmount"] = "1000",
                ["soldAssetIds"] = created!.Assets[0].Id.ToString(),
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1"));
        Assert.Equal("الإحالة إلى البداية من «منفذ جبريا» متاحة فقط للملف المنفذ جزئيًا", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_MissingRequiredFields_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var exNumber = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
                new Dictionary<string, string?> { ["noFundsDemandDate"] = "1/5/2026" }, "lawyer1"));
        Assert.Contains("رقم كتاب المطالعة بعدم وجود أموال للتنفيذ عليها", exNumber.Message);

        var exDate = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
                new Dictionary<string, string?> { ["noFundsDemandNumber"] = "55" }, "lawyer1"));
        Assert.Contains("تاريخ كتاب المطالعة بعدم وجود أموال للتنفيذ عليها", exDate.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_InvalidDate_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
                new Dictionary<string, string?>
                {
                    ["noFundsDemandNumber"] = "55",
                    ["noFundsDemandDate"] = "not-a-date",
                }, "lawyer1"));
        Assert.Contains("تاريخ كتاب المطالعة بعدم وجود أموال للتنفيذ عليها غير صالح", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromDraft_Throws()
    {
        var req = Sample();
        req.FileNumber = "";
        req.FileYear = "";
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_FromStruckOff_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateStatus_ReferredToStart_RecordsOccurrenceWithDetails()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.ReferredToStart, occ.OccurrenceType);
        Assert.Null(occ.FileNumber);
        Assert.Null(occ.FileType);
        Assert.Null(occ.Year);
        Assert.Contains("noFundsDemandNumber", occ.Details);
        Assert.Contains("55", occ.Details);
        Assert.Contains("noFundsDemandDate", occ.Details);
        Assert.Contains("2026-05-01", occ.Details);
        Assert.Contains("startReferralNumber", occ.Details);
        Assert.Contains("startReferralDate", occ.Details);
        Assert.Contains("2026-05-02", occ.Details);
        Assert.Contains("status", _audit.Actions);
    }

    // ── الإحالة إلى البداية: مسار العودة (نقطة return-referred-to-start) ────────────────

    [PostgresFact]
    public async Task ReturnFromReferredToStart_FromCirculatingSourceReturnsToCirculating()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        Assert.True(await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(doc.Id, new ReturnReferredToStartRequest(), "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(ExecutionStatusCatalog.None, loaded.ExecStatus);
        Assert.Null(loaded.ExecSubStatus);
        Assert.Null(loaded.NoFundsDemandNumber);
        Assert.Null(loaded.NoFundsDemandDate);
        Assert.Null(loaded.StartReferralNumber);
        Assert.Null(loaded.StartReferralDate);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id && o.OccurrenceType == OccurrenceTypeCatalog.Revert);
        var details = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(occ.Details!)!;
        Assert.Contains("أعيد السير به بعد موافاتنا بأموال للتنفيذ عليها", details["revertNarration"]);
        Assert.False(details.ContainsKey("renewalFileNumber"));
        Assert.Contains("status", _audit.Actions);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_FromPartialSourceRestoresForceFamily()
    {
        var source = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var persisted = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        persisted.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        persisted.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        persisted.CollectedAmount = 1000m;
        persisted.CollectedCurrency = "ليرة سورية";
        persisted.SoldAssetIds = null;
        _db.Documents.Update(persisted);
        await _db.SaveChangesAsync();
        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        Assert.True(await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(source.Id, new ReturnReferredToStartRequest(), "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.ExecutedForcibly, loaded.ExecStatus);
        Assert.Equal(ExecutionStatusCatalog.SubPartiallyExecuted, loaded.ExecSubStatus);
        Assert.Equal(1000m, loaded.CollectedAmount);
        Assert.Null(loaded.NoFundsDemandNumber);
        Assert.Null(loaded.StartReferralDate);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == source.Id && o.OccurrenceType == OccurrenceTypeCatalog.Revert);
        var details = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(occ.Details!)!;
        Assert.Contains("وعاد منفذًا جزئيًا", details["revertNarration"]);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_WithRenewal_RecordsBaseNumberAndTwoOccurrences()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        Assert.True(await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(doc.Id, new ReturnReferredToStartRequest
        {
            RenewalFileNumber = "999",
            RenewalYear = 2026,
            RenewalFileType = "س",
            RenewalDate = "1/1/2026",
        }, "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(ExecutionStatusCatalog.None, loaded.ExecStatus);
        Assert.Equal("999", loaded.RenewalFileNumber);
        Assert.Equal("س", loaded.RenewalFileType);
        Assert.Equal(new DateTime(2026, 1, 1), loaded.RenewalDate);

        var baseNumber = await _db.BaseNumbers.SingleAsync(b => b.DocumentId == doc.Id);
        Assert.Equal(2026, baseNumber.Year);
        Assert.Equal("999", baseNumber.BaseNumber);

        Assert.Contains(await _db.DocumentOccurrences.Where(o => o.DocumentId == doc.Id).Select(o => o.OccurrenceType).ToListAsync(),
            t => t == OccurrenceTypeCatalog.Revert);
        Assert.Contains(await _db.DocumentOccurrences.Where(o => o.DocumentId == doc.Id).Select(o => o.OccurrenceType).ToListAsync(),
            t => t == OccurrenceTypeCatalog.Renewal);

        var revert = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id && o.OccurrenceType == OccurrenceTypeCatalog.Revert);
        var details = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(revert.Details!)!;
        Assert.Contains("وجدد الملف برقم 999", details["revertNarration"]);
        Assert.True(details.ContainsKey("renewalFileNumber"));
        Assert.True(details.ContainsKey("renewalYear"));
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_InvalidRenewalYear_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(doc.Id, new ReturnReferredToStartRequest
            {
                RenewalFileNumber = "999",
                RenewalYear = 1800,
            }, "lawyer1"));
        Assert.Contains("سنة الإعادة غير صالحة", ex.Message);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_StruckOffDate_AppliedOnCirculatingResultOnly()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        Assert.True(await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(doc.Id, new ReturnReferredToStartRequest
        {
            StruckOffDate = "5/5/2026",
        }, "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(new DateTime(2026, 5, 5), loaded.StruckOffDate);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_StruckOffDate_IgnoredOnPartialResult()
    {
        var source = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var persisted = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        persisted.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        persisted.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        _db.Documents.Update(persisted);
        await _db.SaveChangesAsync();
        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        Assert.True(await _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(source.Id, new ReturnReferredToStartRequest
        {
            StruckOffDate = "5/5/2026",
        }, "lawyer1"));

        var loaded = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.ExecutedForcibly, loaded.ExecStatus);
        Assert.Null(loaded.StruckOffDate);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_FromNonReferredState_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(doc.Id, new ReturnReferredToStartRequest(), "lawyer1"));
        Assert.Contains("لا يمكن العودة إلى السير بالملف من الحالة الحالية", ex.Message);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_ApplicantSide_ReinstatesWithNumberAndYear()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "مشطوب",
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1");

        Assert.True(await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest
        {
            RenewalFileNumber = "999",
            RenewalYear = 2024,
            RenewalFileType = "س",
        }, "lawyer1"));

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(string.Empty, updated!.ExecStatus);
        Assert.Equal(new DateTime(2024, 2, 1), updated.StruckOffDate);
        Assert.Equal("999", updated.RenewalFileNumber);
        Assert.Contains(updated.Occurrences, o => o.OccurrenceType == OccurrenceTypeCatalog.Renewal);
    }

    [PostgresFact]
    public async Task Delete_SoftDeletesDocument_AndHidesItFromQueries()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var ok = await _delete.DeleteAsync(doc.Id, "head1");
        Assert.True(ok);
        Assert.Null(await _service.GetAsync(doc.Id));
        Assert.Contains("delete", _audit.Actions);
        // تثبيت نص التدقيق حرفيًا كما يركّبه DocumentText.
        Assert.Contains(_audit.Details,
            d => d == $"حذف المستند (رقم {doc.Id}) — المنفذ عليه: أحمد خالد الخطيب");

        // الصف لا يزال في القاعدة لكن موسوماً كمحذوف منطقياً
        var row = _db.Documents.IgnoreQueryFilters().First(d => d.Id == doc.Id);
        Assert.True(row.IsDeleted);
        Assert.NotNull(row.DeletedAt);
    }

    [PostgresFact]
    public async Task Delete_ThenRestore_MakesDocumentVisibleAgain()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(doc.Id, "head1");
        Assert.Null(await _service.GetAsync(doc.Id));

        var restored = await RestoreAsync(doc.Id, "head1");
        Assert.True(restored);
        Assert.NotNull(await _service.GetAsync(doc.Id));
        Assert.Contains("restore", _audit.Actions);
        Assert.Contains(_audit.Details,
            d => d == $"استعادة المستند (رقم {doc.Id}) — المنفذ عليه: أحمد خالد الخطيب");

        var row = _db.Documents.IgnoreQueryFilters().First(d => d.Id == doc.Id);
        Assert.False(row.IsDeleted);
        Assert.Null(row.DeletedAt);
    }

    [PostgresFact]
    public async Task Restore_NonDeletedOrUnknownDocument_ReturnsFalse()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        Assert.False(await RestoreAsync(doc.Id, "head1"));
        Assert.False(await RestoreAsync(99_999, "head1"));
    }

    [PostgresFact]
    public async Task SearchDeleted_ReturnsOnlyDeletedDocuments_WithDeletedAt()
    {
        var active = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var deleted = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(deleted.Id, "head1");

        var result = await _search.SearchDeletedAsync(null, 1, 20);

        Assert.Equal(1, result.TotalCount);
        Assert.Contains(result.Items, d => d.Id == deleted.Id);
        Assert.DoesNotContain(result.Items, d => d.Id == active.Id);
        Assert.NotNull(result.Items.Single().DeletedAt);
    }

    [PostgresFact]
    public async Task SearchDeleted_AfterRestore_NoLongerListed()
    {
        var deleted = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(deleted.Id, "head1");
        await RestoreAsync(deleted.Id, "head1");

        var result = await _search.SearchDeletedAsync(null, 1, 20);

        Assert.DoesNotContain(result.Items, d => d.Id == deleted.Id);
    }

    [PostgresFact]
    public async Task SearchDeleted_ByQuery_FiltersByName()
    {
        var deleted = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(deleted.Id, "head1");

        var result = await _search.SearchDeletedAsync("أحمد خالد الخطيب", 1, 20);
        Assert.Contains(result.Items, d => d.Id == deleted.Id);

        var noMatch = await _search.SearchDeletedAsync("اسم غير موجود", 1, 20);
        Assert.Empty(noMatch.Items);
    }

    [PostgresFact]
    public async Task SearchDeleted_WithNoDeletedDocuments_ReturnsEmpty()
    {
        var active = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchDeletedAsync(null, 1, 20);
        Assert.Empty(result.Items);
        Assert.NotNull(await _service.GetAsync(active.Id));
    }

    [PostgresFact]
    public async Task GetDeleted_ReturnsOnlyDeletedDocuments()
    {
        var active = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var deleted = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _delete.DeleteAsync(deleted.Id, "head1");

        Assert.Null(await _getDeleted.GetDeletedAsync(active.Id));
        Assert.Null(await _getDeleted.GetDeletedAsync(99_999));

        var dto = await _getDeleted.GetDeletedAsync(deleted.Id);
        Assert.NotNull(dto);
        Assert.Equal(deleted.Id, dto!.Id);
        Assert.NotNull(dto.DeletedAt);
    }

    [PostgresFact]
    public async Task Create_WithoutBorrowerName_Throws()
    {
        var req = Sample();
        req.BorrowerName = "  ";
        await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task AddAction_AddsExecutionAction()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Text = "تم إشعار المنفذ عليه", ActionDate = "1/8/2026" },
            userId: 1, actorName: "lawyer1");

        Assert.True(action.Id > 0);
        Assert.Equal("تم إشعار المنفذ عليه", action.Text);
        Assert.Equal("1/8/2026", action.ActionDate);

        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Single(list);
        Assert.Contains("action", _audit.Actions);
        Assert.Contains(_audit.Details,
            d => d == "أضاف إجراء: تم إشعار المنفذ عليه — المنفذ عليه: أحمد خالد الخطيب");
    }

    [PostgresFact]
    public async Task AddAction_SavesReminderDurationAndColor()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest
            {
                Text = "متابعة مع المحكمة",
                ActionDate = "1/8/2026",
                ReminderDuration = "أسبوع",
                ReminderColor = "أحمر",
            },
            userId: 1, actorName: "lawyer1");

        Assert.Equal("أسبوع", action.ReminderDuration);
        Assert.Equal("أحمر", action.ReminderColor);

        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Single(list);
        Assert.Equal("أسبوع", list[0].ReminderDuration);
        Assert.Equal("أحمر", list[0].ReminderColor);
    }

    [PostgresFact]
    public async Task AddAction_InvalidReminderDuration_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest
                {
                    Text = "إجراء",
                    ActionDate = "1/8/2026",
                    ReminderDuration = "سنة",
                    ReminderColor = "أحمر",
                },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task AddAction_InvalidReminderColor_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest
                {
                    Text = "إجراء",
                    ActionDate = "1/8/2026",
                    ReminderDuration = "أسبوع",
                    ReminderColor = "أخضر",
                },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task AddAction_UnparsableActionDate_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest
                {
                    Text = "إجراء",
                    ActionDate = "ليس تاريخا",
                },
                userId: 1, actorName: "lawyer1"));
        Assert.Contains("تاريخ الإجراء", ex.Message);
    }

    [PostgresFact]
    public async Task AddAction_InvalidActionType_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest
                {
                    Type = "xyz",
                    Text = "إجراء",
                    ActionDate = "1/8/2026",
                },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task AddAction_PartialReminderWithoutColor_SavesDurationOnly()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest
            {
                Text = "إجراء مع مدة فقط",
                ActionDate = "1/8/2026",
                ReminderDuration = "3 أيام",
            },
            userId: 1, actorName: "lawyer1");

        Assert.Equal("3 أيام", action.ReminderDuration);
        Assert.Null(action.ReminderColor);
    }

    /// <summary>
    /// تعديل الإجراء (نص/تاريخ) لا يكتب أي حالة تذكير — والتذكير يُعدَّل من مساره المستقل
    /// (`SetReminderAsync`). هذا ما يمنع إعادة اقتران تاريخ الإجراء بقرارات الجدولة.
    /// </summary>
    [PostgresFact]
    public async Task UpdateAction_KeepsReminder_AndSetReminderChangesIt()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest
            {
                Text = "إجراء",
                ActionDate = "1/1/2026",
                ReminderDuration = "أسبوع",
                ReminderColor = "أصفر",
            },
            userId: 1, actorName: "lawyer1");

        var updated = await UpdateExecutionActionAsync(doc.Id, action.Id,
            new UpdateExecutionActionRequest
            {
                Type = "action",
                Text = "إجراء محدث",
                ActionDate = "2/2/2026",
            }, "lawyer1");

        // التعديل غيّر النص/التاريخ فقط — والتذكير كما هو، وأساس التذكير لم يُعد تأسيسه (I6).
        Assert.NotNull(updated);
        Assert.Equal("2/2/2026", updated!.ActionDate);
        Assert.Equal("أسبوع", updated.ReminderDuration);
        Assert.Equal("أصفر", updated.ReminderColor);
        Assert.Equal(new DateTime(2026, 1, 1),
            (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!.ReminderBaseDate);
        Assert.Contains(_audit.Details,
            d => d == "عدّل إجراء: إجراء محدث — المنفذ عليه: أحمد خالد الخطيب");

        var reminded = await SetReminderAsync(doc.Id, action.Id,
            new SetActionReminderRequest { ReminderDuration = "شهر", ReminderColor = "بنفسجي" }, "lawyer1");

        Assert.Equal("شهر", reminded.ReminderDuration);
        Assert.Equal("بنفسجي", reminded.ReminderColor);
        // تاريخ الإجراء لم يتغيّر بفعل مسار التذكير، والأساس ثابت لا يُعاد تأسيسه.
        Assert.Equal("2/2/2026", reminded.ActionDate);
        Assert.Equal(new DateTime(2026, 1, 1),
            (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!.ReminderBaseDate);
        Assert.Contains(_audit.Details,
            d => d == "ضبط تذكير إجراء: إجراء محدث (شهر — بنفسجي) — المنفذ عليه: أحمد خالد الخطيب");
    }

    /// <summary>
    /// إنشاء تذكير على إجراء قائم: الأساس يُهيّأ من تاريخ الإجراء مرة واحدة، وتبقى ثابتة عند
    /// تعديل المدة (I2)، وتُصفَّر الحقول الثلاثة عند الإلغاء (I5) بلا مساس بتاريخ الإجراء.
    /// </summary>
    [PostgresFact]
    public async Task SetReminder_InitializesBaseOnce_AndClearNullsAllThree()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Text = "إجراء بلا تذكير", ActionDate = "10-11-2026" },
            userId: 1, actorName: "lawyer1");
        Assert.Null((await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!.ReminderBaseDate);

        await SetReminderAsync(doc.Id, action.Id,
            new SetActionReminderRequest { ReminderDuration = "3 أيام", ReminderColor = "أحمر" }, "lawyer1");
        var stored = (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Equal(new DateTime(2026, 11, 10), stored.ReminderBaseDate);
        Assert.Equal("10-11-2026", stored.ActionDate);

        // تعديل المدة لا يعيد تأسيس الأساس ولا يمسّ تاريخ الإجراء.
        await SetReminderAsync(doc.Id, action.Id,
            new SetActionReminderRequest { ReminderDuration = "أسبوع", ReminderColor = "أحمر" }, "lawyer1");
        stored = (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Equal(new DateTime(2026, 11, 10), stored.ReminderBaseDate);
        Assert.Equal("أسبوع", stored.ReminderDuration);
        Assert.Equal("10-11-2026", stored.ActionDate);

        // الإلغاء بالحقلين الفارغين = تصفير الثلاثة (نقطة قرار واحدة مع DELETE).
        await SetReminderAsync(doc.Id, action.Id, new SetActionReminderRequest(), "lawyer1");
        stored = (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Null(stored.ReminderDuration);
        Assert.Null(stored.ReminderColor);
        Assert.Null(stored.ReminderBaseDate);
        Assert.Equal("10-11-2026", stored.ActionDate);
    }

    /// <summary>
    /// بيانات قديمة بتاريخ إجراء غير قابل للتحليل: **لا** يُجمَّد احتياط `CreatedAt` في الأساس
    /// (وإلا طُفئ وسم «تاريخ مشتبه» بصمت)، بل يبقى `null` فيُحسب الاستحقاق ديناميكيًا موسومًا.
    /// </summary>
    [PostgresFact]
    public async Task SetReminder_LegacyUnparsableActionDate_LeavesBaseNullAndSuspect()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var legacy = new ExecutionAction
        {
            DocumentId = doc.Id,
            Type = "action",
            Text = "إجراء قديم بتاريخ غير صالح",
            ActionDate = "10.11.2026",
            CreatedById = 1,
            CreatedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        _db.ExecutionActions.Add(legacy);
        await _db.SaveChangesAsync();

        await SetReminderAsync(doc.Id, legacy.Id,
            new SetActionReminderRequest { ReminderDuration = "3 أيام", ReminderColor = "أحمر" }, "lawyer1");

        var stored = (await _db.ExecutionActions.AsNoTracking().FirstAsync(a => a.Id == legacy.Id))!;
        Assert.Null(stored.ReminderBaseDate);
        var (due, suspect) = ActionReminderCalculator.TryComputeDueDate(
            stored.ReminderBaseDate, stored.ActionDate, stored.ReminderDuration, stored.CreatedAt);
        Assert.True(suspect);
        Assert.Equal(new DateTime(2026, 8, 4), due);
    }

    [PostgresFact]
    public async Task SetReminder_MissingActionOrMismatchedDocument_ThrowsKeyNotFound()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Text = "إجراء", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");
        var other = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            SetReminderAsync(doc.Id, 999999,
                new SetActionReminderRequest { ReminderDuration = "أسبوع" }, "lawyer1"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            SetReminderAsync(other.Id, action.Id,
                new SetActionReminderRequest { ReminderDuration = "أسبوع" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task AddAction_EmptyText_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id, new AddExecutionActionRequest { Text = "  " },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task GetActions_OrdersNewestFirst()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Text = "أول", ActionDate = "1/1/2026" }, 1, "lawyer1");
        await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Text = "ثان", ActionDate = "2/2/2026" }, 1, "lawyer1");

        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Equal(2, list.Count);
        Assert.Equal("ثان", list[0].Text);
        Assert.Equal("أول", list[1].Text);
    }

    [PostgresFact]
    public async Task AddAction_MissingDocument_ThrowsKeyNotFound()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            AddExecutionActionAsync(9999,
                new AddExecutionActionRequest { Text = "إجراء" }, userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task AddNote_WithoutDate_SetsTodayDate()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var note = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "note", Text = "ملاحظة بلا تاريخ" },
            userId: 1, actorName: "lawyer1");

        Assert.Equal("note", note.Type);
        // توقيت دمشق الجداري حصرًا (لا TestClock.Today الخادمي): بين 21:00 و00:00 UTC
        // يكون تاريخ دمشق تاليًا لتاريخ الخادم فينكسر الادعاء — نفس مصدر الإنتاج.
        Assert.Equal(ServerClock.TodayString(TestClock.Provider, TestClock.TimeZone, "yyyy-MM-dd"), note.ActionDate);
    }

    [PostgresFact]
    public async Task AddAction_WithoutDate_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest { Type = "action", Text = "إجراء بلا تاريخ" },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task AddAction_InvalidType_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            AddExecutionActionAsync(doc.Id,
                new AddExecutionActionRequest { Type = "other", Text = "نص" },
                userId: 1, actorName: "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateAction_ChangesTextAndType()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء قديم", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        var updated = await UpdateExecutionActionAsync(doc.Id, action.Id,
            new UpdateExecutionActionRequest { Type = "note", Text = "ملاحظة محدثة" }, "lawyer1");

        Assert.NotNull(updated);
        Assert.Equal("note", updated!.Type);
        Assert.Equal("ملاحظة محدثة", updated.Text);
        Assert.Contains("action", _audit.Actions);
    }

    [PostgresFact]
    public async Task UpdateAction_WrongDocument_ThrowsKeyNotFound()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            UpdateExecutionActionAsync(doc.Id + 9999, action.Id,
                new UpdateExecutionActionRequest { Type = "note", Text = "x" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateAction_WithoutDate_WhenAction_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "note", Text = "ملاحظة" },
            userId: 1, actorName: "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            UpdateExecutionActionAsync(doc.Id, action.Id,
                new UpdateExecutionActionRequest { Type = "action", Text = "تحويل إلى إجراء بلا تاريخ" }, "lawyer1"));
    }

    [PostgresFact]
    public async Task DeleteAction_RemovesAction()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        var deleted = await DeleteExecutionActionAsync(doc.Id, action.Id, "lawyer1");

        Assert.True(deleted);
        Assert.Empty(await _actions.GetExecutionActionsAsync(doc.Id));
        Assert.Contains("action", _audit.Actions);
        Assert.Contains(_audit.Details,
            d => d == "حذف إجراء: إجراء — المنفذ عليه: أحمد خالد الخطيب");
    }

    [PostgresFact]
    public async Task DeleteAction_WrongDocument_ReturnsFalse()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        var deleted = await DeleteExecutionActionAsync(doc.Id + 9999, action.Id, "lawyer1");
        Assert.False(deleted);
    }

    [PostgresFact]
    public async Task ClearReminder_ClearsReminderFieldsKeepsAction()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest
            {
                Type = "action",
                Text = "إجراء بموعد",
                ActionDate = "1/8/2026",
                ReminderDuration = "أسبوع",
                ReminderColor = "أحمر",
            },
            userId: 1, actorName: "lawyer1");

        var cleared = await ClearReminderAsync(doc.Id, action.Id, "lawyer1");

        Assert.True(cleared);
        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        var single = Assert.Single(list);
        Assert.Equal("إجراء بموعد", single.Text);
        Assert.Null(single.ReminderDuration);
        Assert.Null(single.ReminderColor);
        Assert.Contains("action", _audit.Actions);
        Assert.Contains(_audit.Details,
            d => d == "ألغى التذكير عن إجراء: إجراء بموعد — المنفذ عليه: أحمد خالد الخطيب");
    }

    [PostgresFact]
    public async Task ClearReminder_WrongDocument_ReturnsFalse()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var action = await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        var cleared = await ClearReminderAsync(doc.Id + 9999, action.Id, "lawyer1");
        Assert.False(cleared);
    }

    [PostgresFact]
    public async Task ClearReminder_MissingAction_ReturnsFalse()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var cleared = await ClearReminderAsync(doc.Id, 9999, "lawyer1");
        Assert.False(cleared);
    }

    [PostgresFact]
    public async Task Create_WithInitialActions_SeedsExecutionActions()
    {
        var req = Sample();
        req.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "action", Text = "تم إشعار المنفذ عليه", ActionDate = "1/8/2026" },
            new AddExecutionActionRequest { Type = "note", Text = "ملاحظة افتتاحية" },
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Equal(2, list.Count);
        var action = list.Single(a => a.Type == "action");
        Assert.Equal("تم إشعار المنفذ عليه", action.Text);
        Assert.Equal("1/8/2026", action.ActionDate);
        var note = list.Single(a => a.Type == "note");
        Assert.Equal("ملاحظة افتتاحية", note.Text);
        // توقيت دمشق الجداري حصرًا (لا TestClock.Today الخادمي): بين 21:00 و00:00 UTC
        // يكون تاريخ دمشق تاليًا لتاريخ الخادم فينكسر الادعاء — نفس مصدر الإنتاج.
        Assert.Equal(ServerClock.TodayString(TestClock.Provider, TestClock.TimeZone, "yyyy-MM-dd"), note.ActionDate);
        Assert.Contains("action", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_WithBlankInitialAction_IgnoresIt()
    {
        var req = Sample();
        req.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "action", Text = "   ", ActionDate = "1/8/2026" },
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Empty(await _actions.GetExecutionActionsAsync(doc.Id));
    }

    [PostgresFact]
    public async Task Create_WithMaliciousInitialAction_RollsBackWholeSave()
    {
        var req = Sample();
        req.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "action", Text = "<script>alert(1)</script>", ActionDate = "1/8/2026" },
        };

        await Assert.ThrowsAsync<ArgumentException>(() => _create.CreateAsync(req, 1, "lawyer1", 1));

        // الذرّية: رفض الإجراء الخبيث يُرجع كل معاملة الحفظ (لا مستند ولا إجراءات).
        Assert.Equal(0, _db.Documents.AsNoTracking().Count());
        Assert.Equal(0, _db.ExecutionActions.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task Update_WithInitialActionMatchingExisting_SkipsDuplicate()
    {
        var req = Sample();
        req.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "action", Text = "إشعار أول", ActionDate = "1/8/2026" },
        };
        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var update = Sample();
        update.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "action", Text = "إشعار أول", ActionDate = "2/8/2026" },
            new AddExecutionActionRequest { Type = "note", Text = "متابعة لاحقة" },
        };
        await _update.UpdateAsync(doc.Id, update, "lawyer1", userId: 1);

        // لا يتضاعف الإجراء المطابق، وتُضاف الملاحظة الجديدة فقط.
        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Equal(2, list.Count);
        Assert.Single(list, a => a.Type == "action" && a.Text == "إشعار أول");
        Assert.Single(list, a => a.Type == "note" && a.Text == "متابعة لاحقة");
    }

    [PostgresFact]
    public async Task Update_WithNewInitialAction_AddsPreservingExisting()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await AddExecutionActionAsync(doc.Id,
            new AddExecutionActionRequest { Type = "action", Text = "إجراء قائم", ActionDate = "1/1/2026" },
            userId: 1, actorName: "lawyer1");

        var update = Sample();
        update.InitialActions = new()
        {
            new AddExecutionActionRequest { Type = "note", Text = "ملاحظة جديدة" },
        };
        await _update.UpdateAsync(doc.Id, update, "lawyer1", userId: 1);

        var list = await _actions.GetExecutionActionsAsync(doc.Id);
        Assert.Equal(2, list.Count);
        Assert.Single(list, a => a.Type == "action" && a.Text == "إجراء قائم");
        Assert.Single(list, a => a.Type == "note" && a.Text == "ملاحظة جديدة");
    }

    private async Task SeedUser2Async()
    {
        _db.Users.Add(new User
        {
            Username = "lawyer2",
            FullName = "محامي آخر",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        await _db.SaveChangesAsync();
    }

    private async Task<Document> CreateDocForRotation(
        int ownerId,
        string? execStatus = null,
        string? execSubStatus = null,
        bool draft = false,
        bool deleted = false,
        string? fileNumber = null)
    {
        var req = Sample(fileNumber);
        if (draft)
        {
            req.FileNumber = null;
            req.FileYear = null;
        }
        req.FileType = "حقوق";
        var resp = await _create.CreateAsync(req, ownerId, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == resp.Id);
        if (execStatus is not null) doc.ExecStatus = execStatus;
        if (execSubStatus is not null) doc.ExecSubStatus = execSubStatus;
        if (deleted)
        {
            doc.IsDeleted = true;
            doc.DeletedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
        return doc;
    }

    private async Task AddPreviousYearBaseAsync(int documentId, string baseNumber)
    {
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = documentId,
            Year = TestClock.Today.Year - 1,
            BaseNumber = baseNumber,
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task GetRotationList_ReturnsOnlyEligibleOwnedFiles()
    {
        var active = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(active.Id, "901");
        var partially = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubPartiallyExecuted);
        await AddPreviousYearBaseAsync(partially.Id, "902");
        var settled = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedBySettlement);
        var forced = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubFullyExecuted);
        var draft = await CreateDocForRotation(1, draft: true);
        var deleted = await CreateDocForRotation(1, deleted: true);
        await SeedUser2Async();
        var otherOwner = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(otherOwner.Id, "903");
        otherOwner.CreatedById = 2;
        await _db.SaveChangesAsync();

        var list = await _rotationList.GetRotationListAsync(1, 1, 100);
        var ids = list.Items.Select(r => r.DocumentId).ToHashSet();

        Assert.Contains(active.Id, ids);
        Assert.Contains(partially.Id, ids);
        Assert.DoesNotContain(settled.Id, ids);
        Assert.DoesNotContain(forced.Id, ids);
        Assert.DoesNotContain(draft.Id, ids);
        Assert.DoesNotContain(deleted.Id, ids);
        Assert.DoesNotContain(otherOwner.Id, ids);
    }

    [PostgresFact]
    public async Task GetRotationList_ExcludesFilesWithCurrentYearBaseNumber()
    {
        var current = TestClock.Today.Year;

        // دوّر للسنة الحالية فقط → مخفي.
        var rotated = await CreateDocForRotation(1);
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = rotated.Id,
            Year = current,
            BaseNumber = "2200",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });

        // دوّر في سنة سابقة فقط → يظهر (لم يُدوَّر لهذا العام).
        var previousOnly = await CreateDocForRotation(1, fileNumber: "520");
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = previousOnly.Id,
            Year = current - 1,
            BaseNumber = "1100",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });

        // دوّر للسنتين معًا → مخفي لأنه يملك رقمًا للسنة الحالية.
        var both = await CreateDocForRotation(1);
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = both.Id,
            Year = current - 1,
            BaseNumber = "1100",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = both.Id,
            Year = current,
            BaseNumber = "2200",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });

        // لم يُدوَّر أبدًا → يظهر.
        var never = await CreateDocForRotation(1);

        // مقيد في السنة الحالية دون أي تدوير → مخفي (رقم ملفه الأصلي هو نفسه رقم أساس سنته).
        var currentYearRegistered = await CreateDocForRotation(1);
        currentYearRegistered.FileYear = current.ToString();

        await _db.SaveChangesAsync();

        var list = await _rotationList.GetRotationListAsync(1, 1, 100);
        var ids = list.Items.Select(r => r.DocumentId).ToHashSet();

        Assert.DoesNotContain(rotated.Id, ids);
        Assert.DoesNotContain(both.Id, ids);
        Assert.DoesNotContain(currentYearRegistered.Id, ids);
        Assert.Contains(previousOnly.Id, ids);
        // انتقالي: ملف بلا دائرة (اختبارات البناء اليدوي) يبقى على سلوك «طالبة تنفيذ» القديم.
        Assert.Contains(never.Id, ids);

        // v2: BaseNumber في صفحة التدوير = الرقم الفعّال السابق (لا رقم السنة الحالية).
        var previousRow = Assert.Single(list.Items, r => r.DocumentId == previousOnly.Id);
        Assert.Equal("1100", previousRow.BaseNumber);

        // بقية الحقول تصل سليمة.
        var row = Assert.Single(list.Items, r => r.DocumentId == previousOnly.Id);
        Assert.Equal(previousOnly.Court, row.Court);
        Assert.Equal("520", row.FileNumber);
        Assert.Equal("حقوق", row.FileType);
    }

    [PostgresFact]
    public async Task GetRotationList_PaginatesResultsAcrossPages()
    {
        var doc1 = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(doc1.Id, "911");
        var doc2 = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(doc2.Id, "912");
        var doc3 = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(doc3.Id, "913");

        var first = await _rotationList.GetRotationListAsync(1, 1, 2);
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(1, first.Page);
        Assert.Equal(2, first.PerPage);
        Assert.Equal(2, first.Items.Count);

        var second = await _rotationList.GetRotationListAsync(1, 2, 2);
        Assert.Equal(3, second.TotalCount);
        Assert.Equal(2, second.Page);
        var secondDoc = Assert.Single(second.Items);
        Assert.Contains(secondDoc.DocumentId, new[] { doc1.Id, doc2.Id, doc3.Id });

        // الصفحة خارج النطاق تُرجع قائمة فارغة دون خطأ.
        var beyond = await _rotationList.GetRotationListAsync(1, 10, 2);
        Assert.Equal(3, beyond.TotalCount);
        Assert.Empty(beyond.Items);
    }

    [PostgresFact]
    public async Task GetAsync_DisplayFileNumber_ReplacesFileNumberWithCurrentYearBaseNumber()
    {
        var doc = await CreateDocForRotation(1, fileNumber: "520");

        // دون تدوير: الرقم الظاهر = رقم الملف الأصلي.
        var before = await _service.GetAsync(doc.Id);
        Assert.Equal("520", before!.DisplayFileNumber);
        Assert.Equal("520", before.FileNumber);

        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1500") }, "lawyer1");

        // بعد التدوير: الرقم الظاهر يحل محل رقم الملف، والأصلي يبقى محفوظًا للتاريخ.
        var after = await _service.GetAsync(doc.Id);
        Assert.Equal("1500", after!.DisplayFileNumber);
        Assert.Equal("520", after.FileNumber);
    }

    [PostgresFact]
    public async Task GetBaseNumberHistory_ReturnsAllYearsDescending()
    {
        var doc = await CreateDocForRotation(1);
        var current = TestClock.Today.Year;
        _db.BaseNumbers.AddRange(
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current - 2, BaseNumber = "300", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current, BaseNumber = "1500", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current - 1, BaseNumber = "900", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var history = await _baseNumberHistory.GetBaseNumberHistoryAsync(doc.Id);

        Assert.Equal(3, history.Count);
        Assert.Equal(new[] { current, current - 1, current - 2 }, history.Select(h => h.Year));
        Assert.Equal("1500", history[0].BaseNumber);
        Assert.Equal("900", history[1].BaseNumber);
        Assert.Equal("300", history[2].BaseNumber);
    }

    [PostgresFact]
    public async Task GetBaseNumberHistory_SameYearRowsOrderedByNewestCreatedAtFirst()
    {
        // السجلات المتعددة لنفس السنة تُعرض كلها، مرتبة بالأحدث CreatedAt أولًا (المعتبر هو الأحدث).
        var doc = await CreateDocForRotation(1);
        var current = TestClock.Today.Year;
        _db.BaseNumbers.AddRange(
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current, BaseNumber = "1500", CreatedById = 1, CreatedAt = new DateTime(2026, 1, 5), UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current, BaseNumber = "1501", CreatedById = 1, CreatedAt = new DateTime(2026, 1, 10), UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = current - 1, BaseNumber = "900", CreatedById = 1, CreatedAt = new DateTime(2025, 1, 1), UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var history = await _baseNumberHistory.GetBaseNumberHistoryAsync(doc.Id);

        Assert.Equal(3, history.Count);
        Assert.Equal("1501", history[0].BaseNumber);
        Assert.Equal("1500", history[1].BaseNumber);
        Assert.Equal("900", history[2].BaseNumber);
    }

    [PostgresFact]
    public async Task GetBaseNumberHistory_UnknownDocument_ReturnsEmpty()
    {
        var history = await _baseNumberHistory.GetBaseNumberHistoryAsync(999999);
        Assert.Empty(history);
    }

    [PostgresFact]
    public async Task GetRotationList_ClampsPagingParameters()
    {
        var doc1 = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(doc1.Id, "921");
        var doc2 = await CreateDocForRotation(1);
        await AddPreviousYearBaseAsync(doc2.Id, "922");

        // page=0 يُعتبر الصفحة الأولى، و perPage أكبر من الحد الأقصى يُقصّ إلى 100.
        var clamped = await _rotationList.GetRotationListAsync(1, 0, 500);
        Assert.Equal(1, clamped.Page);
        Assert.Equal(100, clamped.PerPage);
        Assert.Equal(2, clamped.TotalCount);
        Assert.Contains(doc1.Id, clamped.Items.Select(i => i.DocumentId));
    }

    [PostgresFact]
    public async Task GetRotationList_IncludesTradingExecutedFamilyFilesWithPreviousBase()
    {
        // عائلتا «منفذ عليه» (Executed + Deposit) متداولتان وبها رقم أساس لسنة سابقة → مؤهلتان
        // وتظهران في قائمة التدوير باسم طالب العرض (DisplayName) بدل أعمدة المقترض الفارغة.
        var executed = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await AddPreviousYearBaseAsync(executed.Id, "999");
        var deposit = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await AddPreviousYearBaseAsync(deposit.Id, "888");

        var list = await _rotationList.GetRotationListAsync(1, 1, 100);
        var ids = list.Items.Select(r => r.DocumentId).ToHashSet();

        Assert.Contains(executed.Id, ids);
        Assert.Contains(deposit.Id, ids);

        var row = list.Items.Single(r => r.DocumentId == executed.Id);
        Assert.Equal("أحمد خالد الخطيب", row.DisplayName); // اسم طالب العرض
        Assert.Null(row.BorrowerName);
        row = list.Items.Single(r => r.DocumentId == deposit.Id);
        Assert.Equal("هاني سامر النجار", row.DisplayName);
        Assert.Null(row.BorrowerName);
    }

    [PostgresFact]
    public async Task GetRotationList_ExcludesNonTradingExecutedFamilyFiles()
    {
        // عائلة «منفذ عليه» بحالة «منفذ» أو «مشطوب» → مخفية حتى لو دُوِّرت سابقًا.
        var executed = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == executed.Id);
        doc.ExecutedStatus = ExecutedStatusCatalog.Executed;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(executed.Id, "999");

        var struck = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        doc = await _db.Documents.FirstAsync(d => d.Id == struck.Id);
        doc.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(struck.Id, "888");

        // عائلة متداولة لكن بدون رقم أساس لسنة سابقة → مخفية.
        var neverRotated = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var list = await _rotationList.GetRotationListAsync(1, 1, 100);
        var ids = list.Items.Select(r => r.DocumentId).ToHashSet();

        Assert.DoesNotContain(executed.Id, ids);
        Assert.DoesNotContain(struck.Id, ids);
        Assert.DoesNotContain(neverRotated.Id, ids);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_SecondSaveSameYearAppendsAndNewestWins()
    {
        var doc = await CreateDocForRotation(1);
        var year = TestClock.Today.Year;

        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, " 1500 ") }, "lawyer1");
        var first = await _db.BaseNumbers.AsNoTracking().SingleAsync(b => b.DocumentId == doc.Id);
        Assert.Equal(year, first.Year);
        Assert.Equal("1500", first.BaseNumber);
        Assert.Contains("rotate", _audit.Actions);

        // حفظ ثانٍ لنفس السنة يُنشئ سجلًا جديدًا بدل تحديث السجل — والمعتبر هو الأحدث CreatedAt.
        _db.ChangeTracker.Clear();
        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1501") }, "lawyer1");
        var rows = await _db.BaseNumbers.AsNoTracking().Where(b => b.DocumentId == doc.Id).OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal("1500", rows[0].BaseNumber);
        Assert.Equal("1501", rows[1].BaseNumber);

        // الرقم الفعّال المعروض بعد التدوير الثاني هو الأحدث.
        var after = await _service.GetAsync(doc.Id);
        Assert.Equal("1501", after!.DisplayFileNumber);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_EmptyEntryIsNoChange_PreservingAllRows()
    {
        var doc = await CreateDocForRotation(1);
        var year = TestClock.Today.Year;
        _db.BaseNumbers.AddRange(
            new DocumentBaseNumber { DocumentId = doc.Id, Year = year - 1, BaseNumber = "999", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = year, BaseNumber = "1500", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
            new DocumentBaseNumber { DocumentId = doc.Id, Year = year, BaseNumber = "1501", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        _db.ChangeTracker.Clear();
        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "   ") }, "lawyer1");

        // v2/G8: الإدخال الفارغ لا يغيّر شيئًا (الإلغاء له مسار التراجع المستقل).
        var rows = await _db.BaseNumbers.AsNoTracking().Where(b => b.DocumentId == doc.Id).OrderBy(b => b.Year).ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.Equal("999", rows[0].BaseNumber);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsNonOwnedFile()
    {
        await SeedUser2Async();
        var doc = await CreateDocForRotation(1);
        doc.CreatedById = 2;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsExecutedFile()
    {
        var doc = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedBySettlement);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsExecutedLikeFileWithoutPreviousRotation()
    {
        // عائلة «منفذ عليه» متداولة لكنها لم تُدوَّر قط (لا رقم أساس لسنة سابقة) → غير مؤهلة:
        // التدوير فيها استمرار لدوران سبق أن بدأ.
        var resp = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsDepositFileWithoutPreviousRotation()
    {
        // عائلة «منفذ عليه» متداولة لكنها لم تُدوَّر قط (لا رقم أساس لسنة سابقة) → غير مؤهلة.
        var resp = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_AcceptsTradingExecutedLikeFileWithPreviousBase()
    {
        // عائلة «منفذ عليه» متداولة (لا منفذ ولا مشطوب) وبها رقم أساس لسنة سابقة → مؤهلة.
        var resp = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await AddPreviousYearBaseAsync(resp.Id, "999");

        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1");

        var row = _db.BaseNumbers.AsNoTracking()
            .Single(b => b.DocumentId == resp.Id && b.Year == TestClock.Today.Year);
        Assert.Equal("1500", row.BaseNumber);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_AcceptsTradingDepositFileWithPreviousBase()
    {
        var resp = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await AddPreviousYearBaseAsync(resp.Id, "999");

        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1");

        var row = _db.BaseNumbers.AsNoTracking()
            .Single(b => b.DocumentId == resp.Id && b.Year == TestClock.Today.Year);
        Assert.Equal("1500", row.BaseNumber);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsExecutedFamilyFileMarkedExecuted()
    {
        // عائلة «منفذ عليه» بحالة «منفذ» حتى لو دُوِّرت سابقًا → غير مؤهلة.
        var resp = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == resp.Id);
        doc.ExecutedStatus = ExecutedStatusCatalog.Executed;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(resp.Id, "999");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1"));
        Assert.Equal(1, _db.BaseNumbers.AsNoTracking().Count()); // سجل التدوير القديم محفوظ
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsExecutedFamilyFileStruckOff()
    {
        var resp = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == resp.Id);
        doc.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(resp.Id, "999");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1"));
        Assert.Equal(1, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task Rotation_ExecutedFamilyIgnoresLegacyExecStatus()
    {
        // ملف عائلة «منفذ عليه» ببيانات قديمة تحمل حالة تنفيذ قديمة (منفذ بالتسوية) لكن حالة
        // الوضع الحالية «متداول» مع دوران سابق → تُحكم حالته بحالة الوضع (ExecutedStatus) فقط:
        // يظهر في قائمة التدوير ويُدوَّر — لا تعارض بين القائمة والحفظ.
        var resp = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == resp.Id);
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement; // بقايا نظام «طالبة تنفيذ»
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(resp.Id, "999");

        var list = await _rotationList.GetRotationListAsync(1, 1, 100);
        Assert.Contains(resp.Id, list.Items.Select(r => r.DocumentId));

        await _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(resp.Id, "1500") }, "lawyer1");

        var row = _db.BaseNumbers.AsNoTracking()
            .Single(b => b.DocumentId == resp.Id && b.Year == TestClock.Today.Year);
        Assert.Equal("1500", row.BaseNumber);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsDraftFile()
    {
        var doc = await CreateDocForRotation(1, draft: true);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsFileRegisteredInCurrentYear()
    {
        // قاعدة القيد: رقم الملف الأصلي هو نفسه رقم أساس سنة قيده، فالملف المقيد في السنة
        // الحالية يملك رقم أساس لها بالفعل فلا يُدوَّر.
        var doc = await CreateDocForRotation(1);
        doc.FileYear = TestClock.Today.Year.ToString();
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, "1500") }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsDuplicateEntry()
    {
        var doc = await CreateDocForRotation(1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1,
                new List<BaseNumberEntry> { new(doc.Id, "1500"), new(doc.Id, "1501") }, "lawyer1"));
    }
    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsNullEntry()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { null! }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_RejectsTooLongNumber()
    {
        var doc = await CreateDocForRotation(1);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1, new List<BaseNumberEntry> { new(doc.Id, new string('9', 51)) }, "lawyer1"));
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_InvalidEntryRollsBackWholeSave()
    {
        var doc = await CreateDocForRotation(1);
        var executed = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedBySettlement);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _saveBaseNumbers.SaveBaseNumbersAsync(1,
                new List<BaseNumberEntry> { new(doc.Id, "1500"), new(executed.Id, "1600") }, "lawyer1"));

        // الذرّية: لا يُحفظ أي سجل حتى للصف الصالح.
        Assert.Equal(0, _db.BaseNumbers.AsNoTracking().Count());
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_BatchesMultipleFilesInOneSave()
    {
        var doc1 = await CreateDocForRotation(1);
        var doc2 = await CreateDocForRotation(1);
        var doc3 = await CreateDocForRotation(1);
        var year = TestClock.Today.Year;

        _audit.Actions.Clear();

        await _saveBaseNumbers.SaveBaseNumbersAsync(1,
            new List<BaseNumberEntry>
            {
                new(doc1.Id, "1500"),
                new(doc2.Id, "1600"),
                new(doc3.Id, "1700"),
            }, "lawyer1");

        var rows = _db.BaseNumbers.AsNoTracking().OrderBy(b => b.DocumentId).ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal(year, r.Year));
        Assert.Equal("1500", rows.Single(r => r.DocumentId == doc1.Id).BaseNumber);
        Assert.Equal("1600", rows.Single(r => r.DocumentId == doc2.Id).BaseNumber);
        Assert.Equal("1700", rows.Single(r => r.DocumentId == doc3.Id).BaseNumber);

        // دفعة تدقيق واحدة بنفس عدد العمليات — لكل ملف إدخال واحد.
        Assert.Equal(3, _audit.Actions.Count(a => a == "rotate"));
    }

    [PostgresFact]
    public async Task NeedsRotation_ReflectsRedRule()
    {
        var current = TestClock.Today.Year;

        // 1) مقيد غير منفَّذ برقم أساس لسنة سابقة فقط → يحتاج تدوير (أحمر).
        var doc1 = await CreateDocForRotation(1);
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = doc1.Id, Year = current - 1, BaseNumber = "999", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });

        // 2) لديه رقم أساس للسنة الحالية → لا يحتاج.
        var doc2 = await CreateDocForRotation(1);
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = doc2.Id, Year = current, BaseNumber = "1500", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });

        // 3) منفَّذ برقم أساس لسنة سابقة فقط → لا يحتاج.
        var doc3 = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedBySettlement);
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = doc3.Id, Year = current - 1, BaseNumber = "888", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });

        // 4) تحت رفع برقم أساس لسنة سابقة فقط → لا يحتاج.
        var doc4 = await CreateDocForRotation(1, draft: true);
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = doc4.Id, Year = current - 1, BaseNumber = "777", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });

        // 5) جديد بلا أي رقم أساس → لا يحتاج.
        var doc5 = await CreateDocForRotation(1);

        // 6) منفذ جزئيا (متداول) برقم أساس لسنة سابقة فقط → يحتاج تدوير.
        var doc6 = await CreateDocForRotation(1, ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubPartiallyExecuted);
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = doc6.Id, Year = current - 1, BaseNumber = "666", CreatedById = 1, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });

        await _db.SaveChangesAsync();

        Assert.True((await _service.GetAsync(doc1.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(doc2.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(doc3.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(doc4.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(doc5.Id))!.NeedsRotation);
        Assert.True((await _service.GetAsync(doc6.Id))!.NeedsRotation);
    }

    [PostgresFact]
    public async Task NeedsRotation_ExecutedFamilyRedRule()
    {
        // عائلة «منفذ عليه» متداولة بدوران سابق فقط → أحمر.
        var trading = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await AddPreviousYearBaseAsync(trading.Id, "999");

        // عائلة متداولة دوِّرت للسنة الحالية → لا أحمر.
        var rotatedCurrent = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = rotatedCurrent.Id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        // عائلة بحالة «منفذ» بدوران سابق → لا أحمر.
        var executed = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FirstAsync(d => d.Id == executed.Id);
        doc.ExecutedStatus = ExecutedStatusCatalog.Executed;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(executed.Id, "888");

        // عائلة متداولة بدون دوران سابق → لا أحمر.
        var neverRotated = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        // عائلة «تحت رفع» بدوران سابق → لا أحمر أبدًا (القاعدة تقوم على ملف مقيد).
        var draft = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var draftDoc = await _db.Documents.FirstAsync(d => d.Id == draft.Id);
        draftDoc.IsDraft = true;
        draftDoc.FileNumber = null;
        await _db.SaveChangesAsync();
        await AddPreviousYearBaseAsync(draft.Id, "777");

        Assert.True((await _service.GetAsync(trading.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(rotatedCurrent.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(executed.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(neverRotated.Id))!.NeedsRotation);
        Assert.False((await _service.GetAsync(draft.Id))!.NeedsRotation);
    }

    private static DocumentUpsertRequest ExecutedSample(string? fileNumber = null) => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Executed,
        DocumentType = "الجهة العامة منفذ عليها",
        // رقم فريد افتراضيًا (RF-009) — والمؤكِّد لقيمة يمررها صراحة.
        FileNumber = fileNumber ?? $"777{System.Threading.Interlocked.Increment(ref s_sampleSeq):D4}",
        FileYear = "2024",
        FileRegistrationDate = null,
        ContractTypeSelector = "عادي",
        Court = "دمشق",
        Applicant = "المدعي",
        FileReceiptDate = "5/1/2024",
        ExecutedRequiredAmount = 1000m,
        ExecutedPaidAmount = null,
        ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "أحمد", "خالد", "الخطيب", null, "أصالة", null, null, null, null, null, null, null, null),
        },
        ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف العقاري", "فرع المزة"),
        },
        ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "سامر", "حسن", "علي", "عنوان", "دمشق - المزة", "أصالة", null, null, null, null, null, null, null, null, null),
        },
    };

    private static DocumentUpsertRequest DepositSample(string? fileNumber = null) => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
        DocumentType = "عرض وايداع",
        FileNumber = fileNumber ?? $"888{System.Threading.Interlocked.Increment(ref s_sampleSeq):D4}",
        FileYear = "2024",
        FileRegistrationDate = null,
        ContractTypeSelector = "عادي",
        Court = "دمشق",
        Applicant = "معروض",
        FileReceiptDate = "5/1/2024",
        ExecutedRequiredAmount = 1500m,
        ExecutedPaidAmount = null,
        ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "هاني", "سامر", "النجار", null, "أصالة", null, null, null, null, null, null, null, null),
        },
        ExecutedPublicEntities = new()
        {
            new ExecutedPublicEntityDto(null, "المصرف التجاري", "فرع دمشق"),
        },
        ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "رامي", "سالم", "عبد", "عنوان", "دمشق - المدينة", "أصالة", null, null, null, null, null, null, null, null, null),
        },
    };

    [PostgresFact]
    public async Task Create_ExecutedSide_SetsSideAndParties()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        Assert.Equal(GeneralEntitySideCatalog.Executed, doc.GeneralEntitySide);
        Assert.Equal("الجهة العامة منفذ عليها", doc.GeneralEntitySideLabel);
        Assert.False(doc.IsDraft);
        Assert.Equal(ExecutedStatusCatalog.None, doc.ExecutedStatus);
        Assert.Single(doc.ExecutionApplicants);
        Assert.Single(doc.ExecutedPublicEntities);
        Assert.Single(doc.ExecutedNaturalPersons);
        Assert.Equal("أحمد", doc.ExecutionApplicants[0].Name);
        Assert.Equal("المصرف العقاري", doc.ExecutedPublicEntities[0].EntityName);
        Assert.Equal(new DateTime(2024, 1, 5), doc.FileReceiptDate);
        Assert.Equal(1000m, doc.ExecutedRequiredAmount);
        Assert.Null(doc.ExecutedPaidAmount);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WithDeceased_MapsDeceasedName()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "أحمد", "خالد", "الخطيب", "الوكيل", "إضافة لتركة",
                "مورث", "م1", "م2", null, null, null, null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal("إضافة لتركة", applicant.RepresentationType);
        Assert.Equal("مورث", applicant.DeceasedName);
        Assert.Equal("م1", applicant.DeceasedFather);
        Assert.Equal("م2", applicant.DeceasedFamily);
    }

    [PostgresFact]
    public async Task Update_ExecutedSide_ReplacingDeceased_ClearsDeceased()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "أحمد", "خالد", "الخطيب", "الوكيل", "إضافة لتركة",
                "مورث", "م1", "م2", null, null, null, null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        req.ExecutionApplicants = new()
        {
            new ExecutionApplicantDto(null, "بديل", "خالد", "الخطيب", null, "أصالة",
                null, null, null, null, null, null, null, null),
        };

        var updated = await _update.UpdateAsync(doc.Id, req, "lawyer1");
        Assert.NotNull(updated);

        var stored = await _db.ExecutionApplicants
            .AsNoTracking()
            .SingleAsync(a => a.DocumentId == doc.Id);
        Assert.Equal("بديل", stored.Name);
        Assert.Equal("أصالة", stored.RepresentationType);
        Assert.Null(stored.DeceasedName);
    }

    [PostgresFact]
    public async Task Update_ExecutedSide_ReplacingNaturalPerson_ClearsDeceased()
    {
        var req = ExecutedSample();
        req.ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "منفذ", "والد", "عائلة", "أم", "دمشق", "إضافة لتركة",
                "المورث", "أب المورث", "عائلة المورث", null, null, null, null, null, null),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        req.ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "بديل", "والد", "عائلة", null, null, null,
                null, null, null, null, null, null, null, null, null),
        };

        var updated = await _update.UpdateAsync(doc.Id, req, "lawyer1");
        Assert.NotNull(updated);

        var stored = await _db.ExecutedNaturalPersons
            .AsNoTracking()
            .SingleAsync(p => p.DocumentId == doc.Id);
        Assert.Equal("بديل", stored.Name);
        Assert.Equal("أصالة", stored.RepresentationType);
        Assert.Null(stored.DeceasedName);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WithCombinedCapacity_MapsDeceased()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants[0] = req.ExecutionApplicants[0] with
        {
            RepresentationType = "أصالة وإضافة",
            DeceasedName = "المورث",
            DeceasedFather = "أب المورث",
            DeceasedFamily = "نسبة المورث",
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal("أصالة وإضافة", applicant.RepresentationType);
        Assert.Equal("المورث", applicant.DeceasedName);
        Assert.Equal("أب المورث", applicant.DeceasedFather);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_ApplicantWithRepresentative_MapsIt()
    {
        var req = ExecutedSample();
        req.ExecutionApplicants[0] = req.ExecutionApplicants[0] with
        {
            RepresentativeName = "الممثل الشرعي",
            RepresentativeFather = "أب",
            RepresentativeFamily = "نسبة",
            RepresentativeCapacity = "قيم",
            RepresentativeLegalRepresentative = "المحامي القانوني",
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal("الممثل الشرعي", applicant.RepresentativeName);
        Assert.Equal("قيم", applicant.RepresentativeCapacity);
        Assert.Equal("المحامي القانوني", applicant.RepresentativeLegalRepresentative);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_NaturalPersonWithRepresentative_MapsIt()
    {
        var req = ExecutedSample();
        req.ExecutedNaturalPersons[0] = req.ExecutedNaturalPersons[0] with
        {
            RepresentativeName = "ممثل الشخص",
            RepresentativeCapacity = "ولي",
            RepresentativeAddressType = "عنوان",
            RepresentativeAddress = "حلب",
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var person = Assert.Single(doc.ExecutedNaturalPersons);
        Assert.Equal("ممثل الشخص", person.RepresentativeName);
        Assert.Equal("ولي", person.RepresentativeCapacity);
        Assert.Equal("عنوان", person.RepresentativeAddressType);
        Assert.Equal("حلب", person.RepresentativeAddress);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_WithBorrowerRepresentative_MapsIt()
    {
        var req = Sample();
        req.BorrowerRepresentativeName = "ممثل المقترض";
        req.BorrowerRepresentativeFather = "أب";
        req.BorrowerRepresentativeFamily = "نسبة";
        req.BorrowerRepresentativeCapacity = "ولي";
        req.BorrowerRepresentativeAddressType = "وكيل قانوني";
        req.BorrowerRepresentativeAddress = "المحامي سامر";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal("ممثل المقترض", doc.BorrowerRepresentativeName);
        Assert.Equal("أب", doc.BorrowerRepresentativeFather);
        Assert.Equal("نسبة", doc.BorrowerRepresentativeFamily);
        Assert.Equal("ولي", doc.BorrowerRepresentativeCapacity);
        Assert.Equal("وكيل قانوني", doc.BorrowerRepresentativeAddressType);
        Assert.Equal("المحامي سامر", doc.BorrowerRepresentativeAddress);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_WithGuarantorRepresentative_MapsIt()
    {
        var req = Sample();
        req.Guarantors[0] = req.Guarantors[0] with
        {
            RepresentativeName = "ممثل الكفيل",
            RepresentativeFather = "أب2",
            RepresentativeFamily = "نسبة2",
            RepresentativeCapacity = "وصي",
            RepresentativeAddressType = "موطن مختار",
            RepresentativeAddress = "دمشق",
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var guarantor = Assert.Single(doc.Guarantors);
        Assert.Equal("ممثل الكفيل", guarantor.RepresentativeName);
        Assert.Equal("وصي", guarantor.RepresentativeCapacity);
        Assert.Equal("موطن مختار", guarantor.RepresentativeAddressType);
        Assert.Equal("دمشق", guarantor.RepresentativeAddress);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_HeirCapacityAndDomicile_Normalize()
    {
        var req = Sample();
        req.BorrowerHeirs = new List<HeirDto>
        {
            new(null, "وريث", null, null, "إضافة لتركة", "موطن مختار", "دمشق - المزة"),
        };

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        var heir = Assert.Single(doc.BorrowerHeirs);
        Assert.Equal("إضافة لتركة", heir.Capacity);
        Assert.Equal("موطن مختار", heir.AddressType);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_Representative_IgnoresEmptyTripleName()
    {
        var req = Sample();
        req.BorrowerRepresentativeName = "  ";
        req.BorrowerRepresentativeCapacity = "ولي";
        req.BorrowerRepresentativeAddressType = "عنوان";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Null(doc.BorrowerRepresentativeName);
        Assert.Null(doc.BorrowerRepresentativeCapacity);
        Assert.Null(doc.BorrowerRepresentativeAddressType);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_Representative_NormalizesInvalidValues()
    {
        var req = Sample();
        req.BorrowerRepresentativeName = "ممثل";
        req.BorrowerRepresentativeCapacity = "غريب";
        req.BorrowerRepresentativeAddressType = "نوع غير معروف";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal("ممثل", doc.BorrowerRepresentativeName);
        Assert.Equal("", doc.BorrowerRepresentativeCapacity);
        Assert.Equal("عنوان", doc.BorrowerRepresentativeAddressType);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_RejectsBankingContract()
    {
        var req = ExecutedSample();
        req.ContractTypeSelector = "مصرفي";

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_RejectsGuarantorsOrEstates()
    {
        var req = ExecutedSample();
        req.Guarantors.Add(new GuarantorDto(null, 1, "كفيل", "ح", "ع", null, null, null, null, null, null, null, null, null, null, null, null, new()));

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_RequiresFileNumber()
    {
        var req = ExecutedSample();
        req.FileNumber = "";
        req.FileYear = "";

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_DoesNotRequireRegistrationDate()
    {
        // ملف «منفذ عليها» لا يحمل تاريخ قيد (يقيده الخصم)، فالتحقق من تاريخ القيد
        // يُستثنى لهذه الصفة حتى مع إدخال رقم وسنة الملف.
        var req = ExecutedSample();
        req.FileNumber = "999";
        req.FileYear = "2025";
        req.FileRegistrationDate = "";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(GeneralEntitySideCatalog.Executed, doc.GeneralEntitySide);
        Assert.False(doc.IsDraft);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WhenStruckOff_AppliesSubmittedStruckOffDate()
    {
        var req = ExecutedSample();
        req.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        req.StruckOffDate = "10/6/2024";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(ExecutedStatusCatalog.StruckOff, doc.ExecutedStatus);
        Assert.Equal(new DateTime(2024, 6, 10), doc.StruckOffDate);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WhenStruckOff_RejectsInvalidStruckOffDate()
    {
        var req = ExecutedSample();
        req.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        req.StruckOffDate = "ليست تاريخًا";

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ الشطب", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_AcceptsFreeTextFileReceiptDate()
    {
        // «تاريخ ورود الاخطار» نص حر بصيغ مألوفة (1/5/2024، yyyy-MM-dd) ويُخزَّن زمنيًا.
        var req = ExecutedSample();
        req.FileReceiptDate = "2024-01-05";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(new DateTime(2024, 1, 5), doc.FileReceiptDate);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_RejectsInvalidFileReceiptDate()
    {
        var req = ExecutedSample();
        req.FileReceiptDate = "ليست تاريخًا";

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ ورود الاخطار", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_SavesFileReceiptNumber()
    {
        var req = ExecutedSample();
        req.FileReceiptNumber = "  77  ";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal("77", doc.FileReceiptNumber);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_DoesNotStoreFileReceiptNumber()
    {
        var req = Sample();
        req.FileReceiptNumber = "77";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Null(doc.FileReceiptNumber);
    }

    [PostgresFact]
    public async Task Create_ApplicantSide_StillRequiresBorrowerName()
    {
        var req = Sample();
        req.BorrowerName = "";

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Update_ExecutedSide_WithDifferentSide_Rejected()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var req = Sample();
        req.GeneralEntitySide = GeneralEntitySideCatalog.Applicant;

        // W1/B2 (تشديد مقصود): إرسال صفة مختلفة صراحةً = 400، بدل تجاهلها بصمت
        // وتطبيق حمولة لا تخصّ الملف. الصفة المخزّنة تبقى كما هي.
        var error = await Assert.ThrowsAsync<ArgumentException>(
            () => _update.UpdateAsync(doc.Id, req, "lawyer1", 1));
        Assert.Contains("صفة الملف", error.Message);
        var stored = await _service.GetAsync(doc.Id);
        Assert.Equal(GeneralEntitySideCatalog.Executed, stored!.GeneralEntitySide);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_SetsStruckOffWithDate()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.StruckOff, updated!.ExecutedStatus);
        Assert.NotNull(updated.StruckOffDate);
        Assert.Contains("executed-status", _audit.Actions);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_KeepsStruckOffDateButClearsStatus()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        var struckOffDate = (await _service.GetAsync(doc.Id))!.StruckOffDate;

        var ok = await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest
        {
            RenewalFileNumber = "2026/55",
            RenewalFileType = "قضية تنفيذ",
            RenewalFileReceiptNumber = "45",
            RenewalFileReceiptDate = "1/2/2026",
            RenewalDate = "5/2/2026",
        }, "lawyer1");
        Assert.True(ok);

        var restored = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.None, restored!.ExecutedStatus);
        Assert.Equal(struckOffDate, restored.StruckOffDate);
        Assert.Equal("2026/55", restored.RenewalFileNumber);
        Assert.Equal("قضية تنفيذ", restored.RenewalFileType);
        Assert.Equal(new DateTime(2026, 2, 5), restored.RenewalDate);
        Assert.Equal("2026/55", restored.DisplayFileNumber);
        Assert.Contains("restore-struck-off", _audit.Actions);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ReStrikeAfterRestore_RefreshesStruckOffDate()
    {
        // شطب ثم فكّ الشطب (يُبقي تاريخ الشطب السابق للعرض بعد الإعادة) ثم شطب جديد:
        // يجب أن يحمل الشطبُ الجديد تاريخَه الخاص وأن يُسجَّل وقعتا شطب في السجل الزمني.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        var firstStruckOffDate = (await _service.GetAsync(doc.Id))!.StruckOffDate!.Value;

        await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest { RenewalFileNumber = "2026/55" }, "lawyer1");

        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        var reStruck = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.StruckOff, reStruck!.ExecutedStatus);
        Assert.NotNull(reStruck.StruckOffDate);
        Assert.True(reStruck.StruckOffDate!.Value > firstStruckOffDate.AddSeconds(-2),
            "الشطب الجديد يجب أن يحمل تاريخًا أحدث من تاريخ الشطب الأول");
        Assert.Equal(2, reStruck.Occurrences.Count(o => o.OccurrenceType == OccurrenceTypeCatalog.StruckOff));
    }

    [PostgresFact]
    public async Task RestoreStruckOff_ExecutedLike_WithMismatchedRenewalYear_Throws()
    {
        // سنة الإعادة لعائلة «منفذ عليها/عرض وايداع» مقررة كسنة اليوم الحالية فقط: أي سنة
        // مخالفة تُرفض دفاعيًا بدل تجاهلها بصمت (لا اشتقاق من تاريخ التجديد).
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id,
            new RenewalRequest { RenewalFileNumber = "2026/55", RenewalYear = TestClock.Today.Year - 1 }, "lawyer1"));
        Assert.Contains("سنة اليوم", ex.Message);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_ExecutedLike_WithoutRenewalYear_StoresCurrentYear()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var ok = await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id,
            new RenewalRequest { RenewalFileNumber = "2026/55", RenewalDate = "15/3/2026" }, "lawyer1");
        Assert.True(ok);

        var restored = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.None, restored!.ExecutedStatus);
        Assert.Equal("2026/55", restored.RenewalFileNumber);
        // سنة الإعادة تُخزَّن كرقم أساس للعام الحالي (لا حقلاً على المستند ذاته).
        Assert.Contains(_db.BaseNumbers, b => b.DocumentId == doc.Id
            && b.Year == TestClock.Today.Year && b.BaseNumber == "2026/55");
    }

    [PostgresFact]
    public async Task RestoreStruckOff_TwiceSameYear_AppendsTwoRecordsAndLatestWins()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        var year = TestClock.Today.Year;

        // شطب ثم إعادة → سجل رقم أساس أول.
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest { RenewalFileNumber = "2026/55" }, "lawyer1");

        // شطب مرة أخرى ثم إعادة ثانية بنفس السنة برقم مختلف → سجلان لنفس السنة.
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest { RenewalFileNumber = "2026/60" }, "lawyer1");

        var rows = await _db.BaseNumbers.Where(b => b.DocumentId == doc.Id && b.Year == year).OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal("2026/55", rows[0].BaseNumber);
        Assert.Equal("2026/60", rows[1].BaseNumber);

        // الرقم الفعّال المعروض هو الأحدث (2026/60).
        var after = await _service.GetAsync(doc.Id);
        Assert.Equal("2026/60", after!.DisplayFileNumber);

        // وقعتا تجديد مسجلتان.
        var occurrences = await _db.DocumentOccurrences.Where(o => o.DocumentId == doc.Id
            && o.OccurrenceType == OccurrenceTypeCatalog.Renewal).ToListAsync();
        Assert.Equal(2, occurrences.Count);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_ApplicantSide_WithRenewalDateYearMismatch_Throws()
    {
        // نظام «طالبة تنفيذ»: سنة الإعادة المصرّحة يجب أن تطابق سنة تاريخ التجديد إذا أُرسلا معًا.
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(doc.Id, "مشطوب",
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id,
            new RenewalRequest { RenewalFileNumber = "999", RenewalYear = 2024, RenewalDate = "1/8/2025" }, "lawyer1"));
        Assert.Contains("سنة الإعادة لا تطابق", ex.Message);
    }

    [PostgresFact]
    public async Task Update_EditFormReStrike_WithoutDate_RefreshesStruckOffDate()
    {
        // شطبٌ ثم فكّ شطب (تُبقي الخلفية تاريخ الشطب السابق للعرض) ثم شطبٌ جديد من نموذج
        // التعديل بلا تاريخ صريح: يجب أن يُحسب تاريخُ الآن لا إعادةُ استخدام تاريخِ الشطب
        // الأول (كانت قاعدة المسار السابق تُعيد استخدامه خلافًا لمسار أمر الحالة).
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        var firstStruckOffDate = (await _service.GetAsync(doc.Id))!.StruckOffDate!.Value;
        await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest { RenewalFileNumber = "2026/55" }, "lawyer1");

        var req = ExecutedSample();
        req.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        req.StruckOffDate = "";
        var updated = await _update.UpdateAsync(doc.Id, req, "lawyer1", 1);

        Assert.Equal(ExecutedStatusCatalog.StruckOff, updated!.ExecutedStatus);
        Assert.NotNull(updated.StruckOffDate);
        Assert.True(updated.StruckOffDate!.Value > firstStruckOffDate.AddSeconds(-2),
            "الشطب الجديد من نموذج التعديل يجب أن يحمل تاريخًا أحدث لا تاريخ الشطب الأول");
    }

    [PostgresFact]
    public async Task RestoreStruckOff_WithoutRenewalFileNumber_Throws()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest(), "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_OnApplicantSideFile_Throws()
    {
        var doc = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_WithInvalidStatus_Throws()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, "حالة-غير-صالحة", "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_PersistsExecutedFields()
    {
        // حفظ حقول الحالة عند الانتقال إلى «منفذ»: المبلغ وكيفية التنفيذ والوصف تُحفظ
        // ولا تُمسّ المحفوظة سابقًا في سواها.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 2000m,
                ExecutedDescription = "منفذ جزئيا",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.Executed, updated!.ExecutedStatus);
        Assert.Equal(2000m, updated.ExecutedPaidAmount);
        Assert.Equal("منفذ جزئيا", updated.ExecutedDescription);
        Assert.Contains("executed-status", _audit.Actions);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_PersistsThreePaidAmountsWithCurrencies()
    {
        // المبلغ المدفوع حتى ثلاثة بعملاتها (منهج «كل مبلغ له عملة»): تُحفظ كل خانة بعملتها.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 2000m,
                ExecutedPaidCurrency = "دولار أمريكي",
                ExecutedPaidAmount2 = 300m,
                ExecutedPaidCurrency2 = "يورو",
                ExecutedPaidAmount3 = 60m,
                ExecutedPaidCurrency3 = "ليرة سورية",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(2000m, updated!.ExecutedPaidAmount);
        Assert.Equal("دولار أمريكي", updated.ExecutedPaidCurrency);
        Assert.Equal(300m, updated.ExecutedPaidAmount2);
        Assert.Equal("يورو", updated.ExecutedPaidCurrency2);
        Assert.Equal(60m, updated.ExecutedPaidAmount3);
        Assert.Equal("ليرة سورية", updated.ExecutedPaidCurrency3);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_KeepsPriorPaidSlotsWhenNotProvided()
    {
        // الإعادة إلى «منفذ» بحقول فارغة تُبقي ما سبق تسجيله: عند تحديث خانة أولى فقط
        // لا تُمسّ الثانية والثالثة المحفوظتان سابقًا.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000m,
                ExecutedPaidCurrency = "دولار أمريكي",
                ExecutedPaidAmount2 = 200m,
                ExecutedPaidCurrency2 = "يورو",
            }, "lawyer1");

        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1500m,
            }, "lawyer1");

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(1500m, updated!.ExecutedPaidAmount);
        Assert.Equal("دولار أمريكي", updated.ExecutedPaidCurrency);
        Assert.Equal(200m, updated.ExecutedPaidAmount2);
        Assert.Equal("يورو", updated.ExecutedPaidCurrency2);
        Assert.Null(updated.ExecutedPaidAmount3);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_KeepsPriorFieldsWhenNotProvided()
    {
        // الإعادة إلى «منفذ» بوصف وتاريخ تنفيذ فارغين تُبقي ما سبق تسجيله (مبدأ عدم المساس).
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000m,
                ExecutedDescription = "منفذ جزئيا",
                ExecutedExecutionDate = "1/6/2026",
            }, "lawyer1");

        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1200m,
            }, "lawyer1");

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(1200m, updated!.ExecutedPaidAmount);
        Assert.Equal("منفذ جزئيا", updated.ExecutedDescription);
        Assert.Equal(new DateTime(2026, 6, 1), updated.ExecutedExecutionDate);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToExecuted_OnDeposit_PersistsDepositFields()
    {
        // «عرض وايداع» عند الانتقال إلى «منفذ»: يُحفظ المبلغ المودع وتاريخ الإيداع وتُضبط
        // علامة «سبق تنفيذه»، ويبقى الوصف فارغًا (الصفة لا تحمله).
        var doc = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1250m,
                ExecutedDepositDate = "10/6/2024",
                ExecutedDescription = "لا يُحفظ في العرض",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.Executed, updated!.ExecutedStatus);
        Assert.Equal(1250m, updated.ExecutedPaidAmount);
        Assert.Equal(new DateTime(2024, 6, 10), updated.ExecutedDepositDate);
        Assert.Null(updated.ExecutedDescription);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ToStruckOff_UsesSubmittedDate()
    {
        // عند الدخول إلى «مشطوب» يُحدَّث تاريخ الشطب بتاريخه المُرسَل إن وُجد وإلا للآن.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.StruckOff,
                StruckOffDate = "10/6/2026",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.StruckOff, updated!.ExecutedStatus);
        Assert.Equal(new DateTime(2026, 6, 10), updated.StruckOffDate);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_FromStruckOffToCirculating_AppliesRenewal()
    {
        // العودة من «مشطوب» إلى متداول تستلزم تجديد الملف برقم ملف جديد لسنة الإعادة.
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.None,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.None,
                RenewalFileNumber = "2026/55",
                RenewalFileType = "قضية تنفيذ",
                RenewalFileReceiptNumber = "45",
                RenewalFileReceiptDate = "1/2/2026",
                RenewalDate = "5/2/2026",
            }, "lawyer1");
        Assert.True(ok);

        var restored = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.None, restored!.ExecutedStatus);
        Assert.Equal("2026/55", restored.RenewalFileNumber);
        Assert.Equal("قضية تنفيذ", restored.RenewalFileType);
        Assert.Equal(new DateTime(2026, 2, 5), restored.RenewalDate);
        Assert.Equal("2026/55", restored.DisplayFileNumber);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_FromStruckOffToCirculating_WithoutRenewalNumber_Throws()
    {
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.None,
                new ExecutedStatusRequest { Status = ExecutedStatusCatalog.None }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_ExecutedSide_FromExecuted_IsTerminal()
    {
        // حالة «منفذ» في صفة «الجهة العامة منفذ عليها» نهائية: لا تُغيَّر إلى متداول ولا إلى مشطوب
        // (ويبقى الدخول مجددًا إلى «منفذ» ذاتها مسموحًا لتحديث حقول الحالة).
        var doc = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1000m,
            }, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1"));
        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.None, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_Deposit_FromExecutedToStruckOff_Throws()
    {
        // «عرض وايداع» المنفذ لا يُشطب؛ يمكن إرجاعه إلى متداول بكتاب الجهة العامة بالسير بالملف.
        var doc = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1250m,
            }, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_FromStruckOffToExecuted_Throws()
    {
        // «مشطوب → منفذ» مباشرة عبر النافذة ممنوع في العائلتين: يجب المرور بالتجديد
        // إلى «متداول» أولًا (المبدأ 5) — وإلا حُفظت «منفذ» بلا تجديد وبلا رقم أساس وبلا وقعة.
        var executed = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(executed.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(executed.Id, ExecutedStatusCatalog.Executed,
                new ExecutedStatusRequest { Status = ExecutedStatusCatalog.Executed }, "lawyer1"));

        var deposit = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(deposit.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(deposit.Id, ExecutedStatusCatalog.Executed,
                new ExecutedStatusRequest { Status = ExecutedStatusCatalog.Executed }, "lawyer1"));
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_Deposit_FromExecutedToCirculating_RequiresSayerAndKeepsAmount()
    {
        // الإرجاع من «منفذ» إلى «متداول» في «عرض وايداع»: كتاب الجهة العامة بالسير بالملف
        // إلزامي (رقم وتاريخ الكتاب وورودهما)، ويُحفظ مع بقاء المبالغ المودعة.
        var doc = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.Executed,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.Executed,
                ExecutedPaidAmount = 1250m,
                ExecutedDepositDate = "10/6/2024",
            }, "lawyer1");

        // دون كتاب السير: يرفض الإرجاع.
        await Assert.ThrowsAsync<ArgumentException>(
            () => _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.None,
                new ExecutedStatusRequest { Status = ExecutedStatusCatalog.None }, "lawyer1"));

        // مع كتاب السير: يُرجع مع بقاء المبلغ المودع وتاريخ الإيداع.
        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.None,
            new ExecutedStatusRequest
            {
                Status = ExecutedStatusCatalog.None,
                SayerNumber = "45/2024",
                SayerDate = "1/2/2026",
                SayerRegNumber = "88",
                SayerRegDate = "2/2/2026",
            }, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.None, updated!.ExecutedStatus);
        Assert.Equal(1250m, updated.ExecutedPaidAmount);
        Assert.Equal(new DateTime(2024, 6, 10), updated.ExecutedDepositDate);
        Assert.Equal("45/2024", updated.SayerNumber);
        Assert.Contains("executed-status", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_PersistsThreePaidAmountsWithCurrencies()
    {
        var req = ExecutedSample();
        req.ExecutedStatus = ExecutedStatusCatalog.Executed;
        req.ExecutedPaidAmount = 2000m;
        req.ExecutedPaidCurrency = "دولار أمريكي";
        req.ExecutedPaidAmount2 = 300m;
        req.ExecutedPaidCurrency2 = "يورو";
        req.ExecutedPaidAmount3 = 60m;
        req.ExecutedPaidCurrency3 = "ليرة سورية";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);
        var loaded = await _service.GetAsync(doc.Id);

        Assert.Equal(2000m, loaded!.ExecutedPaidAmount);
        Assert.Equal("دولار أمريكي", loaded.ExecutedPaidCurrency);
        Assert.Equal(300m, loaded.ExecutedPaidAmount2);
        Assert.Equal("يورو", loaded.ExecutedPaidCurrency2);
        Assert.Equal(60m, loaded.ExecutedPaidAmount3);
        Assert.Equal("ليرة سورية", loaded.ExecutedPaidCurrency3);
    }

    [PostgresFact]
    public async Task SearchStruckOff_ReturnsOnlyStruckOffExecutedFiles()
    {
        var struck = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(struck.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1); // منفذ عليه متداول
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);          // طالبة تنفيذ

        var result = await _search.SearchStruckOffAsync(null, 1, 20);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal(struck.Id, result.Items.Single().Id);
    }

    [PostgresFact]
    public async Task Create_DepositSide_SetsSideLabelAndDepositStatusFields()
    {
        var req = DepositSample();
        req.ExecutedStatus = ExecutedStatusCatalog.Executed;
        req.ExecutedPaidAmount = 1250m;
        req.ExecutedDepositDate = "10/6/2024";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(GeneralEntitySideCatalog.Deposit, doc.GeneralEntitySide);
        Assert.Equal("عرض وايداع", doc.GeneralEntitySideLabel);
        Assert.False(doc.IsDraft);
        Assert.Equal(ExecutedStatusCatalog.Executed, doc.ExecutedStatus);
        Assert.Equal(1250m, doc.ExecutedPaidAmount);
        Assert.Equal(new DateTime(2024, 6, 10), doc.ExecutedDepositDate);
        // صفة العرض لا تحمل وصفًا إضافيًا: يسجل الفارغ مهما أُرسل.
        Assert.Null(doc.ExecutedDescription);
        Assert.Equal(new DateTime(2024, 1, 5), doc.FileReceiptDate);
    }

    [PostgresFact]
    public async Task Create_DepositSide_RejectsInvalidExecutedDepositDate()
    {
        var req = DepositSample();
        req.ExecutedStatus = ExecutedStatusCatalog.Executed;
        req.ExecutedDepositDate = "ليست تاريخًا";

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("تاريخ ايداعه حساب الجهة العامة", ex.Message);
    }

    [PostgresFact]
    public async Task Create_DepositSide_RejectsBankingContract()
    {
        var req = DepositSample();
        req.ContractTypeSelector = "مصرفي";

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_DepositSide_RejectsBorrowerOrGuarantors()
    {
        var req = DepositSample();
        req.BorrowerName = "مقترض لا يليق";

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_DepositSide_RejectsBorrowerHeirs()
    {
        var req = DepositSample();
        req.BorrowerHeirs = new()
        {
            new HeirDto(null, "وريث", "لأب", "متوفى", "أصالة", "عنوان", "عنوان الوريث"),
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
    }

    [PostgresFact]
    public async Task Create_DepositSide_RequiresFileNumber()
    {
        var req = DepositSample();
        req.FileNumber = "";
        req.FileYear = "";

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _create.CreateAsync(req, 1, "lawyer1", 1));
        Assert.Contains("عرض وايداع", ex.Message);
    }

    [PostgresFact]
    public async Task Create_DepositSide_DoesNotRequireRegistrationDate()
    {
        var req = DepositSample();
        req.FileNumber = "999";
        req.FileYear = "2025";
        req.FileRegistrationDate = "";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(GeneralEntitySideCatalog.Deposit, doc.GeneralEntitySide);
        Assert.False(doc.IsDraft);
    }

    [PostgresFact]
    public async Task Create_DepositSide_WhenStruckOff_AppliesSubmittedStruckOffDate()
    {
        var req = DepositSample();
        req.ExecutedStatus = ExecutedStatusCatalog.StruckOff;
        req.StruckOffDate = "10/6/2024";

        var doc = await _create.CreateAsync(req, 1, "lawyer1", 1);

        Assert.Equal(ExecutedStatusCatalog.StruckOff, doc.ExecutedStatus);
        Assert.Equal(new DateTime(2024, 6, 10), doc.StruckOffDate);
    }

    [PostgresFact]
    public async Task UpdateExecutedStatus_OnDepositSideFile_Works()
    {
        var doc = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);

        var ok = await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        Assert.True(ok);

        var updated = await _service.GetAsync(doc.Id);
        Assert.Equal(ExecutedStatusCatalog.StruckOff, updated!.ExecutedStatus);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_OnDepositSideFile_Works()
    {
        var doc = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(doc.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var ok = await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(doc.Id, new RenewalRequest
        {
            RenewalFileNumber = "2026/77",
        }, "lawyer1");
        Assert.True(ok);

        Assert.Equal(ExecutedStatusCatalog.None, (await _service.GetAsync(doc.Id))!.ExecutedStatus);
    }

    [PostgresFact]
    public async Task SearchStruckOff_IncludesStruckOffDepositFiles()
    {
        var struck = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(struck.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1); // عرض وايداع متداول

        var result = await _search.SearchStruckOffAsync(null, 1, 20);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal(struck.Id, result.Items.Single().Id);
    }

    [PostgresFact]
    public async Task SearchAsync_ExcludesStruckOffDepositFiles()
    {
        var struck = await _create.CreateAsync(DepositSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(struck.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);

        Assert.DoesNotContain(result.Items, d => d.Id == struck.Id);
    }

    [PostgresFact]
    public async Task SearchAsync_ExcludesStruckOffFiles()
    {
        var struck = await _create.CreateAsync(ExecutedSample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateExecutedStatus.UpdateExecutedStatusAsync(struck.Id, ExecutedStatusCatalog.StruckOff, "lawyer1");
        await _create.CreateAsync(Sample(), 1, "lawyer1", 1);

        var result = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);

        Assert.DoesNotContain(result.Items, d => d.Id == struck.Id);
    }

    [PostgresFact]
    public async Task SearchReferredToStartPage_ShowsAllReferredIncludingPartialFromForcible()
    {
        // «جميع المحالة» في صفحة «محال الى البداية»: من المتداول ومن «منفذ جبريا» المنفذ
        // جزئيًا الذي يُحال بجزئيته (ExecStatus=ReferredToStart ويُبقي ExecSubStatus خاصته).
        var fromCirculating = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(fromCirculating.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var fromPartial = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var partialCreated = await _service.GetAsync(fromPartial.Id);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(fromPartial.Id, "منفذ جبريا",
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = ExecutionStatusCatalog.SubPartiallyExecuted,
                ["collectedAmount"] = "750",
                ["soldAssetIds"] = partialCreated!.Assets[0].Id.ToString(),
                ["forcedExecutionDate"] = "1/1/2024",
            }, "lawyer1");
        await _statusCommands.UpdateStatus.UpdateStatusAsync(fromPartial.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var page = await _search.SearchReferredToStartAsync(null, page: 1, perPage: 20);
        Assert.Equal(2, page.TotalCount);
        var rows = page.Items.ToDictionary(d => d.Id);
        Assert.Contains(fromCirculating.Id, rows.Keys);
        Assert.Contains(fromPartial.Id, rows.Keys);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, rows[fromPartial.Id].ExecStatus);
        Assert.Equal(ExecutionStatusCatalog.SubPartiallyExecuted, rows[fromPartial.Id].ExecSubStatus);
    }

    [PostgresFact]
    public async Task SearchAsync_HidesReferredToStart_UnlessTextQuery()
    {
        var referred = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(referred.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var plain = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        Assert.DoesNotContain(plain.Items, d => d.Id == referred.Id);

        var searched = await _search.SearchAsync("أحمد", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Contains(searched.Items, d => d.Id == referred.Id);
    }

    [PostgresFact]
    public async Task SearchAsync_WithQuery_ShowsApplicantSideStruckOff()
    {
        var struck = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(struck.Id, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/2/2024" }, "lawyer1");

        var searched = await _search.SearchAsync("أحمد", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Contains(searched.Items, d => d.Id == struck.Id);

        var plain = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        Assert.DoesNotContain(plain.Items, d => d.Id == struck.Id);
    }

    [PostgresFact]
    public async Task H3_PartialForcibly_AppearsUnderLawyerCirculatingFilter_NotUnderExecuted()
    {
        // قرار المالك: «منفذ جبريا + منفذ جزئيا» متداول دائمًا — في فلتر «متداول»
        // لقائمة المحامين أيضًا (كالبوابة)، لا في فلتر «منفذ».
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FindAsync(created.Id);
        doc!.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        doc.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        await _db.SaveChangesAsync();

        var circulating = await _search.SearchAsync(null, ExecutionStatusCatalog.StateCirculating,
            null, null, null, null, null, null, null, 1, 20);
        Assert.Contains(circulating.Items, d => d.Id == created.Id);

        var executed = await _search.SearchAsync(null, ExecutionStatusCatalog.ExecutedFilter,
            null, null, null, null, null, null, null, 1, 20);
        Assert.DoesNotContain(executed.Items, d => d.Id == created.Id);
    }

    [PostgresFact]
    public async Task H4_LegacyForciblyNullSubstatus_SingleHomedInExecutedPage()
    {
        // صف قديم: جبريا بلا جزئية (ExecSubStatus = NULL) = منفذ كامل بدلالة IsExecuted —
        // يُستبعد من القائمة العامة ويظهر في صفحة المنفذة فقط (لا ازدواج ولا اختفاء).
        // (تثبيت عقد: الصيغة الصريحة الآمنة لـ NULL — لا اعتماد على منطق SQL الثلاثي.)
        var created = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var doc = await _db.Documents.FindAsync(created.Id);
        doc!.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        doc.ExecSubStatus = null;
        await _db.SaveChangesAsync();

        var executed = await _search.SearchExecutedAsync(null, page: 1, perPage: 20);
        Assert.Contains(executed.Items, d => d.Id == created.Id);

        var general = await _search.SearchAsync(null, null, null, null, null, null, null, null, null, 1, 20);
        Assert.DoesNotContain(general.Items, d => d.Id == created.Id);
    }

    [PostgresFact]
    public async Task SearchReferredToStart_ByGuarantorFamilyName_FindsReferred()
    {
        // كفيل العينة «سمير حسن علي»: SearchText يضم الاسم الأول فقط، فيثبت هذا الاختبار
        // تكافؤ تغطية اسم عائلة الكفيل بين صفحة المحالين والقائمة الرئيسية.
        var referred = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(referred.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var page = await _search.SearchReferredToStartAsync("علي", page: 1, perPage: 20);
        Assert.Contains(page.Items, d => d.Id == referred.Id);

        var main = await _search.SearchAsync("علي", null, null, null, null, null, null, null, null, 1, 20);
        Assert.Contains(main.Items, d => d.Id == referred.Id);
    }

    [PostgresFact]
    public async Task SearchReferredToStart_ByHeirNamePair_FindsReferred()
    {
        // «غريب المقترض» (اسم + عائلة بلا أب) لا يطابق SearchText حرفيًا («غريب عن المقترض»)،
        // فيثبت تغطية فلتر الورثة المباشر في صفحة المحالين كما في القائمة الرئيسية.
        var req = Sample();
        req.BorrowerHeirs.Add(new HeirDto(null, "غريب", "عن", "المقترض", null, null, null));
        var referred = await _create.CreateAsync(req, 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(referred.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var page = await _search.SearchReferredToStartAsync("غريب المقترض", page: 1, perPage: 20);
        Assert.Contains(page.Items, d => d.Id == referred.Id);
    }

    [PostgresFact]
    public async Task SearchReferredToStart_ByAppealSnapshotName_FindsReferred()
    {
        // لقطة الاستئناف ليست جزءًا من SearchText، فيثبت هذا الاختبار تغطيتها المباشرة
        // في صفحة المحالين كما في القائمة الرئيسية.
        var referred = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(referred.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");
        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = referred.Id,
            CreatedById = 1,
            Status = AppealStatusCatalog.Pending,
            Direction = AppealDirectionCatalog.Appellants,
            AppellantsJson = "[{\"name\":\"مستأنف فريد\"}]",
            AppelleesJson = "[]",
        });
        _db.SaveChanges();

        var page = await _search.SearchReferredToStartAsync("فريد", page: 1, perPage: 20);
        Assert.Contains(page.Items, d => d.Id == referred.Id);
    }

    [PostgresFact]
    public async Task SearchReferredToStart_NullReferralDate_SortsLast()
    {
        // تاريخ الإحالة اختياري: الغائب يُرتَّب آخرًا حتميًا في كل المزودات (بلا اعتماد
        // على سلوك NULL الافتراضي المختلف بين SQLite وPostgreSQL).
        var dated = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(dated.Id, ExecutionStatusCatalog.ReferredToStart, ReferredToStartFields(), "lawyer1");

        var undated = await _create.CreateAsync(Sample(), 1, "lawyer1", 1);
        var fields = ReferredToStartFields();
        fields["startReferralNumber"] = null;
        fields["startReferralDate"] = null;
        await _statusCommands.UpdateStatus.UpdateStatusAsync(undated.Id, ExecutionStatusCatalog.ReferredToStart, fields, "lawyer1");

        var page = await _search.SearchReferredToStartAsync(null, page: 1, perPage: 20);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(dated.Id, page.Items[0].Id);
        Assert.Equal(undated.Id, page.Items[1].Id);
        Assert.Null(page.Items[1].StartReferralDate);
    }
}

public class AuthServiceTests : PostgresDbTest
{
    private readonly FakeAuditLogger _audit = new();

    public AuthServiceTests()
    {
        // الفرع لازم للمحامي (قيد القاعدة CK_Users_BranchRequiredForBranchRoles) —
        // كل تأكيدات هذا الصنف حيادية الفرع (قفل/تدقيق/اختيار فرع).
        var damascus = _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" }).Entity;
        _db.SaveChanges();
        _db.Users.Add(new User
        {
            Username = "lawyer1",
            FullName = "محامي",
            Role = UserRole.Lawyer,
            BranchId = damascus.Id,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        _db.SaveChanges();
    }


    private ICommandHandler<LoginCommand, LoginResult> CreateService(int maxFailedAttempts = 5, int lockoutMinutes = 15) => new LoginCommandHandler(
        new UserRepository(_db),
        new UnitOfWork(_db),
        new PasswordHasher(),
        new FakeTokenService(),
        new TransactionRunner(_db),
        _audit,
        Microsoft.Extensions.Options.Options.Create(new LockoutOptions
        {
            MaxFailedAttempts = maxFailedAttempts,
            LockoutMinutes = lockoutMinutes,
        }),
        Array.Empty<IPipelineBehavior<LoginCommand, LoginResult>>());

    private ICommandHandler<ChangePasswordCommand, bool> CreateChangePassword() => new ChangePasswordCommandHandler(
        new UserRepository(_db),
        new PasswordHasher(),
        new UnitOfWork(_db),
        new TransactionRunner(_db),
        _audit,
        Array.Empty<IPipelineBehavior<ChangePasswordCommand, bool>>());

    [PostgresFact]
    public async Task Login_WithValidCredentials_ReturnsUser()
    {
        var result = await CreateService().LoginAsync(new LoginRequest("lawyer1", "123456"));
        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.NotNull(result.Response);
        Assert.Equal("lawyer1", result.Response!.User.Username);
        Assert.Contains("login", _audit.Actions);
    }

    [PostgresFact]
    public async Task Login_WithWrongPassword_ReturnsInvalidCredentials()
    {
        var result = await CreateService().LoginAsync(new LoginRequest("lawyer1", "bad"));
        Assert.Equal(LoginStatus.InvalidCredentials, result.Status);
        Assert.Null(result.Response);
        Assert.Contains("login_failed", _audit.Actions);
    }

    // ملاحظة طبقية: حالة «بلا فرع» لرئيس/محامٍ أصبحت غير قابلة للتجسيد عبر EF
    // (قيد القاعدة يرفض الإدراج)، فانتقلت تغطيتها إلى `AuthServiceBranchGateTests`
    // بمستودع مزيف — للرئيس والمحامي معًا، مع إثبات عدم عدّ الإخفاق.

    [PostgresFact]
    public async Task Login_AfterMaxFailedAttempts_LocksAccount()
    {
        var service = CreateService(maxFailedAttempts: 3);

        for (var i = 0; i < 3; i++)
        {
            var failed = await service.LoginAsync(new LoginRequest("lawyer1", "bad"));
            Assert.Equal(LoginStatus.InvalidCredentials, failed.Status);
        }

        Assert.Contains("login_locked", _audit.Actions);

        var locked = await service.LoginAsync(new LoginRequest("lawyer1", "123456"));
        Assert.Equal(LoginStatus.LockedOut, locked.Status);

        var user = _db.Users.First();
        Assert.NotNull(user.LockoutEndUtc);
        Assert.True(user.LockoutEndUtc > DateTime.UtcNow);
        // (S6) لا تصفير عند القفل: الاحتفاظ بالعداد يبني التراجع الأسّي عند تكرار القفل.
        Assert.Equal(3, user.FailedLoginCount);
    }

    [PostgresFact]
    public async Task Login_WhileLockedOut_CorrectPasswordStillReturnsLockedOut()
    {
        var user = _db.Users.First();
        user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(10);
        user.FailedLoginCount = 2;
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("lawyer1", "123456"));

        Assert.Equal(LoginStatus.LockedOut, result.Status);
        Assert.Null(result.Response);
        Assert.Equal(2, _db.Users.First().FailedLoginCount);
    }

    [PostgresFact]
    public async Task Login_AfterLockoutExpires_CorrectPasswordSucceeds()
    {
        var user = _db.Users.First();
        user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(-1);
        user.FailedLoginCount = 3;
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("lawyer1", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.NotNull(result.Response);
        Assert.Equal(0, _db.Users.First().FailedLoginCount);
        Assert.Null(_db.Users.First().LockoutEndUtc);
        // FR-007: تحرير القفل المنتهي حدث مدقق (لا صامت).
        Assert.Contains("lockout_released", _audit.Actions);
    }

    [PostgresFact]
    public async Task Login_AfterLockoutExpires_WrongPassword_RelocksWithBackoff()
    {
        var user = _db.Users.First();
        user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(-1);
        user.FailedLoginCount = 3;
        _db.SaveChanges();

        var service = CreateService(maxFailedAttempts: 3);

        var result = await service.LoginAsync(new LoginRequest("lawyer1", "bad"));

        // (S6) العداد محتفَظ به بعد انتهاء القفل، فالمحاولة الخاطئة التالية تعيد القفل
        // فورًا بمدة مضاعفة بدل بدء عدّاد جديد.
        Assert.Equal(LoginStatus.InvalidCredentials, result.Status);
        Assert.Equal(4, _db.Users.First().FailedLoginCount);
        Assert.NotNull(_db.Users.First().LockoutEndUtc);
    }

    [PostgresFact]
    public async Task Login_Success_ResetsFailedCount()
    {
        var service = CreateService();
        for (var i = 0; i < 2; i++)
            await service.LoginAsync(new LoginRequest("lawyer1", "bad"));

        Assert.Equal(2, _db.Users.First().FailedLoginCount);

        var result = await service.LoginAsync(new LoginRequest("lawyer1", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.Equal(0, _db.Users.First().FailedLoginCount);
        Assert.Null(_db.Users.First().LockoutEndUtc);
    }

    [PostgresFact]
    public async Task ChangePassword_WithCorrectOldPassword_Succeeds()
    {
        var service = CreateService();
        var user = _db.Users.First();
        var ok = await CreateChangePassword().ChangePasswordAsync(user.Id, "123456", "TestPass1234");
        Assert.True(ok);

        var login = await service.LoginAsync(new LoginRequest("lawyer1", "TestPass1234"));
        Assert.Equal(LoginStatus.Success, login.Status);
        Assert.NotNull(login.Response);
    }

    [PostgresFact]
    public async Task ChangePassword_BumpsTokenVersion()
    {
        var service = CreateService();
        var user = _db.Users.First();
        var initial = user.TokenVersion;

        var ok = await CreateChangePassword().ChangePasswordAsync(user.Id, "123456", "TestPass1234");

        Assert.True(ok);
        Assert.Equal(initial + 1, _db.Users.First().TokenVersion);
    }

    [PostgresFact]
    public async Task ChangePassword_WithShortPassword_Throws()
    {
        var service = CreateService();
        var user = _db.Users.First();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateChangePassword().ChangePasswordAsync(user.Id, "123456", "123"));
    }

    [PostgresFact]
    public async Task Login_DuplicateNameAcrossBranches_ReturnsBranchSelection()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        var b2 = _db.Branches.Add(new Branch { Name = "فرع ب", Code = "B2" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("فارس أحمد يوسف");
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b2.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("فارس أحمد يوسف", "123456"));

        Assert.Equal(LoginStatus.BranchSelectionRequired, result.Status);
        Assert.Null(result.Response);
        Assert.NotNull(result.Branches);
        Assert.Equal(2, result.Branches!.Count);
        Assert.Contains(result.Branches, c => c.BranchId == b1.Id && c.BranchName == "فرع أ");
        Assert.Contains(result.Branches, c => c.BranchId == b2.Id && c.BranchName == "فرع ب");
        Assert.DoesNotContain("login_failed", _audit.Actions);
    }

    [PostgresFact]
    public async Task Login_DuplicateName_WithBranchId_LogsIntoThatBranch()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        var b2 = _db.Branches.Add(new Branch { Name = "فرع ب", Code = "B2" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("رامي سامر فادي");
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b2.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("رامي سامر فادي", "123456", b2.Id));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.Equal(b2.Id, result.Response!.User.BranchId);
    }

    [PostgresFact]
    public async Task Login_DuplicateName_ZeroBranchId_SelectsNoBranchAccount()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("مازن خالد رشيد");
        var noBranch = new User { Username = name, FullName = name, Role = UserRole.Manager, BranchId = null, PasswordHash = new PasswordHasher().Hash("123456") };
        _db.Users.Add(noBranch);
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("مازن خالد رشيد", "123456", 0));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.Equal(noBranch.Id, result.Response!.User.Id);
    }

    [PostgresFact]
    public async Task Login_DuplicateName_UnknownBranchId_ReturnsInvalidCredentials()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("غسان وائل هاني");
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        // المرشح الثاني غير المطابق كان محاميًا بلا فرع — حالة محرّمة بالقيد،
        // فاستُبدل بدور بلا فرع بالتصميم (مندوب) مع بقاء نية الاختبار: فرع مجهول لا يطابق أحدًا.
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.EntityManager, BranchId = null, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("غسان وائل هاني", "123456", 999));

        Assert.Equal(LoginStatus.InvalidCredentials, result.Status);
        Assert.Null(result.Response);
        Assert.Contains("login_failed", _audit.Actions);
    }

    [PostgresFact]
    public async Task Login_DuplicateName_WrongPassword_ReturnsGenericFailureWithoutBranches()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        var b2 = _db.Branches.Add(new Branch { Name = "فرع ب", Code = "B2" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("ياسر محمد سامر");
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b2.Id, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        // M-8: كلمة المرور الخاطئة ترفض قبل كشف قائمة الفروع (كانت تعيد الاختيار
        // فتسمح بتعداد الأسماء). والعدّ يُحتسب على المرشحين رغم عدم كشفهم.
        var failed = await CreateService().LoginAsync(new LoginRequest("ياسر محمد سامر", "wrong-password"));
        Assert.Equal(LoginStatus.InvalidCredentials, failed.Status);
        Assert.Null(failed.Branches);
        Assert.Contains("login_failed", _audit.Actions);

        var afterWrong = _db.Users.Where(u => u.Username == name).ToList();
        Assert.All(afterWrong, user => Assert.Equal(1, user.FailedLoginCount));

        // وكلمة المرور الصحيحة (المشتركة) تعيد الاختيار كالمعتاد.
        var selection = await CreateService().LoginAsync(new LoginRequest("ياسر محمد سامر", "123456"));
        Assert.Equal(LoginStatus.BranchSelectionRequired, selection.Status);
        Assert.Equal(2, selection.Branches!.Count);
    }

    [PostgresFact]
    public async Task Login_DuplicateNameWithInactiveAccount_SkipsBranchSelection()
    {
        var b1 = _db.Branches.Add(new Branch { Name = "فرع أ", Code = "B1" }).Entity;
        var b2 = _db.Branches.Add(new Branch { Name = "فرع ب", Code = "B2" }).Entity;
        _db.SaveChanges();
        var name = ArabicNameNormalizer.Normalize("نائل عمر عادل");
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b1.Id, IsActive = true, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.Users.Add(new User { Username = name, FullName = name, Role = UserRole.Lawyer, BranchId = b2.Id, IsActive = false, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();

        var result = await CreateService().LoginAsync(new LoginRequest("نائل عمر عادل", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.Equal(b1.Id, result.Response!.User.BranchId);
    }
}

public class ConsiderDelegationExecutedTests : PostgresDbTest
{
    private static int s_considerSeq;
    private readonly IQueryHandler<GetDocumentQuery, DocumentResponse?> _service;
    private readonly ICommandHandler<CreateDocumentCommand, DocumentResponse> _create;
    private readonly ICommandHandler<UpdateDocumentCommand, DocumentResponse?> _update;
    private readonly ICommandHandler<DeleteDocumentCommand, bool> _delete;
    private readonly ICommandHandler<TransferDocumentCommand, DocumentResponse> _transfer;
    private readonly ICommandHandler<TransferAllDocumentsCommand, int> _transferAll;
    private readonly ICommandHandler<SaveDocumentBaseNumbersCommand, bool> _saveBaseNumbers;
    private readonly DocumentStatusHandlers _statusCommands;
    private readonly IHeadAlertService _alerts;
    private readonly ITransactionRunner _tx;
    private readonly FakeAuditLogger _audit = new();

    public ConsiderDelegationExecutedTests()
    {
        _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" });
        _db.Users.Add(new User { Username = "lawyer1", FullName = "محامي", Role = UserRole.Lawyer, BranchId = 1, PasswordHash = new PasswordHasher().Hash("123456") });
        _db.SaveChanges();
        _tx = new TransactionRunner(_db);
        _alerts = new HeadAlertService(
            new HeadAlertRepository(_db),
            new DocumentRepository(_db),
            new UserRepository(_db),
            new UnitOfWork(_db),
            _tx,
            _audit);
        var considerBundle = DocumentServiceFactory.Create(_db, _audit, alertService: _alerts, tx: _tx);
        _service = considerBundle.Reads.GetDocument;
        _create = considerBundle.CreateDocument;
        _update = considerBundle.UpdateDocument;
        _delete = considerBundle.DeleteDocument;
        _transfer = considerBundle.TransferDocument;
        _transferAll = considerBundle.TransferAllDocuments;
        _saveBaseNumbers = considerBundle.SaveBaseNumbers;
        _statusCommands = considerBundle.StatusCommands;
    }


    private Task FlushAlertsAsync() => HeadAlertOutboxFlush.AllAsync(_db, _alerts, _tx);

    private async Task<Document> CreateSourceAsync(string? fileNumber = null)
    {
        var req = new DocumentUpsertRequest
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountNumeric = 1000,
            Currency = "ليرة سورية",
            ContractNumber = "1/2025",
            Court = "دمشق",
            Applicant = "المدعي",
            // رقم فريد لكل استدعاء (RF-009) — لا يُؤكَّد حرفيًا في هذه الفئة.
            FileNumber = fileNumber ?? $"900{System.Threading.Interlocked.Increment(ref s_considerSeq):D4}",
            FileYear = "2025",
            FileRegistrationDate = "2/1/2025",
            Assets = new()
            {
                new AssetDto(null, AssetKindCatalog.RealEstate, new List<string> { "المدعى عليه" }, "تمام العقار",
                    "بيت", "12345", "المزة", "الصالحية",
                    null, null, null, null,
                    null, null, null, null, null,
                    null,
                    null, null, null,
                    null, null),
            },
        };
        var dto = await _create.CreateAsync(req, userId: 1, actorName: "lawyer1", branchId: 1);
        return await _db.Documents.SingleAsync(d => d.Id == dto.Id);
    }

    private async Task<Document> SourceInPartialForciblyAsync(string? fileNumber = null)
    {
        var doc = await CreateSourceAsync(fileNumber);
        doc.ExecStatus = ExecutionStatusCatalog.ExecutedForcibly;
        doc.ExecSubStatus = ExecutionStatusCatalog.SubPartiallyExecuted;
        _db.Documents.Update(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    private async Task AddExecutedDelegationAsync(int sourceId)
    {
        _db.DocumentDelegations.Add(new DocumentDelegation
        {
            SourceDocumentId = sourceId,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.Executed,
            Assets = new List<DelegationAsset>
            {
                new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "بيت", SalePrice = 500 },
            },
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task ConsiderExecuted_WithExecutedDelegation_MarksFullyAndPersistsTransferFields()
    {
        var source = await SourceInPartialForciblyAsync();
        await AddExecutedDelegationAsync(source.Id);

        var ok = await _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id, new Dictionary<string, string?>
        {
            ["forcedTransferDate"] = "١٥/٨/٢٠٢٦",
            ["forcedTransferNoticeNumber"] = "77/2026",
        }, "lawyer1");

        Assert.True(ok);
        var loaded = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.SubFullyExecuted, loaded.ExecSubStatus);
        Assert.Equal(new DateTime(2026, 8, 15), loaded.ForcibleTransferDate);
        Assert.Equal("77/2026", loaded.ForcibleTransferNoticeNumber);

        // وقعة «منفذ جبريا» كاملة بحقولها تُسجَّل في «وقوعات الملف».
        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == source.Id);
        Assert.Equal(OccurrenceTypeCatalog.Forcible, occ.OccurrenceType);
        Assert.Contains("forcedTransferDate", occ.Details);
        Assert.Contains("15/8/2026", occ.Details);
        Assert.Contains("77/2026", occ.Details);
        Assert.Contains("status", _audit.Actions);
    }

    [PostgresFact]
    public async Task ConsiderExecuted_TransferNoticeOptional_PersistsNullWhenAbsent()
    {
        var source = await SourceInPartialForciblyAsync();
        await AddExecutedDelegationAsync(source.Id);

        var ok = await _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id, new Dictionary<string, string?>
        {
            ["forcedTransferDate"] = "15/8/2026",
            ["forcedTransferNoticeNumber"] = "   ",
        }, "lawyer1");

        Assert.True(ok);
        var loaded = await _db.Documents.SingleAsync(d => d.Id == source.Id);
        Assert.Equal(new DateTime(2026, 8, 15), loaded.ForcibleTransferDate);
        Assert.Null(loaded.ForcibleTransferNoticeNumber);
    }

    [PostgresFact]
    public async Task ConsiderExecuted_WithoutExecutedDelegation_Throws()
    {
        var source = await SourceInPartialForciblyAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id, new Dictionary<string, string?>
            {
                ["forcedTransferDate"] = "15/8/2026",
            }, "lawyer1"));

        Assert.Contains("لا توجد إنابة منفذة", ex.Message);
    }

    [PostgresFact]
    public async Task ConsiderExecuted_FromWrongState_Throws()
    {
        var source = await CreateSourceAsync();
        await AddExecutedDelegationAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id, new Dictionary<string, string?>
            {
                ["forcedTransferDate"] = "15/8/2026",
            }, "lawyer1"));

        Assert.Contains("لا يمكن اعتبار الملف منفذًا كاملًا بهذا البيع", ex.Message);
    }

    [PostgresFact]
    public async Task ConsiderExecuted_MissingTransferDate_Throws()
    {
        var source = await SourceInPartialForciblyAsync();
        await AddExecutedDelegationAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id, new Dictionary<string, string?>(), "lawyer1"));

        Assert.Contains("تاريخ تحويل بدل المبيع للجهة العامة", ex.Message);
    }

    [PostgresFact]
    public async Task ConsiderExecuted_UnknownDocument_ReturnsFalse()
    {
        var ok = await _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(999_999, new Dictionary<string, string?>(), "lawyer1");
        Assert.False(ok);
    }

    [PostgresFact]
    public async Task UpdateSourceAssets_RefreshesPendingDelegationSnapshot_FlagsAdjusted_LeavesExecutedUntouched()
    {
        var doc = await CreateSourceAsync();
        var asset = await _db.Assets.SingleAsync(a => a.DocumentId == doc.Id);
        var originalLabel = AssetDisplay.Label(asset);
        Assert.Equal("العقار 12345 من المنطقة العقارية المزة", originalLabel);

        _db.DocumentDelegations.AddRange(
            new DocumentDelegation
            {
                SourceDocumentId = doc.Id,
                CreatedById = 1,
                DelegatedCourt = "دائرة تنفيذ حلب",
                Status = DelegationStatusCatalog.PendingHead,
                Assets = new List<DelegationAsset>
                {
                    new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = originalLabel },
                },
            },
            new DocumentDelegation
            {
                SourceDocumentId = doc.Id,
                CreatedById = 1,
                DelegatedCourt = "دائرة تنفيذ حماة",
                Status = DelegationStatusCatalog.Executed,
                Assets = new List<DelegationAsset>
                {
                    new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = originalLabel, SalePrice = 500 },
                },
            });
        await _db.SaveChangesAsync();
        var pendingDelegationId = await _db.DocumentDelegations
            .Where(d => d.SourceDocumentId == doc.Id && d.Status == DelegationStatusCatalog.PendingHead)
            .Select(d => d.Id)
            .SingleAsync();

        // تعديل وصف الأصل في الملف المنيب (نفس النوع) يُحدِّث لقطة الإنابة المعلقة ويُعلِّمها؛
        // أما الإنابة المنفذة فسجل نهائي بالبدل فلا تُمسّ لقطتها.
        var req = new DocumentUpsertRequest
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountNumeric = 1000,
            Currency = "ليرة سورية",
            ContractNumber = "1/2025",
            Court = "دمشق",
            Applicant = "المدعي",
            FileNumber = "900",
            FileYear = "2025",
            FileRegistrationDate = "2/1/2025",
            Assets = new()
            {
                new AssetDto(asset.Id, AssetKindCatalog.RealEstate, new List<string> { "المدعى عليه" },
                    "تمام العقار", "بيت — المزة 77", "99999", asset.PropertyDistrict, asset.LandRegistry,
                    null, null, null, null,
                    null, null, null, null, null,
                    null,
                    null, null, null,
                    null, null),
            },
        };
        await _update.UpdateAsync(doc.Id, req, actorName: "lawyer1", userId: 1);

        var pendingSnapshot = await _db.DelegationAssets
            .SingleAsync(a => a.DelegationId == pendingDelegationId);
        Assert.Equal("العقار 99999 من المنطقة العقارية المزة", pendingSnapshot.AssetLabel);
        Assert.True(pendingSnapshot.SnapshotAdjusted);

        var executedSnapshot = await _db.DelegationAssets
            .SingleAsync(a => a.Delegation.SourceDocumentId == doc.Id
                && a.Delegation.Status == DelegationStatusCatalog.Executed);
        Assert.Equal(originalLabel, executedSnapshot.AssetLabel);
        Assert.False(executedSnapshot.SnapshotAdjusted);
    }

    /// <summary>مناب تابع لملف منيب معيّن (إنابة مسجلة مرتبطة عبر SourceDelegationId).</summary>
    private async Task<Document> AddDelegatedTargetForAsync(int sourceId, bool isDraft = false, string? fileNumber = null)
    {
        var delegation = new DocumentDelegation
        {
            SourceDocumentId = sourceId,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.Registered,
            Assets = new List<DelegationAsset>
            {
                new() { AssetKind = AssetKindCatalog.RealEstate, AssetLabel = "بيت" },
            },
        };
        _db.DocumentDelegations.Add(delegation);
        await _db.SaveChangesAsync();

        var target = new Document
        {
            CreatedById = 1,
            BranchId = 1,
            BranchName = "دمشق",
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            IsDraft = isDraft,
            FileType = FileTypeCatalog.Delegation,
            SourceDelegationId = delegation.Id,
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountNumeric = 1000,
            Currency = "ليرة سورية",
            Court = "دمشق",
            Applicant = "المدعي",
            // رقم فريد افتراضيًا (RF-009) — والمؤكِّد لقيمة يمررها صراحة.
            FileNumber = fileNumber ?? $"890{System.Threading.Interlocked.Increment(ref s_considerSeq):D4}",
            FileYear = "2026",
        };
        _db.Documents.Add(target);
        await _db.SaveChangesAsync();
        return target;
    }

    private static Dictionary<string, string?> DeferredFields() => new()
    {
        ["tarithNumber"] = "5",
        ["tarithDate"] = "1/6/2026",
        ["tarithRegNumber"] = "6",
        ["tarithRegDate"] = "2/6/2026",
    };

    private static Dictionary<string, string?> SettlementFields() => new()
    {
        ["baraetNumber"] = "7",
        ["baraetDate"] = "3/7/2026",
    };

    private static Dictionary<string, string?> SayerFields() => new()
    {
        ["sayerNumber"] = "8",
        ["sayerDate"] = "2/6/2026",
        ["sayerRegNumber"] = "9",
        ["sayerRegDate"] = "3/6/2026",
    };

    private static Dictionary<string, string?> ReferredToStartFields() => new()
    {
        ["noFundsDemandNumber"] = "55",
        ["noFundsDemandDate"] = "1/5/2026",
        ["startReferralNumber"] = "66",
        ["startReferralDate"] = "2/5/2026",
    };

    [PostgresFact]
    public async Task UpdateStatus_ToDeferred_InheritsDeferredToPendingTargets()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Deferred, loaded.ExecStatus);
        Assert.Equal("5", loaded.TarithNumber);
        Assert.Equal("1/6/2026", loaded.TarithDate);
        Assert.Equal("6", loaded.TarithRegNumber);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == target.Id);
        Assert.Equal(OccurrenceTypeCatalog.Deferred, occ.OccurrenceType);
        Assert.Contains("tarithNumber", occ.Details);
        Assert.Contains("1/6/2026", occ.Details);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToDeferred_SkipsDraftStruckOffRecoveredAndFinalTargets()
    {
        var source = await CreateSourceAsync();
        var eligible = await AddDelegatedTargetForAsync(source.Id);
        var draft = await AddDelegatedTargetForAsync(source.Id, isDraft: true);
        var struckOff = await AddDelegatedTargetForAsync(source.Id);
        struckOff.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        var recovered = await AddDelegatedTargetForAsync(source.Id);
        recovered.ExecStatus = ExecutionStatusCatalog.Recovered;
        var final = await AddDelegatedTargetForAsync(source.Id);
        final.ExecStatus = ExecutionStatusCatalog.DelegationExecuted;
        _db.Documents.UpdateRange(struckOff, recovered, final);
        await _db.SaveChangesAsync();

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1"));

        var eligibleLoaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == eligible.Id);
        Assert.Equal(ExecutionStatusCatalog.Deferred, eligibleLoaded.ExecStatus);

        var draftLoaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == draft.Id);
        Assert.Equal(string.Empty, draftLoaded.ExecStatus);
        var struckOffLoaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == struckOff.Id);
        Assert.Equal(ExecutionStatusCatalog.StateStruckOff, struckOffLoaded.ExecStatus);
        var recoveredLoaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == recovered.Id);
        Assert.Equal(ExecutionStatusCatalog.Recovered, recoveredLoaded.ExecStatus);
        var finalLoaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == final.Id);
        Assert.Equal(ExecutionStatusCatalog.DelegationExecuted, finalLoaded.ExecStatus);

        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == draft.Id));
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == struckOff.Id));
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == recovered.Id));
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == final.Id));
    }

    [PostgresFact]
    public async Task UpdateStatus_ToDeferred_ReplacesFamilyFields_WithoutCollectedAmountsOrSoldAssets()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        target.CollectedAmount = 500;
        target.CollectedCurrency = "ليرة سورية";
        target.SoldAssetIds = "[1]";
        target.BaraetNumber = "99";
        _db.Documents.Update(target);
        await _db.SaveChangesAsync();

        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1");

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Deferred, loaded.ExecStatus);
        Assert.Null(loaded.CollectedAmount);
        Assert.Null(loaded.CollectedAmount2);
        Assert.Null(loaded.CollectedAmount3);
        Assert.Null(loaded.SoldAssetIds);
        Assert.Null(loaded.BaraetNumber);
        Assert.Null(loaded.ExecSubStatus);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToDeferred_AlreadyInheritedTarget_NoDuplicateOccurrence()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        target.ExecStatus = ExecutionStatusCatalog.Deferred;
        target.TarithNumber = "old";
        _db.Documents.Update(target);
        await _db.SaveChangesAsync();

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal("5", loaded.TarithNumber);
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == target.Id));
    }

    [PostgresFact]
    public async Task UpdateStatus_ToSettlement_RecoversPendingTargets_WithRecoveredOccurrence()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement, SettlementFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Recovered, loaded.ExecStatus);
        Assert.Null(loaded.TarithNumber);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == target.Id);
        Assert.Equal(OccurrenceTypeCatalog.Recovered, occ.OccurrenceType);
        Assert.Contains("recoveryReason", occ.Details);
        Assert.Contains("baraetNumber", occ.Details);
        Assert.Contains("sourceFileNumber", occ.Details);
        using (var details = System.Text.Json.JsonDocument.Parse(occ.Details!))
        {
            Assert.Equal(ExecutionStatusCatalog.ExecutedBySettlement, details.RootElement.GetProperty("recoveryReason").GetString());
        }
    }

    [PostgresFact]
    public async Task UpdateStatus_ToSettlement_RecoversInheritedDeferredTargets()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1");
        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement, SettlementFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Recovered, loaded.ExecStatus);

        var recovered = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == target.Id && o.OccurrenceType == OccurrenceTypeCatalog.Recovered);
        Assert.Contains("recoveryReason", recovered.Details);
    }

    [PostgresFact]
    public async Task RevertStatus_FromDeferred_ReturnsInheritedTarget_WithRevertOccurrence()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1");

        Assert.True(await _statusCommands.RevertStatus.RevertStatusAsync(source.Id, SayerFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.None, loaded.ExecStatus);
        Assert.Null(loaded.TarithNumber);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == target.Id && o.OccurrenceType == OccurrenceTypeCatalog.Revert);
        Assert.Contains("sayerNumber", occ.Details);
        Assert.Contains("8", occ.Details);
        Assert.Contains("sayerRegDate", occ.Details);
    }

    [PostgresFact]
    public async Task RevertStatus_AfterSettlement_DoesNotRestoreRecoveredTargets()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement, SettlementFields(), "lawyer1");

        Assert.True(await _statusCommands.RevertStatus.RevertStatusAsync(source.Id, SayerFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Recovered, loaded.ExecStatus);
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == target.Id && o.OccurrenceType == OccurrenceTypeCatalog.Revert));
    }

    [PostgresFact]
    public async Task UpdateStatus_ToPartialForcibly_HasNoEffectOnTargets()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        var asset = await _db.Assets.SingleAsync(a => a.DocumentId == source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedForcibly,
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = ExecutionStatusCatalog.SubPartiallyExecuted,
                ["forcedExecutionDate"] = "1/8/2026",
                ["soldAssetIds"] = asset.Id.ToString(),
            }, "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(string.Empty, loaded.ExecStatus);
        Assert.Null(loaded.TarithNumber);
        Assert.False(await _db.DocumentOccurrences.AnyAsync(o => o.DocumentId == target.Id));
    }

    [PostgresFact]
    public async Task ConsiderExecuted_RecoversPendingTargets_WithRecoveredOccurrence()
    {
        var source = await SourceInPartialForciblyAsync();
        await AddExecutedDelegationAsync(source.Id);
        var target = await AddDelegatedTargetForAsync(source.Id);

        Assert.True(await _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id,
            new Dictionary<string, string?>
            {
                ["forcedTransferDate"] = "15/8/2026",
                ["forcedTransferNoticeNumber"] = "77/2026",
            }, "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.Recovered, loaded.ExecStatus);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == target.Id);
        Assert.Equal(OccurrenceTypeCatalog.Recovered, occ.OccurrenceType);
        Assert.Contains("forcibleTransferDate", occ.Details);
        Assert.Contains("77/2026", occ.Details);
        using (var details = System.Text.Json.JsonDocument.Parse(occ.Details!))
        {
            Assert.Equal(ExecutionStatusCatalog.ExecutedForcibly, details.RootElement.GetProperty("recoveryReason").GetString());
        }
    }

    // ── ب2: حارس المناب (E1) — حالة المناب تلحق حالة المنيب ─────────────────────────────

    [PostgresFact]
    public async Task UpdateStatus_OnDelegationTarget_RejectsStatusChange()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(target.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1"));
        Assert.Equal("حالة الملف المناب تلحق حالة الملف المنيب في اعتباره منفذ أو تريث", ex.Message);
    }

    [PostgresFact]
    public async Task RevertStatus_OnDelegationTarget_RejectsRevert()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.RevertStatus.RevertStatusAsync(target.Id, SayerFields(), "lawyer1"));
        Assert.Equal("حالة الملف المناب تلحق حالة الملف المنيب في اعتباره منفذ أو تريث", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_OnDelegationTarget_ToStruckOff_AllowedByGuardException()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(target.Id, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == target.Id);
        Assert.Equal(ExecutionStatusCatalog.StateStruckOff, loaded.ExecStatus);
    }

    // ── S1: حارس الشطب (E7) — لا شطب لملف عليه إنابة سارية ───────────────────────────────

    [PostgresFact]
    public async Task UpdateStatus_ToStruckOff_PendingHeadDelegation_Rejected()
    {
        var source = await CreateSourceAsync();
        _db.DocumentDelegations.Add(new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.PendingHead,
        });
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.StateStruckOff,
                new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));
        Assert.Equal("لا يجوز شطب ملف فيه انابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToStruckOff_RegisteredDelegation_Rejected()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        Assert.NotNull(target);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.StateStruckOff,
                new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));
        Assert.Equal("لا يجوز شطب ملف فيه انابة سارية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToStruckOff_OnlyExecutedDelegations_Allowed()
    {
        var source = await CreateSourceAsync();
        _db.DocumentDelegations.Add(new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.Executed,
        });
        await _db.SaveChangesAsync();

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.StateStruckOff, loaded.ExecStatus);
    }

    // ── الإحالة إلى البداية (قرار 9): لا إحالة لملف عليه إنابة سارية ──────────────────────

    [PostgresFact]
    public async Task UpdateStatus_ToReferredToStart_PendingHeadDelegation_Rejected()
    {
        var source = await CreateSourceAsync();
        _db.DocumentDelegations.Add(new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            CreatedById = 1,
            DelegatedCourt = "دائرة تنفيذ حلب",
            Status = DelegationStatusCatalog.PendingHead,
        });
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart,
                ReferredToStartFields(), "lawyer1"));
        Assert.Equal("لا يجوز إحالة ملف فيه إنابة سارية إلى البداية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToReferredToStart_RegisteredDelegation_Rejected()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        Assert.NotNull(target);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart,
                ReferredToStartFields(), "lawyer1"));
        Assert.Equal("لا يجوز إحالة ملف فيه إنابة سارية إلى البداية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToReferredToStart_OnDelegatedFile_Throws()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.UpdateStatus.UpdateStatusAsync(target.Id, ExecutionStatusCatalog.ReferredToStart,
                ReferredToStartFields(), "lawyer1"));
        Assert.Contains("حالة الملف المناب تلحق حالة الملف المنيب", ex.Message);
    }

    [PostgresFact]
    public async Task ReturnFromReferredToStart_OnDelegatedFile_Throws()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ReturnFromReferredToStart.ReturnFromReferredToStartAsync(target.Id, new ReturnReferredToStartRequest(), "lawyer1"));
        Assert.Contains("حالة الملف المناب تلحق حالة الملف المنيب", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateStatus_ToReferredToStart_OnlyExecutedDelegations_Allowed()
    {
        // إنابة مُتممة (كبيعٍ أدى لجزئيا) ليست سارية — لا تمنع الإحالة حتى من جزئيا.
        var source = await SourceInPartialForciblyAsync();
        await AddExecutedDelegationAsync(source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ReferredToStart,
            ReferredToStartFields(), "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.ReferredToStart, loaded.ExecStatus);
    }

    // ── ب3: حارس فك شطب المناب (E2) — فك الشطب يعيد للدائرة المنيبة ──────────────────────

    [PostgresFact]
    public async Task RestoreStruckOff_OnDelegationTarget_Rejected()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        target.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        _db.Documents.Update(target);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(target.Id, new RenewalRequest { RenewalFileNumber = "899", RenewalYear = 2026 }, "lawyer1"));
        Assert.Equal("ملفات الانابة في حال شطبت تعاد الى الدائرة المنيبة ويتوجب تسطير انابة جديدة", ex.Message);
    }

    [PostgresFact]
    public async Task RestoreStruckOff_OnRegularStruckOffFile_StillRestores()
    {
        var source = await CreateSourceAsync();
        source.ExecStatus = ExecutionStatusCatalog.StateStruckOff;
        _db.Documents.Update(source);
        await _db.SaveChangesAsync();

        Assert.True(await _statusCommands.RestoreStruckOff.RestoreStruckOffAsync(source.Id,
            new RenewalRequest { RenewalFileNumber = "899", RenewalYear = 2026 }, "lawyer1"));

        var loaded = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == source.Id);
        Assert.Equal(ExecutionStatusCatalog.None, loaded.ExecStatus);
    }

    // ── F6/E6: اعتبار الكامل إجراء خاص بالملف المنيب — يرفض المناب دفاعيًا ───────────────

    [PostgresFact]
    public async Task ConsiderExecuted_OnDelegationTarget_RejectsWithE6()
    {
        // دفاع في العمق للصفوف القديمة/الطلب المباشر (النافذة تخفي الخيار أصلًا).
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(target.Id,
                new Dictionary<string, string?> { ["forcedTransferDate"] = "15/8/2026" }, "lawyer1"));
        Assert.Equal("اعتبار الملف منفذًا كاملًا بهذا البيع إجراء خاص بالملف المنيب، ولا يُطبَّق على ملف الإنابة", ex.Message);
    }

    // ── T6/N7: شطب المنيب مكتوم — لا تنبيه لمناباته ───────────────────────────────────────

    [PostgresFact]
    public async Task UpdateStatus_ToStruckOff_WithOnlyExecutedDelegations_DoesNotNotify()
    {
        // S1 يسمح بالشطب متى كانت كل الإنابات منفذة؛ وحينها يُكتم تنبيهُ الشطب (N7/T6).
        var source = await CreateSourceAsync();
        await AddExecutedDelegationAsync(source.Id);

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.StateStruckOff,
            new Dictionary<string, string?> { ["struckOffDate"] = "1/9/2026" }, "lawyer1"));

        await FlushAlertsAsync();

        Assert.False(await _db.HeadAlerts.AnyAsync());
    }

    // ── T3 قاصرة على العودة الفعلية: تراجع المنيب من تسوية لا يُنبه «انتهاء حالة التريث» ──

    [PostgresFact]
    public async Task RevertStatus_AfterSettlement_DoesNotSendReturnedAlert()
    {
        // C1: المسترد نهائي بلا رجوع — التراجع من تسوية لا يُرجع منابًا فلا تنبيه T3 (ضلال).
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;

        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement, SettlementFields(), "lawyer1");
        await FlushAlertsAsync();
        var before = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.Contains("منفذًا بالتسوية", before.Message);

        Assert.True(await _statusCommands.RevertStatus.RevertStatusAsync(source.Id, SayerFields(), "lawyer1"));
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.DoesNotContain("انتهاء حالة التريث", alert.Message);
        Assert.Contains("منفذًا بالتسوية", alert.Message);
    }

    // ── ب5: تنبيهات الحالة المخصصة T2-T5 (المنفذ عليه/رقم أساسه/دائرته من وثيقة المناب) ──

    [PostgresFact]
    public async Task StatusChange_ToDeferred_NotifiesTarget_WithDeferredFormula()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id, fileNumber: "890");
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1"));
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.Equal(target.CreatedById, alert.TargetLawyerId);
        Assert.Contains("ورد كتاب تريث بملف الإنابة للمنفذ عليه أحمد خالد الخطيب رقم أساس 890 دائرة تنفيذ دمشق", alert.Message);
        Assert.Contains("يرجى وقف إجراءات الإنابة", alert.Message);
    }

    [PostgresFact]
    public async Task StatusChange_ToSettlement_NotifiesTarget_WithSettlementFormula()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id, fileNumber: "890");
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;

        Assert.True(await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedBySettlement, SettlementFields(), "lawyer1"));
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.Contains("يرجى وقف إجراءات الإنابة في ملف المنفذ عليه أحمد خالد الخطيب رقم أساس 890 دائرة تنفيذ دمشق", alert.Message);
        Assert.Contains("تبعًا لاعتبار الملف المنيب منفذًا بالتسوية، وإعادته لمرجعه الأصلي", alert.Message);
    }

    [PostgresFact]
    public async Task RevertStatus_NotifiesTarget_WithReturnedFormula()
    {
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id, fileNumber: "890");
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;
        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.Deferred, DeferredFields(), "lawyer1");
        await FlushAlertsAsync();

        Assert.True(await _statusCommands.RevertStatus.RevertStatusAsync(source.Id, SayerFields(), "lawyer1"));
        await FlushAlertsAsync();

        // الاستبدال (upsert) يُبدّل آخر رسالة للإنابة والمستلم ذاته — فتعود T3 محل T2.
        var alert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.Contains("يرجى متابعة السير بملف المنفذ عليه أحمد خالد الخطيب رقم أساس 890 دائرة تنفيذ دمشق", alert.Message);
        Assert.Contains("تبعًا لكتاب الجهة العامة للسير بالملف وانتهاء حالة التريث", alert.Message);
    }

    [PostgresFact]
    public async Task StatusChange_ToPartiallyExecuted_DoesNotNotifyTargets()
    {
        // N1: «جزئيا» حكمه متداول — بلا تنبيه.
        var source = await CreateSourceAsync();
        var target = await AddDelegatedTargetForAsync(source.Id);
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;
        var asset = await _db.Assets.SingleAsync(a => a.DocumentId == source.Id);

        await _statusCommands.UpdateStatus.UpdateStatusAsync(source.Id, ExecutionStatusCatalog.ExecutedForcibly,
            new Dictionary<string, string?>
            {
                ["execSubStatus"] = ExecutionStatusCatalog.SubPartiallyExecuted,
                ["forcedExecutionDate"] = "1/8/2026",
                ["soldAssetIds"] = asset.Id.ToString(),
            }, "lawyer1");

        await FlushAlertsAsync();

        Assert.False(await _db.HeadAlerts.AnyAsync(a => a.DelegationId == delegationId));
    }

    [PostgresFact]
    public async Task ConsiderExecuted_NotifiesTarget_WithForcibleRecoveryFormula()
    {
        var source = await SourceInPartialForciblyAsync("900");
        await AddExecutedDelegationAsync(source.Id);
        var target = await AddDelegatedTargetForAsync(source.Id, fileNumber: "890");
        var delegationId = (await _db.DocumentDelegations.SingleAsync(d => d.Id == target.SourceDelegationId)).Id;

        Assert.True(await _statusCommands.ConsiderExecutedByDelegation.ConsiderExecutedByDelegationAsync(source.Id,
            new Dictionary<string, string?>
            {
                ["forcedTransferDate"] = "15/8/2026",
                ["forcedTransferNoticeNumber"] = "77/2026",
            }, "lawyer1"));
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts.SingleAsync(a => a.DelegationId == delegationId && !a.IsArchived);
        Assert.Contains("استُرد ملفك المناب رقم أساس 890 لاعتبار الملف المنيب 900 منفذًا", alert.Message);
        Assert.Contains("بتحصيل المبلغ المطالب به جبريًا في الملف المنيب", alert.Message);
    }
}

public class FakeTokenService : ITokenService
{
    public string CreateToken(User user) => "fake-token";
}
