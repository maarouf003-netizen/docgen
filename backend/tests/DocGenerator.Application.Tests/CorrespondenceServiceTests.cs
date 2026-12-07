using DocGenerator.TestSupport.Builders;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Tests.TestHelpers;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Correspondences;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace DocGenerator.Application.Tests;

public class CorrespondenceServiceTests : PostgresDbTest
{
    private readonly CorrespondenceService _service;
    private readonly IQueryHandler<SearchCorrespondencesQuery, PagedResult<CorrespondenceListItemDto>> _letterSearch;
    private readonly IQueryHandler<GetCorrespondenceQuery, CorrespondenceDto> _letterGet;
    private readonly IQueryHandler<CountUnseenCorrespondencesQuery, int> _unseenCount;
    private readonly IQueryHandler<ListCorrespondencesByDocumentQuery, List<CorrespondenceListItemDto>> _lettersByDocument;
    private readonly IQueryHandler<SearchCorrespondenceTargetsQuery, List<CorrespondenceTargetDto>> _targets;
    private readonly ICommandHandler<CreateCorrespondenceCommand, CorrespondenceDto> _createCorrespondence;
    private readonly ICommandHandler<AddCorrespondenceAddendumCommand, CorrespondenceMessageDto> _addCorrespondenceAddendum;
    private readonly ICommandHandler<ReplyCorrespondenceCommand, CorrespondenceMessageDto> _replyCorrespondence;
    private readonly ICommandHandler<MarkCorrespondenceSeenCommand, CorrespondenceReceiptDto> _markCorrespondenceSeen;
    private readonly FakeAuditLogger _audit = new();
    private readonly int _branchId;
    private readonly int _otherBranchId;
    private readonly int _entryId;
    private readonly int _groupId;
    private readonly int _outEntryId;
    private readonly User _head;
    private readonly User _otherBranchHead;
    private readonly User _lawyer1;
    private readonly User _lawyer2;
    private readonly User _lawyer3;
    private readonly User _manager;
    private readonly User _delegate;
    private readonly User _delegate2;
    private readonly User _groupBound;
    private readonly User _outDelegate;

