using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Appeals;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

public class DocumentAppealServiceTests : PostgresDbTest
{
    private readonly IDocumentAppealService _service;
    private readonly IQueryHandler<SearchAppealsQuery, PagedResult<AppealDto>> _appealSearch;
    private readonly IQueryHandler<GetAppealQuery, AppealDto?> _appealGet;
    private readonly IQueryHandler<CountAssigneeAppealsForHeadQuery, int> _appealCountForHead;
    private readonly IQueryHandler<GetAppealBaseNumberHistoryQuery, List<AppealBaseNumberHistoryDto>> _appealHistory;
    private readonly IQueryHandler<GetAppealActionsQuery, List<AppealActionDto>> _appealActions;
    private readonly IQueryHandler<GetAppealRemindersQuery, List<AppealReminderDto>> _appealReminders;
    private readonly IHeadAlertService _alertService;
    private readonly HeadAlertReadHandlers _alertReads;
    private readonly TransactionRunner _tx;
    private readonly HeadAlertOutbox _outbox;
    private readonly FakeAuditLogger _audit = new();
    private readonly ICommandHandler<DeleteDocumentAppealCommand, bool> _appealDelete;
    private readonly ICommandHandler<CreateDocumentAppealCommand, AppealDto> _appealCreate;
    private readonly ICommandHandler<UpdateDocumentAppealCommand, AppealDto?> _appealUpdate;
    private readonly ICommandHandler<UpdateAppealRegistrationCommand, AppealDto?> _appealRegistration;
    private readonly ICommandHandler<AssignDocumentAppealCommand, AppealDto?> _appealAssign;
    private readonly ICommandHandler<TransferDocumentAppealCommand, AppealDto?> _appealTransfer;
    private readonly ICommandHandler<TransferAllDocumentAppealsCommand, int> _appealTransferAll;
    private readonly ICommandHandler<DecideDocumentAppealCommand, AppealDto?> _appealDecide;
    private readonly ICommandHandler<StrikeDocumentAppealCommand, AppealDto?> _appealStrike;
    private readonly ICommandHandler<ForwardDocumentAppealCommand, AppealDto?> _appealForward;
    private readonly ICommandHandler<RecallAppealForwardCommand, AppealDto?> _appealRecall;
    private readonly ICommandHandler<AddAppealActionCommand, AppealActionDto> _appealAddAction;
    private readonly ICommandHandler<UpdateAppealActionCommand, AppealActionDto?> _appealUpdateAction;
    private readonly ICommandHandler<DeleteAppealActionCommand, bool> _appealDeleteAction;
    private readonly ICommandHandler<SetAppealReminderCommand, AppealActionDto> _appealSetReminder;
    private readonly ICommandHandler<ClearAppealReminderCommand, bool> _appealClearReminder;
    private readonly ICommandHandler<SaveAppealBaseNumbersCommand, bool> _appealSaveBaseNumbers;
    private readonly ICommandHandler<CorrectAppealBaseNumberCommand, bool> _appealCorrectBaseNumber;

    private readonly Branch _branch;
    private readonly Branch _otherBranch;
    private readonly User _lawyer1;
    private readonly User _lawyer2;
    private readonly User _head1;
    private readonly User _head2;

