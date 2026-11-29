using DocGenerator.TestSupport.Builders;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.PublicEntities;
using DocGenerator.Application.UseCases.Portal;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات عزل نطاق بوابة مندوب الجهة (المرحلة 3): قاعدة «أي تطابق طرفي
/// بقيد نهائي»، إخفاء قيود الانتظار، و404 للملفات خارج النطاق.
/// </summary>
public class PortalScopingTests : PostgresDbTest
{
    private readonly IPortalService _portal;
    private readonly PortalReadHandlers _reads;
    private readonly ICommandHandler<RenamePublicEntityGroupCommand, RenameGroupResponse> _renameGroup;
    private readonly FakeAuditLogger _audit = new();
    private readonly int _groupAId;
    private readonly int _entryAId;
    private readonly int _entryBId;
    private readonly int _entryPendingId;
    private readonly int _delegateGroupId;
    private readonly int _delegateEntryAId;
    private readonly int _managerId;

    public PortalScopingTests()
    {

        // مستخدم مرجعي (Id=1) لملكية إنشاء القيود قبل إدراجها.
        _db.Users.Add(new User { Username = "creator", FullName = "منشئ", Role = UserRole.Admin, PasswordHash = "x" });
        _db.SaveChanges();

        var manager = new User { Username = "entity_manager", FullName = "مدير السجل", Role = UserRole.Manager, PasswordHash = "x" };
        _db.Users.Add(manager);
        _db.SaveChanges();
        _managerId = manager.Id;

        var groupA = new PublicEntityGroup { CanonicalName = "وزارة التعليم", EntityType = PublicEntityTypeCatalog.Ministry };
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("دمشق").WithBranchName("الفرع الرئيسي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        groupA.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupA).WithGovernorate("حلب").WithBranchName("فرع حلب").WithStatus(EntityStatusCatalog.Pending).WithCreatedBy(1).Build());
        var groupB = new PublicEntityGroup { CanonicalName = "مديرية النقل", EntityType = PublicEntityTypeCatalog.Administration };
        groupB.Entries.Add(PublicEntityBuilder.Create().ForGroup(groupB).WithGovernorate("دمشق").WithBranchName("فرع النقل").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.AddRange(groupA, groupB);
        _db.SaveChanges();
        _groupAId = groupA.Id;
        _entryAId = groupA.Entries.First(e => e.Status == EntityStatusCatalog.Final).Id;
        _entryPendingId = groupA.Entries.First(e => e.Status == EntityStatusCatalog.Pending).Id;
        _entryBId = groupB.Entries.First().Id;

        var delegateGroup = new User { Username = "delegate_group", FullName = "مندوب الوزارة", Role = UserRole.EntityManager, PasswordHash = "x" };
        var delegateGroup2 = new User { Username = "delegate_group2", FullName = "مندوب الوزارة ٢", Role = UserRole.EntityManager, PasswordHash = "x", PortalGroupId = _groupAId };
        var delegateEntry = new User { Username = "delegate_entry", FullName = "مندوب القيد", Role = UserRole.EntityManager, PasswordHash = "x", PortalEntryId = _entryAId };
        _db.Users.AddRange(delegateGroup, delegateGroup2, delegateEntry);
        _db.SaveChanges();
        // مستخدم المندوب الأول يُربط بعد حفظ المجموعة:
        delegateGroup.PortalGroupId = _groupAId;
        _db.SaveChanges();
        _delegateGroupId = delegateGroup.Id;
        _delegateEntryAId = delegateEntry.Id;

        _portal = PortalServiceFactory.Create(_db, _audit);
        _reads = PortalReadHandlerFactory.Create(_db);

        var tx = new TransactionRunner(_db);
        var entities = new PublicEntityService(
            new PublicEntityRepository(_db),
            new Repository<Branch>(_db),
            new HeadAlertRepository(_db),
            new HeadAlertOutbox(new HeadAlertOutboxStore(_db), tx),
            new Repository<PublicEntityChangeEvent>(_db),
            new Repository<DocumentOccurrence>(_db),
            new UnitOfWork(_db),
            _audit,
            new UserRepository(_db),
            new AppealRepository(_db));
        _renameGroup = new RenamePublicEntityGroupCommandHandler(
            (IPublicEntityWriteRules)entities, new PublicEntityRepository(_db),
            new Repository<DocumentOccurrence>(_db), new UnitOfWork(_db), tx, _audit,
            Array.Empty<IPipelineBehavior<RenamePublicEntityGroupCommand, RenameGroupResponse>>());
    }


    /// <summary>ينشئ ملفاً بروابط أطراف محددة مباشرة في القاعدة (بمعزل عن مسار الحفظ).</summary>
    private async Task<int> SeedDocumentAsync(
        string name,
        int? applicantRegistryId = null,
        (int RegistryId, bool Legal)? executedLink = null,
        (int RegistryId, bool Legal)? executionApplicantLink = null)
    {
        var doc = new Document
        {
            CreatedById = 1,
            IsDraft = false,
            BorrowerName = name,
            AmountNumeric = 100,
            ExecStatus = string.Empty,
            GeneralEntitySide = applicantRegistryId.HasValue ? "applicant" : "executed",
        };
        if (applicantRegistryId.HasValue)
        {
            doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = name, Governorate = "دمشق", RegistryId = applicantRegistryId });
            doc.ApplicantRegistryId = applicantRegistryId;
            doc.Applicant = $"{name} - محافظة دمشق";
        }
        if (executedLink is not null)
        {
            doc.ExecutedPublicEntities.Add(new ExecutedPublicEntity
            {
                EntityName = name,
                EntityNature = executedLink.Value.Legal ? "legal" : "public",
                RegistryId = executedLink.Value.RegistryId,
            });
        }
        if (executionApplicantLink is not null)
        {
            doc.ExecutionApplicants.Add(new ExecutionApplicant
            {
                Name = name,
                ApplicantNature = executionApplicantLink.Value.Legal ? PartyNatureCatalog.Legal : PartyNatureCatalog.Natural,
                // الطبيعي لا يحمل رقم قيد (حسب NormalizeExecutionApplicants): يُصفّر.
                RegistryId = executionApplicantLink.Value.Legal ? executionApplicantLink.Value.RegistryId : null,
            });
        }
        doc.SearchText = DocumentSearchTextBuilder.Build(doc);
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc.Id;
    }