    public CorrespondenceServiceTests()
    {
        var branch = new Branch { Name = "دمشق", Code = "DAM", Governorate = "دمشق" };
        var otherBranch = new Branch { Name = "حلب", Code = "ALP", Governorate = "حلب" };
        _db.Branches.AddRange(branch, otherBranch);

        // نطاق جهة المندوب: قيد نهائي نشط بمحافظة دمشق.
        _db.Users.Add(new User { Username = "creator", FullName = "منشئ", Role = UserRole.Admin, PasswordHash = "x" });
        _db.SaveChanges();
        var group = new PublicEntityGroup { CanonicalName = "وزارة التعليم", EntityType = PublicEntityTypeCatalog.Ministry };
        group.Entries.Add(PublicEntityBuilder.Create().ForGroup(group).WithGovernorate("دمشق").WithBranchName("الفرع الرئيسي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.Add(group);
        var outGroup = new PublicEntityGroup { CanonicalName = "وزارة الصحة", EntityType = PublicEntityTypeCatalog.Ministry };
        outGroup.Entries.Add(PublicEntityBuilder.Create().ForGroup(outGroup).WithGovernorate("حلب").WithBranchName("الفرع الشرقي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.Add(outGroup);
        _db.SaveChanges();
        _branchId = branch.Id;
        _otherBranchId = otherBranch.Id;
        _entryId = group.Entries.First().Id;
        _groupId = group.Id;
        _outEntryId = outGroup.Entries.First().Id;

        _head = EntityBuilders.NewUser("corr_head", "رئيس القسم", UserRole.Head, _branchId);
        _otherBranchHead = EntityBuilders.NewUser("corr_head_alp", "رئيس حلب", UserRole.Head, _otherBranchId);
        _lawyer1 = EntityBuilders.NewUser("corr_law1", "المحامي الأول", UserRole.Lawyer, _branchId);
        _lawyer2 = EntityBuilders.NewUser("corr_law2", "المحامي الثاني", UserRole.Lawyer, _branchId);
        _lawyer3 = EntityBuilders.NewUser("corr_law3", "المحامي الثالث", UserRole.Lawyer, _branchId);
        _manager = EntityBuilders.NewUser("corr_mgr", "المدير", UserRole.Manager, null);
        _delegate = EntityBuilders.NewUser("corr_del1", "مندوب الجهة", UserRole.EntityManager, null);
        _delegate2 = EntityBuilders.NewUser("corr_del2", "مندوب الجهة الثاني", UserRole.EntityManager, null);
        _groupBound = EntityBuilders.NewUser("corr_gdel", "مندوب الهوية الأم", UserRole.EntityManager, null);
        _outDelegate = EntityBuilders.NewUser("corr_outdel", "مندوب حلب", UserRole.EntityManager, null);
        _db.Users.AddRange(_head, _otherBranchHead, _lawyer1, _lawyer2, _lawyer3, _manager,
            _delegate, _delegate2, _groupBound, _outDelegate);
        _db.SaveChanges();
        _delegate.PortalEntryId = _entryId;
        _delegate2.PortalEntryId = _entryId;
        _groupBound.PortalGroupId = _groupId;
        _outDelegate.PortalEntryId = _outEntryId;
        _db.SaveChanges();

        _service = BuildService();
        var reads = BuildReads();
        _letterSearch = reads.Search;
        _letterGet = reads.Get;
        _unseenCount = reads.UnseenCount;
        _lettersByDocument = reads.ListByDocument;
        _targets = reads.Targets;
        var writes = BuildWrites(_service);
        _createCorrespondence = writes.Create;
        _addCorrespondenceAddendum = writes.AddAddendum;
        _replyCorrespondence = writes.Reply;
        _markCorrespondenceSeen = writes.MarkSeen;
    }

    private sealed record CorrespondenceWrites(
        ICommandHandler<CreateCorrespondenceCommand, CorrespondenceDto> Create,
        ICommandHandler<AddCorrespondenceAddendumCommand, CorrespondenceMessageDto> AddAddendum,
        ICommandHandler<ReplyCorrespondenceCommand, CorrespondenceMessageDto> Reply,
        ICommandHandler<MarkCorrespondenceSeenCommand, CorrespondenceReceiptDto> MarkSeen);

    private sealed record CorrespondenceReads(
        IQueryHandler<SearchCorrespondencesQuery, PagedResult<CorrespondenceListItemDto>> Search,
        IQueryHandler<GetCorrespondenceQuery, CorrespondenceDto> Get,
        IQueryHandler<CountUnseenCorrespondencesQuery, int> UnseenCount,
        IQueryHandler<ListCorrespondencesByDocumentQuery, List<CorrespondenceListItemDto>> ListByDocument,
        IQueryHandler<SearchCorrespondenceTargetsQuery, List<CorrespondenceTargetDto>> Targets);

    private CorrespondenceReads BuildReads()
    {
        var repository = new CorrespondenceRepository(_db);
        var documents = new DocumentRepository(_db);
        var branches = new BranchRepository(_db);
        var circuits = new Repository<ExecutionCircuit>(_db);
        var appeals = new AppealRepository(_db);
        var delegations = new DelegationRepository(_db);
        var portal = new PortalRepository(_db);
        var users = new UserRepository(_db);
        var time = TestClock.Provider;
        return new CorrespondenceReads(
            new SearchCorrespondencesQueryHandler(
                repository, branches, time, TestClock.TimeZone,
                Array.Empty<IPipelineBehavior<SearchCorrespondencesQuery, PagedResult<CorrespondenceListItemDto>>>()),
            new GetCorrespondenceQueryHandler(
                repository, documents, circuits, branches, time, TestClock.TimeZone,
                Array.Empty<IPipelineBehavior<GetCorrespondenceQuery, CorrespondenceDto>>()),
            new CountUnseenCorrespondencesQueryHandler(
                repository,
                Array.Empty<IPipelineBehavior<CountUnseenCorrespondencesQuery, int>>()),
            new ListCorrespondencesByDocumentQueryHandler(
                repository, documents, circuits, appeals, delegations, portal, branches, time, TestClock.TimeZone,
                Array.Empty<IPipelineBehavior<ListCorrespondencesByDocumentQuery, List<CorrespondenceListItemDto>>>()),
            new SearchCorrespondenceTargetsQueryHandler(
                documents, users, circuits, appeals, delegations, portal,
                Array.Empty<IPipelineBehavior<SearchCorrespondenceTargetsQuery, List<CorrespondenceTargetDto>>>()));
    }

    /// <summary>بناء معالجات الكتابة فوق خدمة اختبارية بعينها (ساعة/مستودع/وحدة عمل مخصصة).</summary>
    private CorrespondenceWrites BuildWrites(
        CorrespondenceService service,
        IUnitOfWork? uow = null,
        ICorrespondenceRepository? letters = null,
        TimeProvider? clock = null)
    {
        var unitOfWork = uow ?? new UnitOfWork(_db);
        var repository = letters ?? new CorrespondenceRepository(_db);
        var runner = new TransactionRunner(_db);
        var users = new UserRepository(_db);
        var documents = new DocumentRepository(_db);
        var time = clock ?? TestClock.Provider;
        var errors = new DbExceptionClassifier();
        return new CorrespondenceWrites(
            new CreateCorrespondenceCommandHandler(
                (ICorrespondenceWriteRules)service, users, documents, repository, unitOfWork, runner,
                _audit, time, errors,
                Array.Empty<IPipelineBehavior<CreateCorrespondenceCommand, CorrespondenceDto>>()),
            new AddCorrespondenceAddendumCommandHandler(
                (ICorrespondenceWriteRules)service, repository, users, unitOfWork, runner, _audit, time,
                Array.Empty<IPipelineBehavior<AddCorrespondenceAddendumCommand, CorrespondenceMessageDto>>()),
            new ReplyCorrespondenceCommandHandler(
                (ICorrespondenceWriteRules)service, repository, users, unitOfWork, runner, _audit, time, errors,
                Array.Empty<IPipelineBehavior<ReplyCorrespondenceCommand, CorrespondenceMessageDto>>()),
            new MarkCorrespondenceSeenCommandHandler(
                (ICorrespondenceWriteRules)service, repository, unitOfWork, runner, _audit, time, errors,
                Array.Empty<IPipelineBehavior<MarkCorrespondenceSeenCommand, CorrespondenceReceiptDto>>()));
    }

    /// <summary>
    /// P4-03: نطاق فاعل غير صالح (رئيس بلا فرع) = 403 لا 400 — نفس قاعدة
    /// P2-01e/f على المراسلات.
    /// </summary>
    [PostgresFact]
    public async Task Search_HeadWithoutBranch_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _letterSearch.SearchAsync(_head.Id, UserRole.Head, null, null, null, null, 1, 20));
    }


    private CorrespondenceService BuildService(
        ICorrespondenceRepository? letters = null, TimeProvider? clock = null,
        DocGenerator.Application.Common.IEntropySource? entropy = null)
    {
        return new CorrespondenceService(
            letters ?? new CorrespondenceRepository(_db),
            new DocumentRepository(_db),
            new BranchRepository(_db),
            new UserRepository(_db),
            new AppealRepository(_db),
            new DelegationRepository(_db),
            new PortalRepository(_db),
            clock ?? TestClock.Provider, TestClock.TimeZone,
            new Repository<Section>(_db),
            new Repository<ExecutionCircuit>(_db),
            entropy);
    }


    private async Task<Document> AddDocumentAsync(User owner)
    {
        var doc = new Document
        {
            BranchId = _branchId,
            CreatedById = owner.Id,
            IsDraft = false,
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "العلي",
            FileNumber = "77/2026",
            FileType = "تنفيذي",
            FileYear = "2026",
            Court = "دائرة تنفيذ دمشق",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    /// <summary>ربط الملف بقيد نطاق — شرط أهلية المراسلات المربوطة بالملف.</summary>
    private async Task LinkDocumentToEntryAsync(Document doc, int entryId)
    {
        // الربط عبر الجهة الطالبة الكلاسية (ApplicantPublicEntity) لا عبر
        // ExecutionApplicant (أُلغي ربطه السجلي بقرار المالك).
        doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "وزارة التعليم",
            RegistryId = entryId,
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>إسناد محامٍ بإنابة على الملف ليصبح «متابعًا» (أحد «محامي الملف»).</summary>
    private async Task MakeDelegationFollowerAsync(Document doc, int lawyerId)
    {
        _db.DocumentDelegations.Add(new DocumentDelegation
        {
            SourceDocumentId = doc.Id,
            AssignedLawyerId = lawyerId,
            CreatedById = _lawyer1.Id,
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Create_GeneralFromLawyer_GeneratesNumberAndOriginalMessage()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, Correspondence.ImportanceNormal, "<p>نطلب موافاتنا بالبيانات</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.StartsWith("DAM-", letter.CorrespondenceNumber);
        Assert.Equal("دمشق", letter.Governorate);
        Assert.Equal(_branchId, letter.BranchId);
        Assert.Equal("normal", letter.Importance);
        Assert.Equal(_delegate.Id, letter.TargetUserId);
        Assert.Single(letter.Messages);
        Assert.Equal("letter", letter.Messages[0].Kind);
        Assert.Equal(Correspondence.ViewStatusPending, letter.ViewStatus);
        Assert.Empty(letter.Receipts);
    }

    [PostgresFact]
    public async Task Create_NumberGeneration_UsesInjectedEntropy()
    {
        // P1-02: العشوائية عبر المصدر المحقون — بلا Random.Shared.
        var service = BuildService(entropy: new DeterministicEntropy(12345));
        var writes = BuildWrites(service);

        var letter = await writes.Create.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, Correspondence.ImportanceNormal, "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.Matches(@"^DAM-\d{4}-12345$", letter.CorrespondenceNumber);
    }

    [PostgresFact]
    public async Task Create_FileLinked_UsesDocumentBranchAndFileContext()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        // الملف المربوط يقبل مناديب نطاقه فقط: نربطه بقيد المندوب المستلم.
        await LinkDocumentToEntryAsync(doc, _entryId);

        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _delegate.Id, Correspondence.ImportanceUrgent, "<p>عاجل: زودونا بالمستندات</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.StartsWith("DAM-", letter.CorrespondenceNumber);
        Assert.Equal(doc.Id, letter.DocumentId);
        Assert.NotNull(letter.FileContext);
        Assert.Contains("أحمد", letter.FileContext.ExecutedName);
        Assert.Equal("urgent", letter.Importance);
    }

    [PostgresFact]
    public async Task Create_InvalidImportance_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "سوبر", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));
        Assert.Contains("الأهمية", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ToSelf_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _lawyer1.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));
        Assert.Contains("لنفسك", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ToManager_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _manager.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));
        Assert.Contains("المستلم", ex.Message);
    }

    [PostgresFact]
    public async Task Create_ManagerRole_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>نص</p>"),
            _manager.Id, "المدير", UserRole.Manager, null));
    }

    [PostgresFact]
    public async Task Create_FileLinked_ByNonOwnerLawyer_Throws()
    {
        var doc = await AddDocumentAsync(_lawyer1);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _delegate.Id, "normal", "<p>نص</p>"),
            _lawyer2.Id, "المحامي الثاني", UserRole.Lawyer, _branchId));
    }

    [PostgresFact]
    public async Task Create_GeneralFromDelegate_HasNullBranchAndEntityGovernorate()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _lawyer1.Id, "important", "<p>رد الجهة على طلبكم</p>"),
            _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);

        Assert.Null(letter.BranchId);
        Assert.Equal("دمشق", letter.Governorate);
        Assert.StartsWith("دمشق-", letter.CorrespondenceNumber);
        Assert.Equal("important", letter.Importance);
    }

    [PostgresFact]
    public async Task Create_GeneralFromDelegate_ToDepartmentHead_Succeeds()
    {
        // نقطة 4: المندوب (بلا فرع) يراسل رئيس قسم نشطًا حدّده صراحةً (مراسلة عامة).
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _head.Id, "normal", "<p>رسالة إلى رئيس القسم</p>"),
            _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);

        Assert.Null(letter.BranchId);
        Assert.Equal("دمشق", letter.Governorate);
        Assert.Equal(_head.Id, letter.TargetUserId);
        Assert.Null(letter.RecipientSectionId);
    }

    [PostgresFact]
    public async Task Create_GeneralFromDelegate_ToHeadInOtherGovernorate_VisibleInHisInbox()
    {
        // مندوب دمشق يراسل رئيس قسم حلب (محافظة أخرى): يجب أن تظهر في صندوقه رغم اختلاف
        // محافظة المرسِل (TargetUserId)، مطابقةً لعدّاد غير المقروء — لا «جرس بلا قائمة».
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _otherBranchHead.Id, "normal", "<p>رسالة عبر المحافظات</p>"),
            _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);

        Assert.Null(letter.BranchId);
        Assert.Equal("دمشق", letter.Governorate);
        Assert.Equal(_otherBranchHead.Id, letter.TargetUserId);

        var inbox = await _letterSearch.SearchAsync(
            _otherBranchHead.Id, UserRole.Head, _otherBranchId, null, null, null, 1, 20);
        Assert.Contains(inbox.Items, i => i.Id == letter.Id);

        // العدّاد والقائمة متطابقان (لا صفر كاذب).
        var unseen = await _unseenCount.CountUnseenAsync(_otherBranchHead.Id);
        Assert.True(unseen >= 1);
    }

    [PostgresFact]
    public async Task Create_DelegateWithoutScope_Throws()
    {
        var orphan = EntityBuilders.NewUser("corr_orphan", "مندوب بلا نطاق", UserRole.EntityManager, null);
        _db.Users.Add(orphan);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _lawyer1.Id, "normal", "<p>نص</p>"),
            orphan.Id, "مندوب بلا نطاق", UserRole.EntityManager, null));
        Assert.Contains("نطاق", ex.Message);
    }

    [PostgresFact]
    public async Task Head_SeesBranchCorrespondence_ButNotOtherGovernorate()
    {
        await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>للعلم</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var damascus = await _letterSearch.SearchAsync(
            _head.Id, UserRole.Head, _branchId, null, null, null, 1, 20);
        Assert.Equal(1, damascus.TotalCount);

        var aleppo = await _letterSearch.SearchAsync(
            _otherBranchHead.Id, UserRole.Head, _otherBranchId, null, null, null, 1, 20);
        Assert.Equal(0, aleppo.TotalCount);
    }

    [PostgresFact]
    public async Task Manager_SearchRequiresGovernorate()
    {
        await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>للعلم</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var blocked = await _letterSearch.SearchAsync(
            _manager.Id, UserRole.Manager, null, null, null, null, 1, 20);
        Assert.Equal(0, blocked.TotalCount);

        var allowed = await _letterSearch.SearchAsync(
            _manager.Id, UserRole.Manager, null, null, "دمشق", null, 1, 20);
        Assert.Equal(1, allowed.TotalCount);
    }

    [PostgresFact]
    public async Task Addendum_OnlyCreator_AndReply_OnlyTarget()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>الأصل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var addendum = await _addCorrespondenceAddendum.AddAddendumAsync(letter.Id,
            new AddCorrespondenceAddendumRequest("<p>لاحق المنشئ</p>"),
            _lawyer1.Id, "المحامي الأول");
        Assert.Equal("addendum", addendum.Kind);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _addCorrespondenceAddendum.AddAddendumAsync(
            letter.Id, new AddCorrespondenceAddendumRequest("<p>لاحق الدخيل</p>"),
            _delegate.Id, "مندوب الجهة"));

        var reply = await _replyCorrespondence.ReplyAsync(letter.Id,
            new ReplyCorrespondenceRequest("<p>رد المستلم</p>"),
            _delegate.Id, "مندوب الجهة");
        Assert.Equal("reply", reply.Kind);

        // رئيس القسم ليس طرفًا — لا يحق له الرد.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _replyCorrespondence.ReplyAsync(
            letter.Id, new ReplyCorrespondenceRequest("<p>رد الرئيس</p>"),
            _head.Id, "رئيس القسم"));
    }

    [PostgresTheory]
    [InlineData("create")]
    [InlineData("addendum")]
    [InlineData("reply")]
    public async Task BodyText_OverLimit_IsRejectedOnAllWritePaths(string path)
    {
        // النص الصافي فوق 10000 حرف يُرفض قبل الحفظ — والرسالة تذكر الحد.
        var oversized = $"<p>{new string('ن', 10_001)}</p>";
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>الأصل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var ex = path switch
        {
            "create" => await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
                new CreateCorrespondenceRequest(null, _delegate.Id, "normal", oversized),
                _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId)),
            "addendum" => await Assert.ThrowsAsync<ArgumentException>(() => _addCorrespondenceAddendum.AddAddendumAsync(
                letter.Id, new AddCorrespondenceAddendumRequest(oversized),
                _lawyer1.Id, "المحامي الأول")),
            _ => await Assert.ThrowsAsync<ArgumentException>(() => _replyCorrespondence.ReplyAsync(
                letter.Id, new ReplyCorrespondenceRequest(oversized),
                _delegate.Id, "مندوب الجهة")),
        };
        Assert.Contains("10000", ex.Message);
    }

    [PostgresFact]
    public async Task BodyText_AtLimit_IsAccepted()
    {
        // الحدّية: 10000 حرف بالضبط تُقبل — الحد للشذوذ لا للرسائل المشروعة.
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", $"<p>{new string('ن', 10_000)}</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        Assert.Contains(new string('ن', 10_000), letter.Messages.Single().BodyHtml);
    }

    [PostgresFact]
    public async Task BodyText_TagsDoNotCount_TowardLimit()
    {
        // 3000 حرف مرئي داخل ~21000 حرف وسوم (`<b>` المسموح): تُقبل لأن
        // المقياس النص الصافي لا HTML — ولو احتُسبت الوسوم لرُفضت.
        var body = string.Concat(Enumerable.Repeat("<b>ن</b>", 3000));
        Assert.True(body.Length > 10_000);

        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", body),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        Assert.Single(letter.Messages);
    }

    [PostgresTheory]
    [InlineData("get")]
    [InlineData("addendum")]
    [InlineData("reply")]
    [InlineData("markseen")]
    [InlineData("listbydoc")]
    public async Task MissingEntity_ThrowsKeyNotFound(string path)
    {
        // كيان غير موجود ← `KeyNotFoundException` (يترجم إلى 404)، لا
        // `ArgumentException` المخصص لمدخل التحقق الخاطئ (400).
        const int missing = int.MaxValue;
        var validBody = new AddCorrespondenceAddendumRequest("<p>نص</p>");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => path switch
        {
            "get" => _letterGet.GetByIdAsync(missing, _lawyer1.Id, UserRole.Lawyer, _branchId),
            "addendum" => _addCorrespondenceAddendum.AddAddendumAsync(missing, validBody, _lawyer1.Id, "المحامي الأول"),
            "reply" => _replyCorrespondence.ReplyAsync(missing,
                new ReplyCorrespondenceRequest("<p>نص</p>"), _delegate.Id, "مندوب الجهة"),
            "markseen" => _markCorrespondenceSeen.MarkSeenAsync(missing, _delegate.Id, "مندوب الجهة",
                UserRole.EntityManager, null),
            _ => _lettersByDocument.ListByDocumentAsync(missing, _lawyer1.Id, UserRole.Lawyer, _branchId),
        });
    }

    [PostgresFact]
    public async Task MarkSeen_TargetOnly_DocumentsOnce_AndReportsViewStatus()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "urgent", "<p>عاجل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var pending = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.Equal(Correspondence.ViewStatusPending, pending.ViewStatus);
        Assert.Empty(pending.Receipts);

        var first = await _markCorrespondenceSeen.MarkSeenAsync(
            letter.Id, _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);
        var second = await _markCorrespondenceSeen.MarkSeenAsync(
            letter.Id, _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);

        Assert.Equal(first.SeenAt, second.SeenAt);

        var stored = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.Equal(Correspondence.ViewStatusSeen, stored.ViewStatus);
        Assert.Single(stored.Receipts);
        Assert.Equal("مندوب الجهة", stored.Receipts[0].UserName);
    }

    [PostgresFact]
    public async Task Timestamps_ComeFromInjectedClock_NotSystemTime()
    {
        // حتمية الوقت: تجميد الساعة يجعل كل طوابع الكتابة مساوية للحظة
        // المحقونة — فأي `DateTime.UtcNow` مباشر متبقٍّ في مسارات الكتابة
        // الأربعة (تسطير/لاحق/رد/توثيق) سيُفشل هذا الاختبار.
        var frozen = new DateTimeOffset(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);
        var service = BuildService(clock: new FakeTimeProvider(frozen));
        var writes = BuildWrites(service, clock: new FakeTimeProvider(frozen));

        var letter = await writes.Create.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        Assert.Equal(frozen.UtcDateTime, letter.CorrespondenceDate);
        Assert.Equal(frozen.UtcDateTime, letter.CreatedAt);
        Assert.Equal(frozen.UtcDateTime, Assert.Single(letter.Messages).MessageDate);

        var receipt = await writes.MarkSeen.MarkSeenAsync(
            letter.Id, _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);
        Assert.Equal(frozen.UtcDateTime, receipt.SeenAt);

        var addendum = await writes.AddAddendum.AddAddendumAsync(letter.Id,
            new AddCorrespondenceAddendumRequest("<p>لاحق</p>"),
            _lawyer1.Id, "المحامي الأول");
        Assert.Equal(frozen.UtcDateTime, addendum.MessageDate);

        var reply = await writes.Reply.ReplyAsync(letter.Id,
            new ReplyCorrespondenceRequest("<p>رد</p>"),
            _delegate.Id, "مندوب الجهة");
        Assert.Equal(frozen.UtcDateTime, reply.MessageDate);
    }

    [PostgresTheory]
    [InlineData("lawyer")]
    [InlineData("head")]
    [InlineData("manager")]
    public async Task MarkSeen_Rejected_ForEveryoneButTheTarget(string role)
    {
        // القارئ غير المستلم يقرأ الحالة ولا ينشئ توثيقًا: «مشاهدة» بلا مشاهدة
        // تُفسد العدّاد وتدّعي طرفًا استلم وهو لم يستلم.
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "urgent", "<p>عاجل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var actor = role switch
        {
            "lawyer" => _lawyer1,
            "head" => _head,
            _ => _manager,
        };
        var actorRole = role switch
        {
            "lawyer" => UserRole.Lawyer,
            "head" => UserRole.Head,
            _ => UserRole.Manager,
        };
        int? actorBranch = role == "lawyer" || role == "head" ? _branchId : null;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _markCorrespondenceSeen.MarkSeenAsync(
            letter.Id, actor.Id, "قارئ", actorRole, actorBranch));

        // لم يُنشأ توثيق باسم القارئ، والحالة تبقى «بانتظار» عند المستلم.
        var stored = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.Equal(Correspondence.ViewStatusPending, stored.ViewStatus);
        Assert.Empty(stored.Receipts);
    }

    [PostgresFact]
    public async Task Receipts_AreFilteredToTarget_AndListReportsStatusAndRight()
    {
        // مستند قديم: توثيقات أنشأها مرسلون وقت كان الحقل مفتوحًا للجميع.
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "urgent", "<p>عاجل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        var entity = await _db.Correspondences.FirstAsync(c => c.Id == letter.Id);
        entity.Receipts.Add(new CorrespondenceReceipt
        {
            CorrespondenceId = entity.Id,
            UserId = _lawyer1.Id,
            UserName = "المحامي الأول",
            SeenAt = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
        });
        await _db.SaveChangesAsync();

        // القارئ (المدير) يرى توثيق المستلم وحده — لا توثيقه القديم ولا أي اسم آخر.
        var seenByManager = await _letterGet.GetByIdAsync(
            letter.Id, _manager.Id, UserRole.Manager, null);
        Assert.Equal(Correspondence.ViewStatusPending, seenByManager.ViewStatus);
        Assert.Empty(seenByManager.Receipts);
        // وحق التوثيق في التفاصيل قرار خادم: المدير يقرأ ولا يوثق ولا يرد.
        Assert.False(seenByManager.CanMarkSeen);
        Assert.False(seenByManager.CanReply);

        // المرسل المنشئ يقرأ التفاصيل بلا حق توثيق ولا رد، فالقاعدة على هوية المستلم.
        var seenByCreator = await _letterGet.GetByIdAsync(
            letter.Id, _lawyer1.Id, UserRole.Lawyer, _branchId);
        Assert.False(seenByCreator.CanMarkSeen);
        Assert.False(seenByCreator.CanReply);

        // المستلم وحده يحمل حقّي التوثيق والرد في التفاصيل (وهو ما تُبني عليه الواجهة).
        var seenByTarget = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.True(seenByTarget.CanMarkSeen);
        Assert.True(seenByTarget.CanReply);

        await _markCorrespondenceSeen.MarkSeenAsync(
            letter.Id, _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);
        var afterTargetSeen = await _letterGet.GetByIdAsync(
            letter.Id, _manager.Id, UserRole.Manager, null);
        Assert.Equal(Correspondence.ViewStatusSeen, afterTargetSeen.ViewStatus);
        Assert.Single(afterTargetSeen.Receipts);
        Assert.Equal(_delegate.Id, afterTargetSeen.Receipts[0].UserId);

        // القائمة: الحالة مشتركة للجميع، وحقّا التوثيق والرد للمستلم وحده.
        // (المدير لا يطلب قائمة بلا محافظة — فلتره الإجباري.)
        var listForManager = await _letterSearch.SearchAsync(
            _manager.Id, UserRole.Manager, null, null, letter.Governorate, null, 1, 20);
        var managerRow = listForManager.Items.Single(i => i.Id == letter.Id);
        Assert.Equal(Correspondence.ViewStatusSeen, managerRow.ViewStatus);
        Assert.False(managerRow.CanMarkSeen);
        Assert.False(managerRow.CanReply);

        var listForTarget = await _letterSearch.SearchAsync(
            _delegate.Id, UserRole.EntityManager, null, null, null, null, 1, 20);
        var targetRow = listForTarget.Items.Single(i => i.Id == letter.Id);
        Assert.True(targetRow.CanMarkSeen);
        Assert.True(targetRow.CanReply);
    }

    [PostgresFact]
    public async Task UnseenCount_CountsAllUnseenForTargetOnly()
    {
        var urgent = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "urgent", "<p>عاجل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>عادي</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        // الشارة تشمل كل غير المؤكَّد المشاهدة لا العاجل وحده.
        Assert.Equal(2, await _unseenCount.CountUnseenAsync(_delegate.Id));
        // المنشئ يعرف محتواه — لا تنبيه له على ما سطّره.
        Assert.Equal(0, await _unseenCount.CountUnseenAsync(_lawyer1.Id));

        await _markCorrespondenceSeen.MarkSeenAsync(
            urgent.Id, _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);
        Assert.Equal(1, await _unseenCount.CountUnseenAsync(_delegate.Id));
    }

    [PostgresFact]
    public async Task Reply_RecordsSeenReceiptAutomatically()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>الأصل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        Assert.Equal(1, await _unseenCount.CountUnseenAsync(_delegate.Id));

        await _replyCorrespondence.ReplyAsync(letter.Id, new ReplyCorrespondenceRequest("<p>رد المستلم</p>"),
            _delegate.Id, "مندوب الجهة");

        // الرد يُوثّق المشاهدة تلقائيًا: الحالة «تمت المشاهدة»، وتوثيق واحد للمستلم،
        // ويخرج من عدّاد غير المؤكَّد المشاهدة — بلا حاجة لزر «تمت المشاهدة».
        var stored = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.Equal(Correspondence.ViewStatusSeen, stored.ViewStatus);
        var receipt = Assert.Single(stored.Receipts);
        Assert.Equal(_delegate.Id, receipt.UserId);
        Assert.Equal(0, await _unseenCount.CountUnseenAsync(_delegate.Id));

        // التوثيق لا يُكرَّر عند الرد مرة أخرى، ويبقى أول توثيق هو المرجع.
        var firstSeenAt = receipt.SeenAt;
        await _replyCorrespondence.ReplyAsync(letter.Id, new ReplyCorrespondenceRequest("<p>رد ثانٍ</p>"),
            _delegate.Id, "مندوب الجهة");
        var afterSecondReply = await _letterGet.GetByIdAsync(
            letter.Id, _delegate.Id, UserRole.EntityManager, null);
        var again = Assert.Single(afterSecondReply.Receipts);
        Assert.Equal(firstSeenAt, again.SeenAt);
    }

    [PostgresFact]
    public async Task SearchTargets_FindsActivePartyMembersWithoutSelf()
    {
        var targets = await _targets.SearchTargetsAsync(
            _lawyer1.Id, UserRole.Lawyer, _branchId, "مندوب الجهة", null, default);

        Assert.Equal(2, targets.Count);
        Assert.All(targets, t => Assert.NotEqual(_lawyer1.Id, t.UserId));
        var names = targets.Select(t => t.FullName).ToList();
        Assert.Contains("مندوب الجهة", names);
        Assert.Contains("مندوب الجهة الثاني", names);
    }

    [PostgresFact]
    public async Task Delegate_SeesOnlyOwnDocumentCorrespondences()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        // المراسلات المربوطة بملف تقتضي مستلمًا ضمن نطاق الملف: نربط الملف بقيد نطاق المندوبين أولًا.
        await LinkDocumentToEntryAsync(doc, _entryId);
        await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _delegate.Id, "normal", "<p>للأول</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _delegate2.Id, "normal", "<p>للثاني</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        var mine = await _lettersByDocument.ListByDocumentAsync(
            doc.Id, _delegate.Id, UserRole.EntityManager, null);
        Assert.Single(mine);
        Assert.Equal("للأول", mine[0].Snippet);

        var headView = await _lettersByDocument.ListByDocumentAsync(
            doc.Id, _head.Id, UserRole.Head, _branchId);
        Assert.Equal(2, headView.Count);
    }

    [PostgresFact]
    public async Task Create_FileLinkedOnBranchlessDoc_FallsBackToActorBranch()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        doc.BranchId = null;
        await _db.SaveChangesAsync();
        // الملف المربوط يقبل مناديب نطاقه فقط: نربطه بقيد المندوب المستلم.
        await LinkDocumentToEntryAsync(doc, _entryId);

        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _delegate.Id, "normal", "<p>على ملف قديم</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.Equal(_branchId, letter.BranchId);
        Assert.Equal("دمشق", letter.Governorate);
        Assert.StartsWith("DAM-", letter.CorrespondenceNumber);
    }

    [PostgresFact]
    public async Task Numbers_AreUniqueAcrossLetters()
    {
        var first = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>أول</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);
        var second = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>ثانٍ</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.NotEqual(first.CorrespondenceNumber, second.CorrespondenceNumber);
    }

    [PostgresFact]
    public async Task SearchTargets_CapsResultsAtTwenty()
    {
        for (var i = 0; i < 25; i++)
            _db.Users.Add(EntityBuilders.NewUser($"corr_cap{i:00}", $"مرشح تجريبي {i:00}", UserRole.Lawyer, _branchId));
        await _db.SaveChangesAsync();

        var targets = await _targets.SearchTargetsAsync(
            _lawyer1.Id, UserRole.Lawyer, _branchId, "مرشح تجريبي", null, default);

        Assert.Equal(20, targets.Count);
        Assert.All(targets, t => Assert.Contains("مرشح تجريبي", t.FullName));
    }

    [PostgresFact]
    public async Task SearchTargets_General_RemainsOpenAcrossRoles()
    {
        var targets = await _targets.SearchTargetsAsync(
            _lawyer1.Id, UserRole.Lawyer, _branchId, "قسم", null, default);

        var names = targets.Select(t => t.FullName).ToList();
        Assert.Contains("رئيس القسم", names);
    }

    [PostgresFact]
    public async Task SearchTargets_DelegateOnFileLinked_ReturnsDocumentLawyersOnly()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var targets = await _targets.SearchTargetsAsync(
            _delegate.Id, UserRole.EntityManager, null, "المحامي", doc.Id, default);

        var names = targets.Select(t => t.FullName).ToList();
        // مالك الملف فقط هو المؤهل؛ زميل غير منشئ وغير مسند (المحامي الثالث) مستبعد.
        Assert.Single(targets);
        Assert.Contains("المحامي الأول", names);
        Assert.DoesNotContain("المحامي الثالث", names);
        Assert.DoesNotContain("مندوب الجهة", names);
    }

    [PostgresFact]
    public async Task SearchTargets_DelegateOnFileLinked_IncludesDelegationFollower()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);
        await MakeDelegationFollowerAsync(doc, _lawyer2.Id);

        var targets = await _targets.SearchTargetsAsync(
            _delegate.Id, UserRole.EntityManager, null, "المحامي", doc.Id, default);

        var names = targets.Select(t => t.FullName).ToList();
        Assert.Contains("المحامي الأول", names);
        Assert.Contains("المحامي الثاني", names);
    }

    [PostgresFact]
    public async Task SearchTargets_LawyerOnFileLinked_ReturnsScopeDelegatesOnly()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var targets = await _targets.SearchTargetsAsync(
            _lawyer1.Id, UserRole.Lawyer, _branchId, "مندوب", doc.Id, default);

        var names = targets.Select(t => t.FullName).ToList();
        Assert.Equal(3, targets.Count);
        Assert.Contains("مندوب الجهة", names);
        Assert.Contains("مندوب الجهة الثاني", names);
        Assert.Contains("مندوب الهوية الأم", names);
        // مندوب خارج قيد الملف/مجموعته مستبعد، والرؤساء خارج النطاق مستبعدون.
        Assert.DoesNotContain("مندوب حلب", names);
        Assert.DoesNotContain("رئيس القسم", names);
    }

    [PostgresFact]
    public async Task SearchTargets_FileLinked_OutOfScopeActor_Throws()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);
        // المندوب مرتبط بقيد حلب — خارج نطاق ملف دمشق.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _targets.SearchTargetsAsync(
            _outDelegate.Id, UserRole.EntityManager, null, "المحامي", doc.Id, default));
        // محامٍ غير منشئ وغير مسند لا يستطيع البحث عن مستلمي الملف.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _targets.SearchTargetsAsync(
            _lawyer3.Id, UserRole.Lawyer, _branchId, "مندوب", doc.Id, default));
    }

    [PostgresFact]
    public async Task SearchTargets_FileLinked_HeadBehavesLikeLawyer()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var targets = await _targets.SearchTargetsAsync(
            _head.Id, UserRole.Head, _branchId, "مندوب", doc.Id, default);

        var names = targets.Select(t => t.FullName).ToList();
        Assert.Equal(3, targets.Count);
        Assert.Contains("مندوب الجهة", names);
        Assert.DoesNotContain("مندوب حلب", names);
    }

    [PostgresFact]
    public async Task Create_FileLinkedByDelegate_ToUninvolvedLawyer_Throws()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _lawyer3.Id, "normal", "<p>نص</p>"),
            _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null));
        Assert.Contains("محامي الملف", ex.Message);
    }

    [PostgresFact]
    public async Task Create_FileLinkedByLawyer_ToOutOfScopeDelegate_Throws()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _outDelegate.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));
        Assert.Contains("مندوب جهة", ex.Message);
    }

    [PostgresFact]
    public async Task Create_FileLinkedByLawyer_ToHead_Throws()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _head.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));
        Assert.Contains("مندوب جهة", ex.Message);
    }

    [PostgresFact]
    public async Task Create_FileLinkedByDelegate_ToDocumentOwner_Succeeds()
    {
        var doc = await AddDocumentAsync(_lawyer1);
        await LinkDocumentToEntryAsync(doc, _entryId);

        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(doc.Id, _lawyer1.Id, "normal", "<p>استفسار عن الملف</p>"),
            _delegate.Id, "مندوب الجهة", UserRole.EntityManager, null);

        Assert.Equal(doc.Id, letter.DocumentId);
        Assert.Equal(_lawyer1.Id, letter.TargetUserId);
        Assert.StartsWith("DAM-", letter.CorrespondenceNumber);
    }

    [PostgresFact]
    public async Task SearchTargets_GeneralActors_ByQueryAndSelfExclusion_SameAsBefore()
    {
        // عام (بلا ملف): مندوب الجهة يبحث بحرية بين المحامين، والمحامون بين المناديب.
        var byDelegate = await _targets.SearchTargetsAsync(
            _delegate.Id, UserRole.EntityManager, null, "المحامي", null, default);
        Assert.All(byDelegate, t => Assert.NotEqual(_delegate.Id, t.UserId));
        Assert.Contains(byDelegate, t => t.FullName == "المحامي الأول");
        Assert.DoesNotContain(byDelegate, t => t.FullName == "مندوب الجهة");
    }

    /// <summary>
    /// وحدة عمل اختبارية تُفشل أول حفظ (أو أول N حفظ) باستثناء تفرّد حقيقي من
    /// المزود — بلا محاكاة: تُنشئ قاعدة لحظية وتُدخل صفّين بنفس الرقم الفريد
    /// وتلتقط DbUpdateException الفعلي، فيمر عبر المصنّف الحقيقي في الخدمة.
    /// </summary>
    private sealed class FailCountingUnitOfWork : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;
        private readonly int _failTimes;
        private readonly Func<Exception> _failureFactory;
        private Exception? _failure;
        public int Calls { get; private set; }

        public FailCountingUnitOfWork(IUnitOfWork inner, int failTimes, Func<Exception>? failureFactory = null)
        {
            _inner = inner;
            _failTimes = failTimes;
            _failureFactory = failureFactory ?? BuildRealUniqueViolation;
        }

        public void ClearChanges() => _inner.ClearChanges();

        public async Task<int> SaveChangesAsync(CancellationToken ct = default)
        {
            Calls++;
            if (Calls <= _failTimes)
                throw _failure ??= _failureFactory();
            return await _inner.SaveChangesAsync(ct);
        }

        private static DbUpdateException BuildRealUniqueViolation()
        {
            // قاعدة معزولة: الصفوف المتسابقة لا تُلوّث قاعدة الحالة الجارية.
            var pg = PostgresTestDb.Create();
            try
            {
                using var db = pg.CreateContext();
                // الفرع لازم للمحامي (قيد القاعدة) — الدور هنا عرضي لتوليد تعارض فريد.
                var damascus = db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" }).Entity;
                db.SaveChanges();
                var maker = new User { Username = "conflict_maker", FullName = "صانع التعارض", Role = UserRole.Lawyer, BranchId = damascus.Id, PasswordHash = "x" };
                var target = new User { Username = "conflict_target", FullName = "مستلم التعارض", Role = UserRole.EntityManager, PasswordHash = "x" };
                db.Users.AddRange(maker, target);
                db.SaveChanges();
                var duplicate = () => new Correspondence
                {
                    Governorate = "دمشق",
                    CreatedById = maker.Id,
                    TargetUserId = target.Id,
                    CorrespondenceNumber = "CNF-2026-0001",
                    Importance = Correspondence.ImportanceNormal,
                };
                db.Correspondences.Add(duplicate());
                db.SaveChanges();
                db.Correspondences.Add(duplicate());
                try
                {
                    db.SaveChanges();
                }
                catch (DbUpdateException ex)
                {
                    return ex;
                }
                throw new InvalidOperationException("تعذّر توليد تعارض فريد حقيقي من المزود");
            }
            finally
            {
                pg.Dispose();
            }
        }
    }

    /// <summary>
    /// مستودع مراسلات مغلّف يسجّل كل رقمٍ عُرض على فحص التفرّد (NumberExistsAsync)
    /// ويفوّض بقية الاستعلامات للمستودع الحقيقي — لإثبات أن السباق غيّر المرشّح
    /// فعليًا لا أن المحاولة الثانية نجحت بالرقم المتصادم نفسه.
    /// </summary>
    private sealed class RecordingCorrespondenceRepository : ICorrespondenceRepository
    {
        private readonly CorrespondenceRepository _inner;

        public RecordingCorrespondenceRepository(DocGeneratorDbContext db) => _inner = new CorrespondenceRepository(db);

        public List<string> CheckedCandidates { get; } = new();

        public Task<Correspondence?> GetByIdAsync(int id, CancellationToken ct = default) => _inner.GetByIdAsync(id, ct);

        public Task<List<Correspondence>> ListAsync(CancellationToken ct = default) => _inner.ListAsync(ct);

        public Task<List<Correspondence>> ListNoTrackingAsync(CancellationToken ct = default) => _inner.ListNoTrackingAsync(ct);

        public Task AddAsync(Correspondence entity, CancellationToken ct = default) => _inner.AddAsync(entity, ct);

        public void Update(Correspondence entity) => _inner.Update(entity);

        public void Remove(Correspondence entity) => _inner.Remove(entity);

        public Task<(List<Correspondence> Items, int TotalCount)> SearchForPartyAsync(
            int userId, string? q, string? importance, int page, int perPage, CancellationToken ct = default)
            => _inner.SearchForPartyAsync(userId, q, importance, page, perPage, ct);

        public Task<(List<Correspondence> Items, int TotalCount)> SearchForBranchAsync(
            int userId, int branchId, string governorate, string? q, string? importance, int page, int perPage, CancellationToken ct = default)
            => _inner.SearchForBranchAsync(userId, branchId, governorate, q, importance, page, perPage, ct);

        public Task<(List<Correspondence> Items, int TotalCount)> SearchForScopeAsync(
            int userId, int branchId, int sectionId, string? q, string? importance, int page, int perPage, CancellationToken ct = default)
            => _inner.SearchForScopeAsync(userId, branchId, sectionId, q, importance, page, perPage, ct);

        public Task<(List<Correspondence> Items, int TotalCount)> SearchAllAsync(
            string? governorate, string? q, string? importance, int page, int perPage, CancellationToken ct = default)
            => _inner.SearchAllAsync(governorate, q, importance, page, perPage, ct);

        public Task<List<string>> GetGovernoratesAsync(CancellationToken ct = default) => _inner.GetGovernoratesAsync(ct);

        public Task<Correspondence?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default) => _inner.GetByIdWithDetailsAsync(id, ct);

        public Task<List<Correspondence>> ListByDocumentAsync(int documentId, CancellationToken ct = default) => _inner.ListByDocumentAsync(documentId, ct);

        public async Task<bool> NumberExistsAsync(string correspondenceNumber, CancellationToken ct = default)
        {
            CheckedCandidates.Add(correspondenceNumber);
            return await _inner.NumberExistsAsync(correspondenceNumber, ct);
        }

        public Task<int> CountUnseenForTargetAsync(int userId, CancellationToken ct = default) => _inner.CountUnseenForTargetAsync(userId, ct);

        public Task<CorrespondenceReceipt?> FindReceiptAsync(int correspondenceId, int userId, CancellationToken ct = default) => _inner.FindReceiptAsync(correspondenceId, userId, ct);

        public Task<Correspondence?> GetTrackedWithDetailsAsync(int id, CancellationToken ct = default) => _inner.GetTrackedWithDetailsAsync(id, ct);
    }

    [PostgresFact]
    public async Task Create_RaceConflict_RetriesWithFreshNumberAndSucceeds()
    {
        // المحاولة الأولى تصطدم بالقيد الفريد (سباق ترقيم) فتُعاد بالتوليد برقم جديد.
        var recorder = new RecordingCorrespondenceRepository(_db);
        var uow = new FailCountingUnitOfWork(new UnitOfWork(_db), failTimes: 1);
        var service = BuildService(recorder);
        var writes = BuildWrites(service, uow, recorder);

        var letter = await writes.Create.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>سباق الترقيم</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.Equal(2, uow.Calls);
        Assert.StartsWith("DAM-", letter.CorrespondenceNumber);
        Assert.Single(letter.Messages);
        // رقم الرسالة الأولى يتبع الرقم النهائي بعد حل السباق — لا الرقم المتصادم.
        Assert.Equal(letter.CorrespondenceNumber, letter.Messages[0].MessageNumber);
        // التدقيق سُجّل مرة واحدة داخل المحاولة الناجحة، وصف واحد فقط في القاعدة.
        Assert.Single(_audit.Actions, "create_correspondence");
        Assert.Equal(1, await _db.Correspondences.CountAsync());
        // إثبات «تغيّر المرشّح» الذي كان مستنتجًا لا مثبتًا: أول رقم عُرض على فحص
        // التفرّد ≠ الرقم النهائي، والرقم النهائي صدر عن التوليد الثاني بعد الاصطدام.
        // (احتمال تصادف الرقمين عشوائيًا 1/100,000 — نفس حتمية اختبارات التفرّد القائمة.)
        Assert.Equal(2, recorder.CheckedCandidates.Count);
        Assert.NotEqual(recorder.CheckedCandidates[0], letter.CorrespondenceNumber);
        Assert.Equal(recorder.CheckedCandidates[1], letter.CorrespondenceNumber);
    }

    [PostgresFact]
    public async Task Create_PersistentConflict_ThrowsFriendlyAfterExhaustion()
    {
        // 20 = حد محاولات التوليد: كل المحاولات متصادمة فيُرفض الطلب برسالة مفهومة بلا صف يتيم.
        var uow = new FailCountingUnitOfWork(new UnitOfWork(_db), failTimes: 20);
        var service = BuildService();
        var writes = BuildWrites(service, uow);

        var ex = await Assert.ThrowsAsync<DocumentConflictException>(() => writes.Create.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>سباق مستعصٍ</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));

        Assert.Contains("رقم فريد", ex.Message);
        Assert.Equal(20, uow.Calls);
        Assert.Empty(_audit.Actions);
        Assert.Equal(0, await _db.Correspondences.CountAsync());
    }

    [PostgresFact]
    public async Task Create_NonUniqueFailure_PropagatesWithoutRetry()
    {
        // الفشل غير الفريد (عطل حفظ عام) لا يُعاد: يتصاعد كما هو من أول محاولة.
        var boom = new DbUpdateException("فشل حفظ", new InvalidOperationException("سبب داخلي غير فريد"));
        var uow = new FailCountingUnitOfWork(new UnitOfWork(_db), failTimes: 1, failureFactory: () => boom);
        var service = BuildService();
        var writes = BuildWrites(service, uow);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => writes.Create.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>نص</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId));

        Assert.Same(boom, ex);
        Assert.Equal(1, uow.Calls);
        Assert.Empty(_audit.Actions);
        Assert.Equal(0, await _db.Correspondences.CountAsync());
    }

    [PostgresFact]
    public async Task Messages_AreNumberedSequentiallyWithinLetterScope()
    {
        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(null, _delegate.Id, "normal", "<p>الأصل</p>"),
            _lawyer1.Id, "المحامي الأول", UserRole.Lawyer, _branchId);

        Assert.Equal(letter.CorrespondenceNumber, letter.Messages[0].MessageNumber);

        var addendum = await _addCorrespondenceAddendum.AddAddendumAsync(letter.Id,
            new AddCorrespondenceAddendumRequest("<p>لاحق أول</p>"),
            _lawyer1.Id, "المحامي الأول");
        Assert.Equal(letter.CorrespondenceNumber + "-2", addendum.MessageNumber);

        var reply = await _replyCorrespondence.ReplyAsync(letter.Id,
            new ReplyCorrespondenceRequest("<p>رد المستلم</p>"),
            _delegate.Id, "مندوب الجهة");
        Assert.Equal(letter.CorrespondenceNumber + "-3", reply.MessageNumber);

        var secondAddendum = await _addCorrespondenceAddendum.AddAddendumAsync(letter.Id,
            new AddCorrespondenceAddendumRequest("<p>لاحق ثانٍ</p>"),
            _lawyer1.Id, "المحامي الأول");
        Assert.Equal(letter.CorrespondenceNumber + "-4", secondAddendum.MessageNumber);

        // الخيط كاملًا مرتب بالمعرّف، وأرقامه مميزة داخل النطاق.
        var full = await _letterGet.GetByIdAsync(letter.Id, _lawyer1.Id, UserRole.Lawyer, _branchId);
        Assert.Equal(4, full.Messages.Count);
        Assert.Equal(
            new[] { letter.CorrespondenceNumber, addendum.MessageNumber, reply.MessageNumber, secondAddendum.MessageNumber },
            full.Messages.Select(m => m.MessageNumber).ToArray());
        Assert.Equal(4, full.Messages.Select(m => m.MessageNumber).Distinct().Count());
    }

    private async Task<(User Sub, int SectionId)> AddSubHeadWithSectionAsync()
    {
        var section = new Section
        {
            Name = "شعبة مصياف",
            NameNorm = ArabicNameNormalizer.Normalize("شعبة مصياف"),
            BranchId = _branchId,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        _db.Sections.Add(section);
        await _db.SaveChangesAsync();
        var sub = EntityBuilders.NewUser("corr_sub", "رئيس الشعبة", UserRole.SubHead, _branchId);
        sub.SectionId = section.Id;
        _db.Users.Add(sub);
        await _db.SaveChangesAsync();
        return (sub, section.Id);
    }

    private async Task<Document> AddSectionDocumentAsync(User owner, int? sectionId)
    {
        var circuit = new ExecutionCircuit
        {
            BranchId = _branchId,
            SectionId = sectionId,
            Name = sectionId.HasValue ? "دائرة الشعبة" : "دائرة القسم",
            NameNorm = ArabicNameNormalizer.Normalize(sectionId.HasValue ? "دائرة الشعبة" : "دائرة القسم"),
            IsActive = true,
            CreatedById = _head.Id,
        };
        _db.ExecutionCircuits.Add(circuit);
        await _db.SaveChangesAsync();
        var doc = await AddDocumentAsync(owner);
        doc.ExecutionCircuitId = circuit.Id;
        await _db.SaveChangesAsync();
        return doc;
    }

    [PostgresFact]
    public async Task SubHead_FileLinked_Create_AllowedInOwnSectionOnly()
    {
        var (sub, sectionId) = await AddSubHeadWithSectionAsync();
        var ownDoc = await AddSectionDocumentAsync(_lawyer1, sectionId);
        await LinkDocumentToEntryAsync(ownDoc, _entryId);
        var otherDoc = await AddSectionDocumentAsync(_lawyer1, null);
        await LinkDocumentToEntryAsync(otherDoc, _entryId);

        var letter = await _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(ownDoc.Id, _delegate.Id, "normal", "<p>من الشعبة</p>"),
            sub.Id, "رئيس الشعبة", UserRole.SubHead, _branchId, default, sectionId);
        Assert.Equal(ownDoc.Id, letter.DocumentId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(otherDoc.Id, _delegate.Id, "normal", "<p>خارج النطاق</p>"),
            sub.Id, "رئيس الشعبة", UserRole.SubHead, _branchId, default, sectionId));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createCorrespondence.CreateAsync(
            new CreateCorrespondenceRequest(ownDoc.Id, _delegate.Id, "normal", "<p>بلا شعبة</p>"),
            sub.Id, "رئيس الشعبة", UserRole.SubHead, _branchId, default, null));
    }

    [PostgresFact]
    public async Task SubHead_FileLinked_SearchTargets_GatedByScope()
    {
        var (sub, sectionId) = await AddSubHeadWithSectionAsync();
        var ownDoc = await AddSectionDocumentAsync(_lawyer1, sectionId);
        await LinkDocumentToEntryAsync(ownDoc, _entryId);
        var otherDoc = await AddSectionDocumentAsync(_lawyer1, null);
        await LinkDocumentToEntryAsync(otherDoc, _entryId);

        var targets = await _targets.SearchTargetsAsync(
            sub.Id, UserRole.SubHead, _branchId, "مندوب", ownDoc.Id, default, sectionId);
        Assert.NotEmpty(targets);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _targets.SearchTargetsAsync(
            sub.Id, UserRole.SubHead, _branchId, "مندوب", otherDoc.Id, default, sectionId));
    }
}
