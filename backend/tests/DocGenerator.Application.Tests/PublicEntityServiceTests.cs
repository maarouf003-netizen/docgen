using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.PublicEntities;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.TestSupport.Builders;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات خدمة السجل المرجعي للجهات العامة وفق نموذج الحوكمة الجديد:
/// ما يُدخله المحامي يُعتمد فورًا ويبقى «بحاجة مراجعة» مع تنبيه رئيس محافظته،
/// والاعتماد يقفل المراجعة بصمت، والتعديل — وتغيير التسمية تحديدًا — يبلّغ المُدخِل.
/// </summary>
public class PublicEntityServiceTests : PostgresDbTest
{
    private readonly IQueryHandler<ListPublicEntitiesQuery, PagedResult<PublicEntityEntryDto>> _listEntities;
    private readonly IQueryHandler<ListPublicEntitiesNeedingReviewQuery, List<PublicEntityEntryDto>> _listNeedsReview;
    private readonly IQueryHandler<CountPublicEntitiesNeedingReviewQuery, int> _countNeedsReview;
    private readonly IQueryHandler<ListPublicEntityChangeEventsQuery, PagedResult<EntityChangeEventDto>> _listChangeEvents;
    private readonly IQueryHandler<ExportPublicEntityChangeEventsQuery, Stream> _exportChangeEvents;
    private readonly IQueryHandler<PreviewPublicEntityImportQuery, ImportPreviewResponse> _previewImport;
    private readonly IQueryHandler<ListPublicEntityGroupsQuery, PagedResult<PublicEntityGroupDto>> _listGroups;
    private readonly IQueryHandler<FindSimilarPublicEntityGroupsQuery, SimilarToResponse> _findSimilar;
    private readonly IQueryHandler<ListPublicEntityGroupEntriesQuery, IReadOnlyList<PublicEntityEntryDto>> _listGroupEntries;
    private readonly IQueryHandler<ListParentEditSuggestionsQuery, PagedResult<ParentEditSuggestionDto>> _listSuggestions;
    private readonly ICommandHandler<CreatePublicEntityCommand, PublicEntityEntryDto> _createEntity;
    private readonly ICommandHandler<UpdatePublicEntityCommand, PublicEntityEntryDto?> _updateEntity;
    private readonly ICommandHandler<AddPublicEntityAliasCommand, PublicEntityEntryDto?> _addAlias;
    private readonly ICommandHandler<ApprovePublicEntityReviewCommand, PublicEntityEntryDto?> _approveReview;
    private readonly ICommandHandler<CommitPublicEntityImportCommand, ImportCommitResultDto> _commitImport;
    private readonly ICommandHandler<WithdrawParentEditSuggestionCommand, ParentEditSuggestionDto?> _withdrawSuggestion;
    private readonly ICommandHandler<ReviewParentEditSuggestionCommand, ParentEditSuggestionDto?> _reviewSuggestion;
    private readonly ICommandHandler<RenamePublicEntityBranchCommand, RenameBranchResponse> _renameBranch;
    private readonly ICommandHandler<MergePublicEntityBranchesCommand, MergeBranchesResponse> _mergeBranches;
    private readonly ICommandHandler<AbolishPublicEntityBranchCommand, AbolishBranchResponse> _abolishBranch;
    private readonly ICommandHandler<UnifyPublicEntityBranchesCommand, UnifyBranchesResponse> _unifyBranches;
    private readonly ICommandHandler<MovePublicEntityEntryCommand, MoveEntryResponse> _moveEntry;
    private readonly ICommandHandler<MoveAllPublicEntityEntriesCommand, MoveAllEntriesResponse> _moveAllEntries;
    private readonly ICommandHandler<CommitPublicEntityMergeCommand, MergeCommitResponse> _commitMerge;
    private readonly ICommandHandler<RenamePublicEntityGroupCommand, RenameGroupResponse> _renameGroup;
    private readonly ICommandHandler<AbolishAndReplacePublicEntityGroupCommand, AbolishAndReplaceResponse> _abolishAndReplace;
    private readonly ICommandHandler<UnifyPublicEntityNamesCommand, UnifyNamesResponse> _unifyNames;
    private readonly ICommandHandler<ProposePublicEntityEditCommand, PublicEntityEntryDto?> _proposeEdit;
    private readonly ICommandHandler<SuggestPublicEntityParentEditCommand, ParentEditSuggestionDto> _suggestParentEdit;
    private readonly IQueryHandler<PreviewMergeQuery, MergePreviewResponse> _previewMerge;
    private readonly IQueryHandler<PreviewUnifyQuery, UnifyNamesPreviewResponse> _previewUnify;
    private readonly IQueryHandler<PreviewRenameGroupQuery, RenameGroupPreviewResponse> _previewRenameGroup;
    private readonly IQueryHandler<PreviewAbolishAndReplaceQuery, AbolishReplacePreviewResponse> _previewAbolishAndReplace;
    private readonly IQueryHandler<PreviewBranchActionQuery, BranchActionPreviewResponse> _previewBranchAction;
    private readonly IHeadAlertService _headAlerts;
    private readonly TransactionRunner _tx;
    private readonly FakeAuditLogger _audit = new();
    private readonly int _damascusId;
    private readonly int _aleppoId;
    private readonly int _managerId;
    private readonly int _headDamascusId;
    private readonly int _headAleppoId;
    private readonly int _lawyerId;