    [PostgresFact]
    public async Task Search_FindsGuarantorName_EvenWhenSearchTextIsEmpty()
    {
        var id = await SeedDocumentAsync("ملف بلا نص بحث", applicantRegistryId: _entryAId);
        var doc = await _db.Documents.FindAsync(id);
        doc!.SearchText = string.Empty;
        _db.Guarantors.Add(new Guarantor
        {
            DocumentId = id,
            GuarantorNumber = 1,
            GuarantorName = "اسم كفيل مخفي",
            GuarantorFather = "أب",
            GuarantorFamily = "عائلة",
        });
        await _db.SaveChangesAsync();

        var result = await _reads.Files.ListFilesAsync(_delegateGroupId, "اسم كفيل مخفي", null, 1, 20);

        Assert.Contains(result.Items, i => i.Id == id);
    }

    [PostgresFact]
    public async Task GroupScope_MatchesAnySide_FinalOnly_AndExcludesUnrelated()
    {
        var docApplicant = await SeedDocumentAsync("ملف طالب", applicantRegistryId: _entryAId);
        // «أي تطابق طرفي»: ربط المنفذ على قيد من نفس الهوية يُدخل الملف النطاق أيضًا.
        var docExecuted = await SeedDocumentAsync("ملف منفذ", executedLink: (_entryAId, false));
        // ملف مرتبط بهوية أخرى لا يدخل نطاق هوية «وزارة التعليم».
        var docOtherGroup = await SeedDocumentAsync("ملف غير متعلق", executedLink: (_entryBId, false));

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);