    public DocumentAppealServiceTests()
    {

        _branch = new Branch { Name = "دمشق", Code = "DAM" };
        _otherBranch = new Branch { Name = "اللاذقية", Code = "LAT" };
        _db.Branches.AddRange(_branch, _otherBranch);
        _db.SaveChanges();

        _lawyer1 = User(_branch.Id, "lawyer1", "محامي دمشق");
        _lawyer2 = User(_branch.Id, "lawyer2", "محامي دمشق ثانٍ");
        _head1 = User(_branch.Id, "head1", "رئيس قسم دمشق", UserRole.Head);
        _head2 = User(_otherBranch.Id, "head2", "رئيس قسم اللاذقية", UserRole.Head);
        _db.Users.AddRange(_lawyer1, _lawyer2, _head1, _head2);
        _db.SaveChanges();

        _tx = new TransactionRunner(_db);
        _alertService = new HeadAlertService(
            new HeadAlertRepository(_db),
            new DocumentRepository(_db),
            new UserRepository(_db),
            new UnitOfWork(_db),
            _tx,
            _audit);
        _alertReads = HeadAlertReadHandlerFactory.Create(_db);
        _outbox = new HeadAlertOutbox(new HeadAlertOutboxStore(_db), _tx);

        _service = new DocumentAppealService(new AppealRepository(_db));
        _appealSearch = new SearchAppealsQueryHandler(
            new AppealRepository(_db), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<SearchAppealsQuery, PagedResult<AppealDto>>>());
        _appealGet = new GetAppealQueryHandler(
            new AppealRepository(_db), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<GetAppealQuery, AppealDto?>>());
        _appealCountForHead = new CountAssigneeAppealsForHeadQueryHandler(
            new AppealRepository(_db),
            Array.Empty<IPipelineBehavior<CountAssigneeAppealsForHeadQuery, int>>());
        _appealHistory = new GetAppealBaseNumberHistoryQueryHandler(
            new AppealRepository(_db), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<GetAppealBaseNumberHistoryQuery, List<AppealBaseNumberHistoryDto>>>());
        _appealActions = new GetAppealActionsQueryHandler(
            new AppealRepository(_db),
            Array.Empty<IPipelineBehavior<GetAppealActionsQuery, List<AppealActionDto>>>());
        _appealReminders = new GetAppealRemindersQueryHandler(
            new AppealRepository(_db),
            Array.Empty<IPipelineBehavior<GetAppealRemindersQuery, List<AppealReminderDto>>>());
        _appealDelete = new DeleteDocumentAppealCommandHandler(
            new AppealRepository(_db), _alertService, new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<DeleteDocumentAppealCommand, bool>>());
        _appealCreate = new CreateDocumentAppealCommandHandler(
            new DocumentRepository(_db), new AppealRepository(_db), new UserRepository(_db),
            _outbox, new UnitOfWork(_db), _tx, _audit, TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<CreateDocumentAppealCommand, AppealDto>>());
        _appealUpdate = new UpdateDocumentAppealCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<UpdateDocumentAppealCommand, AppealDto?>>());
        _appealRegistration = new UpdateAppealRegistrationCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<UpdateAppealRegistrationCommand, AppealDto?>>());
        _appealAssign = new AssignDocumentAppealCommandHandler(
            new AppealRepository(_db), new UserRepository(_db), _outbox, new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<AssignDocumentAppealCommand, AppealDto?>>());
        _appealTransfer = new TransferDocumentAppealCommandHandler(
            new AppealRepository(_db), new UserRepository(_db), _outbox, new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<TransferDocumentAppealCommand, AppealDto?>>());
        _appealTransferAll = new TransferAllDocumentAppealsCommandHandler(
            new AppealRepository(_db), new UserRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<TransferAllDocumentAppealsCommand, int>>());
        _appealDecide = new DecideDocumentAppealCommandHandler(
            new AppealRepository(_db), _outbox, new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<DecideDocumentAppealCommand, AppealDto?>>());
        _appealStrike = new StrikeDocumentAppealCommandHandler(
            new AppealRepository(_db), _outbox, new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<StrikeDocumentAppealCommand, AppealDto?>>());
        _appealForward = new ForwardDocumentAppealCommandHandler(
            new AppealRepository(_db), new UserRepository(_db), _outbox, new UnitOfWork(_db), _tx, _audit,
            new DbExceptionClassifier(), TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<ForwardDocumentAppealCommand, AppealDto?>>());
        _appealRecall = new RecallAppealForwardCommandHandler(
            new AppealRepository(_db), new UserRepository(_db), _alertService, _outbox,
            new UnitOfWork(_db), _tx, _audit, new DbExceptionClassifier(),
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<RecallAppealForwardCommand, AppealDto?>>());
        _appealAddAction = new AddAppealActionCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<AddAppealActionCommand, AppealActionDto>>());
        _appealUpdateAction = new UpdateAppealActionCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<UpdateAppealActionCommand, AppealActionDto?>>());
        _appealDeleteAction = new DeleteAppealActionCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<DeleteAppealActionCommand, bool>>());
        _appealSetReminder = new SetAppealReminderCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<SetAppealReminderCommand, AppealActionDto>>());
        _appealClearReminder = new ClearAppealReminderCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            Array.Empty<IPipelineBehavior<ClearAppealReminderCommand, bool>>());
        _appealSaveBaseNumbers = new SaveAppealBaseNumbersCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<SaveAppealBaseNumbersCommand, bool>>());
        _appealCorrectBaseNumber = new CorrectAppealBaseNumberCommandHandler(
            new AppealRepository(_db), new UnitOfWork(_db), _tx, _audit,
            TestClock.Provider, TestClock.TimeZone,
            Array.Empty<IPipelineBehavior<CorrectAppealBaseNumberCommand, bool>>());
    }


    private Task FlushAlertsAsync() => HeadAlertOutboxFlush.AllAsync(_db, _alertService, _tx);

    /// <summary>قائمة المستلَم حسب دور المستخدم — صفحة كاملة للاختبار (PR-4: <c>ListForActorAsync</c>).</summary>
    private Task<PagedResult<HeadAlertSummaryDto>> ReceivedAlertsAsync(User user) =>
        _alertReads.ListForActorAsync(
            new HeadAlertActor(user.Id, user.Role, user.BranchId),
            new HeadAlertListQuery { Page = new AlertPageRequest { Page = 1, PageSize = AlertPageRequest.MaxPageSize } });

    private static User User(int? branchId, string username, string fullName, UserRole role = UserRole.Lawyer) => new()
    {
        Username = username,
        FullName = fullName,
        Role = role,
        BranchId = branchId,
        IsActive = true,
        PasswordHash = new Services.PasswordHasher().Hash("123456"),
    };

    /// <summary>ملف «طالبة تنفيذ» مقيد بجهتين عامتين طالبتين، في ملكية lawyer1.</summary>
    private async Task<Document> CreateApplicantDocAsync(bool isDraft = false)
    {
        var doc = NewDoc(GeneralEntitySideCatalog.Applicant);
        doc.IsDraft = isDraft;
        doc.BorrowerName = "أحمد";
        doc.BorrowerFather = "خالد";
        doc.BorrowerFamily = "الخطيب";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        _db.ApplicantPublicEntities.AddRange(
            new ApplicantPublicEntity { DocumentId = doc.Id, Name = "المؤسسة العامة للكهرباء" },
            new ApplicantPublicEntity { DocumentId = doc.Id, Name = "مديرية الموارد المائية" });
        await _db.SaveChangesAsync();
        return doc;
    }

    /// <summary>ملف «منفذ عليه» بطبيعيين منفذ عليهما، في ملكية lawyer1.</summary>
    private async Task<Document> CreateExecutedDocAsync()
    {
        var doc = NewDoc(GeneralEntitySideCatalog.Executed);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        _db.ExecutedNaturalPersons.AddRange(
            new ExecutedNaturalPerson { DocumentId = doc.Id, Name = "سامر", Father = "نبيل", Family = "الحلبي" },
            new ExecutedNaturalPerson { DocumentId = doc.Id, Name = "فادي", Father = "سمير", Family = "الدمشقي" });
        await _db.SaveChangesAsync();
        return doc;
    }

    /// <summary>طالب تنفيذ متوفى «إضافة لتركة» مع وريث واحد — أساس اختبارات استبدال المتوفى بورثته.</summary>
    private async Task<(ExecutionApplicant Applicant, int HeirId)> AddEstateOnlyApplicantAsync(Document doc)
    {
        var applicant = new ExecutionApplicant
        {
            DocumentId = doc.Id,
            Name = "طالب",
            Father = "متوفى",
            Family = "الأول",
            RepresentationType = "إضافة لتركة",
        };
        applicant.Heirs.Add(new ExecutedHeir
        {
            DocumentId = doc.Id,
            HeirName = "وريث",
            HeirFather = "طالب",
            HeirFamily = "الأول",
        });
        _db.ExecutionApplicants.Add(applicant);
        await _db.SaveChangesAsync();
        return (applicant, applicant.Heirs.Single().Id);
    }

    private Document NewDoc(string side) => new()
    {
        CreatedById = _lawyer1.Id,
        BranchId = _branch.Id,
        BranchName = _branch.Name,
        GeneralEntitySide = side,
        IsDraft = false,
        Court = "دمشق",
        FileNumber = "520",
        FileType = "حقوق",
        FileYear = "2024",
        DocumentType = "متداول - أحمد خالد الخطيب",
    };

    private static UpsertAppealRequest Request(
        string direction,
        List<AppealPartySelectionDto>? appellants,
        string decisionDate = "1/8/2026") => new(
        Direction: direction,
        Appellants: appellants,
        AppealTypeLabel: "عادي",
        AppealedDecisionText: "نص القرار المستأنف",
        AppealedDecisionSummary: "ملخص القرار",
        AppealedDecisionDate: decisionDate,
        InspectionBookNumber: "كتاب-10",
        InspectionBookDate: "2/8/2026",
        GroundsSummary: "موجبات الاستئناف",
        NoticeNumber: null,
        NoticeDate: null,
        AppellateCourt: null,
        AppealBaseNumber: null,
        AppealYear: null,
        DepositBookNumber: null,
        DepositBookDate: null,
        DefenseOpinion: null,
        Notes: null);

    [PostgresFact]
    public async Task Create_AppellantsDirection_IntervenerAndHeirJoinAppellantsAndAppellees()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        var plainIntervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.Legal,
            EntityName = "شركة المتدخلة",
            CreatedById = _lawyer1.Id,
        };
        var deceasedIntervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.Natural,
            Name = "متدخل",
            Father = "متوفى",
            Family = "الأول",
            CreatedById = _lawyer1.Id,
        };
        deceasedIntervention.Heirs.Add(new DocumentInterventionHeir
        {
            HeirName = "وريث",
            HeirFather = "المتدخل",
            HeirFamily = "الأول",
        });
        _db.DocumentInterventions.AddRange(plainIntervention, deceasedIntervention);
        await _db.SaveChangesAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("intervention", plainIntervention.Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("شركة المتدخلة", Assert.Single(dto.Appellants).Name);
        // المتدخل المتوفى لا يظهر؛ ورثته هم من يحلّون محله، وهم في «المستأنف عليهم».
        Assert.Contains(dto.Appellees, p => p.Kind == "intervention-heir" && p.Name == "وريث المتدخل الأول");
        Assert.Contains(dto.Appellees, p => p.Kind == "applicant-entity" && p.Name == "المؤسسة العامة للكهرباء");
        Assert.DoesNotContain(dto.Appellees, p => p.Kind == "intervention");
    }

    [PostgresFact]
    public async Task Create_AppellantsDirection_DeceasedApplicantIsReplacedByHeirOptions()
    {
        var doc = await CreateExecutedDocAsync();
        var (_, heirId) = await AddEstateOnlyApplicantAsync(doc);

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("executed-heir", heirId) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("وريث طالب الأول", Assert.Single(dto.Appellants).Name);
        // «الباقي» لا يعيد طالب التنفيذ المتوفى نفسه — الوريث هو الطرف.
        Assert.DoesNotContain(dto.Appellees, p => p.Kind == "execution-applicant");
    }

    [PostgresFact]
    public async Task Create_AppellantsDirection_EstateOnlyApplicant_IsNotSelectableHimself()
    {
        var doc = await CreateExecutedDocAsync();
        var (applicant, _) = await AddEstateOnlyApplicantAsync(doc);

        // المتوفى «إضافة لتركة» ليس طرفًا: اختياره نفسه يُرفض ويُوجَّه إلى ورثته.
        await Assert.ThrowsAsync<ArgumentException>(() => _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("execution-applicant", applicant.Id) }),
            _lawyer1.Id, "lawyer1"));
    }

    [PostgresFact]
    public async Task Create_AppellantsDirection_OriginalAndEstatePersonWithHeirs_StaysSelectable()
    {
        var doc = await CreateExecutedDocAsync();
        var person = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "سامر");
        // «أصالة وإضافة»: حيّ يمثّل نفسه وأُضيف لتركة ⇒ يبقى طرفًا، وورثته يظهرون كذلك.
        person.RepresentationType = "أصالة وإضافة";
        person.Heirs.Add(new ExecutedHeir
        {
            DocumentId = doc.Id,
            HeirName = "وريث",
            HeirFather = "سامر",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();
        var heirId = person.Heirs.Single().Id;

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-natural", person.Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("سامر نبيل الحلبي", Assert.Single(dto.Appellants).Name);
        Assert.Contains(dto.Appellees, p => p.Kind == "executed-heir" && p.PartyId == heirId);
    }

    [PostgresFact]
    public async Task Create_AgainstUs_UnselectedOriginalAndEstatePartiesWithHeirs_StayInAppellees()
    {
        var doc = await CreateExecutedDocAsync();

        // «أصالة وإضافة» في الجهتين: يبقى كلٌّ منهما طرفًا حيًّا وورثته يظهرون كذلك،
        // حتى عند عدم اختياره مستأنفًا — فلا يُستبعد من «الباقي» لمجرد وجود ورثة.
        var applicant = new ExecutionApplicant
        {
            DocumentId = doc.Id,
            Name = "طالب",
            Father = "حي",
            Family = "الثاني",
            RepresentationType = "أصالة وإضافة",
        };
        applicant.Heirs.Add(new ExecutedHeir
        {
            DocumentId = doc.Id,
            HeirName = "وريث الطالب",
            HeirFather = "طالب",
            HeirFamily = "الثاني",
        });
        _db.ExecutionApplicants.Add(applicant);
        var person = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "سامر");
        person.RepresentationType = "أصالة وإضافة";
        person.Heirs.Add(new ExecutedHeir
        {
            DocumentId = doc.Id,
            HeirName = "وريث سامر",
            HeirFather = "سامر",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();
        var applicantHeirId = applicant.Heirs.Single().Id;
        var personHeirId = person.Heirs.Single().Id;

        var other = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "فادي");

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-natural", other.Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("فادي سمير الدمشقي", Assert.Single(dto.Appellants).Name);
        // الحارس ضد `M-14`: إسقاط «أصالة وإضافة» من `BuildAllParties` يخفي خصمًا حيًّا.
        Assert.Contains(dto.Appellees, p =>
            p.Kind == "execution-applicant" && p.PartyId == applicant.Id && p.Name == "طالب حي الثاني");
        Assert.Contains(dto.Appellees, p =>
            p.Kind == "executed-natural" && p.PartyId == person.Id && p.Name == "سامر نبيل الحلبي");
        Assert.Contains(dto.Appellees, p => p.Kind == "executed-heir" && p.PartyId == applicantHeirId);
        Assert.Contains(dto.Appellees, p => p.Kind == "executed-heir" && p.PartyId == personHeirId);
        // أربعة أطراف: الطرفان الحيّان + وريثاهما، بلا تكرار وبلا اختيارٍ ثالث.
        Assert.Equal(4, dto.Appellees.Count);
    }

    [PostgresFact]
    public async Task Create_AppellantsDirection_HeirsAndGuarantorsRemainInAppellees()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        // وريث المقترض (بلا رقم كفيل) يحلّ محل المقترض.
        var borrowerHeir = new Heir
        {
            DocumentId = doc.Id,
            HeirName = "وريث",
            HeirFather = "أحمد",
            HeirFamily = "الخطيب",
        };
        // كفيل بلا ورثة يبقى، وكفيل له وريث يُستبدل بوارثه.
        var keptGuarantor = new Guarantor
        {
            DocumentId = doc.Id,
            GuarantorNumber = 1,
            GuarantorName = "كفيل",
            GuarantorFather = "سالم",
            GuarantorFamily = "العلي",
        };
        var replacedGuarantor = new Guarantor
        {
            DocumentId = doc.Id,
            GuarantorNumber = 2,
            GuarantorName = "كفيل",
            GuarantorFather = "بديل",
            GuarantorFamily = "الثاني",
        };
        var guarantorHeir = new Heir
        {
            DocumentId = doc.Id,
            GuarantorNumber = 2,
            HeirName = "وريث الكفيل",
            HeirFather = "بديل",
            HeirFamily = "الثاني",
        };
        _db.Heirs.AddRange(borrowerHeir, guarantorHeir);
        _db.Guarantors.AddRange(keptGuarantor, replacedGuarantor);
        await _db.SaveChangesAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("المؤسسة العامة للكهرباء", Assert.Single(dto.Appellants).Name);
        // الحارس ضد حذف فروع `doc.Heirs`/`Guarantors` من `BuildAllParties`.
        Assert.Contains(dto.Appellees, p => p.Kind == "applicant-entity" && p.PartyId == entities[1].Id);
        Assert.Contains(dto.Appellees, p => p.Kind == "guarantor" && p.PartyId == keptGuarantor.Id);
        Assert.Contains(dto.Appellees, p => p.Kind == "heir" && p.PartyId == borrowerHeir.Id);
        Assert.Contains(dto.Appellees, p => p.Kind == "heir" && p.PartyId == guarantorHeir.Id);
        // فلتر «ورثة الكفيل يحلّون محله»: الكفيل المستبدل لا يظهر، والمقترض المتوفى لا يظهر.
        Assert.DoesNotContain(dto.Appellees, p => p.Kind == "guarantor" && p.PartyId == replacedGuarantor.Id);
        Assert.DoesNotContain(dto.Appellees, p => p.Kind == "borrower");
        Assert.Equal(4, dto.Appellees.Count);
    }

    [PostgresFact]
    public async Task Create_AgainstUs_ExecutedPublicEntityRemainsInAppellees()
    {
        var doc = await CreateExecutedDocAsync();
        var entity = new ExecutedPublicEntity
        {
            DocumentId = doc.Id,
            EntityName = "جهة منفذ عليها",
        };
        _db.ExecutedPublicEntities.Add(entity);
        await _db.SaveChangesAsync();
        var selected = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "سامر");

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-natural", selected.Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("سامر نبيل الحلبي", Assert.Single(dto.Appellants).Name);
        // الحارس ضد حذف فرع `ExecutedPublicEntities` من `BuildAllParties`.
        Assert.Contains(dto.Appellees, p =>
            p.Kind == "executed-public" && p.PartyId == entity.Id && p.Name == "جهة منفذ عليها");
        Assert.Contains(dto.Appellees, p => p.Kind == "executed-natural" && p.Name == "فادي سمير الدمشقي");
        Assert.Equal(2, dto.Appellees.Count);
    }

    [PostgresFact]
    public async Task Create_AgainstUs_EstateOnlyExecutedNaturalPerson_IsNotInAppellees()
    {
        var doc = await CreateExecutedDocAsync();
        var person = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "سامر");
        // «إضافة لتركة» + ورثة: الشخص متوفى حلّ ورثته محله، فلا يظهر في «المستأنف عليهم»
        // حتى عند عدم اختياره — والفلتر نفسه يجب أن يكون محروسًا (M-E).
        person.RepresentationType = "إضافة لتركة";
        person.Heirs.Add(new ExecutedHeir
        {
            DocumentId = doc.Id,
            HeirName = "وريث",
            HeirFather = "سامر",
            HeirFamily = "الحلبي",
        });
        await _db.SaveChangesAsync();
        var heirId = person.Heirs.Single().Id;
        var other = await _db.ExecutedNaturalPersons
            .SingleAsync(p => p.DocumentId == doc.Id && p.Name == "فادي");

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-natural", other.Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("فادي سمير الدمشقي", Assert.Single(dto.Appellants).Name);
        Assert.DoesNotContain(dto.Appellees, p =>
            p.Kind == "executed-natural" && p.PartyId == person.Id);
        Assert.Contains(dto.Appellees, p => p.Kind == "executed-heir" && p.PartyId == heirId);
    }

    [PostgresFact]
    public async Task Create_AgainstUs_DeceasedBorrowerWithHeirs_IsReplacedByHeirs()
    {
        var doc = await CreateApplicantDocAsync();
        var heir = new Heir
        {
            DocumentId = doc.Id,
            HeirName = "وريث",
            HeirFather = "أحمد",
            HeirFamily = "الخطيب",
        };
        _db.Heirs.Add(heir);
        await _db.SaveChangesAsync();

        // المقترض المتوفى لم يعد طرفًا؛ ورثته حلّوا محله.
        await Assert.ThrowsAsync<ArgumentException>(() => _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("borrower", doc.Id) }),
            _lawyer1.Id, "lawyer1"));

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("heir", heir.Id) }),
            _lawyer1.Id, "lawyer1");
        Assert.Equal("وريث أحمد الخطيب", Assert.Single(dto.Appellants).Name);
        // «الباقي» لا يعيد المقترض المتوفى (M-6): الوريث هو الطرف.
        Assert.DoesNotContain(dto.Appellees, p => p.Kind == "borrower");
    }

    [PostgresFact]
    public async Task Create_AppellantsDirection_BuildsSnapshotsAndAlertsHead()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal(AppealStatusCatalog.Pending, dto.Status);
        Assert.Equal("مستأنِفين", dto.DirectionLabel);
        Assert.Equal("2026-08-01", dto.AppealedDecisionDate);
        Assert.Equal("2026-08-02", dto.InspectionBookDate);
        var appellant = Assert.Single(dto.Appellants);
        Assert.Equal("المؤسسة العامة للكهرباء", appellant.Name);
        // المستأنف عليهم = كل أطراف الملف ناقص المختار: بقية الجهة + المقترض (مواجهة الجميع حكمًا).
        Assert.Equal(2, dto.Appellees.Count);
        Assert.Contains(dto.Appellees, p => p.Name == "مديرية الموارد المائية");
        Assert.Contains(dto.Appellees, p => p.Name == "أحمد خالد الخطيب");
        Assert.DoesNotContain(dto.Appellees, p => p.Name == "المؤسسة العامة للكهرباء");

        await FlushAlertsAsync();
        var headAlerts = (await ReceivedAlertsAsync(_head1)).Items;
        Assert.Contains(headAlerts, a => a.TargetType == "head" && a.MessagePreview.Contains("يرجى اختيار محامٍ لمتابعة الاستئناف"));
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"تسطير الاستئناف (مستأنِفين) على الملف (رقم {doc.Id})");
    }

    [PostgresFact]
    public async Task Create_DepositFields_NulledForAppellants_KeptForAgainstUs()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        // مسار «مستأنِفين»: قيم الإيداع المرسلة تُصفَّر (R1).
        var appellants = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) })
            with
            { DepositBookNumber = "K-1", DepositBookDate = "3/8/2026" },
            _lawyer1.Id, "lawyer1");
        Assert.Null(appellants.DepositBookNumber);
        Assert.Null(appellants.DepositBookDate);

        // مسار «مستأنف علينا»: القيم تُحفظ كما هي.
        var againstUs = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("borrower", doc.Id) })
            with
            { DepositBookNumber = "K-2", DepositBookDate = "4/8/2026" },
            _lawyer1.Id, "lawyer1");
        Assert.Equal("K-2", againstUs.DepositBookNumber);
        Assert.Equal("2026-08-04", againstUs.DepositBookDate);
    }

    [PostgresFact]
    public async Task Create_ByNonOwner_Throws()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task Create_OnDraftFile_Throws()
    {
        var doc = await CreateApplicantDocAsync(isDraft: true);
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1"));
        Assert.Contains("تحت الرفع", ex.Message);
    }

    [PostgresFact]
    public async Task Create_WithoutSelection_Throws()
    {
        var doc = await CreateApplicantDocAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealCreate.CreateAsync(doc.Id, Request(AppealDirectionCatalog.Appellants, null), _lawyer1.Id, "lawyer1"));
    }
    [PostgresFact]
    public async Task Create_AgainstUsDirection_SelectsFromExecutedParties()
    {
        var doc = await CreateExecutedDocAsync();
        var persons = await _db.ExecutedNaturalPersons
            .Where(p => p.DocumentId == doc.Id).OrderBy(p => p.Id).ToListAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-natural", persons[0].Id) }),
            _lawyer1.Id, "lawyer1");

        Assert.Equal("مستأنف علينا", dto.DirectionLabel);
        Assert.Equal("سامر نبيل الحلبي", Assert.Single(dto.Appellants).Name);
        Assert.Equal("فادي سمير الدمشقي", Assert.Single(dto.Appellees).Name);
    }

    [PostgresFact]
    public async Task Create_AgainstUs_OnApplicantFile_IncludesPublicEntityInAppellees()
    {
        var doc = await CreateApplicantDocAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("borrower", doc.Id) }),
            _lawyer1.Id, "lawyer1");

        // المستأنف عليهم يشمل الجهة العامة الطالبة تلقائيًا (مواجهة الجميع).
        Assert.Contains(created.Appellees, p => p.Kind == "applicant-entity");
        Assert.DoesNotContain(created.Appellees, p => p.Name == "أحمد خالد الخطيب");
    }

    [PostgresFact]
    public async Task Create_WithForeignPartySelection_Throws()
    {
        var doc = await CreateApplicantDocAsync();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", 99999) }),
            _lawyer1.Id, "lawyer1"));
        Assert.Contains("لا يتبع أطراف الملف", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateAndDelete_BeforeAssignment_ByCreator_Succeed()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var selections = new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) };
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants, selections), _lawyer1.Id, "lawyer1");

        var updated = await _appealUpdate.UpdateAsync(created.Id,
            Request(AppealDirectionCatalog.Appellants, selections), _lawyer1.Id, "lawyer1");
        Assert.NotNull(updated);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"عدّل الاستئناف (رقم {created.Id}) على الملف (رقم {doc.Id})");

        Assert.True(await _appealDelete.DeleteAsync(created.Id, _lawyer1.Id, "lawyer1"));
        Assert.Null(await _appealGet.GetAsync(created.Id));
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"حذف الاستئناف (رقم {created.Id}) من الملف (رقم {doc.Id})");
    }

    [PostgresFact]
    public async Task Update_AfterAssignment_IsBlocked()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var selections = new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) };
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants, selections), _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealUpdate.UpdateAsync(created.Id, Request(AppealDirectionCatalog.Appellants, selections), _lawyer1.Id, "lawyer1"));
    }

    [PostgresFact]
    public async Task Assign_ByHeadOfOtherBranch_Throws()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head2.Id, "head2"));
    }

    [PostgresFact]
    public async Task Assign_CleansHeadAlertAndNotifiesLawyer()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        var assigned = await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        Assert.NotNull(assigned);
        Assert.Equal(_lawyer2.Id, assigned!.AssignedLawyerId);
        // تنبيه الرئيس المعلّق صُفّي، ووصل المحامي تنبيه الإحالة.
        await FlushAlertsAsync();
        var headAlerts = (await ReceivedAlertsAsync(_head1)).Items;
        Assert.DoesNotContain(headAlerts, a => a.MessagePreview.Contains("يرجى اختيار محامٍ لمتابعة الاستئناف"));
        var lawyerAlerts = (await ReceivedAlertsAsync(_lawyer2)).Items;
        Assert.Contains(lawyerAlerts, a => a.MessagePreview.Contains("أحال إليك رئيس القسم استئناف"));

        // إسناد مكرر مرفوض.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1"));
    }
    [PostgresFact]
    public async Task Decide_ByFollower_SetsOutcomeAndNotifiesBaseLawyer()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var decided = await _appealDecide.DecideAsync(created.Id,
            new DecideAppealRequest("قرار-55", "15/9/2026", "قبول الاستئناف جزئيًا", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");

        Assert.NotNull(decided);
        Assert.Equal(AppealStatusCatalog.Decided, decided!.Status);
        Assert.Equal("2026-09-15", decided.DecisionDate);
        Assert.Equal("للصالح", decided.OutcomeLabel);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"حسم الاستئناف (رقم {created.Id}) بالقرار قرار-55 — النتيجة: للصالح");

        // إشعار محامي الملف الأساس (مختلف عن المتابع) بالحسم.
        await FlushAlertsAsync();
        var baseLawyerAlerts = (await ReceivedAlertsAsync(_lawyer1)).Items;
        Assert.Contains(baseLawyerAlerts, a => a.MessagePreview.Contains("محسومًا"));

        // حسم مكرر مرفوض، وحسم من غير المتابع مرفوض.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealDecide.DecideAsync(created.Id,
                new DecideAppealRequest("قرار-56", "20/9/2026", "نص", AppealOutcomeCatalog.Against),
                _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task Strike_ByFollower_SetsStruckFields()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var struck = await _appealStrike.StrikeAsync(created.Id,
            new StrikeAppealRequest("قرار-شطب-3", "1/10/2026"), _lawyer2.Id, "lawyer2");

        Assert.NotNull(struck);
        Assert.Equal(AppealStatusCatalog.StruckOff, struck!.Status);
        Assert.Equal("2026-10-01", struck.StruckOffDate);
        Assert.Equal("قرار-شطب-3", struck.StruckOffDecisionNumber);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"شطب الاستئناف (رقم {created.Id}) بقرار رقم قرار-شطب-3");
    }

    [PostgresFact]
    public async Task Decide_WithInvalidOutcomeOrMissingFields_Throws()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealDecide.DecideAsync(created.Id,
                new DecideAppealRequest(null, "1/10/2026", "نص", AppealOutcomeCatalog.InFavor), _lawyer2.Id, "lawyer2"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealDecide.DecideAsync(created.Id,
                new DecideAppealRequest("رقم", "تاريخ غير صالح", "نص", AppealOutcomeCatalog.InFavor), _lawyer2.Id, "lawyer2"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealDecide.DecideAsync(created.Id,
                new DecideAppealRequest("رقم", "1/10/2026", "نص", "قيمة غريبة"), _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task UpdateRegistration_ByAssignedLawyer_ParsesFreeDate()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var updated = await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest("جمركي", "محكمة استئناف دمشق", "1450", "2026", "7/8/2026"),
            _lawyer2.Id, "lawyer2");

        Assert.NotNull(updated);
        Assert.Equal("محكمة استئناف دمشق", updated!.AppellateCourt);
        Assert.Equal("1450", updated.AppealBaseNumber);
        Assert.Equal("2026-08-07", updated.RegistrationDate);
        // تثبيت نص التدقيق حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"حدّث قيد الاستئناف (رقم {created.Id}) برقم أساس 1450 لعام 2026");
        // من غير المتابع مرفوض.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _appealRegistration.UpdateRegistrationAsync(created.Id,
                new UpdateAppealRegistrationRequest(null, null, null, null, null), _lawyer1.Id, "lawyer1"));
    }
    [PostgresFact]
    public async Task Rotation_OldYearNeedsRotation_ThenCurrentYearClearsIt()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        // القيد قبل التدوير: رقم أساس لسنة سابقة.
        var previousYear = (TestClock.Today.Year - 1).ToString();
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear, null),
            _lawyer2.Id, "lawyer2");

        // قبل التدوير: رقم لسنة سابقة بلا رقم سنة حالية ← يحتاج تدويرًا.
        var before = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(before);
        Assert.True(before!.NeedsRotation);
        Assert.Equal("900", before.CurrentBaseNumber);

        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
            new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry>
            {
                new(TestClock.Today.Year.ToString()),
            }), _lawyer2.Id, "lawyer2");

        var after = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(after);
        Assert.False(after!.NeedsRotation);
        Assert.Equal(TestClock.Today.Year.ToString(), after.CurrentBaseNumber);
        var history = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Equal(2, history.Count);
        Assert.Contains(history, h => h.BaseNumber == "900");

        // إعادة الإدخال لنفس السنة عبر «التدوير» مرفوضة — التصحيح مساره المستقل ويعدّل في مكانه.
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
                new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry>
                {
                    new("1450"),
                }), _lawyer2.Id, "lawyer2"));
        Assert.Contains("لا حاجة لتدوير", ex.Message);

        // تصحيح رقم السنة الحالية يعدّله في مكانه بلا إلحاق سجل جديد.
        await _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, TestClock.Today.Year,
            new CorrectAppealBaseNumberRequest("1450"), _lawyer2.Id, "lawyer2");

        var after2 = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(after2);
        Assert.False(after2!.NeedsRotation);
        Assert.Equal("1450", after2.CurrentBaseNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), after2.CurrentBaseYear);
        var history2 = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Equal(2, history2.Count);
        // ترتيب تصاعدي بالسنوات: القيد السابق ثم رقم السنة الحالية المصحّح.
        Assert.Equal("900", history2[0].BaseNumber);
        Assert.False(history2[0].IsCurrent);
        Assert.Equal("1450", history2[1].BaseNumber);
        Assert.True(history2[1].IsCurrent);
        Assert.Contains(history2, h => h.BaseNumber == "900");
        // تثبيت نصَّي تدقيق التدوير والتصحيح حرفيًا (P4-01bc).
        Assert.Contains(_audit.Details,
            d => d == $"أضاف سجل رقم أساس استئنافي (رقم {created.Id}) لسنة {TestClock.Today.Year} بالقيمة {TestClock.Today.Year} — تُحفظ السجلات السابقة");
        Assert.Contains(_audit.Details,
            d => d == $"صحّح رقم الأساس الاستئنافي (رقم {created.Id}) لسنة {TestClock.Today.Year} إلى 1450");
    }

    [PostgresFact]
    public async Task UpdateRegistration_EditsCurrentYearRowInPlace_AndKeepsPreviousYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = (TestClock.Today.Year - 1).ToString();
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear, null),
            _lawyer2.Id, "lawyer2");
        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
            new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry> { new("1000") }),
            _lawyer2.Id, "lawyer2");

        // تعديل القيد يعدّل رقم السنة الحالية في مكانه، ويُبقي رقم السنة السابقة في السجل.
        var updated = await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest("جمركي", "محكمة استئناف دمشق", "1450",
                TestClock.Today.Year.ToString(), null),
            _lawyer2.Id, "lawyer2");

        Assert.NotNull(updated);
        Assert.Equal("1450", updated!.CurrentBaseNumber);
        Assert.False(updated.NeedsRotation);
        var history = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Equal(2, history.Count);
        Assert.Equal("900", history[0].BaseNumber);
        Assert.Equal("1450", history[1].BaseNumber);
        Assert.True(history[1].IsCurrent);
        // صف واحد فقط: رقم القيد الأصلي محفوظ في حقول القيد لا كصف تدوير.
        Assert.Equal(1, await _db.AppealBaseNumbers.CountAsync(b => b.AppealId == created.Id));
    }

    [PostgresFact]
    public async Task UpdateRegistration_RejectsFutureYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRegistration.UpdateRegistrationAsync(created.Id,
                new UpdateAppealRegistrationRequest(null, null, "500",
                    (TestClock.Today.Year + 1).ToString(), null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("سنة مستقبلية", ex.Message);
    }

    [PostgresFact]
    public async Task UpdateRegistration_RejectsMovingCurrentNumberOntoArchivedYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = (TestClock.Today.Year - 1).ToString();
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear, null),
            _lawyer2.Id, "lawyer2");
        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
            new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry> { new("1000") }),
            _lawyer2.Id, "lawyer2");

        // نقل الرقم الحالي (صف السنة الحالية) إلى سنة مؤرشفة يطمسها؛ التصحيح هو المسار المخصص.
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRegistration.UpdateRegistrationAsync(created.Id,
                new UpdateAppealRegistrationRequest(null, null, "1450", previousYear, null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("مُدارة آليًا", ex.Message);

        var dto = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(dto);
        Assert.Equal("1000", dto!.CurrentBaseNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), dto.CurrentBaseYear);
    }

    [PostgresFact]
    public async Task UpdateRegistration_DoesNotRelabelRotationRowYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = TestClock.Today.Year - 1;
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear.ToString(), null),
            _lawyer2.Id, "lawyer2");
        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
            new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry> { new("1000") }),
            _lawyer2.Id, "lawyer2");

        // سنة صف التدوير مُولَّدة من الخادم: تحريفها إلى سنة بلا هوية يطمس سنة مؤرشفة.
        var unusedYear = (TestClock.Today.Year - 3).ToString();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRegistration.UpdateRegistrationAsync(created.Id,
                new UpdateAppealRegistrationRequest(null, null, "1450", unusedYear, null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("مُدارة آليًا", ex.Message);

        var dto = await _appealGet.GetAsync(created.Id);
        Assert.Equal("1000", dto!.CurrentBaseNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), dto.CurrentBaseYear);
        var history = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Equal(2, history.Count);
        Assert.Contains(history, h => h.Year == previousYear && h.BaseNumber == "900");
        Assert.Contains(history, h => h.Year == TestClock.Today.Year && h.BaseNumber == "1000");
    }

    [PostgresFact]
    public async Task UpdateRegistration_EmptyNumberKeepsCurrentIdentity()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = (TestClock.Today.Year - 1).ToString();
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear, null),
            _lawyer2.Id, "lawyer2");

        // الإفراغ لا يمسّ الرقم المسجَّل (لا مسار لحذفه): تُحفظ الهوية كما هي.
        var updated = await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest("جمركي", null, null, null, null),
            _lawyer2.Id, "lawyer2");

        Assert.NotNull(updated);
        Assert.Equal("900", updated!.CurrentBaseNumber);
        Assert.Equal(previousYear, updated.CurrentBaseYear);
        Assert.True(updated.NeedsRotation);
    }

    [PostgresFact]
    public async Task UpdateRegistration_LegacyNonNumericYear_IsNotFabricatedToCurrentYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var entity = await _db.DocumentAppeals.SingleAsync(a => a.Id == created.Id);
        entity.AppealBaseNumber = "777";
        entity.AppealYear = "عام غير محدد";
        await _db.SaveChangesAsync();

        // تعديل الرقم بلا سنة لا يختلق سنة للسنة الحالية؛ يبقى بلا سنة ويستوجب التدوير.
        var updated = await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "778", null, null),
            _lawyer2.Id, "lawyer2");

        Assert.NotNull(updated);
        Assert.Equal("778", updated!.CurrentBaseNumber);
        Assert.Null(updated.CurrentBaseYear);
        Assert.True(updated.NeedsRotation);
    }

    [PostgresFact]
    public async Task UpdateRegistration_RejectsNumberLongerThanColumn()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var tooLong = new string('9', AppealBaseNumberPolicy.MaxNumberLength + 1);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRegistration.UpdateRegistrationAsync(created.Id,
                new UpdateAppealRegistrationRequest(null, null, tooLong, null, null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("يتجاوز الحد الأقصى", ex.Message);
    }

    [PostgresFact]
    public async Task Create_RejectsFutureBaseYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealCreate.CreateAsync(doc.Id,
                Request(AppealDirectionCatalog.Appellants,
                    new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }) with
                {
                    AppealBaseNumber = "500",
                    AppealYear = (TestClock.Today.Year + 1).ToString(),
                },
                _lawyer1.Id, "lawyer1"));

        Assert.Contains("سنة مستقبلية", ex.Message);
    }

    [PostgresFact]
    public async Task Create_YearWithoutNumber_IsDropped()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();

        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }) with
            {
                AppealBaseNumber = null,
                AppealYear = TestClock.Today.Year.ToString(),
            },
            _lawyer1.Id, "lawyer1");

        // سنة بلا رقم أساس لا تُحفظ (بيانات نظيفة).
        var entity = await _db.DocumentAppeals.SingleAsync(a => a.Id == created.Id);
        Assert.Null(entity.AppealYear);
        Assert.Null(created.CurrentBaseNumber);
    }

    [PostgresFact]
    public async Task CorrectBaseNumber_RejectsFutureUnknownAndEmpty()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var currentYear = TestClock.Today.Year;
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, currentYear + 1,
                new CorrectAppealBaseNumberRequest("1"), _lawyer2.Id, "lawyer2"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, currentYear - 2,
                new CorrectAppealBaseNumberRequest("1"), _lawyer2.Id, "lawyer2"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, currentYear,
                new CorrectAppealBaseNumberRequest("   "), _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task CorrectBaseNumber_RequiresAssignedLawyer()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, TestClock.Today.Year,
                new CorrectAppealBaseNumberRequest("1"), _lawyer1.Id, "lawyer1"));
    }

    [PostgresFact]
    public async Task CorrectBaseNumber_AllowedAfterDecision()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = TestClock.Today.Year - 1;
        await _appealRegistration.UpdateRegistrationAsync(created.Id,
            new UpdateAppealRegistrationRequest(null, null, "900", previousYear.ToString(), null),
            _lawyer2.Id, "lawyer2");
        await _appealDecide.DecideAsync(created.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");

        // التصحيح الموضعي كـ«تعديل القيد»: متاح في أي حالة للمسند له، بخلاف التدوير.
        await _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, previousYear,
            new CorrectAppealBaseNumberRequest("950"), _lawyer2.Id, "lawyer2");

        var history = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Equal("950", Assert.Single(history).BaseNumber);
    }

    [PostgresFact]
    public async Task AppealDto_ToleratesLegacyNonNumericYear()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        // بيانات قديمة: AppealYear كان نصًا حرًا، فقيمة غير رقمية يجب ألا تعطّل العرض.
        var entity = await _db.DocumentAppeals.SingleAsync(a => a.Id == created.Id);
        entity.AppealBaseNumber = "777";
        entity.AppealYear = "عام غير محدد";
        await _db.SaveChangesAsync();

        var dto = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(dto);
        Assert.Equal("777", dto!.CurrentBaseNumber);
        Assert.Null(dto.CurrentBaseYear);
        Assert.True(dto.NeedsRotation);
        Assert.Empty(await _appealHistory.GetBaseNumberHistoryAsync(created.Id));
    }

    [PostgresFact]
    public async Task AppealDto_CurrentYearRegistrationBeatsOlderRow()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        _db.AppealBaseNumbers.Add(new AppealBaseNumber
        {
            AppealId = created.Id,
            Year = TestClock.Today.Year - 1,
            BaseNumber = "900",
            CreatedById = _lawyer2.Id,
        });
        // هوية قيد أحدث سنة (بيانات مسجَّلة مسبقًا) تغلب صف السنة الأقدم في العرض.
        var entity = await _db.DocumentAppeals.SingleAsync(a => a.Id == created.Id);
        entity.AppealBaseNumber = "500";
        entity.AppealYear = TestClock.Today.Year.ToString();
        await _db.SaveChangesAsync();

        var dto = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(dto);
        Assert.Equal("500", dto!.CurrentBaseNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), dto.CurrentBaseYear);
        Assert.False(dto.NeedsRotation);
    }

    [PostgresFact]
    public async Task CorrectBaseNumber_EditsArchivedRowInPlace()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var previousYear = TestClock.Today.Year - 1;
        _db.AppealBaseNumbers.Add(new AppealBaseNumber
        {
            AppealId = created.Id,
            Year = previousYear,
            BaseNumber = "900",
            CreatedById = _lawyer2.Id,
        });
        await _db.SaveChangesAsync();

        await _appealCorrectBaseNumber.CorrectBaseNumberAsync(created.Id, previousYear,
            new CorrectAppealBaseNumberRequest("950"), _lawyer2.Id, "lawyer2");

        var history = await _appealHistory.GetBaseNumberHistoryAsync(created.Id);
        Assert.Single(history);
        Assert.Equal("950", history[0].BaseNumber);
        Assert.False(history[0].IsCurrent);
        Assert.Equal(1, await _db.AppealBaseNumbers.CountAsync(b => b.AppealId == created.Id));
    }

    [PostgresFact]
    public async Task Rotation_PastYearRowNeedsRotation_UntilCurrentYearRowExists()
    {
        // سجل رقم أساس فعلي لسنة سابقة (لا مجرد عمودي القيد) ولا سجل لسنة اليوم
        // ← يحتاج تدويرًا، ويبقى الرقم الفعّال المعروض هو رقم السنة السابقة.
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        _db.AppealBaseNumbers.Add(new AppealBaseNumber
        {
            AppealId = created.Id,
            Year = TestClock.Today.Year - 1,
            BaseNumber = "777",
            CreatedById = _lawyer2.Id,
        });
        await _db.SaveChangesAsync();

        var before = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(before);
        Assert.True(before!.NeedsRotation);
        Assert.Equal("777", before.CurrentBaseNumber);

        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id,
            new SaveAppealBaseNumbersRequest(new List<AppealBaseNumberEntry>
            {
                new(TestClock.Today.Year.ToString()),
            }), _lawyer2.Id, "lawyer2");

        var after = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(after);
        Assert.False(after!.NeedsRotation);
    }

    private static SaveAppealBaseNumbersRequest SaveAs(string number) =>
        new(new List<AppealBaseNumberEntry> { new(number) });

    [PostgresFact]
    public async Task Rotation_RequiresAssigneeAndPending()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        // بلا إسناد: المنشئ نفسه مرفوض (R3).
        var exUnassigned = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id, SaveAs("100"), _lawyer1.Id, "lawyer1"));
        Assert.Contains("لا تتابعه", exUnassigned.Message);

        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        // المنشئ غير المسند مرفوض بعد الإسناد.
        var exCreator = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id, SaveAs("100"), _lawyer1.Id, "lawyer1"));
        Assert.Contains("لا تتابعه", exCreator.Message);

        // المحسوم: المسند نفسه مرفوض بعد الحسم.
        await _appealDecide.DecideAsync(created.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");
        var exDecided = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id, SaveAs("100"), _lawyer2.Id, "lawyer2"));
        Assert.Contains("لم يبق منظورًا", exDecided.Message);

        // المشطوب: مرفوض أيضًا.
        var second = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[1].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(second.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        await _appealStrike.StrikeAsync(second.Id,
            new StrikeAppealRequest("شطب-1", "1/10/2026"), _lawyer2.Id, "lawyer2");
        var exStruck = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSaveBaseNumbers.SaveBaseNumbersAsync(second.Id, SaveAs("100"), _lawyer2.Id, "lawyer2"));
        Assert.Contains("لم يبق منظورًا", exStruck.Message);
    }

    [PostgresFact]
    public async Task Rotation_WithoutAnyNumber_IsAllowedForAssignee()
    {
        // Request() بلا AppealBaseNumber/AppealYear — المسند المنظور بلا أي رقم يحتاج تدويرًا (R3).
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var before = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(before);
        Assert.True(before!.NeedsRotation);

        await _appealSaveBaseNumbers.SaveBaseNumbersAsync(created.Id, SaveAs("100"), _lawyer2.Id, "lawyer2");

        var after = await _appealGet.GetAsync(created.Id);
        Assert.NotNull(after);
        Assert.Equal("100", after!.CurrentBaseNumber);
        Assert.False(after.NeedsRotation);
    }

    [PostgresFact]
    public async Task Actions_CrudAndReminders_WorkForAssignedLawyer()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        var action = await _appealAddAction.AddActionAsync(created.Id,
            new AddAppealActionRequest("action", "إيداع موجبات الاستئناف", "3/8/2026", "أسبوع", "أحمر"),
            _lawyer2.Id, "lawyer2");
        Assert.True(action.Id > 0);

        var updatedAction = await _appealUpdateAction.UpdateActionAsync(created.Id, action.Id,
            new UpdateAppealActionRequest("action", "نص معدّل", "4/8/2026"),
            _lawyer2.Id, "lawyer2");
        Assert.Equal("نص معدّل", updatedAction!.Text);
        Assert.Equal("4/8/2026", updatedAction!.ActionDate);
        // تعديل الإجراء لا يمسّ التذكير (يُدار من مساره المستقل).
        Assert.Equal("أحمر", updatedAction!.ReminderColor);
        // تثبيت نصَّي تدقيق الإضافة والتعديل حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"أضاف إجراءً على الاستئناف (رقم {created.Id})");
        Assert.Contains(_audit.Details,
            d => d == $"عدّل إجراءً على الاستئناف (رقم {created.Id})");

        var reminded = await _appealSetReminder.SetReminderAsync(created.Id, action.Id,
            new SetAppealReminderRequest("شهر", "أصفر"), _lawyer2.Id, "lawyer2");
        Assert.Equal("أصفر", reminded.ReminderColor);
        Assert.Equal("شهر", reminded.ReminderDuration);
        Assert.Equal("4/8/2026", reminded.ActionDate);
        // تثبيت نص تدقيق ضبط التذكير حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"ضبط تذكير إجراء على الاستئناف (رقم {created.Id}) (شهر — أصفر)");

        // تذكير يظهر للمتابع فقط.
        var reminders = await _appealReminders.GetRemindersAsync(_lawyer2.Id);
        Assert.Contains(reminders, r => r.ActionId == action.Id && r.AppealId == created.Id);
        var otherReminders = await _appealReminders.GetRemindersAsync(_lawyer1.Id);
        Assert.DoesNotContain(otherReminders, r => r.ActionId == action.Id);

        Assert.True(await _appealClearReminder.ClearReminderAsync(created.Id, action.Id, _lawyer2.Id, "lawyer2"));
        Assert.DoesNotContain(await _appealReminders.GetRemindersAsync(_lawyer2.Id), r => r.ActionId == action.Id);
        // تثبيت نص تدقيق الإلغاء حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"ألغى تذكير إجراء على الاستئناف (رقم {created.Id})");

        Assert.True(await _appealDeleteAction.DeleteActionAsync(created.Id, action.Id, _lawyer2.Id, "lawyer2"));
        Assert.Empty(await _appealActions.GetActionsAsync(created.Id));
        // تثبيت نص تدقيق حذف الإجراء حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"حذف إجراءً من الاستئناف (رقم {created.Id})");
    }

    [PostgresFact]
    public async Task Reminders_AppealOnExecutedFile_UsesDocumentLabel()
    {
        var doc = NewDoc(GeneralEntitySideCatalog.Executed);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        _db.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            DocumentId = doc.Id,
            EntityName = "شركة بركات التجارية",
            EntityNature = PartyNatureCatalog.Legal,
        });
        await _db.SaveChangesAsync();
        var entity = await _db.ExecutedPublicEntities.SingleAsync(e => e.DocumentId == doc.Id);

        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.AgainstUs,
                new List<AppealPartySelectionDto> { new("executed-public", entity.Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        var action = await _appealAddAction.AddActionAsync(created.Id,
            new AddAppealActionRequest("action", "متابعة", "3/8/2026", "أسبوع", "أحمر"),
            _lawyer2.Id, "lawyer2");

        var reminder = Assert.Single(await _appealReminders.GetRemindersAsync(_lawyer2.Id),
            r => r.ActionId == action.Id);

        Assert.Equal("شركة بركات التجارية", reminder.DocumentLabel);
        Assert.Contains("استئناف قرار رئيس التنفيذ", reminder.AppealTitle);
    }

    [PostgresFact]
    public async Task Actions_SanitizeHtmlOnWrite_StripsDisallowedTags()
    {
        // FR-009: نص الإجراء يُعرض كـ HTML فيُخزَّن معقّمًا خادميًا (القائمة البيضاء المركزية).
        var appealId = await CreateAppealWithAssigneeAsync();

        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "<b>نص</b><script>alert(1)</script>", "3/8/2026", null, null),
            _lawyer2.Id, "lawyer2");

        Assert.DoesNotContain("<script", action.Text);
        Assert.Contains("نص", action.Text);
    }

    [PostgresFact]
    public async Task Actions_ScriptOnlyText_NeverStoredRaw()
    {
        // نص لا يحمل إلا وسومًا مرفوضة: يُخزَّن بلا أي وسم (أو يُرفض لفراغه بعد التعقيم).
        var appealId = await CreateAppealWithAssigneeAsync();

        try
        {
            var action = await _appealAddAction.AddActionAsync(appealId,
                new AddAppealActionRequest("action", "<script>alert(1)</script>", "3/8/2026", null, null),
                _lawyer2.Id, "lawyer2");
            Assert.DoesNotContain("<", action.Text);
        }
        catch (ArgumentException)
        {
            // مقبول أيضًا: الرفض لفراغ النص بعد التعقيم.
        }
    }

    private async Task<int> CreateAppealWithAssigneeAsync()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var created = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(created.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        return created.Id;
    }

    [PostgresTheory]
    [InlineData("3/8/2026", "سنة", "أحمر")]
    [InlineData("3/8/2026", "أسبوع", "أخضر")]
    [InlineData("ليس تاريخا", "أسبوع", "أحمر")]
    public async Task Actions_InvalidReminderOrDate_Throws(string? date, string? duration, string? color)
    {
        // اتساقًا مع مسار إجراءات الملفات: لا مدد/ألوان/تواريخ ميتة تُخزَّن.
        var appealId = await CreateAppealWithAssigneeAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAddAction.AddActionAsync(appealId,
                new AddAppealActionRequest("action", "إجراء بتذكير ميت", date, duration, color),
                _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task Actions_SetReminderWithInvalidDuration_Throws()
    {
        var appealId = await CreateAppealWithAssigneeAsync();
        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء سليم", "3/8/2026", "أسبوع", "أحمر"),
            _lawyer2.Id, "lawyer2");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealSetReminder.SetReminderAsync(appealId, action.Id,
                new SetAppealReminderRequest("سنة", "أحمر"), _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task Actions_SetReminder_InitializesBaseOnce_AndClearNullsFields()
    {
        var appealId = await CreateAppealWithAssigneeAsync();
        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء بلا تذكير", "10-11-2026", null, null),
            _lawyer2.Id, "lawyer2");
        Assert.Null((await _db.AppealActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!.ReminderBaseDate);

        await _appealSetReminder.SetReminderAsync(appealId, action.Id,
            new SetAppealReminderRequest("3 أيام", "أحمر"), _lawyer2.Id, "lawyer2");
        var stored = (await _db.AppealActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Equal(new DateTime(2026, 11, 10), stored.ReminderBaseDate);
        Assert.Equal("10-11-2026", stored.ActionDate);

        // تعديل المدة لا يعيد تأسيس الأساس ولا يمسّ تاريخ الإجراء.
        await _appealSetReminder.SetReminderAsync(appealId, action.Id,
            new SetAppealReminderRequest("أسبوع", "أحمر"), _lawyer2.Id, "lawyer2");
        stored = (await _db.AppealActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Equal(new DateTime(2026, 11, 10), stored.ReminderBaseDate);
        Assert.Equal("أسبوع", stored.ReminderDuration);

        // الإلغاء بالحقلين الفارغين = تصفير الكل.
        await _appealSetReminder.SetReminderAsync(appealId, action.Id,
            new SetAppealReminderRequest(null, null), _lawyer2.Id, "lawyer2");
        stored = (await _db.AppealActions.AsNoTracking().FirstAsync(a => a.Id == action.Id))!;
        Assert.Null(stored.ReminderDuration);
        Assert.Null(stored.ReminderColor);
        Assert.Null(stored.ReminderBaseDate);
        Assert.Equal("10-11-2026", stored.ActionDate);
    }

    [PostgresFact]
    public async Task Actions_SetReminder_NonFollower_Throws()
    {
        var appealId = await CreateAppealWithAssigneeAsync();
        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء سليم", "3/8/2026", null, null),
            _lawyer2.Id, "lawyer2");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _appealSetReminder.SetReminderAsync(appealId, action.Id,
                new SetAppealReminderRequest("أسبوع", "أحمر"), _lawyer1.Id, "lawyer1"));
    }

    [PostgresFact]
    public async Task Reminders_IncludeAppealActionWithExplicitBaseOnly()
    {
        var appealId = await CreateAppealWithAssigneeAsync();
        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء", "1/11/2026", null, null),
            _lawyer2.Id, "lawyer2");

        // القاعدة تمنع تذكيرًا بلا مدة/لون عبر الخدمة ⇒ يُزرع الأساس مباشرة لإثبات
        // أن فلتر بطاقة التذكيرات الموسّع لا يُسقط تذكيرًا له استحقاق صريح.
        var tracked = await _db.AppealActions.FirstAsync(a => a.Id == action.Id);
        tracked.ReminderBaseDate = new DateTime(2026, 11, 5);
        await _db.SaveChangesAsync();

        var reminders = await _appealReminders.GetRemindersAsync(_lawyer2.Id);
        var reminder = Assert.Single(reminders, r => r.ActionId == action.Id);
        Assert.Equal(new DateTime(2026, 11, 5), reminder.DueDate.Date);
        Assert.False(reminder.DueDateSuspect);
    }

    [PostgresFact]
    public async Task Actions_InvalidActionType_ThrowsOnAddAndUpdate()
    {
        var appealId = await CreateAppealWithAssigneeAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAddAction.AddActionAsync(appealId,
                new AddAppealActionRequest("xyz", "إجراء بنوع ميت", "3/8/2026", null, null),
                _lawyer2.Id, "lawyer2"));

        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء سليم", "3/8/2026", null, null),
            _lawyer2.Id, "lawyer2");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealUpdateAction.UpdateActionAsync(appealId, action.Id,
                new UpdateAppealActionRequest("xyz", "إجراء سليم", "3/8/2026"),
                _lawyer2.Id, "lawyer2"));
    }

    [PostgresFact]
    public async Task Actions_DateRequiredForAction_OptionalForNote()
    {
        // مرآة قاعدة إجراءات الملف: الإجراء بلا تاريخ مرفوض، والملاحظة بلا تاريخ مباحة.
        var appealId = await CreateAppealWithAssigneeAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAddAction.AddActionAsync(appealId,
                new AddAppealActionRequest("action", "إجراء بلا تاريخ", null, null, null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("تاريخ الإجراء", ex.Message);

        var note = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("note", "ملاحظة بلا تاريخ", null, null, null),
            _lawyer2.Id, "lawyer2");
        Assert.Null(note.ActionDate);

        var action = await _appealAddAction.AddActionAsync(appealId,
            new AddAppealActionRequest("action", "إجراء مؤرخ", "5/8/2026", null, null),
            _lawyer2.Id, "lawyer2");
        var exUpdate = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealUpdateAction.UpdateActionAsync(appealId, action.Id,
                new UpdateAppealActionRequest("action", "إجراء مؤرخ", null),
                _lawyer2.Id, "lawyer2"));
        Assert.Contains("تاريخ الإجراء", exUpdate.Message);
    }

    [PostgresFact]
    public async Task Transfer_IndividualAndAll_AreIndependentFromFiles()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();

        // استئنافان: الأول أُسند إلى lawyer2، والثاني لم يُسند بعد.
        var first = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(first.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        var second = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[1].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(second.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        // نقل فردي: من lawyer2 إلى lawyer1.
        var transferred = await _appealTransfer.TransferAsync(first.Id,
            new TransferAppealRequest(_lawyer1.Id), _head1.Id, "head1");
        Assert.NotNull(transferred);
        Assert.Equal(_lawyer1.Id, transferred!.AssignedLawyerId);
        // تثبيت نصَّي التدقيق (إسناد/نقل) حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"أسند الاستئناف (رقم {first.Id}) إلى المحامي {_lawyer2.FullName}");
        Assert.Contains(_audit.Details,
            d => d == $"نقل الاستئناف (رقم {first.Id}) إلى المحامي {_lawyer1.FullName}");

        // نقل جملة ضمن الفرع: كل استئنافات lawyer2 تصير لـ lawyer1 (الاستئناف الثاني).
        var count = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer2.Id, _lawyer1.Id), _branch.Id, null, "head1");
        Assert.Equal(1, count);
        // تثبيت نص تدقيق النقل الجماعي حرفيًا.
        Assert.Contains(_audit.Details,
            d => d == $"نقل 1 استئنافًا منظورًا من المحامي (رقم {_lawyer2.Id}) إلى المحامي {_lawyer1.FullName}");

        // نقل جملة من رئيس فرع آخر مرفوض (نطاق الفرع).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealTransferAll.TransferAllAsync(new TransferAllAppealsRequest(_lawyer1.Id, _lawyer2.Id), _otherBranch.Id, null, "head2"));
    }

    [PostgresFact]
    public async Task TransferAll_SkipsDecidedAndStruckOff()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var first = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(first.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        var second = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[1].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(second.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        await _appealDecide.DecideAsync(first.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");
        await _appealStrike.StrikeAsync(second.Id,
            new StrikeAppealRequest("شطب-1", "1/10/2026"), _lawyer2.Id, "lawyer2");

        // لا منظور قابل للنقل ← صفر، والمحسوم والمشطوب يبقيان عند المسند الأصلي (R5).
        var count = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer2.Id, _lawyer1.Id), _branch.Id, null, "head1");
        Assert.Equal(0, count);
        Assert.Equal(_lawyer2.Id, (await _appealGet.GetAsync(first.Id))!.AssignedLawyerId);
        Assert.Equal(_lawyer2.Id, (await _appealGet.GetAsync(second.Id))!.AssignedLawyerId);
    }

    [PostgresFact]
    public async Task Create_WithOverlongText_ThrowsFriendlyError()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var request = Request(AppealDirectionCatalog.Appellants,
            new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) })
            with
        { AppealedDecisionText = new string('م', 2001) };

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _appealCreate.CreateAsync(doc.Id, request, _lawyer1.Id, "lawyer1"));
        Assert.Contains("يتجاوز الحد الأقصى", ex.Message);
    }

    [PostgresFact]
    public async Task CountByAssigneeForHead_ScopesToBranch_AndRejectsBranchlessHead()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        var first = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        var second = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[1].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(first.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        Assert.Equal(1, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer2.Id, _branch.Id, null));
        Assert.Equal(0, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer1.Id, _branch.Id, null));

        // استئناف محسوم مسند لنفس المحامي لا يدخل العدّاد (المنظورة فقط — R5/C3).
        await _appealAssign.AssignAsync(second.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        await _appealDecide.DecideAsync(second.Id,
            new DecideAppealRequest("قرار-2", "15/9/2026", "نص", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");
        Assert.Equal(1, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer2.Id, _branch.Id, null));

        // رئيس قسم بلا فرع يُرفض بدل تسريب العدّادات.
        await Assert.ThrowsAsync<ArgumentException>(
            () => _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer2.Id, null, null));
        Assert.True(second.Id > 0);
    }

    [PostgresFact]
    public async Task Search_ScopesAndTextMatching_WorkPerRole()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();
        var first = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");
        await _appealAssign.AssignAsync(first.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        // بحث بالاسم المستأنف (من اللقطة).
        var byName = await _appealSearch.SearchAsync("المؤسسة العامة للكهرباء", null, null, null, null, 1, 20);
        Assert.Single(byName.Items);

        // نطاق المحامي المسند إليه يرى الاستئناف؛ والمنشئ غير المسند لا يراه (R6).
        var followerScope = await _appealSearch.SearchAsync(null, null, null, _lawyer2.Id, null, 1, 20);
        Assert.Single(followerScope.Items);
        var creatorScope = await _appealSearch.SearchAsync(null, null, null, _lawyer1.Id, null, 1, 20);
        Assert.Empty(creatorScope.Items);

        // فلتر الحالة.
        var pendingOnly = await _appealSearch.SearchAsync(null, AppealStatusCatalog.Pending, null, null, null, 1, 20);
        Assert.Single(pendingOnly.Items);
    }

    [PostgresFact]
    public async Task AppealDto_DocumentEffectiveNumber_FollowsFileRotation()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        // بدون تدوير: الرقم الفعّال = رقم الملف الأصلي وسنته.
        Assert.Equal("520", dto.DocumentEffectiveNumber);
        Assert.Equal("2024", dto.DocumentEffectiveYear);

        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = doc.Id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();

        var rotated = await _appealGet.GetAsync(dto.Id);
        Assert.Equal("1500", rotated!.DocumentEffectiveNumber);
        Assert.Equal(TestClock.Today.Year.ToString(), rotated.DocumentEffectiveYear);
    }

    [PostgresFact]
    public async Task AppealDto_CurrentBaseNumber_IgnoresFutureYears()
    {
        var doc = await CreateApplicantDocAsync();
        var entities = await _db.ApplicantPublicEntities
            .Where(e => e.DocumentId == doc.Id).OrderBy(e => e.Id).ToListAsync();

        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            _lawyer1.Id, "lawyer1");

        _db.AppealBaseNumbers.Add(new AppealBaseNumber
        {
            AppealId = dto.Id,
            Year = TestClock.Today.Year + 1,
            BaseNumber = "9999",
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();

        var list = await _appealGet.GetAsync(dto.Id);

        // لا يوجد رقم أساس فعّال حتى الآن (المستقبلي لا يُحتسب) → لا يُعرض رقم مستقبلي أبدًا.
        Assert.Null(list!.CurrentBaseNumber);
    }

    private async Task<int> AddSectionAsync(string name, int branchId)
    {
        var section = new Section { BranchId = branchId, Name = name, NameNorm = name, IsActive = true };
        _db.Sections.Add(section);
        await _db.SaveChangesAsync();
        return section.Id;
    }

    private async Task<User> AddSubHeadAsync(string username, int branchId, int sectionId)
    {
        var user = User(branchId, username, username, UserRole.SubHead);
        user.SectionId = sectionId;
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private async Task<int> AddCircuitAsync(string name, int branchId, int? sectionId, int creatorId)
    {
        var circuit = new ExecutionCircuit
        {
            BranchId = branchId,
            SectionId = sectionId,
            Name = name,
            NameNorm = name,
            IsActive = true,
            CreatedById = creatorId,
        };
        _db.ExecutionCircuits.Add(circuit);
        await _db.SaveChangesAsync();
        return circuit.Id;
    }

    private async Task SetDocCircuitAsync(int docId, int? circuitId)
    {
        var doc = await _db.Documents.SingleAsync(d => d.Id == docId);
        doc.ExecutionCircuitId = circuitId;
        await _db.SaveChangesAsync();
    }

    private async Task<DocumentAppeal> CreatePendingAppealAsync(int docId, int? circuitId = null, int? creatorId = null)
    {
        if (circuitId.HasValue)
            await SetDocCircuitAsync(docId, circuitId);
        var doc = await _db.Documents.SingleAsync(d => d.Id == docId);
        var entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        if (doc.GeneralEntitySide != GeneralEntitySideCatalog.Applicant || entities.Count == 0)
        {
            doc = await CreateApplicantDocAsync();
            if (circuitId.HasValue)
                await SetDocCircuitAsync(doc.Id, circuitId);
            entities = await _db.ApplicantPublicEntities.Where(e => e.DocumentId == doc.Id).ToListAsync();
        }
        var creator = creatorId ?? _lawyer1.Id;
        var dto = await _appealCreate.CreateAsync(doc.Id,
            Request(AppealDirectionCatalog.Appellants,
                new List<AppealPartySelectionDto> { new("applicant-entity", entities[0].Id) }),
            creator, "lawyer");
        return (await _db.DocumentAppeals.SingleAsync(a => a.Id == dto.Id))!;
    }

    private async Task SetDocNumberAsync(int docId, string number)
    {
        var doc = await _db.Documents.SingleAsync(d => d.Id == docId);
        doc.FileNumber = number;
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Forward_HappyPath_SetsStateAuditsAndRetargetsAlert()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);

        var forwarded = await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest("سبب"), sub.Id, "sub_masyaf");

        Assert.NotNull(forwarded);
        Assert.Equal(AppealForwardCatalog.ForwardedToHead, forwarded!.ForwardState);
        Assert.Equal(sectionId, forwarded.SectionId);
        Assert.Equal(circuitId, forwarded.ExecutionCircuitId);
        Assert.Contains("forward_appeal", _audit.Actions);
        // تثبيت نص التدقيق حرفيًا (يشمل سبب الإحالة).
        Assert.Contains(_audit.Details,
            d => d == $"يرجى التفضل بإسناد الاستئناف (ملف {appeal.Id} — محال من {sub.FullName}) — السبب: سبب");
        await FlushAlertsAsync();
        var alerts = await _db.HeadAlerts.Include(a => a.Recipients)
            .Where(a => a.AppealId == appeal.Id && a.ArchivedAt == null).ToListAsync();
        var headAlert = Assert.Single(alerts);
        Assert.Equal(_head1.Id, Assert.Single(headAlert.Recipients).UserId);
    }

    [PostgresFact]
    public async Task Forward_ByHeadOrLawyer_Throws()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), _head1.Id, "head1"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), _lawyer1.Id, "lawyer1"));
    }

    [PostgresFact]
    public async Task Forward_WrongSectionOrAssignedOrDouble_Throws()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var otherId = await AddSectionAsync("شعبة أخرى", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var stranger = await AddSubHeadAsync("sub_other", _branch.Id, otherId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), stranger.Id, "stranger"));
        // الإسناد (بمالك النطاق) يغلق باب الإحالة.
        await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), sub.Id, "sub");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub"));
    }

    [PostgresFact]
    public async Task Forward_NoDivisionHead_Throws()
    {
        var lonely = new Branch { Name = "بلا رئيس", Code = "NOR" };
        _db.Branches.Add(lonely);
        await _db.SaveChangesAsync();
        var sectionId = await AddSectionAsync("شعبة يتيمة", lonely.Id);
        var sub = await AddSubHeadAsync("sub_lonely", lonely.Id, sectionId);
        var lawyer = User(lonely.Id, "law_lonely", "محام يتيم");
        _db.Users.Add(lawyer);
        await _db.SaveChangesAsync();
        var doc = NewDoc(GeneralEntitySideCatalog.Applicant);
        doc.CreatedById = lawyer.Id;
        doc.BranchId = lonely.Id;
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        _db.ApplicantPublicEntities.Add(new ApplicantPublicEntity { DocumentId = doc.Id, Name = "جهة" });
        await _db.SaveChangesAsync();
        var circuitId = await AddCircuitAsync("دائرة يتيمة", lonely.Id, sectionId, sub.Id);
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId, lawyer.Id);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub"));
    }

    [PostgresFact]
    public async Task Recall_ByForwarderAndByHead_RestoresOwned()
    {
        foreach (var byHead in new[] { false, true })
        {
            var sectionId = await AddSectionAsync($"شعبة {Guid.NewGuid():N}"[..12], _branch.Id);
            var sub = await AddSubHeadAsync($"sub_{Guid.NewGuid():N}"[..12], _branch.Id, sectionId);
            var circuitId = await AddCircuitAsync($"دائرة {Guid.NewGuid():N}"[..12], _branch.Id, sectionId, _head1.Id);
            var doc = await CreateApplicantDocAsync();
            var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);
            await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");

            var callerId = byHead ? _head1.Id : sub.Id;
            var recalled = await _appealRecall.RecallForwardAsync(appeal.Id, callerId, byHead ? "head1" : "sub");

            Assert.NotNull(recalled);
            Assert.Equal(AppealForwardCatalog.Owned, recalled!.ForwardState);
            Assert.Contains("recall_forward", _audit.Actions);
            // تثبيت نص التدقيق حرفيًا حسب هوية المتراجع.
            Assert.Contains(_audit.Details,
                d => d == (byHead
                    ? $"أعاد رئيس القسم الإحالة (رقم {appeal.Id}) لمحيلها"
                    : $"استرجع المحيل إحالته للاستئناف (رقم {appeal.Id})"));
        }
    }
    [PostgresFact]
    public async Task Recall_RestoresSingleAlertForForwarder()
    {
        // التراجع بفرعيه (استرجاع المحيل / إعادة الرئيس) يجب أن يترك تنبيهًا
        // واحدًا للمحيل فقط — لا تنبيه يتيم لرئيس القسم.
        foreach (var byHead in new[] { false, true })
        {
            var sectionId = await AddSectionAsync($"شعبة {Guid.NewGuid():N}"[..12], _branch.Id);
            var sub = await AddSubHeadAsync($"sub_{Guid.NewGuid():N}"[..12], _branch.Id, sectionId);
            var circuitId = await AddCircuitAsync($"دائرة {Guid.NewGuid():N}"[..12], _branch.Id, sectionId, _head1.Id);
            var doc = await CreateApplicantDocAsync();
            var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);
            await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");

            var callerId = byHead ? _head1.Id : sub.Id;
            await _appealRecall.RecallForwardAsync(appeal.Id, callerId, byHead ? "head1" : "sub");

            await FlushAlertsAsync();
            var alerts = await _db.HeadAlerts.Include(a => a.Recipients)
                .Where(a => a.AppealId == appeal.Id && a.ArchivedAt == null).ToListAsync();
            var alert = Assert.Single(alerts);
            Assert.Equal(sub.Id, Assert.Single(alert.Recipients).UserId);
        }
    }

    [PostgresFact]
    public async Task Decide_And_Strike_BumpVersion()
    {
        // كل تحوّل للحالة خارج «منظور» يرفع الرمز لإبطال الكتابات المتزامنة القديمة.
        var doc = await CreateApplicantDocAsync();
        await SetDocNumberAsync(doc.Id, "540");
        var appeal = await CreatePendingAppealAsync(doc.Id);
        Assert.Equal(1, (await _service.GetEntityAsync(appeal.Id))!.Version);
        await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        Assert.Equal(2, (await _service.GetEntityAsync(appeal.Id))!.Version);
        await _appealDecide.DecideAsync(appeal.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص المنطوق", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");
        Assert.Equal(3, (await _service.GetEntityAsync(appeal.Id))!.Version);

        var doc2 = await CreateApplicantDocAsync();
        await SetDocNumberAsync(doc2.Id, "541");
        var appeal2 = await CreatePendingAppealAsync(doc2.Id);
        await _appealAssign.AssignAsync(appeal2.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        await _appealStrike.StrikeAsync(appeal2.Id,
            new StrikeAppealRequest("قرار-2", "16/9/2026"),
            _lawyer2.Id, "lawyer2");
        Assert.Equal(3, (await _service.GetEntityAsync(appeal2.Id))!.Version);
    }

    [PostgresFact]
    public async Task Recall_ByStrangerOrAfterAssign_Throws()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);
        await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRecall.RecallForwardAsync(appeal.Id, _lawyer2.Id, "lawyer2"));

        await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealRecall.RecallForwardAsync(appeal.Id, sub.Id, "sub"));
    }

    [PostgresFact]
    public async Task Assign_ForwardedAppeal_ByHead_Succeeds_WithException()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);
        await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");

        var assigned = await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");

        Assert.NotNull(assigned);
        Assert.Equal(_lawyer2.Id, assigned!.AssignedLawyerId);
        Assert.Equal(AppealForwardCatalog.ForwardedToHead, assigned.ForwardState);
    }

    [PostgresFact]
    public async Task Assign_SectionFile_ByHead_WithoutForward_ThrowsOutOfScope()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1"));
        Assert.Contains("ليست ضمن نطاقك", ex.Message);
    }

    [PostgresFact]
    public async Task Assign_BySubHead_OwnSection_Succeeds_Forwarded_Throws()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id, circuitId);

        var assigned = await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id), sub.Id, "sub");
        Assert.NotNull(assigned);

        var doc2 = await CreateApplicantDocAsync();
        await SetDocNumberAsync(doc2.Id, "521");
        var appeal2 = await CreatePendingAppealAsync(doc2.Id, circuitId);
        await _appealForward.ForwardAsync(appeal2.Id, new ForwardAppealRequest(), sub.Id, "sub");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _appealAssign.AssignAsync(appeal2.Id, new AssignAppealRequest(_lawyer2.Id), sub.Id, "sub"));
    }

    [PostgresFact]
    public async Task Assign_StaleVersion_Conflict()
    {
        var doc = await CreateApplicantDocAsync();
        var appeal = await CreatePendingAppealAsync(doc.Id);

        // نسخة قديمة صراحةً → `409` ودية بالفحص المسبق (السباق الحقيقي يصطاده الرمز).
        await Assert.ThrowsAsync<DocumentConflictException>(() =>
            _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer2.Id, 9999), _head1.Id, "head1"));
    }

    [PostgresFact]
    public async Task TransferAll_Intersection_ByScope()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var divisionCircuit = await AddCircuitAsync("دائرة القسم", _branch.Id, null, _head1.Id);
        var sectionCircuit = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var docA = await CreateApplicantDocAsync();
        await SetDocCircuitAsync(docA.Id, divisionCircuit);
        var docB = await CreateApplicantDocAsync();
        await SetDocCircuitAsync(docB.Id, sectionCircuit);
        var appealA = await CreatePendingAppealAsync(docA.Id);
        var appealB = await CreatePendingAppealAsync(docB.Id);
        await _appealAssign.AssignAsync(appealA.Id, new AssignAppealRequest(_lawyer1.Id), _head1.Id, "head1");
        await _appealAssign.AssignAsync(appealB.Id, new AssignAppealRequest(_lawyer1.Id), sub.Id, "sub");

        var subCount = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer1.Id, _lawyer2.Id), _branch.Id, sectionId, "sub");
        Assert.Equal(1, subCount);
        var headCount = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer1.Id, _lawyer2.Id), _branch.Id, null, "head1");
        Assert.Equal(1, headCount);
        Assert.Equal(0, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer1.Id, _branch.Id, sectionId));
    }

    [PostgresFact]
    public async Task NotifyHeadPending_TargetedToOwnerOnly()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var circuitId = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        await CreatePendingAppealAsync(doc.Id, circuitId);

        await FlushAlertsAsync();
        var alerts = await _db.HeadAlerts.Include(a => a.Recipients)
            .Where(a => a.AppealId != null && a.ArchivedAt == null).ToListAsync();
        var creation = Assert.Single(alerts);
        Assert.Equal(sub.Id, Assert.Single(creation.Recipients).UserId);
    }

    [PostgresFact]
    public async Task Search_HeadExcludesSection_IncludesForwardedUntilDecided()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var divisionCircuit = await AddCircuitAsync("دائرة القسم", _branch.Id, null, _head1.Id);
        var sectionCircuit = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var docDivision = await CreateApplicantDocAsync();
        await SetDocNumberAsync(docDivision.Id, "530");
        var docSection = await CreateApplicantDocAsync();
        await SetDocNumberAsync(docSection.Id, "531");
        var appealDivision = await CreatePendingAppealAsync(docDivision.Id, divisionCircuit);
        var appealSection = await CreatePendingAppealAsync(docSection.Id, sectionCircuit);

        // العزل: القسم يرى قسمه دون الشعبة، والشعبة ترى شعبته دون القسم.
        var headResults = await _appealSearch.SearchAsync(null, null, _branch.Id, null, null, 1, 20);
        Assert.Contains(headResults.Items, a => a.Id == appealDivision.Id);
        Assert.DoesNotContain(headResults.Items, a => a.Id == appealSection.Id);
        var subResults = await _appealSearch.SearchAsync(null, null, _branch.Id, null, sectionId, 1, 20);
        Assert.Contains(subResults.Items, a => a.Id == appealSection.Id);
        Assert.DoesNotContain(subResults.Items, a => a.Id == appealDivision.Id);

        // الاستثناء القرائي (22′): المحال المنظور يظهر للقسم، وبعد الحسم يختفي.
        await _appealForward.ForwardAsync(appealSection.Id, new ForwardAppealRequest(), sub.Id, "sub");
        headResults = await _appealSearch.SearchAsync(null, null, _branch.Id, null, null, 1, 20);
        Assert.Contains(headResults.Items, a => a.Id == appealSection.Id);

        await _appealAssign.AssignAsync(appealSection.Id, new AssignAppealRequest(_lawyer2.Id), _head1.Id, "head1");
        await _appealDecide.DecideAsync(appealSection.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص المنطوق", AppealOutcomeCatalog.InFavor),
            _lawyer2.Id, "lawyer2");
        headResults = await _appealSearch.SearchAsync(null, null, _branch.Id, null, null, 1, 20);
        Assert.DoesNotContain(headResults.Items, a => a.Id == appealSection.Id);
        // مالك النطاق (الشعبة) يبقى يرى ملفه بعد الحسم.
        subResults = await _appealSearch.SearchAsync(null, null, _branch.Id, null, sectionId, 1, 20);
        Assert.Contains(subResults.Items, a => a.Id == appealSection.Id);
    }

    [PostgresFact]
    public async Task TransferAll_IncludesForwardedPendingAppeal_ForHead()
    {
        // F2: المحال المنظور المسند يبقى في نطاق القسم للنقل الجملي (قرار §2.22) —
        // مرآة استثناء البحث، والمشترك الوحيد `InScope` يغطي العدّ والنقل معًا.
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var sectionCircuit = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        await SetDocCircuitAsync(doc.Id, sectionCircuit);
        var appeal = await CreatePendingAppealAsync(doc.Id);
        await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");
        await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer1.Id), _head1.Id, "head1");

        Assert.Equal(1, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer1.Id, _branch.Id, null));

        var moved = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer1.Id, _lawyer2.Id), _branch.Id, null, "head1");
        Assert.Equal(1, moved);
        Assert.Equal(_lawyer2.Id, (await _appealGet.GetAsync(appeal.Id))!.AssignedLawyerId);
    }

    [PostgresFact]
    public async Task TransferAll_ExcludesDecidedForwardedAppeal_SubScopeUnchanged()
    {
        var sectionId = await AddSectionAsync("شعبة مصياف", _branch.Id);
        var sub = await AddSubHeadAsync("sub_masyaf", _branch.Id, sectionId);
        var sectionCircuit = await AddCircuitAsync("دائرة الشعبة", _branch.Id, sectionId, _head1.Id);
        var doc = await CreateApplicantDocAsync();
        await SetDocCircuitAsync(doc.Id, sectionCircuit);
        var appeal = await CreatePendingAppealAsync(doc.Id);
        await _appealForward.ForwardAsync(appeal.Id, new ForwardAppealRequest(), sub.Id, "sub");
        await _appealAssign.AssignAsync(appeal.Id, new AssignAppealRequest(_lawyer1.Id), _head1.Id, "head1");
        await _appealDecide.DecideAsync(appeal.Id,
            new DecideAppealRequest("قرار-1", "15/9/2026", "نص المنطوق", AppealOutcomeCatalog.InFavor),
            _lawyer1.Id, "lawyer1");

        // المحسوم مستبعد من العدّ والنقل ولو كان محالًا (قيد `Pending` الأصلي).
        Assert.Equal(0, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer1.Id, _branch.Id, null));
        var moved = await _appealTransferAll.TransferAllAsync(
            new TransferAllAppealsRequest(_lawyer1.Id, _lawyer2.Id), _branch.Id, null, "head1");
        Assert.Equal(0, moved);

        // فرع الشعبة بلا تغيير: المحال خارج شعبته لا يدخل نطاقها.
        var otherSection = await AddSectionAsync("شعبة أخرى", _branch.Id);
        Assert.Equal(0, await _appealCountForHead.CountByAssigneeForHeadAsync(_lawyer1.Id, _branch.Id, otherSection));
    }
}