    public PublicEntityServiceTests()
    {
        _db.Branches.AddRange(
            new Branch { Name = "الفرع الرئيسي - دمشق", Code = "DAM", Governorate = "دمشق" },
            new Branch { Name = "فرع حلب", Code = "ALP", Governorate = "حلب" });
        _db.SaveChanges();

        _damascusId = _db.Branches.Single(b => b.Code == "DAM").Id;
        _aleppoId = _db.Branches.Single(b => b.Code == "ALP").Id;

        var mgr = new User { Username = "mgr", FullName = "المدير", Role = UserRole.Manager, PasswordHash = "x" };
        var headDam = new User { Username = "head_dam", FullName = "رئيس قسم دمشق", Role = UserRole.Head, BranchId = _damascusId, PasswordHash = "x" };
        var headAlp = new User { Username = "head_alp", FullName = "رئيس قسم حلب", Role = UserRole.Head, BranchId = _aleppoId, PasswordHash = "x" };
        var lawyer = new User { Username = "lawyer1", FullName = "محامي دمشق", Role = UserRole.Lawyer, BranchId = _damascusId, PasswordHash = "x" };
        _db.Users.AddRange(mgr, headDam, headAlp, lawyer);
        _db.SaveChanges();
        _managerId = mgr.Id;
        _headDamascusId = headDam.Id;
        _headAleppoId = headAlp.Id;
        _lawyerId = lawyer.Id;

        var alertsRepo = new HeadAlertRepository(_db);
        var branches = new Repository<Branch>(_db);
        var users = new UserRepository(_db);
        var uow = new UnitOfWork(_db);
        _tx = new TransactionRunner(_db);
        var outbox = new HeadAlertOutbox(new HeadAlertOutboxStore(_db), _tx);
        _headAlerts = new HeadAlertService(alertsRepo, new DocumentRepository(_db), users,
            uow, _tx, _audit, _tx);
        var service = new PublicEntityService(
            new PublicEntityRepository(_db),
            branches,
            alertsRepo,
            outbox,
            new Repository<PublicEntityChangeEvent>(_db),
            new Repository<DocumentOccurrence>(_db),
            uow,
            _audit,
            users,
            new AppealRepository(_db));

        var rules = (IPublicEntityWriteRules)service;
        var entityRepository = new PublicEntityRepository(_db);
        _createEntity = new CreatePublicEntityCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<CreatePublicEntityCommand, PublicEntityEntryDto>>());
        _updateEntity = new UpdatePublicEntityCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<UpdatePublicEntityCommand, PublicEntityEntryDto?>>());
        _addAlias = new AddPublicEntityAliasCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<AddPublicEntityAliasCommand, PublicEntityEntryDto?>>());
        _approveReview = new ApprovePublicEntityReviewCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<ApprovePublicEntityReviewCommand, PublicEntityEntryDto?>>());
        _commitImport = new CommitPublicEntityImportCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<CommitPublicEntityImportCommand, ImportCommitResultDto>>());
        _withdrawSuggestion = new WithdrawParentEditSuggestionCommandHandler(
            rules, new Repository<ParentEditSuggestion>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<WithdrawParentEditSuggestionCommand, ParentEditSuggestionDto?>>());
        _reviewSuggestion = new ReviewParentEditSuggestionCommandHandler(
            rules, entityRepository, new Repository<ParentEditSuggestion>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<ReviewParentEditSuggestionCommand, ParentEditSuggestionDto?>>());
        _renameBranch = new RenamePublicEntityBranchCommandHandler(
            rules, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<RenamePublicEntityBranchCommand, RenameBranchResponse>>());
        _mergeBranches = new MergePublicEntityBranchesCommandHandler(
            rules, entityRepository, new UserRepository(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<MergePublicEntityBranchesCommand, MergeBranchesResponse>>());
        _abolishBranch = new AbolishPublicEntityBranchCommandHandler(
            rules, entityRepository, new UserRepository(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<AbolishPublicEntityBranchCommand, AbolishBranchResponse>>());
        _unifyBranches = new UnifyPublicEntityBranchesCommandHandler(
            rules, entityRepository, new UserRepository(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<UnifyPublicEntityBranchesCommand, UnifyBranchesResponse>>());
        _moveEntry = new MovePublicEntityEntryCommandHandler(
            rules, entityRepository, new UserRepository(_db), new Repository<DocumentOccurrence>(_db),
            outbox, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<MovePublicEntityEntryCommand, MoveEntryResponse>>());
        _moveAllEntries = new MoveAllPublicEntityEntriesCommandHandler(
            rules, entityRepository, new Repository<DocumentOccurrence>(_db), outbox, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<MoveAllPublicEntityEntriesCommand, MoveAllEntriesResponse>>());
        _commitMerge = new CommitPublicEntityMergeCommandHandler(
            rules, entityRepository, new Repository<DocumentOccurrence>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<CommitPublicEntityMergeCommand, MergeCommitResponse>>());
        _renameGroup = new RenamePublicEntityGroupCommandHandler(
            rules, entityRepository, new Repository<DocumentOccurrence>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<RenamePublicEntityGroupCommand, RenameGroupResponse>>());
        _abolishAndReplace = new AbolishAndReplacePublicEntityGroupCommandHandler(
            rules, entityRepository, new Repository<DocumentOccurrence>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<AbolishAndReplacePublicEntityGroupCommand, AbolishAndReplaceResponse>>());
        _unifyNames = new UnifyPublicEntityNamesCommandHandler(
            rules, entityRepository, new Repository<DocumentOccurrence>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<UnifyPublicEntityNamesCommand, UnifyNamesResponse>>());
        _proposeEdit = new ProposePublicEntityEditCommandHandler(
            rules, entityRepository, uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<ProposePublicEntityEditCommand, PublicEntityEntryDto?>>());
        _suggestParentEdit = new SuggestPublicEntityParentEditCommandHandler(
            rules, entityRepository, new Repository<Branch>(_db), new Repository<ParentEditSuggestion>(_db), uow, _tx, _audit,
            Array.Empty<IPipelineBehavior<SuggestPublicEntityParentEditCommand, ParentEditSuggestionDto>>());
        _previewMerge = new PreviewMergeQueryHandler(
            entityRepository,
            Array.Empty<IPipelineBehavior<PreviewMergeQuery, MergePreviewResponse>>());
        _previewUnify = new PreviewUnifyQueryHandler(
            entityRepository,
            Array.Empty<IPipelineBehavior<PreviewUnifyQuery, UnifyNamesPreviewResponse>>());
        _previewRenameGroup = new PreviewRenameGroupQueryHandler(
            rules, entityRepository,
            Array.Empty<IPipelineBehavior<PreviewRenameGroupQuery, RenameGroupPreviewResponse>>());
        _previewAbolishAndReplace = new PreviewAbolishAndReplaceQueryHandler(
            entityRepository, new UserRepository(_db),
            Array.Empty<IPipelineBehavior<PreviewAbolishAndReplaceQuery, AbolishReplacePreviewResponse>>());
        _previewBranchAction = new PreviewBranchActionQueryHandler(
            rules, entityRepository,
            Array.Empty<IPipelineBehavior<PreviewBranchActionQuery, BranchActionPreviewResponse>>());
        _listEntities = new ListPublicEntitiesQueryHandler(
            entityRepository,
            Array.Empty<IPipelineBehavior<ListPublicEntitiesQuery, PagedResult<PublicEntityEntryDto>>>());
        _listNeedsReview = new ListPublicEntitiesNeedingReviewQueryHandler(
            entityRepository, branches,
            Array.Empty<IPipelineBehavior<ListPublicEntitiesNeedingReviewQuery, List<PublicEntityEntryDto>>>());
        _countNeedsReview = new CountPublicEntitiesNeedingReviewQueryHandler(
            entityRepository, branches,
            Array.Empty<IPipelineBehavior<CountPublicEntitiesNeedingReviewQuery, int>>());
        _listChangeEvents = new ListPublicEntityChangeEventsQueryHandler(
            entityRepository, branches,
            Array.Empty<IPipelineBehavior<ListPublicEntityChangeEventsQuery, PagedResult<EntityChangeEventDto>>>());
        _exportChangeEvents = new ExportPublicEntityChangeEventsQueryHandler(
            entityRepository, branches, _audit,
            Array.Empty<IPipelineBehavior<ExportPublicEntityChangeEventsQuery, Stream>>());
        _previewImport = new PreviewPublicEntityImportQueryHandler(
            rules,
            Array.Empty<IPipelineBehavior<PreviewPublicEntityImportQuery, ImportPreviewResponse>>());
        _listGroups = new ListPublicEntityGroupsQueryHandler(
            entityRepository, branches,
            Array.Empty<IPipelineBehavior<ListPublicEntityGroupsQuery, PagedResult<PublicEntityGroupDto>>>());
        _findSimilar = new FindSimilarPublicEntityGroupsQueryHandler(
            entityRepository,
            Array.Empty<IPipelineBehavior<FindSimilarPublicEntityGroupsQuery, SimilarToResponse>>());
        _listGroupEntries = new ListPublicEntityGroupEntriesQueryHandler(
            entityRepository, branches,
            Array.Empty<IPipelineBehavior<ListPublicEntityGroupEntriesQuery, IReadOnlyList<PublicEntityEntryDto>>>());
        _listSuggestions = new ListParentEditSuggestionsQueryHandler(
            new Repository<ParentEditSuggestion>(_db),
            Array.Empty<IPipelineBehavior<ListParentEditSuggestionsQuery, PagedResult<ParentEditSuggestionDto>>>());
    }


    private Task FlushAlertsAsync() => HeadAlertOutboxFlush.AllAsync(_db, _headAlerts, _tx);

    private EntityRegistryActor ManagerActor() => new(_managerId, "المدير", UserRole.Manager, null);

    private int UserId() => _managerId;

    private EntityRegistryActor LawyerActor() => new(_lawyerId, "محامي دمشق", UserRole.Lawyer, _damascusId);

    private EntityRegistryActor HeadDamascusActor() =>
        new(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

    private EntityRegistryActor HeadAleppoActor() =>
        new(_headAleppoId, "رئيس قسم حلب", UserRole.Head, _aleppoId);

    private async Task<Document> SeedApplicantDocumentAsync(string entityName, string governorate, string generalSide = "applicant")
    {
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = generalSide,
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = entityName, Governorate = governorate, Branch = "فرع الجهة" },
            },
        };
        doc.Applicant = $"{entityName} - محافظة {governorate}";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    [PostgresFact]
    public async Task Create_BuildsGroupAndFinalEntry_WithAliasesAndAudit()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي",
            CitationFormulaCatalog.AddToPosition, new[] { "وزارة التعليم العالي" }), ManagerActor());

        Assert.True(dto.Id > 0);
        Assert.Equal("final", dto.Status);
        Assert.Equal("ministry", dto.EntityType);
        Assert.Equal(CitationFormulaCatalog.AddToPosition, dto.CitationFormula);
        Assert.Contains("وزارة التعليم العالي", dto.Aliases);
        Assert.Contains("create_public_entity", _audit.Actions);

        var stored = await _db.PublicEntities.Include(e => e.Group).SingleAsync(e => e.Id == dto.Id);
        Assert.Equal("وزارة التعليم", stored.Group.CanonicalName);
    }

    [PostgresFact]
    public async Task Create_EmptyName_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest(" ", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_InvalidEntityType_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة جديدة", "union", "دمشق", "الفرع الرئيسي"), ManagerActor()));
    }

    [PostgresTheory]
    [InlineData("foundation")]
    [InlineData("company")]
    [InlineData("directorate")]
    [InlineData("sub-administration")]
    [InlineData("general-secretariat")]
    [InlineData("governorate-body")]
    [InlineData("city-council")]
    [InlineData("town-council")]
    public async Task Create_AcceptsNewCatalogEntityTypes(string entityType)
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            $"جهة تجريبية {entityType}", entityType, "دمشق", ""), ManagerActor());

        Assert.True(dto.Id > 0);
        Assert.Equal(entityType, dto.EntityType);
    }

    [PostgresFact]
    public async Task Create_RejectsNearMissEntityType_NotInCatalog()
    {
        // رمز شبيه بالأسماء الجديدة لكنه خارج الكتالوج النهائي — يُرفض (حماية من كتالوج ناقص).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة تجريبية", "secretariat", "دمشق", ""), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_DuplicateSameGovernorateAndBranch_Throws()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_AllowsSameEntity_InDifferentGovernorates()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var second = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "حلب", "فرع حلب"), ManagerActor());

        Assert.True(second.Id > 0);
    }

    [PostgresFact]
    public async Task Create_DefaultsBranchName_WhenMissing()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("مديرية النقل", "administration", "حمص", ""), ManagerActor());

        Assert.Equal("الجهة الأم", dto.BranchName);
        Assert.True(dto.IsParentEntity);
    }

    [PostgresFact]
    public async Task Create_LawyerExplicitIsParentEntity_ThrowsUnauthorized()
    {
        var beforeGroups = await _db.PublicEntityGroups.CountAsync();
        var beforeEntries = await _db.PublicEntities.CountAsync();

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest(
                "هيئة أم مقترحة", "authority", "دمشق", "الجهة الأم", IsParentEntity: true), LawyerActor()));
        Assert.Contains("الإدارة", ex.Message);

        // الحارس قبل أي إنشاء — لا مجموعة ولا قيد يتركان أثرًا.
        Assert.Equal(beforeGroups, await _db.PublicEntityGroups.CountAsync());
        Assert.Equal(beforeEntries, await _db.PublicEntities.CountAsync());
    }

    [PostgresFact]
    public async Task Create_LawyerDefaultBranchName_DerivesBranch_AndKeepsNeedsReview()
    {
        // حوكمة S1: إنشاء المحامي بالاسم الافتراضي لا يولِّد «جهة أم» — يبقى فرعًا،
        // وتبقى مراجعة رئيس القسم مطلوبة (NeedsReview) كما هو النموذج.
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة جديدة للمحامي", "authority", "دمشق", ""), LawyerActor());

        Assert.Equal("الجهة الأم", dto.BranchName);
        Assert.False(dto.IsParentEntity);
        Assert.True(dto.NeedsReview);

        var stored = await _db.PublicEntities.SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.IsParentEntity);
        Assert.True(stored.NeedsReview);
    }

    [PostgresFact]
    public async Task Create_LawyerExplicitFalse_Accepted_AsRegularBranch()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة محامٍ بفرع صريح", "authority", "دمشق", "فرع المزة", IsParentEntity: false), LawyerActor());

        Assert.Equal("فرع المزة", dto.BranchName);
        Assert.False(dto.IsParentEntity);

        var stored = await _db.PublicEntities.SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.IsParentEntity);
    }

    [PostgresFact]
    public async Task List_HidesPending_ByDefault_AndFiltersByGovernorate()
    {
        var final = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var pendingEntry = PublicEntityBuilder.Create()
            .WithGroup(final.GroupId)
            .WithGovernorate("حلب")
            .WithBranchName("فرع حلب")
            .WithStatus(EntityStatusCatalog.Pending)
            .WithCreatedBy(_managerId)
            .Build();
        _db.PublicEntities.Add(pendingEntry);
        await _db.SaveChangesAsync();

        var hidden = await _listEntities.ListAsync(new EntityRegistryListQuery(null, null, null, IncludePending: false, 1, 20));
        var visible = await _listEntities.ListAsync(new EntityRegistryListQuery(null, "دمشق", null, IncludePending: true, 1, 20));
        var pendingOnly = await _listEntities.ListAsync(new EntityRegistryListQuery(null, null, "pending", IncludePending: true, 1, 20));

        Assert.Equal(1, hidden.TotalCount);
        Assert.Equal(1, visible.TotalCount);
        Assert.Equal(1, pendingOnly.TotalCount);
        Assert.Equal(EntityStatusCatalog.Pending, pendingOnly.Items[0].Status);
    }

    [PostgresFact]
    public async Task Search_MatchesNormalizedArabicSpelling()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("الإدارة العامة للكتابة", "administration", "دمشق", "الفرع الرئيسي"), ManagerActor());

        // «الاداره» بلا همزات وتاء مربوطة تطابق «الإدارة العامة» بعد التطبيع.
        var result = await _listEntities.ListAsync(new EntityRegistryListQuery("الاداره العامه", null, null, IncludePending: false, 1, 20));

        Assert.Equal(1, result.TotalCount);
    }

    [PostgresFact]
    public async Task Search_ExcludesInactiveEntries_SoTheyCannotBeLinkedOrBound()
    {
        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة معايير قديمة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _updateEntity.UpdateAsync(entry.Id,
            new UpdatePublicEntityRequest(null, null, null, null, null, null, IsActive: false), ManagerActor());

        var pickerView = await _listEntities.ListAsync(new EntityRegistryListQuery(null, null, null, IncludePending: true, 1, 50, IncludeInactive: false));
        var managementView = await _listEntities.ListAsync(new EntityRegistryListQuery(null, null, null, IncludePending: true, 1, 50));

        Assert.Equal(0, pickerView.TotalCount);      // نافذة الاختيار وربط المندوبين
        Assert.Equal(1, managementView.TotalCount);  // شاشة الإدارة ترى الموقوف أيضًا
    }

    [PostgresFact]
    public async Task Search_FiltersByExactBranchName()
    {
        // الجهة الأم تُبقي ظاهرة عند فلترة الفرع (تغطي كل المحافظات)، لكن الفرع الآخر غير المطابق يُستثنى.
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الجهة الأم"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "حلب", "فرع حلب"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "فرع المزة"), ManagerActor());

        var onlyMain = await _listEntities.ListAsync(new EntityRegistryListQuery("وزارة التعليم", null, null, IncludePending: true, 1, 50, IncludeInactive: false, BranchName: "الجهة الأم"));
        var onlyBranch = await _listEntities.ListAsync(new EntityRegistryListQuery("وزارة التعليم", null, null, IncludePending: true, 1, 50, IncludeInactive: false, BranchName: "فرع حلب"));
        var all = await _listEntities.ListAsync(new EntityRegistryListQuery("وزارة التعليم", null, null, IncludePending: true, 1, 50, IncludeInactive: false));

        // فلتر «الجهة الأم» يعيدها فقط.
        Assert.Equal(1, onlyMain.TotalCount);
        Assert.Equal("الجهة الأم", onlyMain.Items[0].BranchName);
        Assert.True(onlyMain.Items[0].IsParentEntity);
        // فلتر «فرع حلب» يضيّق على فرع حلب ويبقي الجهة الأم — ويستبعد فرع المزة.
        Assert.Equal(2, onlyBranch.TotalCount);
        Assert.Contains(onlyBranch.Items, i => i.BranchName == "فرع حلب" && !i.IsParentEntity);
        Assert.Contains(onlyBranch.Items, i => i.IsParentEntity);
        Assert.Equal(3, all.TotalCount);
    }

    [PostgresFact]
    public async Task Search_MainBranch_IsReachableAcrossGovernorates_ForFundamentalEntity()
    {
        // الجهة الأم (بلا فرع — تغطي كل المحافظات) تُخزَّن في محافظة ما لكنها تمثل كيانًا عامًا؛
        // بحثٌ بفرع «الجهة الأم» يعيدها أينما كانت محافظتها كي يمكن اختيارها عند مخاصمة الجهة الأساسية.
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "حلب", "الجهة الأم"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "دمشق", "فرع دمشق"), ManagerActor());

        var main = await _listEntities.ListAsync(new EntityRegistryListQuery("المركزي", null, null, IncludePending: true, 1, 50, IncludeInactive: false, BranchName: "الجهة الأم"));

        Assert.Equal(1, main.TotalCount);
        Assert.Equal("حلب", main.Items[0].Governorate);
        Assert.Equal("الجهة الأم", main.Items[0].BranchName);
        Assert.True(main.Items[0].IsParentEntity);
    }

    [PostgresFact]
    public async Task List_IncludesParentEntity_AcrossAnyGovernorateFilter()
    {
        // الجهة الأم تخزَّن في محافظة واحدة لكنها تمثل كل المحافظات؛ فلتر المحافظة يجب أن يبقيها ظاهرة.
        var parent = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "دمشق", "الجهة الأم"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "حلب", "فرع حلب"), ManagerActor());

        var aleppoFiltered = await _listEntities.ListAsync(new EntityRegistryListQuery("المركزي", "حلب", null, IncludePending: true, 1, 50, IncludeInactive: false));

        Assert.True(parent.IsParentEntity);
        Assert.Equal(2, aleppoFiltered.TotalCount); // الأم (دمشق المخزّنة) + فرع حلب
        Assert.Contains(aleppoFiltered.Items, i => i.IsParentEntity);
        Assert.Contains(aleppoFiltered.Items, i => i.Governorate == "حلب" && !i.IsParentEntity);
    }

    [PostgresFact]
    public async Task List_IncludesParentEntity_WhenFilteringByBranch()
    {
        // فلتر الفرع يضيّق على فرع محدد لكنه يُبقي الجهة الأم ظاهرة (تغطي كل المحافظات) لاختيارها.
        var parent = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "دمشق", "الجهة الأم"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("المركزي", "company", "حلب", "فرع حلب"), ManagerActor());

        var branchFiltered = await _listEntities.ListAsync(new EntityRegistryListQuery("المركزي", null, null, IncludePending: true, 1, 50, IncludeInactive: false, BranchName: "فرع حلب"));

        Assert.True(parent.IsParentEntity);
        Assert.Equal(2, branchFiltered.TotalCount); // الأم + فرع حلب المختار
        Assert.Contains(branchFiltered.Items, i => i.IsParentEntity);
        Assert.Contains(branchFiltered.Items, i => i.BranchName == "فرع حلب" && !i.IsParentEntity);
    }

    [PostgresFact]
    public async Task Update_RenameByManager_SyncsBothSides_AndLogsFieldChanges()
    {
        var applicantDoc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق", "applicant");
        var executedDoc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            BorrowerName = "شركة الأمل",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "executed",
        };
        executedDoc.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            EntityName = "وزارة التعليم",
            EntityBranch = "فرع التنفيذ",
            EntityNature = "public",
        });
        _db.Documents.Add(executedDoc);

        // ملف يحمل متدخل جهة عامة فقط (بلا صف طرف مطابق): يختبر مسار المزامنة
        // المستقل عبر جدول المتدخلين، لا عبر استعلامات الأطراف.
        var interventionOnlyDoc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "ملف متدخل فقط",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
        };
        _db.Documents.Add(interventionOnlyDoc);
        await _db.SaveChangesAsync();

        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        // متدخل جهة عامة مرتبط بالقيد نفسه: إعادة التسمية يجب أن تزامن اسمه المجمّد كذلك
        // (فرع __Col_Interventions) لا صفوف الأطراف فقط.
        applicantDoc.Interventions.Add(new DocumentIntervention
        {
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة التعليم",
            RegistryId = entry.Id,
            ReceiptDate = new DateTime(2026, 8, 1),
            CreatedById = _lawyerId,
        });
        interventionOnlyDoc.Interventions.Add(new DocumentIntervention
        {
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة التعليم",
            RegistryId = entry.Id,
            ReceiptDate = new DateTime(2026, 8, 2),
            CreatedById = _lawyerId,
        });
        await _db.SaveChangesAsync();
        _audit.Actions.Clear();

        var updated = await _updateEntity.UpdateAsync(entry.Id,
            new UpdatePublicEntityRequest("وزارة التربية", null, null, null, null, null, null), ManagerActor());

        Assert.NotNull(updated);
        Assert.Equal("وزارة التربية", updated.CanonicalName);

        var applicantRow = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(a => a.DocumentId == applicantDoc.Id);
        Assert.Equal("وزارة التربية", applicantRow.Name);

        var applicantAfter = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == applicantDoc.Id);
        Assert.Equal("وزارة التربية - محافظة دمشق", applicantAfter.Applicant);
        // `PB-001`: البلوب مطبَّع (العرض خام كما هو).
        Assert.Contains("وزاره التربيه", applicantAfter.SearchText);

        var executedRow = await _db.ExecutedPublicEntities.AsNoTracking().SingleAsync(e => e.DocumentId == executedDoc.Id);
        Assert.Equal("وزارة التربية", executedRow.EntityName);

        var syncedLogs = _audit.ChangeLogs.Where(c => c.ActionType == "rename_public_entity_sync").ToList();
        Assert.Equal(3, syncedLogs.Count);
        var applicantLog = syncedLogs.Single(c => c.DocumentId == applicantDoc.Id);
        Assert.Contains(applicantLog.Changes, ch => ch.FieldKey == nameof(Document.Applicant)
            && ch.OldValue == "وزارة التعليم - محافظة دمشق"
            && ch.NewValue == "وزارة التربية - محافظة دمشق");
        var executedLog = syncedLogs.Single(c => c.DocumentId == executedDoc.Id);
        Assert.Contains(executedLog.Changes, ch => ch.FieldKey == "__Col_ExecutedPublicEntities"
            && ch.OldValue!.Contains("وزارة التعليم")
            && ch.NewValue!.Contains("وزارة التربية"));

        var intervention = await _db.DocumentInterventions.AsNoTracking()
            .SingleAsync(i => i.DocumentId == applicantDoc.Id);
        Assert.Equal("وزارة التربية", intervention.EntityName);
        Assert.Contains(applicantLog.Changes, ch => ch.FieldKey == "__Col_Interventions"
            && ch.OldValue == "وزارة التعليم"
            && ch.NewValue == "وزارة التربية");

        // ملف المتدخل وحده (بلا صف طرف) يُلتقط عبر مزامنة جدول المتدخلين.
        var interventionOnly = await _db.DocumentInterventions.AsNoTracking()
            .SingleAsync(i => i.DocumentId == interventionOnlyDoc.Id);
        Assert.Equal("وزارة التربية", interventionOnly.EntityName);
        var interventionOnlyAfter = await _db.Documents.AsNoTracking()
            .SingleAsync(d => d.Id == interventionOnlyDoc.Id);
        Assert.Contains("وزاره التربيه", interventionOnlyAfter.SearchText);
        var interventionOnlyLog = syncedLogs.Single(c => c.DocumentId == interventionOnlyDoc.Id);
        Assert.Contains(interventionOnlyLog.Changes, ch => ch.FieldKey == "__Col_Interventions"
            && ch.NewValue == "وزارة التربية");

        Assert.Contains("rename_public_entity", _audit.Actions);
    }

    [PostgresFact]
    public async Task Update_Rename_PreservesUnrelatedSearchTokens_AndRebuildsOncePerDocument()
    {
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "executed",
        };
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "دمشق" });
        doc.Guarantors.Add(new Guarantor { GuarantorNumber = 1, GuarantorName = "كفيل مستقل", GuarantorFamily = "عنابي" });
        doc.Heirs.Add(new Heir { HeirName = "وريث مستقل" });
        doc.ExecutedPublicEntities.Add(new ExecutedPublicEntity { EntityName = "وزارة التعليم", EntityNature = "public" });
        doc.ExecutedPublicEntities.Add(new ExecutedPublicEntity { EntityName = "هيئة أخرى", EntityNature = "public" });
        doc.Applicant = "وزارة التعليم - محافظة دمشق";
        // CreateDocumentCommand يبني نص البحث عند الإنشاء؛ نمثّل حالته الابتدائية الغنية.
        doc.SearchText = DocumentSearchTextBuilder.Build(doc);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        Assert.Contains("كفيل مستقل", doc.SearchText);
        Assert.Contains("وريث مستقل", doc.SearchText);
        // `PB-001`: البلوب مطبَّع (`ة`←`ه` و`ى`←`ي`؛ `ؤ` تبقى).
        Assert.Contains("هيئه اخري", doc.SearchText);

        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        _audit.Actions.Clear();

        await _updateEntity.UpdateAsync(entry.Id,
            new UpdatePublicEntityRequest("وزارة التربية", null, null, null, null, null, null), ManagerActor());

        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        // `PB-001`: البلوب مطبَّع (العرض في `Applicant` خام كما هو).
        Assert.Contains("وزاره التربيه", after.SearchText);
        Assert.Contains("كفيل مستقل", after.SearchText);
        Assert.Contains("وريث مستقل", after.SearchText);
        Assert.Contains("هيئه اخري", after.SearchText);
        Assert.DoesNotContain("وزاره التعليم", after.SearchText);

        // إدخال تدقيق واحد للملف يجمع تغيّرَي الطالب والمنفذ المطابق.
        var syncLog = Assert.Single(_audit.ChangeLogs.Where(c => c.DocumentId == doc.Id));
        Assert.Contains(syncLog.Changes, c => c.FieldKey == nameof(Document.Applicant));
        Assert.Contains(syncLog.Changes, c => c.FieldKey == "__Col_ExecutedPublicEntities");
    }

    [PostgresFact]
    public async Task Update_RenameByHead_OfOtherGovernorate_IsForbidden()
    {
        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _updateEntity.UpdateAsync(entry.Id,
                new UpdatePublicEntityRequest("وزارة المواصلات", null, null, null, null, null, null), headDamascus));

        var unchanged = await _db.PublicEntityGroups.AsNoTracking().SingleAsync();
        Assert.Equal("وزارة النقل", unchanged.CanonicalName);
    }

    [PostgresFact]
    public async Task Update_RenameByHeadWithinHisGovernorate_Succeeds()
    {
        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        var updated = await _updateEntity.UpdateAsync(entry.Id,
            new UpdatePublicEntityRequest("وزارة المواصلات", null, null, null, null, null, null), headDamascus);
        Assert.NotNull(updated);

        Assert.Equal("وزارة المواصلات", updated.CanonicalName);
    }

    [PostgresFact]
    public async Task Update_RenameToExistingCanonical_Throws()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة الداخلية", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var other = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة الخارجية", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _updateEntity.UpdateAsync(other.Id,
                new UpdatePublicEntityRequest("وزارة الداخلية", null, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task AddAlias_RejectsNormalizedDuplicate_ButAcceptsNew()
    {
        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _addAlias.AddAliasAsync(entry.Id, new AddPublicEntityAliasRequest("وزاره التعليم"), ManagerActor()));

        var updated = await _addAlias.AddAliasAsync(entry.Id, new AddPublicEntityAliasRequest("التعليم العالي"), ManagerActor());
        Assert.NotNull(updated);

        Assert.Contains("التعليم العالي", updated.Aliases);
    }

    // ── نموذج الحوكمة الجديد: دخول فوري + مراجعة لاحقة ──

    [PostgresFact]
    public async Task Create_ByLawyer_IsFinalImmediately_NeedsReview_WithoutReviewAlert()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة التفتيش", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());

        // تُعتمد أصوليًا نهائية فورًا (Status=Final) لكنها تبقى «بحاجة مراجعة»؛
        // لا تظهر لبوات المندوبين حتى يُقفلها رئيس القسم (المواءمة السلوكية §6bis).
        Assert.Equal(EntityStatusCatalog.Final, dto.Status);
        Assert.True(dto.NeedsReview);

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.True(stored.NeedsReview);

        // R1 متقاعد: لا تنبيه مراجعة عند الإنشاء.
        Assert.Empty(await _db.HeadAlerts.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task Create_ByLawyer_InAnotherGovernorate_KeepsNeedsReviewWithoutReviewAlert()
    {
        // محامٍ من فرع دمشق يُدخل جهة تتبع محافظة حلب — تبقى بحاجة مراجعة بلا تنبيه مراجعة (R1 متقاعد).
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة حلبية", "authority", "حلب", "فرع حلب", CitationFormulaCatalog.AddToJob),
            LawyerActor());

        Assert.True(dto.NeedsReview);
        Assert.Empty(await _db.HeadAlerts.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task ApproveReview_ClearsFlagSilently_NoAlertToCreator()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة التخطيط", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        var approved = await _approveReview.ApproveReviewAsync(dto.Id, headDamascus);

        Assert.NotNull(approved);
        Assert.False(approved.NeedsReview);
        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.NeedsReview);
        Assert.NotNull(stored.ReviewedAtUtc);
        Assert.Equal(_headDamascusId, stored.ReviewedById);
        // الاعتماد كما هو بلا أي تعديل: لا إشعار للمُدخِل ولا تنبيه مراجعة (R1 متقاعد).
        Assert.Equal(0, await _db.HeadAlerts.CountAsync(a => a.TargetType == HeadAlertTargetType.Branch));
        Assert.Equal(0, await _db.HeadAlerts.CountAsync(a => a.TargetType == HeadAlertTargetType.Lawyer));
        Assert.Contains("approve_entity_review", _audit.Actions);
    }

    [PostgresFact]
    public async Task ApproveReview_ByHead_OfAnotherBranchesLawyer_IsForbidden()
    {
        // جهة في محافظة دمشق أدخلها محامٍ من فرع دمشق — رئيس حلب لا يملكها
        // (لا محاميه ولا محافظة فرعه).
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة الري", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        var headAleppo = new EntityRegistryActor(_headAleppoId, "رئيس قسم حلب", UserRole.Head, _aleppoId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _approveReview.ApproveReviewAsync(dto.Id, headAleppo));
    }

    [PostgresFact]
    public async Task ApproveReview_ByHead_OfHisBranchLawyer_InAnotherGovernorate_Succeeds()
    {
        // محامٍ من فرع دمشق يُدخل جهة تتبع محافظة حلب (قد يقيم ملفًا تنفيذيًا عليها):
        // رئيس قسم دمشق يراها ويعتمدها رغم أنها جهة من محافظة أخرى، لأنها من عمل محاميه.
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة الري", "authority", "حلب", "فرع حلب", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        var approved = await _approveReview.ApproveReviewAsync(dto.Id, headDamascus);

        Assert.NotNull(approved);
        Assert.False(approved.NeedsReview);
        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.NeedsReview);
        Assert.Equal(_headDamascusId, stored.ReviewedById);
    }

    [PostgresFact]
    public async Task Update_ByHead_OfHisBranchLawyer_InAnotherGovernorate_Succeeds()
    {
        // السيناريو المبلّغ: رئيس قسم دمشق يعدّل جهة أضافها محامٍ من فرعه
        // حتى لو كانت الجهة تتبع محافظة أخرى (حلب) — قد يقيم المحامي ملفًا تنفيذيًا عليها هناك.
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة الري", "authority", "حلب", "فرع حلب", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        var updated = await _updateEntity.UpdateAsync(dto.Id,
            new UpdatePublicEntityRequest("هيئة الري المحدثة", null, null, null, null, null, null), headDamascus);
        Assert.NotNull(updated);

        Assert.Equal("هيئة الري المحدثة", updated.CanonicalName);
    }

    [PostgresFact]
    public async Task RenameDuringReview_ByHead_NotifiesCreatorLawyer_WithOldAndNewNames_AndClosesReview()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة السوق", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);

        var edited = await _updateEntity.UpdateAsync(dto.Id,
            new UpdatePublicEntityRequest("هيئة السوق المركزية", null, null, null, null, null, null), headDamascus);
        Assert.NotNull(edited);

        Assert.Equal("هيئة السوق المركزية", edited.CanonicalName);
        Assert.False(edited.NeedsReview);

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.NeedsReview);
        Assert.NotNull(stored.ReviewedAtUtc);

        // إشعار واحد فقط: تعديل الاسم للمحامي (لا تنبيه مراجعة أولًا — R1 متقاعد).
        await FlushAlertsAsync();
        Assert.Equal(1, await _db.HeadAlerts.CountAsync());
        var notice = await _db.HeadAlerts.AsNoTracking()
            .Include(a => a.Recipients)
            .SingleAsync(a => a.TargetType == HeadAlertTargetType.Lawyer);
        Assert.Equal(_lawyerId, notice.Recipients.Single().UserId);
        Assert.Contains("هيئة السوق", notice.Message);
        Assert.Contains("هيئة السوق المركزية", notice.Message);
    }

    [PostgresFact]
    public async Task ReviewQueue_HeadSeesHisBranchesLawyersEntries_ManagerSeesAll()
    {
        // محامٍ واحد من فرع دمشق أدخل جهة في محافظته وجهة في محافظة أخرى:
        // رئيس قسم دمشق يرى الاثنتين (كلاهما من عمل محاميه)، والمدير يرى الكل.
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة أ", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة ب", "authority", "حلب", "فرع حلب", CitationFormulaCatalog.AddToJob),
            LawyerActor());

        var headDamascus = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, _damascusId);
        var forDamascus = await _listNeedsReview.ListNeedsReviewAsync(headDamascus);
        var forManager = await _listNeedsReview.ListNeedsReviewAsync(ManagerActor());

        Assert.Equal(2, forDamascus.Count);
        Assert.Contains(forDamascus, i => i.CanonicalName == "هيئة أ");
        Assert.Contains(forDamascus, i => i.CanonicalName == "هيئة ب");
        Assert.Equal(2, forManager.Count);
        // مُدخلها ظاهر في بطاقة المراجعة.
        Assert.All(forManager, i => Assert.Equal("محامي دمشق", i.CreatedByName));
    }

    [PostgresFact]
    public async Task Create_ByManager_DoesNotNeedReview()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة إدارية", "authority", "دمشق", "الفرع الرئيسي"),
            ManagerActor());

        Assert.False(dto.NeedsReview);
        Assert.Equal(0, await _db.HeadAlerts.CountAsync());
    }

    [PostgresFact]
    public async Task ImportPreview_GroupsNormalizedVariants_WithCounts()
    {
        await SeedApplicantDocumentAsync("مديرية النقل", "دمشق");
        await SeedApplicantDocumentAsync("مديريه النقل", "دمشق");
        var executedDoc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            BorrowerName = "س",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "executed",
        };
        executedDoc.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        { EntityName = "مديرية النقل", Governorate = "حلب", EntityNature = "public" });
        _db.Documents.Add(executedDoc);
        await _db.SaveChangesAsync();

        var preview = await _previewImport.PreviewImportAsync();

        var item = Assert.Single(preview.Items);
        Assert.Equal(ArabicNameNormalizer.Normalize("مديرية النقل"), item.NormalizedName);
        Assert.Equal("مديرية النقل", item.SuggestedCanonicalName);
        Assert.Equal(3, item.TotalDocuments);
        Assert.Equal(new[] { "دمشق", "حلب" }, item.Governorates);
        Assert.Equal(3, item.Variants.Count);
    }

    [PostgresFact]
    public async Task ImportCommit_CreatesFinalEntriesWithAliases_AndSkipsReCommit()
    {
        await SeedApplicantDocumentAsync("مديرية الاقتصاد الوطني", "دمشق");
        await SeedApplicantDocumentAsync("مديريه الاقتصاد الوطني", "دمشق");
        var preview = await _previewImport.PreviewImportAsync();
        var candidate = preview.Items[0];

        // الاسم المعتمد المختار يخالف تطبيع الكتابات الأصلية، فتُسجَّل الكتابات أسماءً بديلة.
        var result = await _commitImport.CommitImportAsync(new ImportCommitRequest(new[]
        {
            new ImportCommitItemRequest(candidate.NormalizedName, "مديرية النقل والاقتصاد", "administration",
                "دمشق", "الفرع الرئيسي", AddVariantsAsAliases: true),
        }), UserId(), "المدير");

        Assert.Equal(1, result.GroupsCreated);
        Assert.Equal(1, result.EntriesCreated);
        // الكتابتان تتطابقان بعد التطبيع (ة/ه)، فتُختزن كتابة واحدة بديلة لكل تطبيع مميز.
        Assert.Equal(1, result.AliasesAdded);

        var entry = await _db.PublicEntities
            .Include(e => e.Group).Include(e => e.Aliases)
            .AsNoTracking().SingleAsync();
        Assert.Equal(EntityStatusCatalog.Final, entry.Status);
        Assert.Equal("مديرية النقل والاقتصاد", entry.Group.CanonicalName);
        var alias = Assert.Single(entry.Aliases);
        Assert.Equal("مديرية الاقتصاد الوطني", alias.AliasText);
        Assert.Contains("import_entity_registry", _audit.Actions);

        // إعادة الاعتماد لنفس البند لا يكرر القيد (سلوك اتصالي آمن).
        var again = await _commitImport.CommitImportAsync(new ImportCommitRequest(new[]
        {
            new ImportCommitItemRequest(candidate.NormalizedName, "مديرية النقل والاقتصاد", "administration",
                "دمشق", "الفرع الرئيسي"),
        }), UserId(), "المدير");
        Assert.Equal(0, again.EntriesCreated);
        Assert.Equal(1, await _db.PublicEntities.CountAsync());
    }

    [PostgresFact]
    public async Task ImportCommit_UnknownNormalizedName_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _commitImport.CommitImportAsync(new ImportCommitRequest(new[]
            {
                new ImportCommitItemRequest("غير موجود", "غير موجود", "ministry", "دمشق", "الفرع الرئيسي"),
            }), UserId(), "المدير"));
    }

    // ── MoveEntry tests ──

    private async Task<(int groupId1, int entryId1, int groupId2, int entryId2)> SeedTwoGroupsForMoveAsync()
    {
        var dto1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var dto2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة سكن", "authority", "دمشق", "فرع التجهيز"), ManagerActor());
        return (dto1.GroupId, dto1.Id, dto2.GroupId, dto2.Id);
    }

    private async Task<(int groupId1, int entryId1, int groupId2, int entryId2)> SeedTwoGroupsSameBranchForFoldAsync()
    {
        var dto1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة التعليم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var dto2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة سكن", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        return (dto1.GroupId, dto1.Id, dto2.GroupId, dto2.Id);
    }

    private async Task SeedConflictEntryAsync(int groupId, string name, string governorate, string branch)
    {
        var conflictEntry = PublicEntityBuilder.Create()
            .WithGroup(groupId)
            .WithGovernorate(governorate)
            .WithBranchName(branch)
            .WithStatus(EntityStatusCatalog.Final)
            .WithCreatedBy(_managerId)
            .Build();
        _db.PublicEntities.Add(conflictEntry);
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task MoveEntry_ModeA_ReassignsGroupId()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        var result = await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor());

        Assert.Equal(g2, result.ToGroupId);
        Assert.Equal(g1, result.FromGroupId);

        var entry = await _db.PublicEntities.FindAsync(e1);
        Assert.Equal(g2, entry!.GroupId);
        Assert.Contains("move_entity_registry", _audit.Actions);

        var changeEvent = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(ActionKindCatalog.Move, changeEvent.ActionKind);
        Assert.Equal(e1, changeEvent.EntryId);
    }

    [PostgresFact]
    public async Task MoveEntry_FoldInto_MigratesRegistryLinksAndDeactivatesSource()
    {
        var (g1, e1, g2, e2) = await SeedTwoGroupsSameBranchForFoldAsync();
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = e1;
        doc.Interventions.Add(new DocumentIntervention
        {
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة التعليم",
            RegistryId = e1,
            ReceiptDate = new DateTime(2026, 8, 1),
            CreatedById = _lawyerId,
        });
        await _db.SaveChangesAsync();

        var result = await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(null, e2, null, null, null, null), ManagerActor());

        Assert.Equal(g2, result.ToGroupId);
        Assert.True(result.AffectedDocuments > 0);

        var sourceEntry = await _db.PublicEntities.FindAsync(e1);
        Assert.False(sourceEntry!.IsActive);

        var targetEntry = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Id == e2);
        Assert.Contains(targetEntry.Aliases, a => a.AliasText == "وزارة التعليم");

        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        Assert.Equal(e2, updatedRow!.RegistryId);

        // متدخل الجهة العامة يتبع نفس القيد بعد الطيّ (لا يبقى على قيد مُعطَّل).
        var intervention = await _db.DocumentInterventions.AsNoTracking().SingleAsync();
        Assert.Equal(e2, intervention.RegistryId);

        Assert.Contains("move_entity_registry", _audit.Actions);
    }

    [PostgresFact]
    public async Task MoveEntry_NeedsReview_Throws()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        var entry = await _db.PublicEntities.FindAsync(e1);
        entry!.NeedsReview = true;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_ConflictInTargetGroup_Throws()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        await SeedConflictEntryAsync(g2, "هيئة سكن", "دمشق", "الفرع الرئيسي");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_NoTarget_Throws()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(null, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_SendsHeadAlert()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor());
        await FlushAlertsAsync();

        var alert = await _db.HeadAlerts.Include(h => h.Recipients).SingleAsync();
        Assert.Contains("أُلحق بقيدكم فرع", alert.Message);
        Assert.Contains(alert.Recipients, r => r.UserId == _headDamascusId);
    }

    [PostgresFact]
    public async Task MoveAllEntries_ModeA_TransfersAllEntries()
    {
        var (g1, e1, g2, e2) = await SeedTwoGroupsForMoveAsync();
        var result = await _moveAllEntries.MoveAllEntriesAsync(
            new MoveAllEntriesRequest(g1, g2, null, null, null, null), ManagerActor());

        Assert.Equal(1, result.EntriesMoved);
        Assert.Equal(g2, result.TargetGroupId);

        var movedEntry = await _db.PublicEntities.FindAsync(e1);
        Assert.Equal(g2, movedEntry!.GroupId);

        Assert.Contains("move_all_entity_registry", _audit.Actions);
    }

    [PostgresFact]
    public async Task MoveAllEntries_ConflictInTarget_Throws()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        await SeedConflictEntryAsync(g2, "هيئة سكن", "دمشق", "الفرع الرئيسي");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveAllEntries.MoveAllEntriesAsync(new MoveAllEntriesRequest(g1, g2, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_SelfMoveFold_Throws()
    {
        var (g1, e1, _, _) = await SeedTwoGroupsForMoveAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(null, e1, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_NonExistentEntry_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(9999, new MoveEntryRequest(1, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_SameGroup_Throws()
    {
        var (g1, e1, _, _) = await SeedTwoGroupsForMoveAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g1, null, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveAllEntries_SameGroup_Throws()
    {
        var (g1, _, _, _) = await SeedTwoGroupsForMoveAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveAllEntries.MoveAllEntriesAsync(new MoveAllEntriesRequest(g1, g1, null, null, null, null), ManagerActor()));
    }

    [PostgresFact]
    public async Task MoveEntry_FoldParentEntry_Throws_AndLeavesParentUntouched()
    {
        // مصدر «جهة أم» يُطوى إلى قيد مطابق — الحارس يمنع قبل أي أثر.
        var sourceParent = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة النقل الأم", "ministry", "دمشق", "الجهة الأم", IsParentEntity: true), ManagerActor());
        var foldedTarget = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الإدارة العامة للنقل", "administration", "دمشق", "الجهة الأم"), ManagerActor());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(sourceParent.Id, new MoveEntryRequest(null, foldedTarget.Id, null, null, null, null), ManagerActor()));
        Assert.Contains("لا يُنقَل ولا يُطوى", ex.Message);

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == sourceParent.Id);
        Assert.True(stored.IsActive);
        Assert.Equal(sourceParent.GroupId, stored.GroupId);
        Assert.Equal(0, await _db.PublicEntityChangeEvents.CountAsync(e => e.ActionKind == ActionKindCatalog.Move));
    }

    [PostgresFact]
    public async Task MoveEntry_ReassignParentEntry_Throws_AndKeepsGroupId()
    {
        // نقل أمّ إلى هوية أخرى (وضع أ) — الحارس يمنع؛ لا «أمّين» في مجموعة ولا مجموعة بلا أمّ.
        var entry = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المديرية الأم", "administration", "دمشق", "الجهة الأم", IsParentEntity: true), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المديرية الهدف", "administration", "حمص", "فرع حمص"), ManagerActor());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _moveEntry.MoveEntryAsync(entry.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor()));

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == entry.Id);
        Assert.True(stored.IsActive);
        Assert.Equal(entry.GroupId, stored.GroupId);
    }

    [PostgresFact]
    public async Task MoveEntry_FoldBranchIntoParentTarget_StillAllowed()
    {
        // حدّية الحارس على المصدر فقط: طيّ فرع عادي إلى قيد «جهة أم» هدف يبقى مباحًا.
        var branch = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة التعليم", "ministry", "دمشق", "فرع المزة"), ManagerActor());
        var parentTarget = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة التعليم المطوِّرة", "ministry", "دمشق", "فرع المزة", IsParentEntity: true), ManagerActor());

        var result = await _moveEntry.MoveEntryAsync(
            branch.Id, new MoveEntryRequest(null, parentTarget.Id, null, null, null, null), ManagerActor());

        Assert.Equal(parentTarget.GroupId, result.ToGroupId);

        var source = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == branch.Id);
        Assert.False(source.IsActive);
        Assert.Contains("move_entity_registry", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_WithCoverageLabel_StoresLabel()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي", CoverageLabel: "تغطية دمشق"), ManagerActor());

        Assert.Equal("تغطية دمشق", dto.CoverageLabel);
        var stored = await _db.PublicEntities.FindAsync(dto.Id);
        Assert.Equal("تغطية دمشق", stored!.CoverageLabel);
    }

    [PostgresFact]
    public async Task Create_CoverageLabelExceeds150_Throws()
    {
        var longLabel = new string('أ', 151);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest(
                "هيئة جديدة", "authority", "دمشق", "الفرع الرئيسي", CoverageLabel: longLabel), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_CoverageLabelMatchesGovernorate_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest(
                "هيئة جديدة", "authority", "دمشق", "الفرع الرئيسي", CoverageLabel: "دمشق"), ManagerActor()));
    }

    [PostgresFact]
    public async Task Update_CoverageLabel_StoresLabel()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var updated = await _updateEntity.UpdateAsync(dto.Id, new UpdatePublicEntityRequest(
            null, null, null, null, null, null, null, CoverageLabel: "تغطية دمشق"), ManagerActor());
        Assert.Equal("تغطية دمشق", updated!.CoverageLabel);
    }

    [PostgresFact]
    public async Task Update_CoverageLabelMatchesGovernorate_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة جديدة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _updateEntity.UpdateAsync(dto.Id, new UpdatePublicEntityRequest(
                null, null, null, null, null, null, null, CoverageLabel: "دمشق"), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_CoverageLabelWithArabicDigits_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest(
                "هيئة جديدة", "authority", "دمشق", "الفرع الرئيسي", CoverageLabel: "تغطية ١٢٣"), ManagerActor()));
    }

    [PostgresFact]
    public async Task Create_CoverageLabelTrimmed()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الثقافة", "ministry", "دمشق", "الفرع الرئيسي", CoverageLabel: "  تغطية ثقافة  "), ManagerActor());
        Assert.Equal("تغطية ثقافة", dto.CoverageLabel);
    }

    [PostgresFact]
    public async Task MoveEntry_Fold_CreatesDocumentOccurrence()
    {
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var (g1, e1, g2, e2) = await SeedTwoGroupsSameBranchForFoldAsync();
        var entry1 = await _db.PublicEntities.FindAsync(e1);
        doc.ApplicantPublicEntities.First().RegistryId = e1;
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, e2, null, null, null, null), ManagerActor());

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Equal(OccurrenceSourceCatalog.System, occ.Source);
        Assert.Contains("نقل", occ.Details!);
    }

    [PostgresFact]
    public async Task MoveEntry_Fold_MigratesEntryDelegates()
    {
        var (g1, e1, g2, e2) = await SeedTwoGroupsSameBranchForFoldAsync();

        _db.Users.AddRange(
            new User { Username = "del.entry", FullName = "مندوب القيد", Role = UserRole.EntityManager, PortalEntryId = e1, PasswordHash = "x" },
            new User { Username = "del.group", FullName = "مندوب المجموعة", Role = UserRole.EntityManager, PortalGroupId = g1, PasswordHash = "x" });
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, e2, null, null, null, null), ManagerActor());

        // مندوب القيد المطوي يرحل إلى القيد الهدف وحده (لا تتوسّع رؤيته إلى الهوية).
        var entryDel = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "del.entry");
        Assert.Null(entryDel.PortalGroupId);
        Assert.Equal(e2, entryDel.PortalEntryId);

        // مندوب مجموعة المصدر بلا مساس (لا يُطوى على قيد واحد).
        var groupDel = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "del.group");
        Assert.Equal(g1, groupDel.PortalGroupId);
        Assert.Null(groupDel.PortalEntryId);
    }

    [PostgresFact]
    public async Task MoveEntry_ModeA_CreatesDocumentOccurrence()
    {
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        doc.ApplicantPublicEntities.First().RegistryId = e1;
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor());

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Equal(OccurrenceSourceCatalog.System, occ.Source);
        Assert.Contains("نقل", occ.Details!);
    }

    [PostgresFact]
    public async Task MoveEntry_OccurrenceDto_ExposesNarrativeAsDetailsText()
    {
        // انحدار الفجوة ب: السرد العربي المخزون نصًا حرًا يجب أن يصل الواجهة عبر
        // DetailsText (لا قاموس Details) — مع لاحقة المرجع «بموجب…».
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        doc.ApplicantPublicEntities.First().RegistryId = e1;
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, "قرار إداري", "123", "1/8/2026", null), ManagerActor());

        var loaded = await _db.Documents.Include(d => d.Occurrences).SingleAsync(d => d.Id == doc.Id);
        var dto = DocumentResponse.FromEntity(loaded, 2026);
        var occ = Assert.Single(dto.Occurrences);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Null(occ.Details);
        Assert.Contains("نقل", occ.DetailsText);
        Assert.Contains("بموجب", occ.DetailsText);
        Assert.Contains("123", occ.DetailsText);
    }

    [PostgresFact]
    public async Task MoveEntry_CreatesChangeEvent()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        // `RF-014`: صيغة السنة-أولًا غير المبطنة (`2026/1/1`) مرفوضة — نفس التاريخ بصيغة يوم/شهر.
        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, "admin_decision", "123", "1/1/2026", "ملاحظة"), ManagerActor());

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(e1, evt.EntryId);
        Assert.Equal(ActionKindCatalog.Move, evt.ActionKind);
        Assert.Equal("admin_decision", evt.DecreeKind);
        Assert.Equal("123", evt.DecreeNumber);
        var payload = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.Equal("ملاحظة", payload.GetProperty("note").GetString());
    }

    [PostgresFact]
    public async Task MoveAllEntries_CreatesChangeEvent()
    {
        var (g1, _, g2, _) = await SeedTwoGroupsForMoveAsync();
        await _moveAllEntries.MoveAllEntriesAsync(new MoveAllEntriesRequest(g1, g2, null, null, null, "نقل جماعي"), ManagerActor());

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(ActionKindCatalog.Move, evt.ActionKind);
        var payload = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.Equal("نقل جماعي", payload.GetProperty("note").GetString());
    }

    [PostgresFact]
    public async Task MoveEntry_DecreeDate_ParsesDayFirst_FreeText()
    {
        // انحدار: «1/8/2026» يجب أن تُفسَّر 1 آب (يوم/شهر) لا 8 كانون الثاني —
        // الصيغة ISO السابقة («2026/1/1») متناظرة وعمياء عن هذا الصنف.
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, "admin_decision", "123", "1/8/2026", null), ManagerActor());

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(new DateTime(2026, 8, 1), evt.DecreeDate);
    }

    [PostgresFact]
    public async Task MoveAllEntries_DecreeDate_ParsesDayFirst_FreeText()
    {
        var (g1, _, g2, _) = await SeedTwoGroupsForMoveAsync();
        await _moveAllEntries.MoveAllEntriesAsync(new MoveAllEntriesRequest(g1, g2, "admin_decision", "7", "1/8/2026", null), ManagerActor());

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(new DateTime(2026, 8, 1), evt.DecreeDate);
    }

    // ── الدمج N←1 (د5 §4) ──

    private async Task<(int survivorGroupId, int absorbedGroupId1, int absorbedGroupId2)> SeedThreeGroupsForMergeAsync()
    {
        var survivor = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "مديرية الصحة", "administration", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة الإغاثة", "authority", "حلب", "فرع حلب"), ManagerActor());
        return (survivor.GroupId, absorbed1.GroupId, absorbed2.GroupId);
    }

    [PostgresFact]
    public async Task PreviewMerge_ShowsCorrectBranchMapping()
    {
        var (sg, ag1, ag2) = await SeedThreeGroupsForMergeAsync();
        var preview = await _previewMerge.PreviewMergeAsync(new MergePreviewRequest(sg, new[] { ag1, ag2 }));

        Assert.Equal(2, preview.AbsorbedGroups.Count);
        Assert.Empty(preview.Warnings);
        Assert.True(preview.TotalAffectedDocuments >= 0);
    }

    [PostgresFact]
    public async Task PreviewMerge_SurvivorNotFound_Throws()
    {
        var (_, ag1, _) = await SeedThreeGroupsForMergeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _previewMerge.PreviewMergeAsync(new MergePreviewRequest(9999, new[] { ag1 })));
    }

    [PostgresFact]
    public async Task PreviewMerge_SelfMerge_Throws()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _previewMerge.PreviewMergeAsync(new MergePreviewRequest(sg, new[] { sg })));
    }

    [PostgresFact]
    public async Task PreviewMerge_EmptyAbsorbed_Throws()
    {
        var (sg, _, _) = await SeedThreeGroupsForMergeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _previewMerge.PreviewMergeAsync(new MergePreviewRequest(sg, Array.Empty<int>())));
    }

    [PostgresFact]
    public async Task CommitMerge_MigratesAndDeactivates()
    {
        var (sg, ag1, ag2) = await SeedThreeGroupsForMergeAsync();
        var doc = await SeedApplicantDocumentAsync("مديرية الصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == ag1);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var result = await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1, ag2 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        Assert.Equal(2, result.AbsorbedGroupsCount);
        Assert.True(result.TotalAffectedDocuments > 0);
        Assert.True(result.AliasesAdded > 0);

        var absorbedGroup1 = await _db.PublicEntityGroups.FindAsync(ag1);
        Assert.False(absorbedGroup1!.IsActive);

        var absorbedGroup2 = await _db.PublicEntityGroups.FindAsync(ag2);
        Assert.False(absorbedGroup2!.IsActive);

        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        var survivorEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == sg);
        Assert.Equal(survivorEntry.Id, updatedRow!.RegistryId);

        Assert.Contains("merge_entity_registry", _audit.Actions);
    }

    [PostgresFact]
    public async Task CommitMerge_CreatesChangeEvent()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(ActionKindCatalog.Merge, evt.ActionKind);
        Assert.Equal(sg, evt.GroupId);
        var payload = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.Equal(1, payload.GetProperty("entriesMigrated").GetInt32());
    }

    [PostgresFact]
    public async Task CommitMerge_SendsHeadAlert()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());
        await FlushAlertsAsync();

        var alerts = await _db.HeadAlerts.Include(h => h.Recipients).ToListAsync();
        Assert.Contains(alerts, a => a.Message.Contains("دمج"));
    }

    [PostgresFact]
    public async Task CommitMerge_CreatesDocumentOccurrences()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var doc = await SeedApplicantDocumentAsync("مديرية الصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == ag1);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Contains("دمج", occ.Details!);
    }

    [PostgresFact]
    public async Task CommitMerge_AddsAliases()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == ag1);
        var absorbedGroup = await _db.PublicEntityGroups.FindAsync(ag1);

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var survivorEntries = await _db.PublicEntities
            .Include(e => e.Aliases)
            .Where(e => e.GroupId == sg)
            .ToListAsync();

        Assert.Contains(survivorEntries.SelectMany(e => e.Aliases),
            a => a.AliasText == absorbedGroup!.CanonicalName);
    }

    [PostgresFact]
    public async Task CommitMerge_MigratesPriorAliasesOfAbsorbedEntry_ToSurvivor()
    {
        // جهة ممتصة قيدها يحمل اسمًا بديلًا سابقًا إضافه المستخدمون (يُحفظ حجّة للبحث).
        var survivor = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "مديرية الصحة", "administration", "دمشق", "الفرع الرئيسي",
            Aliases: new[] { "مصلحة الصحة المؤقتة" }), ManagerActor());

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(survivor.GroupId, new[] { absorbed.GroupId },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        // الاسم البديل السابق للقيد الممتص (المُلغى) يُرحَّل إلى القيد الهدف ليستمر البحث به.
        var survivorEntry = await _db.PublicEntities
            .Include(e => e.Aliases)
            .SingleAsync(e => e.GroupId == survivor.GroupId);
        Assert.Contains(survivorEntry.Aliases, a => a.AliasText == "مصلحة الصحة المؤقتة");
        Assert.Contains(survivorEntry.Aliases, a => a.AliasText == "مديرية الصحة");
    }

    [PostgresFact]
    public async Task CommitMerge_TotalAffectedDocs_CountsUnionOfNameMatchedAndRegistryMigrated()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();

        // ملف اسمُه مطابق للاسم الممتص لكنه غير مرتبط عبر RegistryId — لا يُلتقط إلا بالمزامنة
        // الاسمية (nameMatchedDocs)، فيُحتسب في العداد الموحّد (اتساق 7-و).
        var nameOnlyDoc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "مديرية الصحة", Governorate = "دمشق", Branch = "فرع الجهة" },
            },
        };
        nameOnlyDoc.Applicant = "مديرية الصحة - محافظة دمشق";
        _db.Documents.Add(nameOnlyDoc);
        await _db.SaveChangesAsync();

        var result = await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        // العداد يشمل الملف الملتقط بالمزامنة الاسمية ولو لم يكن مرتبطًا عبر RegistryId.
        Assert.True(result.TotalAffectedDocuments >= 1);
    }

    [PostgresFact]
    public async Task CommitMerge_MissingDecree_Throws()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _commitMerge.CommitMergeAsync(new MergeCommitRequest(sg, new[] { ag1 }), ManagerActor()));
        Assert.Contains("نوع المرجع", ex.Message);
    }

    [PostgresFact]
    public async Task CommitMerge_WithNewName_RenamesSurvivor()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                NewCanonicalName: "وزارة الصحة والسكان",
                DecreeKind: "قرار", DecreeNumber: "55", DecreeDate: "15/9/2026"), ManagerActor());

        var survivor = await _db.PublicEntityGroups.FindAsync(sg);
        Assert.Equal("وزارة الصحة والسكان", survivor!.CanonicalName);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync();
        Assert.Equal(ActionKindCatalog.Merge, evt.ActionKind);
        Assert.Equal("قرار", evt.DecreeKind);
        Assert.Equal("55", evt.DecreeNumber);
        var payload = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.True(payload.GetProperty("renamedSurvivor").GetBoolean());
        Assert.Equal("وزارة الصحة والسكان", payload.GetProperty("newCanonical").GetString());
    }

    [PostgresFact]
    public async Task CommitMerge_MigratesDelegates()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var delegateUser = new User
        {
            Username = "delegate_abs",
            FullName = "مندوب مديرية الصحة",
            Role = UserRole.EntityManager,
            PortalGroupId = ag1,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        Assert.Equal(sg, updated.PortalGroupId);
    }

    [PostgresFact]
    public async Task CommitMerge_WithNewName_SyncsSurvivorOwnDocs_ToNewName()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var survivorEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == sg);

        // ملف مرتطم بقيد الناجي نفسه (بلا أي ترحيل من جهة ممتصة) — الاسم القديم للناجي.
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "وزارة الصحة", Governorate = "دمشق", Branch = "فرع الجهة", RegistryId = survivorEntry.Id },
            },
        };
        doc.Applicant = "وزارة الصحة - محافظة دمشق";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                NewCanonicalName: "وزارة الصحة والسكان",
                DecreeKind: "قرار", DecreeNumber: "55", DecreeDate: "15/9/2026"), ManagerActor());

        var row = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(a => a.DocumentId == doc.Id);
        Assert.Equal("وزارة الصحة والسكان", row.Name);

        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        Assert.Equal("وزارة الصحة والسكان - محافظة دمشق", after.Applicant);
        // `PB-001`: البلوب مطبَّع.
        Assert.Contains("وزاره الصحه والسكان", after.SearchText);
        Assert.False(ArabicNameNormalizer.Normalize(after.SearchText)
            .Contains("وزارة الصحة -", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task CommitMerge_WithNewName_SyncsAbsorbedDocs_ToNewName()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == ag1);

        // ملف مرتطم بقيد الجهة الممتصة — اسمها القديم.
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "مديرية الصحة", Governorate = "دمشق", Branch = "فرع الجهة", RegistryId = absorbedEntry.Id },
            },
        };
        doc.Applicant = "مديرية الصحة - محافظة دمشق";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                NewCanonicalName: "وزارة الصحة والسكان",
                DecreeKind: "قرار", DecreeNumber: "56", DecreeDate: "16/9/2026"), ManagerActor());

        var row = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(a => a.DocumentId == doc.Id);
        Assert.Equal("وزارة الصحة والسكان", row.Name);

        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        Assert.Equal("وزارة الصحة والسكان - محافظة دمشق", after.Applicant);
        // `PB-001`: البلوب مطبَّع.
        Assert.Contains("وزاره الصحه والسكان", after.SearchText);
        Assert.DoesNotContain("مديريه الصحه", after.SearchText);
    }

    [PostgresFact]
    public async Task CommitMerge_MigratesEntryLevelDelegates()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == ag1);

        var delegateUser = new User
        {
            Username = "delegate_entry_abs",
            FullName = "مندوب قيد مديرية الصحة",
            Role = UserRole.EntityManager,
            PortalEntryId = absorbedEntry.Id,
            PortalGroupId = null,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        Assert.Null(updated.PortalGroupId);
        Assert.NotNull(updated.PortalEntryId);
        Assert.Equal(
            await _db.PublicEntities.Where(e => e.GroupId == sg).Select(e => e.Id).FirstOrDefaultAsync(),
            updated.PortalEntryId);
    }

    // بذر دمج متعدد الفروع: الناجية والممتصة كل منهما بقيدين (دمشق وحلب)،
    // فيُطوى كل قيد ممتصّ على قيد الناجي المطابق لفرعه.
    private async Task<(int survivorGroupId, int absorbedGroupId, int damascusSurvivorId, int aleppoSurvivorId, int damascusAbsorbedId, int aleppoAbsorbedId)>
        SeedTwoBranchMergeAsync()
    {
        var survivor = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة الصحة", "ministry", "دمشق", "فرع دمشق"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة الصحة", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("مديرية الصحة", "administration", "دمشق", "فرع دمشق"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("مديرية الصحة", "administration", "حلب", "فرع حلب"), ManagerActor());

        var sD = await _db.PublicEntities.FirstAsync(e => e.GroupId == survivor.GroupId && e.Governorate == "دمشق");
        var sA = await _db.PublicEntities.FirstAsync(e => e.GroupId == survivor.GroupId && e.Governorate == "حلب");
        var aD = await _db.PublicEntities.FirstAsync(e => e.GroupId == absorbed.GroupId && e.Governorate == "دمشق");
        var aA = await _db.PublicEntities.FirstAsync(e => e.GroupId == absorbed.GroupId && e.Governorate == "حلب");
        return (survivor.GroupId, absorbed.GroupId, sD.Id, sA.Id, aD.Id, aA.Id);
    }

    [PostgresFact]
    public async Task CommitMerge_MigratesEntryDelegatesByBranchMatch()
    {
        var (sg, ag, sD, sA, aD, aA) = await SeedTwoBranchMergeAsync();

        var damascusDelegate = new User
        {
            Username = "delegate_damascus_abs",
            FullName = "مندوب قيد دمشق",
            Role = UserRole.EntityManager,
            PortalEntryId = aD,
            PasswordHash = "x",
        };
        var aleppoDelegate = new User
        {
            Username = "delegate_aleppo_abs",
            FullName = "مندوب قيد حلب",
            Role = UserRole.EntityManager,
            PortalEntryId = aA,
            PasswordHash = "x",
        };
        _db.Users.AddRange(damascusDelegate, aleppoDelegate);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var d = await _db.Users.SingleAsync(u => u.Id == damascusDelegate.Id);
        var a = await _db.Users.SingleAsync(u => u.Id == aleppoDelegate.Id);
        // مندوبا القيود يبقيان على قيد واحد (لا توسيع إلى الهوية).
        Assert.Null(d.PortalGroupId);
        Assert.Equal(sD, d.PortalEntryId);
        Assert.Null(a.PortalGroupId);
        Assert.Equal(sA, a.PortalEntryId);
    }
    [PostgresFact]
    public async Task CommitMerge_EntryLevelDelegate_FallsBackToFirst_WhenNoBranchMatch()
    {
        // الممتصة فيها قيد (اللاذقية) بلا نظير في الناجية؛ فيسقط المندوب على أول قيد ناجٍ
        // (نفس قانون طيّ الملفات) — لكنه يبقى داخل المجموعة الهدف.
        var survivor = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة الصحة", "ministry", "دمشق", "فرع دمشق"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("مديرية الصحة", "administration", "اللاذقية", "فرع اللاذقية"), ManagerActor());
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        var survivorEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == survivor.GroupId);

        var delegateUser = new User
        {
            Username = "delegate_lattakia_abs",
            FullName = "مندوب قيد اللاذقية",
            Role = UserRole.EntityManager,
            PortalEntryId = absorbedEntry.Id,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(survivor.GroupId, new[] { absorbed.GroupId },
                DecreeKind: "قرار", DecreeNumber: "124", DecreeDate: "2/8/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        Assert.Null(updated.PortalGroupId);
        Assert.Equal(survivorEntry.Id, updated.PortalEntryId);
    }

    [PostgresFact]
    public async Task CommitMerge_GroupLevelDelegate_UnaffectedByBranchMapping()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var delegateUser = new User
        {
            Username = "delegate_group_abs",
            FullName = "مندوب مجموعتي",
            Role = UserRole.EntityManager,
            PortalGroupId = ag1,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "125", DecreeDate: "3/8/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        Assert.Equal(sg, updated.PortalGroupId);
    }

    [PostgresFact]
    public async Task CommitMerge_SelfMerge_Throws()
    {
        var (sg, _, _) = await SeedThreeGroupsForMergeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _commitMerge.CommitMergeAsync(
                new MergeCommitRequest(sg, new[] { sg },
                    DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor()));
    }

    [PostgresFact]
    public async Task CommitMerge_NeedsReviewOnAbsorbed_Throws()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == ag1);
        absorbedEntry.NeedsReview = true;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _commitMerge.CommitMergeAsync(
                new MergeCommitRequest(sg, new[] { ag1 },
                    DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor()));
        Assert.Contains("مراجعة", ex.Message);
    }

    [PostgresFact]
    public async Task CommitMerge_NeedsReviewOnSurvivor_Throws()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var survivorEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == sg);
        survivorEntry.NeedsReview = true;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _commitMerge.CommitMergeAsync(
                new MergeCommitRequest(sg, new[] { ag1 },
                    DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor()));
        Assert.Contains("مراجعة", ex.Message);
    }

    // ── سجل تغييرات الجهات (د5 §7) ──

    [PostgresFact]
    public async Task ChangeLog_FiltersByActionKindAndGovernorate()
    {
        var g1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة أ1", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var g2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة أ2", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await _moveEntry.MoveEntryAsync(g1.Id, new MoveEntryRequest(g2.GroupId, null, null, null, null, null), ManagerActor());
        var paged = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery("دمشق", "move", null, null, null, 1, 20), ManagerActor());
        Assert.True(paged.TotalCount >= 1);
        Assert.All(paged.Items, i => Assert.Equal("move", i.ActionKind));
    }

    [PostgresFact]
    public async Task ChangeLog_PaginationWorks()
    {
        var a1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ب1", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var b1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ب1-ت", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var a2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ب2", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var b2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ب2-ت", "ministry", "حلب", "فرع التجهيز 2"), ManagerActor());
        await _moveEntry.MoveEntryAsync(a1.Id, new MoveEntryRequest(b1.GroupId, null, null, null, null, null), ManagerActor());
        await _moveEntry.MoveEntryAsync(a2.Id, new MoveEntryRequest(b2.GroupId, null, null, null, null, null), ManagerActor());
        var p1 = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, null, null, null, 1, 1), ManagerActor());
        var p2 = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, null, null, null, 2, 1), ManagerActor());
        Assert.Single(p1.Items);
        Assert.Single(p2.Items);
        Assert.NotEqual(p1.Items[0].Id, p2.Items[0].Id);
    }

    [PostgresFact]
    public async Task ChangeLog_FilterByActorAndPeriod()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ج1", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var b = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ج1-ت", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await _moveEntry.MoveEntryAsync(a.Id, new MoveEntryRequest(b.GroupId, null, null, null, null, null), ManagerActor());
        var from = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");
        var to = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        var paged = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, _managerId, from, to, 1, 20), ManagerActor());
        Assert.True(paged.TotalCount >= 1);
        var byOther = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, 999999, from, to, 1, 20), ManagerActor());
        Assert.Equal(0, byOther.TotalCount);
    }

    [PostgresTheory]
    [InlineData("ليس تاريخا", null)]
    [InlineData(null, "32/13/2026")]
    [InlineData("غدًا", "أمس")]
    public async Task ChangeLog_InvalidPeriodFilter_ThrowsArgumentException(string? from, string? to)
    {
        // رفض صريح بدل التوسيع الصامت إلى بلا فلتر (قرار إداري على مجموعة موسعة خطأ).
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, null, from, to, 1, 20), ManagerActor()));
        Assert.Contains("غير صالح", ex.Message);
    }

    [PostgresFact]
    public async Task ChangeLog_ActorFilterNormalizingToEmpty_MatchesNothing()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ط1", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var b = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ط1-ت", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await _moveEntry.MoveEntryAsync(a.Id, new MoveEntryRequest(b.GroupId, null, null, null, null, null), ManagerActor());

        var all = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(null, null, null, null, null, 1, 20), ManagerActor());
        Assert.True(all.TotalCount >= 1);

        // "ـ" (تطويل) يُطبَّع إلى فراغ — فلتر بلا معنى يطابق لا شيء، لا الكل.
        var none = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20, Actor: "ـ"), ManagerActor());
        Assert.Equal(0, none.TotalCount);
    }

    [PostgresFact]
    public async Task ChangeLog_ExportProducesWorkbook()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة د", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await using var stream = await _exportChangeEvents.ExportChangeEventsAsync(new EntityChangeEventQuery(null, null, null, null, null, 1, 20), ManagerActor());
        var bytes = XlsxReader.ToArray(stream);
        Assert.True(bytes.Length > 100);
        Assert.Equal((byte)'P', bytes[0]); // PK zip header
        Assert.Equal((byte)'K', bytes[1]);
    }

    [PostgresFact]
    public async Task ChangeLog_Export_WritesSheetNameHeadersRowsAndAutoFilter()
    {
        // حارس محتوى حقيقي لمسار التصدير بعد مشاركته محرّك `WriteWorkbook` مع
        // تصدير البوابة: «إنه ملف zip» لا يكشف كسرًا في اسم الورقة ولا العناوين ولا
        // صفوف البيانات ولا مدى الفلتر — وكلها عقدٌ يلتزم به هذا المسار.
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحارس", "ministry", "حمص", "فرع حمص"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الهدف", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        // نقلٌ لا إنشاء: الحدث المسجَّل في سجل التغييرات هو النقل — الإنشاء وحده
        // لا يُسجّل صفًّا، فيبقى المصنّف بلا بيانات إن لم يُنفَّذ نقل.
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        await using var stream = await _exportChangeEvents.ExportChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20), ManagerActor());

        var sheetXml = XlsxReader.FirstSheetXml(stream);
        Assert.Equal("سجل التغييرات", XlsxReader.FirstSheetName(stream));
        Assert.Equal(
            new[] { "التاريخ", "الفاعل", "النوع", "الجهة", "المحافظة", "المرسوم", "التفاصيل" },
            XlsxReader.RowTexts(sheetXml, 0));

        // صفّ بيانات واحد على الأقل يتضمّن اسم الجهة والمحافظة (لا صفوفًا فارغة).
        var dataRow = XlsxReader.RowTexts(sheetXml, 1);
        Assert.Equal(7, dataRow.Count);
        Assert.Contains("جهة الحارس", dataRow);
        Assert.Contains("حمص", dataRow);

        // مدى الفلتر مشتقّ من عدد العناوين(=G) وعدد الصفوف المحققة(+1 للعناوين).
        Assert.Equal($"A1:G{1 + XlsxReader.DataRowCount(sheetXml)}", XlsxReader.AutoFilterReference(sheetXml));
    }

    // ── سجل التغييرات: الملخّص العربي القابل للعرض (إصلاح عرض PayloadJson الخام) ──

    [PostgresFact]
    public void ChangeLog_DtoExposesNoRawPayload()
    {
        // عقد أمني: الحمل الخام لا يغادر الخادم — أي إعادة لإضافة الحقل تكسر هذا الاختبار عمدًا.
        Assert.Null(typeof(EntityChangeEventDto).GetProperty("PayloadJson"));

        var dto = new EntityChangeEventDto(
            1, null, 2, "rename", "قرار", "77", "2026-08-01",
            9, "فاعل", "2026-08-01T00:00:00Z", "دمشق", "جهة",
            "إعادة تسمية", "ملخص", false);
        var json = System.Text.Json.JsonSerializer.Serialize(dto,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            });

        Assert.DoesNotContain("payload", json, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task ChangeEvents_AllWrittenKindsAreCatalogValid()
    {
        // نقطة الخنق TrackChangeEventAsync ترفض أي صنف خارج الكتالوج — هذا الاختبار
        // يثبت الحارس عبر عمليات كتابة متنوعة (نقل/إعادة تسمية) ثم يدقق الأصناف المخزّنة.
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحارس أ", "ministry", "دمشق", "فرع أ"), ManagerActor());
        var b = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحارس ب", "ministry", "دمشق", "فرع ب"), ManagerActor());
        await _moveEntry.MoveEntryAsync(a.Id, new MoveEntryRequest(b.GroupId, null, null, null, null, null), ManagerActor());
        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(b.GroupId, "جهة الحارس ب الجديدة", "قرار", "1", "1/8/2026"), ManagerActor());

        var kinds = _db.PublicEntityChangeEvents.Select(e => e.ActionKind).Distinct().ToList();

        Assert.NotEmpty(kinds);
        Assert.All(kinds, k => Assert.True(ActionKindCatalog.IsValid(k), $"kind: {k}"));
    }

    [PostgresFact]
    public async Task ChangeLog_SummaryShowsArabicMoveDetails_NotRawJson()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الملخص أ", "ministry", "دمشق", "فرع المصدر"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الملخص ب", "ministry", "دمشق", "فرع الهدف"), ManagerActor());
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, "move", null, null, null, 1, 20), ManagerActor());

        Assert.True(paged.TotalCount >= 1);
        var item = paged.Items.First(i => i.ActionKind == "move");
        Assert.Equal(ActionKindCatalog.ToLabel("move"), item.ActionKindLabel);
        Assert.Equal("نقل قيد", item.ActionKindLabel);
        Assert.Contains("تم نقل قيد من", item.SummaryAr);
        Assert.Contains("جهة الملخص أ", item.SummaryAr);
        Assert.Contains("جهة الملخص ب", item.SummaryAr);
        Assert.DoesNotContain("{", item.SummaryAr);
        Assert.DoesNotContain("\\u", item.SummaryAr);
    }

    [PostgresFact]
    public async Task ChangeLog_RenameSummaryShowsBeforeAfterAndDecree()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة التسمية القديمة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(dto.GroupId, "جهة التسمية الجديدة", "قرار", "77", "1/8/2026"), ManagerActor());

        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, "rename", null, null, null, 1, 20), ManagerActor());

        Assert.True(paged.TotalCount >= 1);
        var item = paged.Items.First(i => i.ActionKind == "rename");
        Assert.Equal("إعادة تسمية", item.ActionKindLabel);
        Assert.Contains("تم تعديل اسم الجهة من «جهة التسمية القديمة» إلى «جهة التسمية الجديدة»", item.SummaryAr);
        Assert.Contains("بموجب قرار رقم 77 بتاريخ 2026-08-01", item.SummaryAr);
    }

    [PostgresFact]
    public async Task ChangeLog_MergeSummaryShowsSurvivorAndAbsorbed()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var survivorName = (await _db.PublicEntityGroups.FindAsync(sg))!.CanonicalName;
        var absorbedName = (await _db.PublicEntityGroups.FindAsync(ag1))!.CanonicalName;
        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, "merge", null, null, null, 1, 20), ManagerActor());

        var item = paged.Items.First(i => i.ActionKind == "merge");
        Assert.Equal("دمج", item.ActionKindLabel);
        Assert.Contains($"تم دمج \"{absorbedName}\" مع \"{survivorName}\"", item.SummaryAr);
        Assert.Contains("بموجب قرار رقم 123", item.SummaryAr);
    }

    [PostgresFact]
    public void ChangeLog_SummaryDecodesEscapedUnicodePayload()
    {
        // يحاكي صفًّا مخزّنًا بالمُرمِّز الافتراضي (هروب \uXXXX): الملخّص يعرض عربيًا صريحًا.
        var escaped = System.Text.Json.JsonSerializer.Serialize(new
        {
            oldCanonicalNames = new[] { "مديرية الزراعة والإصلاح الزراعي" },
            newCanonical = "وزارة الزراعة",
        });
        Assert.Contains("\\u", escaped); // حارس: الفيكسشر مهروب فعلًا

        var summary = EntityChangeLogSummary.Build("merge", escaped, "قرار", "5", null);

        Assert.False(summary.IsDegraded);
        Assert.Contains("مديرية الزراعة والإصلاح الزراعي", summary.Summary);
        Assert.Contains("وزارة الزراعة", summary.Summary);
        Assert.DoesNotContain("\\u", summary.Summary);
    }

    [PostgresFact]
    public void ChangeLog_SummaryFallsBackToLabelOnCorruptPayload()
    {
        // التالف/الناقص موسوم التدهور؛ الفارغ تطبيع لا تدهور (لا تفاصيل متوقعة).
        var corrupt = EntityChangeLogSummary.Build("move", "{broken", null, null, null);
        Assert.Equal("نقل قيد", corrupt.Summary);
        Assert.True(corrupt.IsDegraded);

        var empty = EntityChangeLogSummary.Build("move", null, null, null, null);
        Assert.Equal("نقل قيد", empty.Summary);
        Assert.False(empty.IsDegraded);

        var missingKeys = EntityChangeLogSummary.Build("move", "{}", null, null, null);
        Assert.Equal("نقل قيد", missingKeys.Summary);
        Assert.True(missingKeys.IsDegraded);

        var unknownKind = EntityChangeLogSummary.Build("some-unknown-kind", "{}", null, null, null);
        Assert.Equal("some-unknown-kind", unknownKind.Summary);
        Assert.True(unknownKind.IsDegraded);
    }

    [PostgresFact]
    public async Task ChangeLog_ExportDetailsAreReadableArabic()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة التصدير أ", "ministry", "دمشق", "فرع المصدر"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة التصدير ب", "ministry", "دمشق", "فرع الهدف"), ManagerActor());
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        await using var stream = await _exportChangeEvents.ExportChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20), ManagerActor());

        var dataRow = XlsxReader.RowTexts(XlsxReader.FirstSheetXml(stream), 1);
        Assert.Equal(7, dataRow.Count);
        Assert.Equal("نقل قيد", dataRow[2]);
        Assert.Contains("تم نقل قيد من", dataRow[6]);
        Assert.DoesNotContain("{", dataRow[6]);
    }

    [PostgresFact]
    public async Task ChangeLog_FilterByActorNameMatchesFullName()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الاسم أ", "ministry", "دمشق", "فرع المصدر"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الاسم ب", "ministry", "دمشق", "فرع الهدف"), ManagerActor());
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20, Actor: "المدير"), ManagerActor());

        Assert.True(paged.TotalCount >= 1);
        Assert.All(paged.Items, i => Assert.Equal(_managerId, i.ActorUserId));
    }

    [PostgresFact]
    public async Task ChangeLog_FilterByActorNameMatchesUsername()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الدخول أ", "ministry", "دمشق", "فرع المصدر"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الدخول ب", "ministry", "دمشق", "فرع الهدف"), ManagerActor());
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20, Actor: "mgr"), ManagerActor());

        Assert.True(paged.TotalCount >= 1);
        Assert.All(paged.Items, i => Assert.Equal(_managerId, i.ActorUserId));
    }

    [PostgresFact]
    public async Task ChangeLog_UnknownActorNameReturnsEmpty()
    {
        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20, Actor: "اسم غير موجود إطلاقًا"), ManagerActor());

        Assert.Equal(0, paged.TotalCount);
    }

    [PostgresFact]
    public async Task ChangeLog_ArabicDigitsActorIdIsAccepted()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الرقم أ", "ministry", "دمشق", "فرع المصدر"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الرقم ب", "ministry", "دمشق", "فرع الهدف"), ManagerActor());
        await _moveEntry.MoveEntryAsync(source.Id, new MoveEntryRequest(target.GroupId, null, null, null, null, null), ManagerActor());

        var arabicDigits = string.Concat(_managerId.ToString().Select(c => (char)('٠' + (c - '0'))));
        var paged = await _listChangeEvents.ListChangeEventsAsync(
            new EntityChangeEventQuery(null, null, null, null, null, 1, 20, Actor: arabicDigits), ManagerActor());

        Assert.True(paged.TotalCount >= 1);
        Assert.All(paged.Items, i => Assert.Equal(_managerId, i.ActorUserId));
    }

    // ── قائمة المجموعات وتوحيد التسمية N←1 (المدير/المشرف) ──

    [PostgresFact]
    public async Task ListGroups_ReturnsGroupsOrderedWithCountsAndGovernorates()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مجموعة أ", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مجموعة ب", "authority", "حلب", "فرع حلب"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مجموعة أ", "ministry", "حمص", "فرع حمص"), ManagerActor());

        var paged = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(null, null, 1, 20), ManagerActor());
        Assert.True(paged.TotalCount >= 2);
        // مرتبة حسب CanonicalName
        Assert.True(string.Compare(paged.Items[0].CanonicalName, paged.Items[1].CanonicalName, StringComparison.Ordinal) <= 0);
        var groupA = paged.Items.First(g => g.CanonicalName == "جهة مجموعة أ");
        Assert.Equal(2, groupA.EntryCount);
        Assert.Contains("دمشق", groupA.Governorates);
        Assert.Contains("حمص", groupA.Governorates);
    }

    [PostgresFact]
    public async Task ListGroups_FiltersByQueryAndGovernorate()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var qPaged = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("النقل", null, 1, 20), ManagerActor());
        Assert.Single(qPaged.Items);
        Assert.Equal("وزارة النقل", qPaged.Items[0].CanonicalName);

        var govPaged = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(null, "حلب", 1, 20), ManagerActor());
        Assert.All(govPaged.Items, g => Assert.Contains("حلب", g.Governorates));
    }

    [PostgresFact]
    public async Task ListGroups_HeadSeesOnlyHisGovernorate()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة دمشق فقط", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة حلب فقط", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var damPaged = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(null, null, 1, 20), HeadDamascusActor());
        Assert.All(damPaged.Items, g => Assert.Contains("دمشق", g.Governorates));
        Assert.DoesNotContain(damPaged.Items, g => g.CanonicalName == "جهة حلب فقط");

        var alpPaged = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(null, null, 1, 20), HeadAleppoActor());
        Assert.All(alpPaged.Items, g => Assert.Contains("حلب", g.Governorates));
    }

    [PostgresFact]
    public async Task ListGroups_PaginationWorks()
    {
        for (int i = 0; i < 5; i++)
            await _createEntity.CreateAsync(new CreatePublicEntityRequest($"جهة ترقيم {i}", "ministry", "دمشق", $"فرع {i}"), ManagerActor());

        var p1 = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("جهة ترقيم", null, 1, 2), ManagerActor());
        var p2 = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("جهة ترقيم", null, 2, 2), ManagerActor());
        Assert.Equal(2, p1.Items.Count);
        Assert.Equal(2, p2.Items.Count);
        Assert.NotEqual(p1.Items[0].GroupId, p2.Items[0].GroupId);
        Assert.Equal(5, p1.TotalCount);
    }

    [PostgresFact]
    public async Task ListGroups_IncludeIdsForcesTargetGroupIntoPageRegardlessOfOrder()
    {
        // تُنبأ 5 جهات تُفرز أبجديًا: «جهة ترقيم 4» هي آخرها أبجديًا (كأعلى رقم) — أي خارج
        // الصفحة الأولى (perPage=2) عند الفرز التنازلي الطبيعي الصاعد.
        for (int i = 0; i < 5; i++)
            await _createEntity.CreateAsync(new CreatePublicEntityRequest($"جهة ترقيم {i}", "ministry", "دمشق", $"فرع {i}"), ManagerActor());

        var page = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("جهة ترقيم", null, 1, 2), ManagerActor());
        var all = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("جهة ترقيم", null, 1, 10), ManagerActor());
        var target = all.Items.First(g => g.CanonicalName == "جهة ترقيم 4");
        Assert.DoesNotContain(page.Items, g => g.GroupId == target.GroupId);

        // بما أن الهدف خارج الصفحة الأولى، يضمن IncludeIds حضوره دون كسر الفرز/الترقيم.
        var forced = await _listGroups.ListGroupsAsync(new EntityGroupListQuery("جهة ترقيم", null, 1, 2, IncludeIds: new[] { target.GroupId }), ManagerActor());
        Assert.Contains(forced.Items, g => g.GroupId == target.GroupId);
        Assert.Equal(page.Items.Count + 1, forced.Items.Count);
        Assert.Equal(page.TotalCount, forced.TotalCount);
    }

    [PostgresFact]
    public async Task ListGroups_IncludeIdsIgnoresNonExistentOrInactiveIds()
    {
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة نشطة أ", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());

        var result = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(null, null, 1, 20, IncludeIds: new[] { 999999 }), ManagerActor());
        Assert.Empty(result.Items.Where(g => g.GroupId == 999999));
    }

    private async Task<(int targetGroupId, int absorbedGroupId)> SeedTwoGroupsForUnifyAsync()
    {
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الجهة الموحدة الهدف", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الجهة الممتصة", "ministry", "حلب", "فرع حلب"), ManagerActor());
        return (target.GroupId, absorbed.GroupId);
    }

    [PostgresFact]
    public async Task PreviewUnify_ShowsTotalEntriesAndWarnings()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var preview = await _previewUnify.PreviewUnifyAsync(new UnifyNamesPreviewRequest(target, new[] { absorbed }));
        Assert.Equal("الجهة الموحدة الهدف", preview.TargetName);
        Assert.Single(preview.AbsorbedGroups);
        Assert.Equal(1, preview.TotalEntriesToMove);
    }

    [PostgresFact]
    public async Task PreviewUnify_ListsFoldsWithCounts()
    {
        // قيد مطابق حرفيًا (المحافظة/الفرع) في الهدف ← يُعرض كطي لا تعارضًا.
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة تعارض", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة تعارض ممتصة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);

        var doc = await SeedApplicantDocumentAsync("جهة تعارض ممتصة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var preview = await _previewUnify.PreviewUnifyAsync(new UnifyNamesPreviewRequest(target.GroupId, new[] { absorbed.GroupId }));
        Assert.Equal(0, preview.TotalEntriesToMove);
        Assert.Equal(1, preview.TotalEntriesFolded);
        var fold = Assert.Single(preview.FoldsToApply);
        Assert.Equal(absorbed.GroupId, fold.AbsorbedGroupId);
        Assert.Equal("جهة تعارض ممتصة", fold.AbsorbedGroupName);
        Assert.Equal("دمشق", fold.Governorate);
        Assert.Equal("الفرع الرئيسي", fold.BranchName);
        Assert.Equal(1, fold.LinkedDocumentCount);
        Assert.DoesNotContain(preview.Warnings, w => w.Contains("تعارض"));

        // الحالة الثانية: ممتصتان بنفس المفتاح والهدف يخلو منه ← محاكاة مطابقة للتنفيذ:
        // الأولى تُنقل (تضيف مفتاحها للمجموعة التجميعية) والثانية تُطوى عليها.
        var target2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة فارغة", "ministry", "دمشق", "فرع شاغر"), ManagerActor());
        var target2Entry = await _db.PublicEntities.SingleAsync(e => e.GroupId == target2.GroupId);
        await _updateEntity.UpdateAsync(target2Entry.Id, new UpdatePublicEntityRequest(null, null, null, null, null, null, IsActive: false), ManagerActor());
        var first = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الأولى", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var second = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الثانية", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var preview2 = await _previewUnify.PreviewUnifyAsync(new UnifyNamesPreviewRequest(target2.GroupId, new[] { first.GroupId, second.GroupId }));
        Assert.Equal(1, preview2.TotalEntriesToMove);
        Assert.Equal(1, preview2.TotalEntriesFolded);
        var fold2 = Assert.Single(preview2.FoldsToApply);
        Assert.Equal(second.GroupId, fold2.AbsorbedGroupId);
    }

    [PostgresFact]
    public async Task PreviewUnify_SelfUnify_Throws()
    {
        var (target, _) = await SeedTwoGroupsForUnifyAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => _previewUnify.PreviewUnifyAsync(new UnifyNamesPreviewRequest(target, new[] { target })));
    }

    [PostgresFact]
    public async Task PreviewUnify_EmptyAbsorbed_Throws()
    {
        var (target, _) = await SeedTwoGroupsForUnifyAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => _previewUnify.PreviewUnifyAsync(new UnifyNamesPreviewRequest(target, Array.Empty<int>())));
    }

    [PostgresFact]
    public async Task Unify_MovesEntriesAndDeactivatesGroupsAndLogsEvent()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var result = await _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }), ManagerActor());

        Assert.Equal(1, result.GroupsUnified);
        Assert.Equal(1, result.EntriesMoved);
        Assert.Equal(0, result.EntriesFolded);
        Assert.Equal(target, result.TargetGroupId);

        var absorbedGroup = await _db.PublicEntityGroups.FindAsync(absorbed);
        Assert.False(absorbedGroup!.IsActive);

        var movedEntry = await _db.PublicEntities.SingleAsync(e => e.Governorate == "حلب" && e.BranchName == "فرع حلب");
        Assert.Equal(target, movedEntry.GroupId);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == target);
        Assert.Equal(ActionKindCatalog.Unify, evt.ActionKind);
        var payloadEl = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        var oldNames = payloadEl.GetProperty("oldCanonicalNames").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("الجهة الممتصة", oldNames);
        Assert.Contains("unify_entity_names", _audit.Actions);
    }

    [PostgresFact]
    public async Task Unify_KeepsOldNamesAsSearchOnlyAliases()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        await _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }), ManagerActor());

        // الأسماء الممتصة تُحفظ أسماءً بديلة «للبحث فقط» على قيود الهدف الممتصة (المُنقلة)
        // كي يبقى البحث بالاسم القديم يجد الجهة بعد التوحيد.
        var movedEntry = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Governorate == "حلب" && e.BranchName == "فرع حلب");
        Assert.Contains(movedEntry.Aliases, a => a.AliasText == "الجهة الممتصة");
    }

    [PostgresFact]
    public async Task Unify_MatchingBranch_FoldsOntoSurvivor()
    {
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الموحدة الهدف", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الممتصة", "ministry", "دمشق", "الفرع الرئيسي",
            Aliases: new[] { "المصلحة المؤقتة" }), ManagerActor());
        _db.PublicEntities.Add(PublicEntityBuilder.Create()
            .WithGroup(absorbed.GroupId)
            .WithGovernorate("حلب")
            .WithBranchName("فرع حلب")
            .WithStatus(EntityStatusCatalog.Final)
            .WithCreatedBy(_managerId)
            .Build());
        await _db.SaveChangesAsync();

        var result = await _unifyNames.UnifyNamesAsync(
            new UnifyNamesRequest(target.GroupId, new[] { absorbed.GroupId }), ManagerActor());

        Assert.Equal(1, result.GroupsUnified);
        Assert.Equal(1, result.EntriesMoved);
        Assert.Equal(1, result.EntriesFolded);

        var foldedEntry = await _db.PublicEntities
            .Include(e => e.Aliases)
            .SingleAsync(e => e.Governorate == "دمشق" && e.BranchName == "الفرع الرئيسي" && e.GroupId == absorbed.GroupId);
        Assert.False(foldedEntry.IsActive);

        var survivor = await _db.PublicEntities
            .Include(e => e.Aliases)
            .SingleAsync(e => e.Governorate == "دمشق" && e.BranchName == "الفرع الرئيسي" && e.GroupId == target.GroupId);
        Assert.True(survivor.IsActive);
        Assert.Contains(survivor.Aliases, a => a.AliasText == "الجهة الممتصة");
        Assert.Contains(survivor.Aliases, a => a.AliasText == "الجهة الممتصة — دمشق / الفرع الرئيسي");
        Assert.Contains(survivor.Aliases, a => a.AliasText == "المصلحة المؤقتة");

        var movedEntry = await _db.PublicEntities.SingleAsync(e => e.Governorate == "حلب" && e.BranchName == "فرع حلب");
        Assert.Equal(target.GroupId, movedEntry.GroupId);

        var absorbedGroup = await _db.PublicEntityGroups.FindAsync(absorbed.GroupId);
        Assert.False(absorbedGroup!.IsActive);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == target.GroupId);
        var payloadEl = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.Equal(1, payloadEl.GetProperty("entriesFolded").GetInt32());
        Assert.Single(payloadEl.GetProperty("folds").EnumerateArray());
    }

    [PostgresFact]
    public async Task Unify_Fold_RepointsDocumentsAndDelegates()
    {
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الموحدة الهدف", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الممتصة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var foldedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        _db.PublicEntities.Add(PublicEntityBuilder.Create()
            .WithGroup(absorbed.GroupId)
            .WithGovernorate("حلب")
            .WithBranchName("فرع حلب")
            .WithStatus(EntityStatusCatalog.Final)
            .WithCreatedBy(_managerId)
            .Build());
        await _db.SaveChangesAsync();
        var movedEntry = await _db.PublicEntities.SingleAsync(e => e.Governorate == "حلب" && e.BranchName == "فرع حلب");

        // ملف مرتبط بالمطوي عبر الطرفين الكلاسيين (Applicant + Executed).
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "الجهة الممتصة", Governorate = "دمشق", Branch = "فرع الجهة", RegistryId = foldedEntry.Id },
            },
            ExecutedPublicEntities =
            {
                new ExecutedPublicEntity { EntityName = "الجهة الممتصة", EntityBranch = "فرع الجهة", Governorate = "دمشق", RegistryId = foldedEntry.Id },
            },
        };
        doc.Applicant = "الجهة الممتصة - محافظة دمشق";
        _db.Documents.Add(doc);

        // مندوب قيدي على المطوي + مندوب قيدي على المنقول
        _db.Users.AddRange(
            new User { Username = "del.folded", FullName = "مندوب المطوي", Role = UserRole.EntityManager, PortalEntryId = foldedEntry.Id, PasswordHash = "x" },
            new User { Username = "del.moved", FullName = "مندوب المنقول", Role = UserRole.EntityManager, PortalEntryId = movedEntry.Id, PasswordHash = "x" });
        await _db.SaveChangesAsync();

        var result = await _unifyNames.UnifyNamesAsync(
            new UnifyNamesRequest(target.GroupId, new[] { absorbed.GroupId }), ManagerActor());

        Assert.Equal(1, result.EntriesFolded);
        Assert.Equal(1, result.EntriesMoved);

        var survivor = await _db.PublicEntities.SingleAsync(e => e.GroupId == target.GroupId && e.IsActive && e.Governorate == "دمشق" && e.BranchName == "الفرع الرئيسي");

        var after = await _db.Documents.AsNoTracking()
            .Include(d => d.ApplicantPublicEntities)
            .Include(d => d.ExecutedPublicEntities)
            .SingleAsync(d => d.Id == doc.Id);
        Assert.Contains(after.ApplicantPublicEntities, a => a.RegistryId == survivor.Id);
        Assert.Contains(after.ExecutedPublicEntities, a => a.RegistryId == survivor.Id);
        Assert.Equal(survivor.Id, after.ApplicantRegistryId);

        // النص أُعيد بناؤه بالاسم الموحّد.
        // `PB-001`: البلوب مطبَّع.
        Assert.Contains("الجهه الموحده الهدف", after.SearchText);
        Assert.DoesNotContain("الجهه الممتصه", after.SearchText);

        // مندوب المطوي يرحل لقيد ناجيه وحده؛ مندوب المنقول يبقى على قيده (المنقول ما زال قيدًا صالحًا).
        var foldedDelegate = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "del.folded");
        Assert.Null(foldedDelegate.PortalGroupId);
        Assert.Equal(survivor.Id, foldedDelegate.PortalEntryId);

        var movedDelegate = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "del.moved");
        Assert.Equal(movedEntry.Id, movedDelegate.PortalEntryId);

        // وقوع entity-change للملف واحتسابه في العداد عبر الحمولة.
        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Equal(OccurrenceSourceCatalog.System, occ.Source);
        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == target.GroupId);
        var payloadEl = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(evt.PayloadJson);
        Assert.Equal(1, payloadEl.GetProperty("totalAffectedDocs").GetInt32());
        Assert.Contains("unify_entity_names", _audit.Actions);
    }

    [PostgresFact]
    public async Task Unify_TwoAbsorbedSameKey_MovesFirstFoldsSecond()
    {
        // الهدف بلا قيود نشطة: بركة الناجين تبدأ فارغة، فأول ممتصة (حسب ترتيب Distinct) تُنقل
        // وتُضاف للبركة، والثانية المطابقة تُطوى عليها — حتمية مرتبطة بترتيب الطلب.
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الموحدة", "ministry", "دمشق", "فرع شاغر"), ManagerActor());
        var targetEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == target.GroupId);
        await _updateEntity.UpdateAsync(targetEntry.Id, new UpdatePublicEntityRequest(null, null, null, null, null, null, IsActive: false), ManagerActor());
        var first = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الأولى", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var second = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الثانية", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var result = await _unifyNames.UnifyNamesAsync(
            new UnifyNamesRequest(target.GroupId, new[] { first.GroupId, second.GroupId }), ManagerActor());

        Assert.Equal(1, result.EntriesMoved);
        Assert.Equal(1, result.EntriesFolded);

        var survivor = await _db.PublicEntities
            .Include(e => e.Aliases)
            .SingleAsync(e => e.GroupId == target.GroupId && e.IsActive);
        // الأولى نُقلت (حملت اسمها بديلًا) والثانية طُويت عليها (حملت معياريها).
        Assert.Contains(survivor.Aliases, a => a.AliasText == "الهوية الأولى");
        Assert.Contains(survivor.Aliases, a => a.AliasText == "الهوية الثانية");

        // معكوس الترتيب يعكس الحتمية: من يُنقل يتبدّل.
        var target2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "الجهة الموحدة 2", "ministry", "دمشق", "فرع شاغر"), ManagerActor());
        var target2Entry = await _db.PublicEntities.SingleAsync(e => e.GroupId == target2.GroupId);
        await _updateEntity.UpdateAsync(target2Entry.Id, new UpdatePublicEntityRequest(null, null, null, null, null, null, IsActive: false), ManagerActor());
        var third = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الثالثة", "ministry", "حلب", "فرع حلب"), ManagerActor());
        var fourth = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهوية الرابعة", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var result2 = await _unifyNames.UnifyNamesAsync(
            new UnifyNamesRequest(target2.GroupId, new[] { fourth.GroupId, third.GroupId }), ManagerActor());

        Assert.Equal(1, result2.EntriesMoved);
        Assert.Equal(1, result2.EntriesFolded);

        var survivor2 = await _db.PublicEntities
            .Include(e => e.Aliases)
            .SingleAsync(e => e.GroupId == target2.GroupId && e.IsActive);
        Assert.Contains(survivor2.Aliases, a => a.AliasText == "الهوية الرابعة");
        Assert.Contains(survivor2.Aliases, a => a.AliasText == "الهوية الثالثة");
    }

    [PostgresFact]
    public async Task Unify_NeedsReview_Throws()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == absorbed);
        absorbedEntry.NeedsReview = true;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }), ManagerActor()));
    }

    [PostgresFact]
    public async Task Unify_SelfUnify_Throws()
    {
        var (target, _) = await SeedTwoGroupsForUnifyAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { target }), ManagerActor()));
    }

    [PostgresFact]
    public async Task ListEntriesByGroup_HeadSeesOnlyHisGovernorate()
    {
        var g1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة فروع", "ministry", "دمشق", "فرع دمشق 1"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة فروع", "ministry", "حلب", "فرع حلب 1"), ManagerActor());

        var damEntries = await _listGroupEntries.ListEntriesByGroupAsync(g1.GroupId, HeadDamascusActor());
        Assert.All(damEntries, e => Assert.Equal("دمشق", e.Governorate));
        Assert.Single(damEntries);

        var managerEntries = await _listGroupEntries.ListEntriesByGroupAsync(g1.GroupId, ManagerActor());
        Assert.Equal(2, managerEntries.Count);
    }

    [PostgresFact]
    public async Task Update_WithDecree_SucceedsAndStoresDecree()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مرسوم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var updated = await _updateEntity.UpdateAsync(dto.Id, new UpdatePublicEntityRequest(CanonicalName: "جهة مرسوم جديدة", DecreeKind: "مرسوم تشريعي", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());
        Assert.NotNull(updated);
        Assert.Equal("جهة مرسوم جديدة", updated!.CanonicalName);
        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal("مرسوم تشريعي", evt.DecreeKind);
        Assert.Equal("123", evt.DecreeNumber);
        Assert.NotNull(evt.DecreeDate);
        Assert.Equal(new DateTime(2026, 8, 1), evt.DecreeDate!.Value.Date);
    }

    [PostgresFact]
    public async Task Update_WithInvalidDecreeDate_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مرسوم 2", "ministry", "دمشق", "فرع 2"), ManagerActor());
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _updateEntity.UpdateAsync(dto.Id, new UpdatePublicEntityRequest(CanonicalName: "جهة مرسوم 2 جديدة", DecreeDate: "تاريخ فاسد"), ManagerActor()));
        Assert.Contains("تاريخ المرسوم", ex.Message);
    }

    [PostgresFact]
    public async Task Unify_WithDecree_SucceedsAndStoresDecree()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var result = await _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }, DecreeKind: "قرار وزاري", DecreeNumber: "99", DecreeDate: "15/3/2026"), ManagerActor());
        Assert.Equal(1, result.GroupsUnified);
        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal("قرار وزاري", evt.DecreeKind);
        Assert.Equal("99", evt.DecreeNumber);
        Assert.NotNull(evt.DecreeDate);
    }

    [PostgresFact]
    public async Task Unify_WithInvalidDecreeDate_Throws()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }, DecreeDate: "not-a-date-xyz"), ManagerActor()));
        Assert.Contains("تاريخ المرسوم", ex.Message);
    }

    [PostgresFact]
    public async Task Unify_WithArabicDigitsDecreeDate_Succeeds()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        // أرقام عربية-هندية ١٥/٣/٢٠٢٦
        var result = await _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }, DecreeDate: "١٥/٣/٢٠٢٦"), ManagerActor());
        Assert.Equal(1, result.GroupsUnified);
        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.NotNull(evt.DecreeDate);
    }

    [PostgresFact]
    public async Task Unify_NameSync_CreatesOccurrencesForAffectedDocuments()
    {
        var (target, absorbed) = await SeedTwoGroupsForUnifyAsync();
        var movedEntry = await _db.PublicEntities.SingleAsync(e => e.Governorate == "حلب" && e.BranchName == "فرع حلب");

        // ملف مرتبط بقيد الجهة الممتصة (RegistryId) وصف نصي يحمل الاسم الممتص
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "الجهة الممتصة", Governorate = "حلب", Branch = "فرع حلب", RegistryId = movedEntry.Id },
            },
        };
        doc.Applicant = "الجهة الممتصة - محافظة حلب";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        await _unifyNames.UnifyNamesAsync(new UnifyNamesRequest(target, new[] { absorbed }), ManagerActor());

        // وقعة entity-change أُنشئت للملف المتأثر (نص الاسم الممتص غدا التسمية الموحدة)
        var occ = await _db.DocumentOccurrences.SingleOrDefaultAsync(o => o.DocumentId == doc.Id);
        Assert.NotNull(occ);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ!.OccurrenceType);
        Assert.Equal(OccurrenceSourceCatalog.System, occ.Source);
        Assert.Contains("توحيد تسمية", occ.Details);
        // لا رابط مرسوم عائمًا «بموجب _ رقم _» — التوحيد بلا مرسوم (حقول اختيارية تُستقبل null)
        Assert.DoesNotContain("بموجب", occ.Details);

        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        Assert.Equal("الجهة الموحدة الهدف - محافظة حلب", after.Applicant);
    }

    [PostgresFact]
    public async Task FindSimilarToGroup_ReturnsFunctionalWordSuggestions()
    {
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة الاستثمار", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("هيئة الاستثمار والتجارة", "authority", "حلب", "فرع حلب"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مختلفة تماما لا علاقة", "authority", "دمشق", "فرع آخر"), ManagerActor());

        var resp = await _findSimilar.FindSimilarToGroupAsync(target.GroupId, 0.55, 10);
        Assert.Single(resp.Items);
        Assert.Equal("هيئة الاستثمار والتجارة", resp.Items[0].CanonicalName);
        Assert.True(resp.Items[0].Similarity >= 0.55);
    }

    [PostgresFact]
    public async Task ListGroups_IncludesLinkedDocumentCount()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة بعداد", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var entry = await _db.PublicEntities.SingleAsync(e => e.GroupId == dto.GroupId);

        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "applicant",
            ApplicantPublicEntities =
            {
                new ApplicantPublicEntity { Name = "جهة بعداد", Governorate = "دمشق", Branch = "الفرع الرئيسي", RegistryId = entry.Id },
            },
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();

        var result = await _listGroups.ListGroupsAsync(new EntityGroupListQuery(Q: "جهة بعداد", Governorate: null), ManagerActor());
        var item = result.Items.Single(g => g.GroupId == dto.GroupId);
        Assert.Equal(1, item.LinkedDocumentCount);
    }

    [PostgresFact]
    public async Task ProposeEdit_ByLawyer_SucceedsWithoutAlert()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة قابلة للاقتراح", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var proposed = await _proposeEdit.ProposeEditAsync(dto.Id, new ProposeEditRequest(CanonicalName: "جهة مقترحة جديدة"), LawyerActor());
        Assert.NotNull(proposed);
        Assert.Equal("جهة مقترحة جديدة", proposed!.CanonicalName);
        Assert.True(proposed.NeedsReview);
        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal(ActionKindCatalog.Propose, evt.ActionKind);
        Assert.Equal(dto.Id, evt.EntryId);
        // R2 متقاعد: لا تنبيه اقتراح تعديل.
        Assert.Empty(await _db.HeadAlerts.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task ProposeEdit_ByNonLawyer_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة أخرى", "ministry", "دمشق", "فرع 2"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _proposeEdit.ProposeEditAsync(dto.Id, new ProposeEditRequest(CanonicalName: "تعديل"), ManagerActor()));
    }

    [PostgresFact]
    public async Task ProposeEdit_DuplicateBranch_Throws()
    {
        var dto1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مكررة فروع", "ministry", "دمشق", "فرع 1"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة مكررة فروع", "ministry", "دمشق", "فرع 2"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() => _proposeEdit.ProposeEditAsync(dto1.Id, new ProposeEditRequest(BranchName: "فرع 2"), LawyerActor()));
    }

    [PostgresFact]
    public async Task ProposeEdit_LawyerExplicitIsParentEntity_Throws_AndLeavesEntryUntouched()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة ثابتة", "ministry", "دمشق", "فرع المزة"), ManagerActor());

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _proposeEdit.ProposeEditAsync(dto.Id, new ProposeEditRequest(CanonicalName: "جهة ترقية", IsParentEntity: true), LawyerActor()));
        Assert.Equal("لا يُغيَّر وضع «الجهة الأم» عبر الاقتراحات — للإدارة فقط", ex.Message);

        // الحارس قبل أي كتابة: لا ترقية ولا اقتراح ولا حدث.
        var stored = await _db.PublicEntities.Include(e => e.Group).AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.IsParentEntity);
        Assert.False(stored.NeedsReview);
        Assert.Equal("جهة ثابتة", stored.Group.CanonicalName);
        Assert.Equal(0, await _db.PublicEntityChangeEvents.CountAsync(e => e.ActionKind == ActionKindCatalog.Propose));
    }

    [PostgresFact]
    public async Task ProposeEdit_LawyerRenameToDefaultBranchName_KeepsParentFlagFalse()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة تغيير فرع", "ministry", "دمشق", "فرع المزة"), ManagerActor());

        var proposed = await _proposeEdit.ProposeEditAsync(
            dto.Id, new ProposeEditRequest(BranchName: "الجهة الأم"), LawyerActor());

        Assert.NotNull(proposed);
        Assert.Equal("الجهة الأم", proposed!.BranchName);
        Assert.True(proposed.NeedsReview);

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        // تجميد العلم: طلب فرع افتراضي لا يرقّي القيد.
        Assert.False(stored.IsParentEntity);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.ActionKind == ActionKindCatalog.Propose);
        Assert.Equal(dto.Id, evt.EntryId);
    }

    [PostgresFact]
    public async Task ProposeEdit_OnParentEntry_WithoutFlag_Succeeds_AndKeepsParent()
    {
        // حدّية: اقتراح على قيد أمّ (دون طلب تغيير الوضع) مقبول، ويبقى قيدًا أمًّا
        // — التجميد يحفظ الاتجاهين (لا ترقية ولا تخفيض) عبر الاقتراحات.
        var entryId = await SeedParentEntityAsync("وزارة الأم المقترح عليها", "دمشق", "الفرع الرئيسي");

        var proposed = await _proposeEdit.ProposeEditAsync(
            entryId, new ProposeEditRequest(CanonicalName: "وزارة الأم (تعديل مقترح)"), LawyerActor());

        Assert.NotNull(proposed);
        Assert.Equal("وزارة الأم (تعديل مقترح)", proposed!.CanonicalName);

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == entryId);
        Assert.True(stored.IsParentEntity);
        Assert.True(stored.NeedsReview);
    }

    // ── إعادة تسمية هوية أم (أ2) ──

    [PostgresFact]
    public async Task RenameGroup_RenamesAndSyncsTexts()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("وزارة النقل", "دمشق");

        var result = await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(dto.GroupId, "وزارة المواصلات", "قرار", "77", "10/5/2026"), ManagerActor());

        Assert.Equal("وزارة المواصلات", result.NewCanonicalName);
        Assert.Equal("وزارة النقل", result.OldCanonicalName);
        Assert.True(result.AffectedDocuments > 0);

        var group = await _db.PublicEntityGroups.FindAsync(dto.GroupId);
        Assert.Equal("وزارة المواصلات", group!.CanonicalName);

        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal(ActionKindCatalog.Rename, evt.ActionKind);
        Assert.Equal("قرار", evt.DecreeKind);
        Assert.NotNull(evt.DecreeDate);

        Assert.Contains("rename_public_entity_group", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_SavesOldNameAsAlias()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("الهيئة العامة للطيران", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(dto.GroupId, "الهيئة العامة للطيران المدني", "مرسوم", "5", "1/1/2026"), ManagerActor());

        var entries = await _db.PublicEntities.Include(e => e.Aliases).Where(e => e.GroupId == dto.GroupId).ToListAsync();
        Assert.Contains(entries.SelectMany(e => e.Aliases), a => a.AliasText == "الهيئة العامة للطيران");
    }

    [PostgresFact]
    public async Task RenameGroup_MissingDecree_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة بدون مرسوم", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _renameGroup.RenameGroupAsync(new RenameGroupRequest(dto.GroupId, "اسم جديد", "", "1", "1/1/2026"), ManagerActor()));
        Assert.Contains("نوع المرجع", ex.Message);
    }

    [PostgresFact]
    public async Task RenameGroup_ByHead_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحوكمة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _renameGroup.RenameGroupAsync(new RenameGroupRequest(dto.GroupId, "اسم محظور", "قرار", "1", "1/1/2026"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task RenameGroup_NeedsReview_Throws()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة بانتظار المراجعة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var entry = await _db.PublicEntities.FirstAsync(e => e.GroupId == dto.GroupId);
        entry.NeedsReview = true;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _renameGroup.RenameGroupAsync(new RenameGroupRequest(dto.GroupId, "اسم جديد", "قرار", "1", "1/1/2026"), ManagerActor()));
        Assert.Contains("مراجعة", ex.Message);
    }

    // ── الحلول: الإلغاء والاستبدال (أ4) ──

    [PostgresFact]
    public async Task AbolishAndReplace_CreatesNewAndMovesLinks()
    {
        var absorbed1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المؤسسة القديمة أ", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المؤسسة القديمة ب", "authority", "حلب", "فرع حلب"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("المؤسسة القديمة أ", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed1.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed1.GroupId, absorbed2.GroupId },
                "المؤسسة الجديدة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "200", DecreeDate: "20/6/2026"), ManagerActor());

        Assert.True(result.NewGroupId > 0);
        Assert.Equal(2, result.AbolishedGroups);

        var oldGroup1 = await _db.PublicEntityGroups.FindAsync(absorbed1.GroupId);
        Assert.False(oldGroup1!.IsActive);

        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        var newEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == result.NewGroupId);
        Assert.Equal(newEntry.Id, updatedRow!.RegistryId);

        var evt = await _db.PublicEntityChangeEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal(ActionKindCatalog.Abolish, evt.ActionKind);
        Assert.Equal("قرار", evt.DecreeKind);

        Assert.Contains("abolish_and_replace_entity", _audit.Actions);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_MissingDecree_Throws()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحل أ", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _abolishAndReplace.AbolishAndReplaceAsync(
                new AbolishAndReplaceRequest(new[] { absorbed.GroupId }, "جهة جديدة", "authority", "دمشق"), ManagerActor()));
        Assert.Contains("نوع المرجع", ex.Message);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_ByHead_Throws()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة الحل ب", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _abolishAndReplace.AbolishAndReplaceAsync(
                new AbolishAndReplaceRequest(new[] { absorbed.GroupId }, "جهة جديدة", "authority", "دمشق",
                    DecreeKind: "قرار", DecreeNumber: "1", DecreeDate: "1/1/2026"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task AbolishAndReplace_MigratesDelegates()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة المناديب", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var delegateUser = new User
        {
            Username = "delegate_abol",
            FullName = "مندوب الجهة الملغاة",
            Role = UserRole.EntityManager,
            PortalGroupId = absorbed.GroupId,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(new[] { absorbed.GroupId }, "الجهة البديلة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "9", DecreeDate: "3/4/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        Assert.Equal(result.NewGroupId, updated.PortalGroupId);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_MigratesEntryLevelDelegates()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة المناديب قيد", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == absorbed.GroupId);

        var delegateUser = new User
        {
            Username = "delegate_entry_abol",
            FullName = "مندوب قيد الجهة الملغاة",
            Role = UserRole.EntityManager,
            PortalEntryId = absorbedEntry.Id,
            PortalGroupId = null,
            PasswordHash = "x",
        };
        _db.Users.Add(delegateUser);
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(new[] { absorbed.GroupId }, "الجهة البديلة القيد", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "9", DecreeDate: "3/4/2026"), ManagerActor());

        var updated = await _db.Users.SingleAsync(u => u.Id == delegateUser.Id);
        // مندوب القيد يبقى على قيد واحد داخل الهوية الجديدة (لا توسيع إلى كل قيودها).
        Assert.Null(updated.PortalGroupId);
        Assert.NotNull(updated.PortalEntryId);
        var entryGroupId = await _db.PublicEntities
            .Where(e => e.Id == updated.PortalEntryId!.Value)
            .Select(e => e.GroupId)
            .SingleAsync();
        Assert.Equal(result.NewGroupId, entryGroupId);
    }

    [PostgresFact]
    public async Task AbolishPreview_CountsEntryLevelDelegates()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest("جهة العدادة قيد", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbedEntry = await _db.PublicEntities.FirstAsync(e => e.GroupId == absorbed.GroupId);

        _db.Users.AddRange(
            new User { Username = "d_group", FullName = "مندوب مجموعة", Role = UserRole.EntityManager, PortalGroupId = absorbed.GroupId, PasswordHash = "x" },
            new User { Username = "d_entry", FullName = "مندوب قيد", Role = UserRole.EntityManager, PortalEntryId = absorbedEntry.Id, PortalGroupId = null, PasswordHash = "x" });
        await _db.SaveChangesAsync();

        var preview = await _previewAbolishAndReplace.PreviewAbolishAndReplaceAsync(
            new AbolishReplacePreviewRequest(new[] { absorbed.GroupId }));

        Assert.Equal(2, preview.DelegatesToReassign);
    }

    // ── مزامنة لقطات الاستئنافات عند حلول / دمج / إعادة تسمية الجهات العامة ──

    private async Task<DocumentAppeal> SeedAppealAsync(
        int documentId,
        List<AppealPartyDto> appellants,
        List<AppealPartyDto> appellees)
    {
        var appeal = new DocumentAppeal
        {
            DocumentId = documentId,
            Direction = AppealDirectionCatalog.Appellants,
            Status = AppealStatusCatalog.Pending,
            AppellantsJson = AppealSnapshotSerializer.SerializeParties(appellants),
            AppelleesJson = AppealSnapshotSerializer.SerializeParties(appellees),
            CreatedById = _lawyerId,
        };
        _db.DocumentAppeals.Add(appeal);
        await _db.SaveChangesAsync();
        return appeal;
    }

    private static AppealPartyDto EntityParty(string kind, int partyId, string name)
        => new(kind, partyId, name);

    [PostgresFact]
    public async Task AbolishAndReplace_UpdatesFileAndAppealSnapshots()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المركز الوطني للصحة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("المركز الوطني للصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id, "المركز الوطني للصحة") },
            new List<AppealPartyDto>());

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "هيئة الصحة العامة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "300", DecreeDate: "21/6/2026"), ManagerActor());

        // الاسم في صف الطالب حُلّ مباشرة بالاسم الجديد
        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        Assert.Equal("هيئة الصحة العامة", updatedRow!.Name);

        // لقطة الاستئناف حُلّت باسم الجهة الجديدة
        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Single(parties);
        Assert.Equal("هيئة الصحة العامة", parties[0].Name);

        Assert.Contains("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_UpdatesPublicInterventionWhenItIsTheOnlyLink()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المركز الوطني للصحة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("ملف بلا ربط طرفي", "دمشق");
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);

        // المتدخل الجهة العامة هو الرابط الوحيد للقيد في الملف (لا صف طالب/منفذ عليه مربوط).
        var intervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "المركز الوطني للصحة",
            RegistryId = absorbedEntry.Id,
            CreatedById = _lawyerId,
        };
        _db.DocumentInterventions.Add(intervention);
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto>
            {
                EntityParty("intervention", intervention.Id, "المركز الوطني للصحة"),
            },
            new List<AppealPartyDto>());

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "هيئة الصحة العامة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "305", DecreeDate: "26/6/2026"), ManagerActor());

        var updated = await _db.DocumentInterventions.FindAsync(intervention.Id);
        var newParent = await _db.PublicEntities.SingleAsync(
            e => e.GroupId == result.NewGroupId && e.IsParentEntity);
        Assert.Equal("هيئة الصحة العامة", updated!.EntityName);
        Assert.Equal(newParent.Id, updated.RegistryId);

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Equal("هيئة الصحة العامة", Assert.Single(parties).Name);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_UpdatesInterventionWhenDocumentAlsoHasLinkedPartyRow()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المركز الوطني للصحة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("المركز الوطني للصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;

        var intervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "المركز الوطني للصحة",
            RegistryId = absorbedEntry.Id,
            EntityBranch = "فرع قديم",
            Governorate = "حلب",
            CreatedById = _lawyerId,
        };
        _db.DocumentInterventions.Add(intervention);
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "هيئة الصحة العامة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "306", DecreeDate: "27/6/2026"), ManagerActor());

        var updated = await _db.DocumentInterventions.FindAsync(intervention.Id);
        var newParent = await _db.PublicEntities.SingleAsync(
            e => e.GroupId == result.NewGroupId && e.IsParentEntity);
        Assert.Equal("هيئة الصحة العامة", updated!.EntityName);
        Assert.Equal(newParent.Id, updated.RegistryId);
        Assert.Equal(newParent.BranchName, updated.EntityBranch);
        Assert.Equal("دمشق", updated.Governorate);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_CorruptedAppealSnapshot_SkipsSyncWithAuditAndKeepsOriginal()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "جهة اللقطة التالفة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("جهة اللقطة التالفة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id, "جهة اللقطة التالفة") },
            new List<AppealPartyDto>());

        // إتلاف اللقطة مباشرة في القاعدة (لا يمكن إنتاجها عبر المسارات المُتحقَّق منها).
        const string corrupted = "{bad json";
        appeal.AppellantsJson = corrupted;
        await _db.SaveChangesAsync();

        await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "هيئة اللقطة البديلة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "310", DecreeDate: "24/6/2026"), ManagerActor());

        // الملف حُلّ؛ اللقطة التالفة بقيت كما هي مع واقعة تخطٍّ بدل الصمت.
        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        Assert.Equal("هيئة اللقطة البديلة", updatedRow!.Name);

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        Assert.Equal(corrupted, updatedAppeal!.AppellantsJson);
        Assert.Contains("appeal_entity_sync_skipped", _audit.Actions);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_NameSnapshot_DifferingFromCanonical()
    {
        // الثغرة: اسم اللقطة المخزَّن يختلف عن الاسم المعياري المُلغى — يجب أن يُحدَّث مباشرة
        // لأن التقاط الملف يتم بالـ RegistryId وليس بمطابقة الاسم.
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "مصلحة الضرائب العامة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("مصلحة الضرائب", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id, "مصلحة الضرائب") },
            new List<AppealPartyDto>());

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "الهيئة الضريبية الوطنية", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "301", DecreeDate: "22/6/2026"), ManagerActor());

        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        Assert.Equal("الهيئة الضريبية الوطنية", updatedRow!.Name);

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Single(parties);
        Assert.Equal("الهيئة الضريبية الوطنية", parties[0].Name);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_SingleGroup_IsAllowedAndMovesLinks()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "جهة واحدة للحل", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("جهة واحدة للحل", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "الجهة البديلة الوحيدة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "302", DecreeDate: "23/6/2026"), ManagerActor());

        Assert.Equal(1, result.AbolishedGroups);
        var updatedRow = await _db.ApplicantPublicEntities.FindAsync(row.Id);
        var newEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == result.NewGroupId);
        Assert.Equal(newEntry.Id, updatedRow!.RegistryId);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_AppealEmptyJson_StaysUnchanged()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "جهة لقطة فارغة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("جهة لقطة فارغة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        // لقطة بلا أطراف ([] أو فارغة)
        var appeal = await SeedAppealAsync(doc.Id, new List<AppealPartyDto>(), new List<AppealPartyDto>());

        await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "الجهة الجديدة الفارغة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "303", DecreeDate: "24/6/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        Assert.Equal("[]", updatedAppeal!.AppellantsJson);
        Assert.Equal("[]", updatedAppeal.AppelleesJson);
        // لا يُكتب سجل تدقيق للمزامنة لأن لا تغيير
        Assert.DoesNotContain("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_AppealNoMatch_StaysUnchanged()
    {
        var absorbed = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "جهة المنفذة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("جهة المنفذة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        // طرف آخر في اللقطة غير مطابق (معرّف صف وصلة مختلف / شخص طبيعي) — يبقى كما هو
        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id + 1000, "شركة البناء الحديثة") },
            new List<AppealPartyDto>());

        await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed.GroupId },
                "الجهة الجديدة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "304", DecreeDate: "25/6/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Single(parties);
        Assert.Equal("شركة البناء الحديثة", parties[0].Name);
        Assert.DoesNotContain("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_UpdatesAppealSnapshots()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("وزارة النقل", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id, "وزارة النقل") },
            new List<AppealPartyDto>());

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "وزارة النقل والمواصلات",
                DecreeKind: "قرار", DecreeNumber: "105", DecreeDate: "5/7/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Single(parties);
        Assert.Equal("وزارة النقل والمواصلات", parties[0].Name);

        Assert.Contains("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_UpdatesPublicInterventionInAppealSnapshots()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("مديرية الصحة", "دمشق");

        // متدخل جهة عامة: يُخزَّن بنوع `intervention` في لقطة الأطراف (لا executed-public).
        var intervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة الصحة",
            CreatedById = _lawyerId,
        };
        _db.DocumentInterventions.Add(intervention);
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto>
            {
                EntityParty("intervention", intervention.Id, "وزارة الصحة"),
            },
            new List<AppealPartyDto>());

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "وزارة الصحة والسكان",
                DecreeKind: "قرار", DecreeNumber: "107", DecreeDate: "7/7/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Equal("وزارة الصحة والسكان", Assert.Single(parties).Name);
        Assert.Contains("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_LeavesNaturalInterventionNameUnchanged()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة الصحة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        // صف طرف مطابق بالاسم القديم كي يدخل الملف في `affectedDocs` وتعمل المزامنة فعلًا؛
        // بدونه كانت المزامنة تعود مبكرًا فيكون اختبار المتدخل الطبيعي أجوف.
        var doc = await SeedApplicantDocumentAsync("وزارة الصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities
            .SingleAsync(a => a.DocumentId == doc.Id);

        // متدخل طبيعي اسمه الثلاثي لا يُستبدل باسم الجهة العامة عند إعادة تسميتها.
        var intervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.Natural,
            Name = "وزارة الصحة",
            Father = "خالد",
            Family = "الخطيب",
            CreatedById = _lawyerId,
        };
        _db.DocumentInterventions.Add(intervention);
        await _db.SaveChangesAsync();

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto>
            {
                EntityParty("applicant-entity", row.Id, "وزارة الصحة"),
                EntityParty("intervention", intervention.Id, "وزارة الصحة خالد الخطيب"),
            },
            new List<AppealPartyDto>());

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "وزارة الصحة والسكان",
                DecreeKind: "قرار", DecreeNumber: "108", DecreeDate: "8/7/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        // المزامنة عملت فعلًا: صف الطرف تغيّر.
        Assert.Contains(parties, p => p.Kind == "applicant-entity" && p.Name == "وزارة الصحة والسكان");
        // والمتدخل الطبيعي بقي باسمه الثلاثي.
        Assert.Contains(parties, p =>
            p.Kind == "intervention" && p.PartyId == intervention.Id && p.Name == "وزارة الصحة خالد الخطيب");
    }

    [PostgresFact]
    public async Task RenameGroup_DecidedAppeal_StaysHistorical()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("وزارة النقل", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("applicant-entity", row.Id, "وزارة النقل") },
            new List<AppealPartyDto>());
        appeal.Status = AppealStatusCatalog.Decided;
        appeal.DecisionDate = new DateTime(2026, 7, 5);
        await _db.SaveChangesAsync();
        var originalJson = appeal.AppellantsJson;

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "وزارة النقل والمواصلات",
                DecreeKind: "قرار", DecreeNumber: "106", DecreeDate: "6/7/2026"), ManagerActor());

        var unchanged = await _db.DocumentAppeals.FindAsync(appeal.Id);
        Assert.Equal(originalJson, unchanged!.AppellantsJson);
        Assert.DoesNotContain("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_ExecutedParty_UpdatesAppealSnapshots()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "بلدية دمشق", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة الإنشاءات",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            ExecutedPublicEntities =
            {
                new ExecutedPublicEntity { EntityName = "بلدية دمشق", EntityBranch = "المركزي", Governorate = "دمشق" },
            },
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        var executedRow = await _db.ExecutedPublicEntities.SingleAsync(e => e.DocumentId == doc.Id);

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto>(),
            new List<AppealPartyDto> { EntityParty("executed-public", executedRow.Id, "بلدية دمشق") });

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "أمانة دمشق",
                DecreeKind: "قرار", DecreeNumber: "106", DecreeDate: "6/7/2026"), ManagerActor());

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var appellees = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppelleesJson).Parties;
        Assert.Single(appellees);
        Assert.Equal("أمانة دمشق", appellees[0].Name);
        Assert.Contains("appeal_entity_sync", _audit.Actions);
    }

    [PostgresFact]
    public async Task RenameGroup_DoesNotRenameFreeLegalExecutionApplicant()
    {
        var group = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "المؤسسة السورية للتجارة", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var entry = await _db.PublicEntities.SingleAsync(e => e.GroupId == group.GroupId);
        var doc = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة البناء",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "executed",
            ExecutionApplicants =
            {
                new ExecutionApplicant
                {
                    Name = "شركة بركات التجارية",
                    ApplicantNature = PartyNatureCatalog.Legal,
                    // قيمة تاريخية متبقية من المرحلة الملغاة: لا يجب أن تُقرأ أو تُحدَّث.
                    RegistryId = entry.Id,
                },
            },
        };
        doc.Applicant = "شركة بركات التجارية";
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        var row = await _db.ExecutionApplicants.SingleAsync(a => a.DocumentId == doc.Id);

        var appeal = await SeedAppealAsync(
            doc.Id,
            new List<AppealPartyDto> { EntityParty("execution-applicant", row.Id, "شركة بركات التجارية") },
            new List<AppealPartyDto>());

        await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(group.GroupId, "هيئة التجارة الموحدة",
                DecreeKind: "قرار", DecreeNumber: "108", DecreeDate: "8/7/2026"), ManagerActor());

        // الاسم حر: لا يُزامَن مع تغيير السجل، والقيمة التاريخية RegistryId لا تُقرأ.
        var updatedRow = await _db.ExecutionApplicants.AsNoTracking().SingleAsync(a => a.Id == row.Id);
        Assert.Equal("شركة بركات التجارية", updatedRow.Name);
        Assert.Equal(entry.Id, updatedRow.RegistryId);

        var updatedAppeal = await _db.DocumentAppeals.FindAsync(appeal.Id);
        var parties = AppealSnapshotSerializer.TryDeserializeParties(updatedAppeal!.AppellantsJson).Parties;
        Assert.Single(parties);
        Assert.Equal("شركة بركات التجارية", parties[0].Name);
    }

    // ── ApplicantRegistryId = EntryId (لا GroupId) — إصلاح المواضع الخمسة في PublicEntityService ──

    [PostgresFact]
    public async Task MoveEntry_Fold_ApplicantRegistryId_IsEntryId_NotGroupId()
    {
        var (g1, e1, g2, e2) = await SeedTwoGroupsSameBranchForFoldAsync();
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = e1;
        doc.Interventions.Add(new DocumentIntervention
        {
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة التعليم",
            RegistryId = e1,
            ReceiptDate = new DateTime(2026, 8, 1),
            CreatedById = _lawyerId,
        });
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(null, e2, null, null, null, null), ManagerActor());

        var after = await _db.Documents.AsNoTracking().Include(d => d.ApplicantPublicEntities).SingleAsync(d => d.Id == doc.Id);
        // نسخة التسريع تُشتق من أول RegistryId غير فارغ = القيد الهدف (EntryId).
        Assert.Equal(e2, after.ApplicantRegistryId);
        // الصفوف حُدّثت إلى القيد الهدف.
        Assert.Contains(after.ApplicantPublicEntities, a => a.RegistryId == e2);
    }

    [PostgresFact]
    public async Task MoveEntry_ModeA_ApplicantRegistryId_IsEntryId_NotGroupId()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = e1;
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor());

        var after = await _db.Documents.AsNoTracking().Include(d => d.ApplicantPublicEntities).SingleAsync(d => d.Id == doc.Id);
        // القيد لم يتغير معرّفه، فالاشتقاق يعيد e1 (EntryId) ولا يضع g2 (GroupId) الجديد.
        Assert.Equal(e1, after.ApplicantRegistryId);
        // الصفوف لم تُمس نحو قيد جديد.
        Assert.Contains(after.ApplicantPublicEntities, a => a.RegistryId == e1);
    }

    [PostgresFact]
    public async Task MoveAllEntries_ApplicantRegistryId_IsEntryId_NotGroupId()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        var doc = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = e1;
        await _db.SaveChangesAsync();

        await _moveAllEntries.MoveAllEntriesAsync(
            new MoveAllEntriesRequest(g1, g2, null, null, null, null), ManagerActor());

        var movedEntry = await _db.PublicEntities.FindAsync(e1);
        Assert.Equal(g2, movedEntry!.GroupId);

        var after = await _db.Documents.AsNoTracking().Include(d => d.ApplicantPublicEntities).SingleAsync(d => d.Id == doc.Id);
        // القيد نفسه — Id ثابت (e1)، فقط GroupId تغير؛ الاشتقاق يعيد e1 لا g2.
        Assert.Equal(e1, after.ApplicantRegistryId);
    }

    [PostgresFact]
    public async Task CommitMerge_ApplicantRegistryId_RederivedAsEntryId()
    {
        var (sg, ag1, _) = await SeedThreeGroupsForMergeAsync();
        var doc = await SeedApplicantDocumentAsync("مديرية الصحة", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == ag1);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        await _commitMerge.CommitMergeAsync(
            new MergeCommitRequest(sg, new[] { ag1 },
                DecreeKind: "قرار", DecreeNumber: "123", DecreeDate: "1/8/2026"), ManagerActor());

        var survivorEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == sg);
        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        // بعد الدمج الصفوف حُدّثت إلى القيد الناجي؛ الاشتقاق يعيد EntryId الناجي.
        Assert.Equal(survivorEntry.Id, after.ApplicantRegistryId);
    }

    [PostgresFact]
    public async Task AbolishAndReplace_ApplicantRegistryId_IsNewParentEntryId()
    {
        var absorbed1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المؤسسة القديمة أ", "authority", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("المؤسسة القديمة ب", "authority", "حلب", "فرع حلب"), ManagerActor());
        var doc = await SeedApplicantDocumentAsync("المؤسسة القديمة أ", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        var absorbedEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == absorbed1.GroupId);
        row.RegistryId = absorbedEntry.Id;
        await _db.SaveChangesAsync();

        var result = await _abolishAndReplace.AbolishAndReplaceAsync(
            new AbolishAndReplaceRequest(
                new[] { absorbed1.GroupId, absorbed2.GroupId },
                "المؤسسة الجديدة", "authority", "دمشق",
                DecreeKind: "قرار", DecreeNumber: "200", DecreeDate: "20/6/2026"), ManagerActor());

        var newEntry = await _db.PublicEntities.SingleAsync(e => e.GroupId == result.NewGroupId);
        var after = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        // بعد الحلّ الصفوف حُدّثت إلى القيد الأم الجديد؛ الاشتقاق يعيد EntryId الجديد.
        Assert.Equal(newEntry.Id, after.ApplicantRegistryId);
    }

    [PostgresFact]
    public async Task MoveEntry_DocumentWithoutApplicantLink_ApplicantRegistryId_StaysNull()
    {
        var (g1, e1, g2, _) = await SeedTwoGroupsForMoveAsync();
        // ملف applicant مرتبط للتحقق من عدم كسر المسار (إسقاط مسار المقارنة).
        var linked = await SeedApplicantDocumentAsync("وزارة التعليم", "دمشق");
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == linked.Id);
        row.RegistryId = e1;
        await _db.SaveChangesAsync();

        // ملف executed بلا أي ApplicantPublicEntities (لا ربط سجلي).
        var unlinked = new Document
        {
            BranchId = _damascusId,
            CreatedById = _lawyerId,
            IsDraft = false,
            BorrowerName = "شركة المباني",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
            GeneralEntitySide = "executed",
        };
        unlinked.Applicant = "جهة منفذ عليها";
        _db.Documents.Add(unlinked);
        await _db.SaveChangesAsync();

        await _moveEntry.MoveEntryAsync(e1, new MoveEntryRequest(g2, null, null, null, null, null), ManagerActor());

        // الملف بلا ربط يبقى ApplicantRegistryId = null، ولا يُكتب GroupId.
        var unlinkedAfter = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == unlinked.Id);
        Assert.Null(unlinkedAfter.ApplicantRegistryId);

        // الملف المرتبط يُصحَّح إلى EntryId (تكافؤ مع Apply).
        var linkedAfter = await _db.Documents.AsNoTracking().SingleAsync(d => d.Id == linked.Id);
        Assert.Equal(e1, linkedAfter.ApplicantRegistryId);
    }

    // ── عمليات فروع رئيس القسم (تعديل التسمية/دمج/إلغاء/توحيد — ضمن محافظته) ──

    private async Task<Document> LinkDocumentToEntryAsync(string entityName, string governorate, string branch, int entryId)
    {
        var doc = await SeedApplicantDocumentAsync(entityName, governorate);
        var row = await _db.ApplicantPublicEntities.SingleAsync(a => a.DocumentId == doc.Id);
        row.RegistryId = entryId;
        row.Branch = branch;
        await _db.SaveChangesAsync();
        return doc;
    }

    [PostgresFact]
    public async Task RenameBranch_HeadInScope_SyncsBranchLabelsAndWritesEvent()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var doc = await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", a.Id);

        var intervention = new DocumentIntervention
        {
            DocumentId = doc.Id,
            Nature = PartyNatureCatalog.PublicEntity,
            EntityName = "وزارة النقل",
            EntityBranch = "الفرع الرئيسي",
            Governorate = "دمشق",
            RegistryId = a.Id,
            CreatedById = _lawyerId,
        };
        _db.DocumentInterventions.Add(intervention);
        await _db.SaveChangesAsync();

        var result = await _renameBranch.RenameBranchAsync(
            a.GroupId, a.Id, new RenameBranchRequest("الفرع الرئيسي الجديد"), HeadDamascusActor());

        Assert.Equal("الفرع الرئيسي", result.OldBranchName);
        Assert.Equal("الفرع الرئيسي الجديد", result.NewBranchName);
        Assert.Equal(1, result.AffectedDocuments);

        var entry = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Id == a.Id);
        Assert.Equal("الفرع الرئيسي الجديد", entry.BranchName);

        var row = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(r => r.DocumentId == doc.Id);
        Assert.Equal("الفرع الرئيسي الجديد", row.Branch);

        var updatedIntervention = await _db.DocumentInterventions.FindAsync(intervention.Id);
        Assert.Equal("الفرع الرئيسي الجديد", updatedIntervention!.EntityBranch);

        // الاسم الكامل القديم أُضيف كاسم بديل للبحث.
        Assert.Contains(entry.Aliases, al => al.AliasText.Contains("الفرع الرئيسي"));

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == a.GroupId);
        Assert.Equal(ActionKindCatalog.Rename, evt.ActionKind);
        Assert.Contains("rename_branch", _audit.Actions);

        var occ = await _db.DocumentOccurrences.SingleAsync(o => o.DocumentId == doc.Id);
        Assert.Equal(OccurrenceTypeCatalog.EntityChange, occ.OccurrenceType);
        Assert.Equal(OccurrenceSourceCatalog.System, occ.Source);
    }

    [PostgresFact]
    public async Task RenameBranch_HeadOutOfScope_Throws()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _renameBranch.RenameBranchAsync(a.GroupId, a.Id, new RenameBranchRequest("اسم آخر"), HeadAleppoActor()));
    }

    [PostgresFact]
    public async Task RenameBranch_SameName_Throws()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _renameBranch.RenameBranchAsync(a.GroupId, a.Id, new RenameBranchRequest("الفرع الرئيسي"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task RenameBranch_DuplicateBranchName_Throws()
    {
        var a1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var a2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _renameBranch.RenameBranchAsync(a1.GroupId, a2.Id, new RenameBranchRequest("الفرع الرئيسي"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task MergeBranches_HeadInScope_MergesAndFolds()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var docSource = await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", source.Id);

        var result = await _mergeBranches.MergeBranchesAsync(
            source.GroupId, new MergeBranchesRequest(source.Id, target.Id), HeadDamascusActor());

        Assert.Equal(source.Id, result.SourceEntryId);
        Assert.Equal(target.Id, result.TargetEntryId);
        Assert.Single(await _db.DocumentOccurrences.Where(o => o.DocumentId == docSource.Id).ToListAsync());

        var src = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == source.Id);
        var tgt = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Id == target.Id);
        Assert.False(src.IsActive);
        Assert.True(tgt.IsActive);
        Assert.Contains(tgt.Aliases, al => al.AliasText.Contains("وزارة النقل"));

        var srcRows = await _db.ApplicantPublicEntities.Where(r => r.DocumentId == docSource.Id).ToListAsync();
        Assert.All(srcRows, r => Assert.Equal(target.Id, r.RegistryId));
        Assert.All(srcRows, r => Assert.Equal(target.BranchName, r.Branch));

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == source.GroupId);
        Assert.Equal(ActionKindCatalog.Merge, evt.ActionKind);
        // الوقوعات تُسجَّل للملفات المعاد توجيهها (المصدر) فقط — ملف الهدف لم يتغير.
        Assert.Single(await _db.DocumentOccurrences.Where(o => o.DocumentId == docSource.Id).ToListAsync());
        Assert.Contains("merge_branches", _audit.Actions);
    }

    [PostgresFact]
    public async Task MergeBranches_DifferentGovernorate_Throws()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "حلب", "فرع حلب"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _mergeBranches.MergeBranchesAsync(source.GroupId, new MergeBranchesRequest(source.Id, target.Id), ManagerActor()));
    }

    [PostgresFact]
    public async Task MergeBranches_NeedsReview_Throws()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var tgtEntry = await _db.PublicEntities.SingleAsync(e => e.Id == target.Id);
        tgtEntry.NeedsReview = true;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _mergeBranches.MergeBranchesAsync(source.GroupId, new MergeBranchesRequest(source.Id, target.Id), HeadDamascusActor()));
        Assert.Contains("مراجعة", ex.Message);
    }

    [PostgresFact]
    public async Task MergeBranches_HeadOutOfScope_Throws()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _mergeBranches.MergeBranchesAsync(source.GroupId, new MergeBranchesRequest(source.Id, target.Id), HeadAleppoActor()));
    }

    [PostgresFact]
    public async Task AbolishBranch_LinkedDocs_NoTarget_Throws()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var other = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", a.Id);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _abolishBranch.AbolishBranchAsync(a.GroupId, a.Id, new AbolishBranchRequest(), HeadDamascusActor()));
        Assert.Contains("فرع هدف بديل", ex.Message);
    }

    [PostgresFact]
    public async Task AbolishBranch_NoLinks_DirectDeactivate()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var other = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());

        var result = await _abolishBranch.AbolishBranchAsync(a.GroupId, a.Id, new AbolishBranchRequest(), HeadDamascusActor());

        Assert.False(result.TargetEntryId.HasValue);
        Assert.Equal(0, result.AffectedDocuments);
        var entry = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == a.Id);
        Assert.False(entry.IsActive);
        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == a.GroupId);
        Assert.Equal(ActionKindCatalog.Abolish, evt.ActionKind);
        Assert.Contains("abolish_branch", _audit.Actions);
    }

    [PostgresFact]
    public async Task AbolishBranch_WithTarget_ImplicitMerge()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var doc = await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", source.Id);

        var result = await _abolishBranch.AbolishBranchAsync(
            source.GroupId, source.Id, new AbolishBranchRequest(target.Id), HeadDamascusActor());

        Assert.Equal(target.Id, result.TargetEntryId);
        Assert.Equal(1, result.AffectedDocuments);
        var src = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == source.Id);
        var tgt = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Id == target.Id);
        Assert.False(src.IsActive);
        Assert.Contains(tgt.Aliases, al => al.AliasText.Contains("وزارة النقل"));

        var row = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(r => r.DocumentId == doc.Id);
        Assert.Equal(target.Id, row.RegistryId);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == source.GroupId);
        Assert.Equal(ActionKindCatalog.Merge, evt.ActionKind);
    }

    [PostgresFact]
    public async Task AbolishBranch_LastActiveEntry_Throws()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _abolishBranch.AbolishBranchAsync(a.GroupId, a.Id, new AbolishBranchRequest(), HeadDamascusActor()));
        Assert.Contains("آخر فرع نشط", ex.Message);
    }

    [PostgresFact]
    public async Task UnifyBranches_UnifiesIntoSurvivorWithCorrectedName()
    {
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var absorbed1 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var absorbed2 = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع المعارض"), ManagerActor());
        var doc1 = await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "فرع التجهيز", absorbed1.Id);
        var doc2 = await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "فرع المعارض", absorbed2.Id);

        var result = await _unifyBranches.UnifyBranchesAsync(
            target.GroupId,
            new UnifyBranchesRequest(target.Id, new[] { absorbed1.Id, absorbed2.Id }, CorrectedName: "الفرع الإداري"),
            HeadDamascusActor());

        Assert.Equal(target.Id, result.TargetEntryId);
        Assert.Equal(2, result.EntriesUnified);
        Assert.Equal(2, result.AffectedDocuments);

        var tgt = await _db.PublicEntities.Include(e => e.Aliases).SingleAsync(e => e.Id == target.Id);
        Assert.Equal("الفرع الإداري", tgt.BranchName);
        Assert.False((await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == absorbed1.Id)).IsActive);
        Assert.False((await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == absorbed2.Id)).IsActive);
        Assert.Contains(tgt.Aliases, al => al.AliasText.Contains("فرع التجهيز"));

        foreach (var docId in new[] { doc1.Id, doc2.Id })
        {
            var row = await _db.ApplicantPublicEntities.AsNoTracking().SingleAsync(r => r.DocumentId == docId);
            Assert.Equal(target.Id, row.RegistryId);
            Assert.Equal("الفرع الإداري", row.Branch);
        }

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.GroupId == target.GroupId);
        Assert.Equal(ActionKindCatalog.Unify, evt.ActionKind);
        Assert.Contains("unify_branches", _audit.Actions);
    }

    [PostgresFact]
    public async Task PreviewBranchAction_Rename_ReportsAffectedWithoutWriting()
    {
        var a = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", a.Id);

        var preview = await _previewBranchAction.PreviewBranchActionAsync(
            a.GroupId,
            new PreviewBranchActionRequest(ActionKindCatalog.Rename, a.Id, NewBranchName: "فرع مقترح"),
            HeadDamascusActor());

        Assert.Empty(preview.Errors);
        Assert.Equal(1, preview.TotalAffectedDocuments);
        Assert.Contains("فرع مقترح", preview.Summary);
        Assert.Equal(0, await _db.PublicEntityChangeEvents.CountAsync());
        var entry = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == a.Id);
        Assert.Equal("الفرع الرئيسي", entry.BranchName);
    }

    [PostgresFact]
    public async Task PreviewBranchAction_Merge_OutOfGovernorateScope_Forbidden()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _previewBranchAction.PreviewBranchActionAsync(
                source.GroupId,
                new PreviewBranchActionRequest(ActionKindCatalog.Merge, source.Id, TargetId: target.Id),
                HeadAleppoActor()));
    }

    [PostgresFact]
    public async Task PreviewBranchAction_Merge_CanceledToken_ThrowsOperationCanceled()
    {
        // انحدار R0-1: مسار المعاينة (بما فيه ValidateMergeablePairAsync) يجب أن
        // ينشر الإلغاء عبر ct بدل الحجب المتزامن — رمز ملغى مسبقًا = رمي حتمي.
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            _previewBranchAction.PreviewBranchActionAsync(
                source.GroupId,
                new PreviewBranchActionRequest(ActionKindCatalog.Merge, source.Id, TargetId: target.Id),
                HeadDamascusActor(),
                cts.Token));
    }

    [PostgresFact]
    public async Task PreviewBranchAction_Merge_NeedsReview_ReportsError()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        var tgtEntry = await _db.PublicEntities.SingleAsync(e => e.Id == target.Id);
        tgtEntry.NeedsReview = true;
        await _db.SaveChangesAsync();

        var preview = await _previewBranchAction.PreviewBranchActionAsync(
            source.GroupId,
            new PreviewBranchActionRequest(ActionKindCatalog.Merge, source.Id, TargetId: target.Id),
            HeadDamascusActor());

        Assert.Contains(preview.Errors, e => e.Contains("مراجعة"));
    }

    // ── اقتراح تعديل الجهة الأم (رئيس القسم → مدير/مشرف) ──

    private async Task<int> SeedParentEntityAsync(string canonical, string governorate, string branch)
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(canonical, "ministry", governorate, branch), ManagerActor());
        var entry = await _db.PublicEntities.SingleAsync(e => e.Id == dto.Id);
        entry.IsParentEntity = true;
        await _db.SaveChangesAsync();
        return dto.Id;
    }

    [PostgresFact]
    public async Task SuggestParentEdit_Head_CreatesPendingSuggestionAndEvent()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");

        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(
            entryId,
            new SuggestParentEditRequest("وزارة التعليم المقترحة", "authority", null, "توحيد المسميات"),
            HeadDamascusActor());

        Assert.Equal(ParentEditSuggestionStatusCatalog.Pending, suggestion.Status);
        Assert.Equal("وزارة التعليم المقترحة", suggestion.ProposedCanonicalName);
        Assert.Equal("وزارة التعليم", suggestion.CanonicalName);
        Assert.Equal(_headDamascusId, suggestion.CreatedById);
        Assert.Equal(_damascusId, suggestion.CreatedBranchId);

        var stored = await _db.ParentEditSuggestions.SingleAsync(s => s.Id == suggestion.Id);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Pending, stored.Status);
        Assert.Equal(entryId, stored.EntryId);

        var evt = await _db.PublicEntityChangeEvents.SingleAsync(e => e.ActionKind == ActionKindCatalog.Propose);
        Assert.Equal(entryId, evt.EntryId);
        Assert.Contains("suggest_parent_edit", _audit.Actions);
    }

    [PostgresFact]
    public async Task SuggestParentEdit_NonHead_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), ManagerActor()));
    }

    private async Task<EntityRegistryActor> SubHeadDamascusActorAsync()
    {
        var sub = new User { Username = "sub_dam", FullName = "رئيس شعبة دمشق", Role = UserRole.SubHead, BranchId = _damascusId, PasswordHash = "x" };
        _db.Users.Add(sub);
        await _db.SaveChangesAsync();
        return new EntityRegistryActor(sub.Id, "رئيس شعبة دمشق", UserRole.SubHead, _damascusId);
    }

    [PostgresFact]
    public async Task SuggestParentEdit_SubHead_ParityWithHead()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var sub = await SubHeadDamascusActorAsync();

        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(
            entryId, new SuggestParentEditRequest("وزارة التعليم المقترحة", Reason: "سبب"), sub);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Pending, suggestion.Status);

        // خارج محافظة فرعه مرفوض كما القسم.
        var alpEntry = await SeedParentEntityAsync("وزارة الصحة", "حلب", "فرع حلب");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _suggestParentEdit.SuggestParentEditAsync(alpEntry, new SuggestParentEditRequest(Reason: "سبب"), sub));
    }

    [PostgresFact]
    public async Task ListSuggestions_SubHead_SeesOwnOnly()
    {
        var subEntry = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var headEntry = await SeedParentEntityAsync("وزارة النقل", "دمشق", "فرع التجهيز");
        var sub = await SubHeadDamascusActorAsync();
        await _suggestParentEdit.SuggestParentEditAsync(subEntry, new SuggestParentEditRequest("اقتراح الشعبة", Reason: "سبب"), sub);
        await _suggestParentEdit.SuggestParentEditAsync(headEntry, new SuggestParentEditRequest("اقتراح القسم", Reason: "سبب"), HeadDamascusActor());

        var subView = await _listSuggestions.ListParentEditSuggestionsAsync(new ParentEditSuggestionListQuery(), sub);
        Assert.Equal(1, subView.TotalCount);
        Assert.Equal("اقتراح الشعبة", subView.Items[0].ProposedCanonicalName);
    }

    [PostgresFact]
    public async Task WithdrawParentEditSuggestion_SubHead_OwnOnly()
    {
        var subEntry = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var headEntry = await SeedParentEntityAsync("وزارة النقل", "دمشق", "فرع التجهيز");
        var sub = await SubHeadDamascusActorAsync();
        var own = await _suggestParentEdit.SuggestParentEditAsync(subEntry, new SuggestParentEditRequest(Reason: "سبب"), sub);
        var withdrawn = await _withdrawSuggestion.WithdrawParentEditSuggestionAsync(own.Id, sub);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Withdrawn, withdrawn!.Status);

        var headSuggestion = await _suggestParentEdit.SuggestParentEditAsync(headEntry, new SuggestParentEditRequest("اقتراح القسم", Reason: "سبب"), HeadDamascusActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _withdrawSuggestion.WithdrawParentEditSuggestionAsync(headSuggestion.Id, sub));
    }

    [PostgresFact]
    public async Task Registry_SubHead_ScopedLikeHead_AndParentBanned()
    {
        await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        await SeedParentEntityAsync("وزارة الصحة", "حلب", "فرع حلب");
        var sub = await SubHeadDamascusActorAsync();

        // نطاق المجموعات: محافظة فرعه فقط — مجموعة حلب محجوبة.
        var groups = await _listGroups.ListGroupsAsync(
            new EntityGroupListQuery(null, null, 1, 50, null, null), sub, default);
        Assert.Contains(groups.Items, g => g.CanonicalName == "وزارة التعليم");
        Assert.DoesNotContain(groups.Items, g => g.CanonicalName == "وزارة الصحة");

        // حظر الأم المباشر كما القسم.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createEntity.CreateAsync(
            new CreatePublicEntityRequest("جهة أم مباشرة", "ministry", "دمشق", "الجهة الأم", IsParentEntity: true),
            sub, default));
    }

    [PostgresFact]
    public async Task SuggestParentEdit_DuplicatePendingPerBranch_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest("الاسم الأول", Reason: "سبب"), HeadDamascusActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest("الاسم الثاني", Reason: "سبب"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task SuggestParentEdit_NoActiveBranchInHeadGovernorate_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "حلب", "فرع حلب");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task ListSuggestions_ManagerSeesAll_HeadSeesOwn()
    {
        var damEntry = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var alpEntry = await SeedParentEntityAsync("وزارة الصحة", "حلب", "فرع حلب");
        await _suggestParentEdit.SuggestParentEditAsync(damEntry, new SuggestParentEditRequest("اقتراح دمشق", Reason: "سبب"), HeadDamascusActor());
        await _suggestParentEdit.SuggestParentEditAsync(alpEntry, new SuggestParentEditRequest("اقتراح حلب", Reason: "سبب"), HeadAleppoActor());

        var managerView = await _listSuggestions.ListParentEditSuggestionsAsync(new ParentEditSuggestionListQuery(), ManagerActor());
        Assert.Equal(2, managerView.TotalCount);

        var damView = await _listSuggestions.ListParentEditSuggestionsAsync(new ParentEditSuggestionListQuery(), HeadDamascusActor());
        Assert.Equal(1, damView.TotalCount);
        Assert.Equal("اقتراح دمشق", damView.Items[0].ProposedCanonicalName);

        var pendingFilter = await _listSuggestions.ListParentEditSuggestionsAsync(
            new ParentEditSuggestionListQuery(Status: ParentEditSuggestionStatusCatalog.Pending), ManagerActor());
        Assert.Equal(2, pendingFilter.TotalCount);
    }

    [PostgresFact]
    public async Task ReviewSuggestion_Head_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _reviewSuggestion.ReviewParentEditSuggestionAsync(
                suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task ReviewSuggestion_ManagerApprove_FlipsStatus()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor());

        var reviewed = await _reviewSuggestion.ReviewParentEditSuggestionAsync(
            suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor());

        Assert.NotNull(reviewed);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Approved, reviewed.Status);
        Assert.Equal(_managerId, reviewed.ReviewedById);
        var stored = await _db.ParentEditSuggestions.SingleAsync(s => s.Id == suggestion.Id);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Approved, stored.Status);
        Assert.NotNull(stored.ReviewedAtUtc);
        Assert.Contains("review_parent_edit_suggestion", _audit.Actions);
    }

    [PostgresFact]
    public async Task ReviewSuggestion_ManagerReject_WithoutReason_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _reviewSuggestion.ReviewParentEditSuggestionAsync(
                suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Rejected), ManagerActor()));
    }

    [PostgresFact]
    public async Task ReviewSuggestion_Twice_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor());
        await _reviewSuggestion.ReviewParentEditSuggestionAsync(
            suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Rejected, "اسم مقترح غير دقيق"), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _reviewSuggestion.ReviewParentEditSuggestionAsync(
                suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor()));
    }

    [PostgresFact]
    public async Task WithdrawSuggestion_HeadCreator_FlipsWithdrawn()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest("اسم مقترح", Reason: "سبب"), HeadDamascusActor());

        var withdrawn = await _withdrawSuggestion.WithdrawParentEditSuggestionAsync(suggestion.Id, HeadDamascusActor());

        Assert.NotNull(withdrawn);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Withdrawn, withdrawn.Status);
        var stored = await _db.ParentEditSuggestions.SingleAsync(s => s.Id == suggestion.Id);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Withdrawn, stored.Status);
        Assert.Contains("withdraw_parent_edit_suggestion", _audit.Actions);
    }

    [PostgresFact]
    public async Task WithdrawSuggestion_NotOwner_Throws()
    {
        var damEntry = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var alpEntry = await SeedParentEntityAsync("وزارة الصحة", "حلب", "فرع حلب");
        await _suggestParentEdit.SuggestParentEditAsync(alpEntry, new SuggestParentEditRequest("اقتراح حلب", Reason: "سبب"), HeadAleppoActor());
        var damSuggestion = await _suggestParentEdit.SuggestParentEditAsync(damEntry, new SuggestParentEditRequest("اقتراح دمشق", Reason: "سبب"), HeadDamascusActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _withdrawSuggestion.WithdrawParentEditSuggestionAsync(damSuggestion.Id, HeadAleppoActor()));
    }

    [PostgresFact]
    public async Task WithdrawSuggestion_AfterReview_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(Reason: "سبب"), HeadDamascusActor());
        await _reviewSuggestion.ReviewParentEditSuggestionAsync(
            suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _withdrawSuggestion.WithdrawParentEditSuggestionAsync(suggestion.Id, HeadDamascusActor()));
    }

    // ── إصلاحات حوكمة الجهة الأم (PARENT_GOVERNANCE_FIX_PLAN.md) ──
    // البند 1: ظهور أحداث مستوى المجموعة (بلا EntryId) في سجل محافظة الرئيس.

    private async Task<PublicEntityChangeEvent> SeedGroupLevelChangeEventAsync(int groupId)
    {
        // حدث مستوى مجموعة حقيقي (بلا EntryId) كما تكتبه العمليات المركزية بمرسوم (Rename/Unify/Abolish).
        var e = new PublicEntityChangeEvent
        {
            EntryId = null,
            GroupId = groupId,
            ActionKind = ActionKindCatalog.Rename,
            DecreeKind = "مرسوم",
            DecreeNumber = "123",
            DecreeDate = new DateTime(2026, 8, 1),
            PayloadJson = "{}",
            ActorUserId = _managerId,
            CreatedAtUtc = DateTime.UtcNow,
        };
        _db.PublicEntityChangeEvents.Add(e);
        await _db.SaveChangesAsync();
        return e;
    }

    [PostgresFact]
    public async Task ChangeEvents_GroupLevelEvent_VisibleToHeadOfMemberGovernorate()
    {
        // مجموعة تضم فرعًا في محافظة الرئيس (دمشق) — حدث المجموعة يُعرض لرئيس عضو بمحافظته.
        // قبل إصلاح ThenInclude(g => g.Entries) كان Group.Entries فارغًا فلا يظهر الحدث،
        // وGovernorate/CanonicalName يبقيان null في DTO.
        var dam = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "حلب", "فرع حلب"), ManagerActor());

        var evt = await SeedGroupLevelChangeEventAsync(dam.GroupId);

        var result = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(Governorate: null, ActionKind: null, ActorUserId: null, From: null, To: null), HeadDamascusActor());

        var shown = Assert.Single(result.Items, e => e.Id == evt.Id);
        Assert.NotNull(shown.Governorate);
        Assert.Equal("وزارة النقل", shown.CanonicalName);
    }

    [PostgresFact]
    public async Task ChangeEvents_GroupLevelEvent_HiddenFromGovernorateWithoutMembers()
    {
        // مجموعة بفروع دمشق فقط — حدث المجموعة لا يظهر لرئيس محافظة بلا عضو في المجموعة.
        var dam = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());

        var evt = await SeedGroupLevelChangeEventAsync(dam.GroupId);

        var result = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(Governorate: null, ActionKind: null, ActorUserId: null, From: null, To: null), HeadAleppoActor());

        Assert.DoesNotContain(result.Items, e => e.Id == evt.Id);
    }

    [PostgresFact]
    public async Task ChangeEvents_EntryLevelEvent_HiddenFromOtherMemberGovernorate()
    {
        // أحداث مستوى القيد (بها EntryId) تُنطاق بمحافظة القيد وحدها: حدث إعادة تسمية فرع دمشق
        // لا يتسرب لرئيس حلب رغم أن المجموعة تضم فرعًا في حلب (ثغرة Scope بعد ThenInclude).
        var dam = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "حلب", "فرع حلب"), ManagerActor());

        await _renameBranch.RenameBranchAsync(dam.GroupId, dam.Id, new RenameBranchRequest("فرع دمشق المحدث"), HeadDamascusActor());

        var aleppo = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(Governorate: null, ActionKind: null, ActorUserId: null, From: null, To: null), HeadAleppoActor());
        Assert.DoesNotContain(aleppo.Items, e => e.ActionKind == ActionKindCatalog.Rename && e.GroupId == dam.GroupId);

        var damascus = await _listChangeEvents.ListChangeEventsAsync(new EntityChangeEventQuery(Governorate: null, ActionKind: null, ActorUserId: null, From: null, To: null), HeadDamascusActor());
        Assert.Contains(damascus.Items, e => e.ActionKind == ActionKindCatalog.Rename && e.GroupId == dam.GroupId);
    }

    // البند 2: إغلاق ترقية فرع→أم على رئيس القسم (صراحةً + الاشتقاق الضمني).

    [PostgresFact]
    public async Task Update_HeadExplicitIsParentEntity_ThrowsUnauthorized()
    {
        var created = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _updateEntity.UpdateAsync(created.Id, new UpdatePublicEntityRequest(IsParentEntity: true), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task Update_HeadRenameToDefaultBranchName_KeepsIsParentEntityFalse()
    {
        var created = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        await _updateEntity.UpdateAsync(created.Id, new UpdatePublicEntityRequest(BranchName: "الجهة الأم"), HeadDamascusActor());

        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == created.Id);
        Assert.Equal("الجهة الأم", stored.BranchName);
        Assert.False(stored.IsParentEntity);
    }

    [PostgresFact]
    public async Task Create_HeadExplicitIsParentEntity_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "عشوائي", IsParentEntity: true), HeadDamascusActor()));
    }

    [PostgresFact]
    public async Task Create_HeadDefaultBranchName_DerivesIsParentEntityFalse()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الجهة الأم"), HeadDamascusActor());
        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.False(stored.IsParentEntity);
    }

    [PostgresFact]
    public async Task Create_ManagerIsParentEntity_StillAllowed()
    {
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الجهة الأم"), ManagerActor());
        var stored = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == dto.Id);
        Assert.True(stored.IsParentEntity);
    }

    // البند 3: منع استهداف قيد «الجهة الأم» في عمليات الفروع (منع صريح للجميع).

    [PostgresFact]
    public async Task BranchOp_OnParentEntry_Throws_ForManager()
    {
        var parentId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var parent = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == parentId);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _abolishBranch.AbolishBranchAsync(parent.GroupId, parentId, new AbolishBranchRequest(), ManagerActor()));
        Assert.Contains("للفروع فقط", ex.Message);
    }

    [PostgresFact]
    public async Task Preview_BranchOp_OnParentEntry_ReportsError()
    {
        var parentId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var parent = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == parentId);

        var preview = await _previewBranchAction.PreviewBranchActionAsync(
            parent.GroupId,
            new PreviewBranchActionRequest(ActionKindCatalog.Rename, parentId, NewBranchName: "فرع مقترح"),
            ManagerActor());

        Assert.Contains(preview.Errors, e => e.Contains("للفروع فقط"));
        Assert.Empty(preview.Entries);
    }

    [PostgresFact]
    public async Task PreviewMerge_OnParentEntry_ReportsError()
    {
        // معاينة الدمج على قيد أم: خطأ ضمن Errors (200) لا استثناء مرمي (400) — تناسق مع باقي العمليات.
        var parentId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var parent = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == parentId);
        var other = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة التعليم", "ministry", "دمشق", "فرع آخر"), ManagerActor());

        var preview = await _previewBranchAction.PreviewBranchActionAsync(
            parent.GroupId,
            new PreviewBranchActionRequest(ActionKindCatalog.Merge, parentId, TargetId: other.Id),
            ManagerActor());

        Assert.Contains(preview.Errors, e => e.Contains("للفروع فقط"));
        Assert.Empty(preview.Entries);
    }

    // البند 4: لا اعتماد اسم مقترح لم يُطبَّق بعد؛ اقتراح بلا اسم غير متأثر.

    [PostgresFact]
    public async Task ReviewApprove_WithoutAppliedRename_Throws()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest("الاسم الصحيح الجديد", Reason: "سبب"), HeadDamascusActor());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _reviewSuggestion.ReviewParentEditSuggestionAsync(
                suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor()));
        Assert.Contains("طبّق إعادة التسمية", ex.Message);

        var stored = await _db.ParentEditSuggestions.SingleAsync(s => s.Id == suggestion.Id);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Pending, stored.Status);
    }

    [PostgresFact]
    public async Task ReviewApprove_AfterAppliedRename_Accepts()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest("الاسم الصحيح الجديد", Reason: "سبب"), HeadDamascusActor());
        var entry = await _db.PublicEntities.AsNoTracking().SingleAsync(e => e.Id == entryId);

        // تطبيق التسمية فعليًا ثم المراجعة تُقبل (إعادة التسمية أصبحت منفذة قبل القرار).
        var group = await _db.PublicEntityGroups.SingleAsync(g => g.Id == entry.GroupId);
        group.CanonicalName = "الاسم الصحيح الجديد";
        await _db.SaveChangesAsync();

        var reviewed = await _reviewSuggestion.ReviewParentEditSuggestionAsync(
            suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor());

        Assert.NotNull(reviewed);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Approved, reviewed.Status);
    }

    [PostgresFact]
    public async Task ReviewApprove_WithoutProposedName_Accepts()
    {
        var entryId = await SeedParentEntityAsync("وزارة التعليم", "دمشق", "الفرع الرئيسي");
        var suggestion = await _suggestParentEdit.SuggestParentEditAsync(entryId, new SuggestParentEditRequest(ProposedEntityType: "authority", Reason: "سبب"), HeadDamascusActor());

        var reviewed = await _reviewSuggestion.ReviewParentEditSuggestionAsync(
            suggestion.Id, new ReviewParentEditSuggestionRequest(ParentEditSuggestionStatusCatalog.Approved), ManagerActor());

        Assert.NotNull(reviewed);
        Assert.Equal(ParentEditSuggestionStatusCatalog.Approved, reviewed.Status);
    }

    // البند 5: معاينة الإلغاء بهدف تعرض اسم الهدف الحقيقي في الملخص والحقل.

    [PostgresFact]
    public async Task PreviewAbolish_WithTarget_ShowsTargetBranchName()
    {
        var source = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());
        var target = await _createEntity.CreateAsync(new CreatePublicEntityRequest("وزارة النقل", "ministry", "دمشق", "فرع التجهيز"), ManagerActor());
        await LinkDocumentToEntryAsync("وزارة النقل", "دمشق", "الفرع الرئيسي", source.Id);

        var preview = await _previewBranchAction.PreviewBranchActionAsync(
            source.GroupId,
            new PreviewBranchActionRequest(ActionKindCatalog.Abolish, source.Id, TargetId: target.Id),
            HeadDamascusActor());

        Assert.Equal("فرع التجهيز", preview.TargetBranchName);
        Assert.Contains("فرع التجهيز", preview.Summary);
        Assert.DoesNotContain(preview.Errors, e => e.Contains("للفروع فقط"));
    }

    [PostgresFact]
    public async Task CountNeedsReview_BranchlessHead_ReturnsZero()
    {
        // رئيس بلا فرع: صفر بلا نطاق (الحالة الشاذة لا تُحتسب) — يُختبر على مستوى
        // الخدمة لأن قيد القاعدة يمنع تجسيد الصف الشاذ في قاعدة الاختبار.
        var branchlessHead = new EntityRegistryActor(_headDamascusId, "رئيس قسم دمشق", UserRole.Head, null);

        Assert.Equal(0, await _countNeedsReview.CountNeedsReviewAsync(branchlessHead));
    }

    [PostgresFact]
    public async Task RenameGroupPreview_ShowsOldNewAndCountsWithoutWriting()
    {
        // توصيف `RF-022`: المعاينة تعرض القديم/الجديد وعدد الملفات والفروع بلا أي كتابة.
        var dto = await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "جهة المعاينة", "ministry", "دمشق", "الفرع الرئيسي"), ManagerActor());

        var preview = await _previewRenameGroup.PreviewRenameGroupAsync(
            new RenameGroupPreviewRequest(dto.GroupId, "جهة المعاينة الجديدة"));

        Assert.Equal("جهة المعاينة", preview.OldCanonicalName);
        Assert.Equal("جهة المعاينة الجديدة", preview.NewCanonicalName);
        Assert.Equal(0, preview.AffectedDocuments);
        Assert.Contains("الفرع الرئيسي", preview.Branches);

        var group = await _db.PublicEntityGroups.FindAsync(dto.GroupId);
        Assert.Equal("جهة المعاينة", group!.CanonicalName);
    }

    // ── F3: تماثل إشعار الجهات العامة لرؤساء الشعب (قرار أ — بالنطاق حسب الاستعلام) ──

    [PostgresFact]
    public async Task Create_ByLawyer_DoesNotCreateReviewAlert_ForAnyHead()
    {
        var subDam = new User { Username = "sub_dam", FullName = "رئيس شعبة دمشق", Role = UserRole.SubHead, BranchId = _damascusId, IsActive = true, PasswordHash = "x" };
        var subAlp = new User { Username = "sub_alp", FullName = "رئيس شعبة حلب", Role = UserRole.SubHead, BranchId = _aleppoId, IsActive = true, PasswordHash = "x" };
        _db.Users.AddRange(subDam, subAlp);
        await _db.SaveChangesAsync();

        await _createEntity.CreateAsync(new CreatePublicEntityRequest(
            "هيئة الشعبة", "authority", "دمشق", "الفرع الرئيسي", CitationFormulaCatalog.AddToJob),
            LawyerActor());

        // R1 متقاعد: لا تنبيه مراجعة لأي رئيس أو رئيس شعبة عند إنشاء محامٍ لجهة.
        Assert.Empty(await _db.HeadAlerts.AsNoTracking().Include(a => a.Recipients).ToListAsync());
    }

    [PostgresFact]
    public async Task ListActiveHeadsByGovernorate_IncludesSubHeads_OfSameGovernorateOnly()
    {
        var subDam = new User { Username = "sub_dam", FullName = "رئيس شعبة دمشق", Role = UserRole.SubHead, BranchId = _damascusId, IsActive = true, PasswordHash = "x" };
        var subAlp = new User { Username = "sub_alp", FullName = "رئيس شعبة حلب", Role = UserRole.SubHead, BranchId = _aleppoId, IsActive = true, PasswordHash = "x" };
        var inactiveSub = new User { Username = "sub_off", FullName = "رئيس شعبة معطل", Role = UserRole.SubHead, BranchId = _damascusId, IsActive = false, PasswordHash = "x" };
        _db.Users.AddRange(subDam, subAlp, inactiveSub);
        await _db.SaveChangesAsync();

        var repo = new PublicEntityRepository(_db);
        var damascus = await repo.ListActiveHeadsByGovernorateAsync("دمشق");
        Assert.Contains(damascus, u => u.Id == _headDamascusId);
        Assert.Contains(damascus, u => u.Id == subDam.Id);
        Assert.DoesNotContain(damascus, u => u.Id == _headAleppoId);
        Assert.DoesNotContain(damascus, u => u.Id == subAlp.Id);
        Assert.DoesNotContain(damascus, u => u.Id == inactiveSub.Id);

        var branch = await repo.ListActiveHeadsByBranchAsync(_damascusId);
        Assert.Contains(branch, u => u.Id == _headDamascusId);
        Assert.Contains(branch, u => u.Id == subDam.Id);
    }
}