        Assert.Equal(2, page.TotalCount);
        Assert.Contains(page.Items, i => i.Id == docApplicant);
        Assert.Contains(page.Items, i => i.Id == docExecuted);
        Assert.DoesNotContain(page.Items, i => i.Id == docOtherGroup);
    }

    [PostgresFact]
    public async Task EntryScope_MatchesExactEntryOnly()
    {
        await SeedDocumentAsync("ملف طالب", applicantRegistryId: _entryAId);
        var docOther = await SeedDocumentAsync("ملف منفذ", executedLink: (_entryBId, false));

        var page = await _reads.Files.ListFilesAsync(_delegateEntryAId, null, null, 1, 20);

        Assert.Equal(1, page.TotalCount);
        Assert.DoesNotContain(page.Items, i => i.Id == docOther);
    }

    [PostgresFact]
    public async Task ExecutionApplicantRegistryId_IsIgnoredByDelegateScope()
    {
        // الربط السجلي لطالب التنفيذ الاعتباري أُلغي بقرار المالك: حتى لو بقي
        // RegistryId تاريخيًا في صف قديم، لا يدخل الملف نطاق مندوب الجهة.
        var doc = await SeedDocumentAsync("ملف طالب تنفيذ اعتباري", executionApplicantLink: (_entryAId, true));

        var page = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);

        Assert.DoesNotContain(page.Items, i => i.Id == doc);
    }

    [PostgresFact]
    public async Task PendingLinkedDocuments_AreHidden_UntilHeadApproves()
    {
        await SeedDocumentAsync("ملف بانتظار الاعتماد", applicantRegistryId: _entryPendingId);

        var before = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Equal(0, before.TotalCount);

        // الاعتماد يحوّل القيد إلى نهائي فيظهر الملف تلقائيًا (د4).
        var entry = await _db.PublicEntities.SingleAsync(e => e.Id == _entryPendingId);
        entry.Status = EntityStatusCatalog.Final;
        await _db.SaveChangesAsync();

        var after = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Equal(1, after.TotalCount);
    }

    [PostgresFact]
    public async Task Detail_OutOfScope_ReturnsNull_WithoutViewAudit()
    {
        var docOutOfScope = await SeedDocumentAsync("ملف منفذ", executedLink: (_entryBId, false));

        var result = await _portal.GetFileAsync(_delegateEntryAId, docOutOfScope, "مندوب");

        Assert.Null(result);
        Assert.DoesNotContain("view_entity_portal_files", _audit.Actions);
    }

    [PostgresFact]
    public async Task Detail_InScope_ReturnsFullReadModel_AndLogsSessionView()
    {
        var docId = await SeedDocumentAsync("ملف طالب", applicantRegistryId: _entryAId);

        var file = await _portal.GetFileAsync(_delegateGroupId, docId, "مندوب");

        Assert.NotNull(file);
        Assert.Equal("ملف طالب", file.BorrowerName);
        Assert.Contains("view_entity_portal_files", _audit.Actions);
    }

    [PostgresFact]
    public async Task Appeals_OutOfScope_ReturnsNull_InScope_Lists()
    {
        var docId = await SeedDocumentAsync("ملف طالب", applicantRegistryId: _entryAId);

        Assert.Null(await _reads.Appeals.ListAppealsAsync(_delegateEntryAId, 999_999));
        var inScope = await _reads.Appeals.ListAppealsAsync(_delegateGroupId, docId);
        Assert.NotNull(inScope);
        Assert.Empty(inScope);
    }

    [PostgresFact]
    public async Task LegacyDelegateWithGroupAndEntry_ResolvesToEntryOnly()
    {
        // بيانات قديمة جمعت الحقلين (ترحيل سابق): الأضيق يفوز — قيد واحد لا كل الهوية.
        var legacy = new User
        {
            Username = "delegate_legacy",
            FullName = "مندوب قديم",
            Role = UserRole.EntityManager,
            PasswordHash = "x",
            PortalGroupId = _groupAId,
            PortalEntryId = _entryAId,
        };
        _db.Users.Add(legacy);
        await _db.SaveChangesAsync();

        var scope = await _reads.Scope.HandleAsync(new GetPortalScopeQuery(legacy.Id), default);

        Assert.NotNull(scope);
        Assert.Equal("entry", scope!.ScopeType);
        Assert.Single(scope.Entries);
        Assert.Equal(_entryAId, scope.Entries[0].Id);
    }

    [PostgresFact]
    public async Task StatusFilter_Executed_NarrowsWithinScope()
    {
        var normalDoc = await SeedDocumentAsync("ملف طالب متداول", applicantRegistryId: _entryAId);
        var executedDoc = new Document
        {
            CreatedById = 1,
            BorrowerName = "ملف طالب منفذ",
            AmountNumeric = 50,
            IsDraft = false,
            ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement,
            GeneralEntitySide = "applicant",
        };
        executedDoc.ApplicantPublicEntities.Add(new ApplicantPublicEntity { Name = "وزارة التعليم", Governorate = "دمشق", RegistryId = _entryAId });
        // طرف «منفذ عليه» بحالة منفذ: حالته من `ExecutedStatus` لا `ExecStatus`.
        var executedSideDoc = new Document
        {
            CreatedById = 1,
            BorrowerName = "ملف جهة منفذ عليها",
            AmountNumeric = 10,
            IsDraft = false,
            ExecStatus = string.Empty,
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutedStatus = ExecutedStatusCatalog.Executed,
        };
        executedSideDoc.ExecutedPublicEntities.Add(new ExecutedPublicEntity
        {
            EntityName = "وزارة التعليم",
            EntityNature = PartyNatureCatalog.PublicEntity,
            RegistryId = _entryAId,
        });
        _db.Documents.AddRange(executedDoc, executedSideDoc);
        await _db.SaveChangesAsync();

        var executed = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.ExecutedFilter, 1, 20);
        var circulating = await _reads.Files.ListFilesAsync(_delegateGroupId, null, ExecutionStatusCatalog.StateCirculating, 1, 20);
        var all = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);

        Assert.Equal(2, executed.TotalCount);
        Assert.Contains(executedDoc.Id, executed.Items.Select(i => i.Id));
        Assert.Contains(executedSideDoc.Id, executed.Items.Select(i => i.Id));
        Assert.Equal(1, circulating.TotalCount);
        Assert.Equal(normalDoc, circulating.Items[0].Id);
        Assert.Equal(3, all.TotalCount);
        Assert.Contains(normalDoc, all.Items.Select(i => i.Id));
    }

    [PostgresFact]
    public async Task Export_ExceedingMaxRows_IsRejected_WithFriendlyCapMessage()
    {
        await SeedDocumentAsync("ملف أ", applicantRegistryId: _entryAId);
        await SeedDocumentAsync("ملف ب", applicantRegistryId: _entryAId);

        var cappedPortal = PortalServiceFactory.Create(_db, _audit, maxRows: 1);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            cappedPortal.ExportWorkbookAsync(_delegateGroupId, null, null, "مندوب"));

        Assert.Contains("الحد الأقصى للتصدير", ex.Message);
    }

    [PostgresFact]
    public async Task Export_WithinCap_ProducesWorkbook_AndLogsExportAction()
    {
        await SeedDocumentAsync("ملف تصدير", applicantRegistryId: _entryAId);

        await using var stream = await _portal.ExportWorkbookAsync(_delegateGroupId, null, null, "مندوب");

        var bytes = XlsxReader.ToArray(stream);
        Assert.NotEmpty(bytes);
        // توقيع xlsx: ملف ZIP يبدأ بالبايتات PK.
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        Assert.Contains("export_entity_portal_excel", _audit.Actions);
    }

    [PostgresFact]
    public async Task DelegateWithoutBinding_SeesNothing_ButGetsEmptyScope()
    {
        var unbound = new User { Username = "delegate_none", FullName = "مندوب بلا نطاق", Role = UserRole.EntityManager, PasswordHash = "x" };
        _db.Users.Add(unbound);
        await _db.SaveChangesAsync();
        await SeedDocumentAsync("ملف طالب", applicantRegistryId: _entryAId);

        var scope = await _reads.Scope.GetMyScopeAsync(unbound.Id);
        var files = await _reads.Files.ListFilesAsync(unbound.Id, null, null, 1, 20);

        Assert.NotNull(scope);
        Assert.Empty(files.Items);
        Assert.Equal(0, files.TotalCount);
    }

    // ── المواءمة السلوكية (§6bis): قيد بانتظار مراجعة (Status=Final + NeedsReview=true)
    //    — كما يُنشئه CreateAsync للمحامي — لا يظهر لبوات المندوبين قبل اعتماد رئيس القسم. ──

    [PostgresFact]
    public async Task NeedsReviewEntry_IsHiddenFromPortal_UntilApproved()
    {
        // قيد Status=Final لكن NeedsReview=true (الحالة التي يُنتجها CreateAsync للمحامي).
        var pendingEntry = PublicEntityBuilder.Create()
            .WithGroup(_groupAId)
            .WithGovernorate("حمص")
            .WithBranchName("فرع حمص")
            .WithStatus(EntityStatusCatalog.Final)
            .NeedsReview()
            .WithCreatedBy(1)
            .Build();
        _db.PublicEntities.Add(pendingEntry);
        await _db.SaveChangesAsync();

        var pendingId = pendingEntry.Id;
        var delegateEntryId = new User
        {
            Username = "delegate_review",
            FullName = "مندوب مراجعة",
            Role = UserRole.EntityManager,
            PasswordHash = "x",
            PortalEntryId = pendingId,
        };
        _db.Users.Add(delegateEntryId);
        await _db.SaveChangesAsync();

        await SeedDocumentAsync("ملف بانتظار مراجعة", applicantRegistryId: pendingId);

        // قبل الاعتماد: لا يظهر الملف للمندوب (DoD#5) رغم أن Status=Final.
        var before = await _reads.Files.ListFilesAsync(delegateEntryId.Id, null, null, 1, 20);
        Assert.Equal(0, before.TotalCount);

        // الاعتماد (approve-review) يقفل NeedsReview فيظهر الملف للمندوب لحظيًا.
        var entry = await _db.PublicEntities.SingleAsync(e => e.Id == pendingId);
        entry.NeedsReview = false;
        await _db.SaveChangesAsync();

        var after = await _reads.Files.ListFilesAsync(delegateEntryId.Id, null, null, 1, 20);
        Assert.Equal(1, after.TotalCount);
    }

    [PostgresFact]
    public async Task NeedsReviewGroupEntries_AreExcludedFromScopeResolution()
    {
        // مندوب مربوط بمجموعة: القيد (Status=Final + NeedsReview=true) لا يدخل نطاقه.
        var pendingEntry = PublicEntityBuilder.Create()
            .WithGroup(_groupAId)
            .WithGovernorate("طرطوس")
            .WithBranchName("فرع طرطوس")
            .WithStatus(EntityStatusCatalog.Final)
            .NeedsReview()
            .WithCreatedBy(1)
            .Build();
        _db.PublicEntities.Add(pendingEntry);
        await _db.SaveChangesAsync();
        var pendingId = pendingEntry.Id;

        var scope = await _reads.Scope.GetMyScopeAsync(_delegateGroupId);

        Assert.NotNull(scope);
        Assert.DoesNotContain(scope.Entries, e => e.Id == pendingId);
        Assert.Contains(scope.Entries, e => e.Id == _entryAId);
    }

    // ── المواءمة السلوكية (§8.7): عمليات مراجعة السجل (rename) لا تُظهر للمندوب
    //     الملفات المرتبطة بقيدٍ ما زال بانتظار مراجعة رئيس القسم (NeedsReview=true). ──

    [PostgresFact]
    public async Task Rename_ProducedEntriesSurface_WhilePendingReviewEntry_StaysHiddenUntilApproval()
    {
        var doc = await SeedDocumentAsync("ملف وزارة التعليم", applicantRegistryId: _entryAId);

        // إعادة تسمية جماعية ناجحة عبر خدمة السجل (ريّن يُنتج قيودًا نهائية غير NeedsReview).
        var rename = await _renameGroup.RenameGroupAsync(
            new RenameGroupRequest(_groupAId, "وزارة التربية", "قرار", "88", "1/8/2026"),
            new EntityRegistryActor(_managerId, "مدير السجل", UserRole.Manager, null));

        Assert.Equal("وزارة التربية", rename.NewCanonicalName);

        // بعد الريّن: ملف القيد النهائي يظهر للمندوب فورًا (لا NeedsReview).
        var afterRename = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Contains(afterRename.Items, i => i.Id == doc);

        // اقتراح محامٍ جديد داخل الهوية المُعاد تسميتها: قيد Final + NeedsReview=true
        // لا يُظهر ملفه للمندوب قبل اعتماد رئيس القسم (عزل §6bis/§8.7).
        var propEntry = PublicEntityBuilder.Create()
            .WithGroup(_groupAId)
            .WithGovernorate("حمص")
            .WithBranchName("فرع حمص")
            .WithStatus(EntityStatusCatalog.Final)
            .NeedsReview()
            .WithCreatedBy(_db.Users.Single(u => u.Username == "entity_manager").Id)
            .Build();
        _db.PublicEntities.Add(propEntry);
        await _db.SaveChangesAsync();
        var pendingDoc = await SeedDocumentAsync("ملف مقترح بانتظار المراجعة", applicantRegistryId: propEntry.Id);

        var pendingFiles = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.DoesNotContain(pendingFiles.Items, i => i.Id == pendingDoc);

        // الاعتماد يقفل NeedsReview فيظهر الملف فورًا.
        propEntry.NeedsReview = false;
        await _db.SaveChangesAsync();

        var afterApproval = await _reads.Files.ListFilesAsync(_delegateGroupId, null, null, 1, 20);
        Assert.Contains(afterApproval.Items, i => i.Id == pendingDoc);
    }
}
