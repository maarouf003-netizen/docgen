using DocGenerator.TestSupport.Builders;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Audit;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.PublicEntities;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>اختبارات إدارة حسابات مندوبي الجهات وربط نطاقهم (د11 — المرحلة 3).</summary>
public class EntityDelegateServiceTests : PostgresDbTest
{
    private readonly IQueryHandler<ListEntityDelegatesQuery, List<DelegateDto>> _list;
    private readonly ICommandHandler<CreateEntityDelegateCommand, DelegateDto> _createDelegate;
    private readonly ICommandHandler<UpdateEntityDelegateCommand, DelegateDto?> _updateDelegate;
    private readonly FakeAuditLogger _audit = new();
    private readonly int _groupId;
    private readonly int _entryId;

    public EntityDelegateServiceTests()
    {

        // مستخدم مرجعي (Id=1) لملكية إنشاء القيود قبل إدراجها.
        _db.Users.Add(new User { Username = "creator", FullName = "منشئ", Role = UserRole.Admin, PasswordHash = "x" });

        var group = new PublicEntityGroup { CanonicalName = "وزارة التعليم", EntityType = PublicEntityTypeCatalog.Ministry };
        group.Entries.Add(PublicEntityBuilder.Create().ForGroup(group).WithGovernorate("دمشق").WithBranchName("الفرع الرئيسي").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.Add(group);
        _db.SaveChanges();
        _groupId = group.Id;
        _entryId = group.Entries.First().Id;

        var service = new EntityDelegateService(
            new PublicEntityRepository(_db),
            new Repository<Branch>(_db));

        _list = new ListEntityDelegatesQueryHandler(
            new UserRepository(_db),
            new PublicEntityRepository(_db),
            Array.Empty<IPipelineBehavior<ListEntityDelegatesQuery, List<DelegateDto>>>(),
            new Repository<Branch>(_db));

        var rules = (IEntityDelegateWriteRules)service;
        var users = new UserRepository(_db);
        var hasher = new PasswordHasher();
        var uow = new UnitOfWork(_db);
        var tx = new TransactionRunner(_db);
        _createDelegate = new CreateEntityDelegateCommandHandler(
            rules, users, hasher, uow, tx, _audit,
            Array.Empty<IPipelineBehavior<CreateEntityDelegateCommand, DelegateDto>>());
        _updateDelegate = new UpdateEntityDelegateCommandHandler(
            rules, users, hasher, uow, tx, _audit,
            Array.Empty<IPipelineBehavior<UpdateEntityDelegateCommand, DelegateDto?>>());
    }


    /// <summary>قيد إضافي بحالة محددة لاختبارات أهلية الربط (معلق/مراجعة/موقوف).</summary>
    private async Task<int> AddEntryAsync(string branch, string? status = null, bool needsReview = false, bool isActive = true)
    {
        var entry = PublicEntityBuilder.Create()
            .WithGroup(_groupId)
            .WithGovernorate("دمشق")
            .WithBranchName(branch)
            .WithStatus(status ?? EntityStatusCatalog.Final)
            .NeedsReview(needsReview)
            .Active(isActive)
            .WithCreatedBy(1)
            .Build();
        _db.PublicEntities.Add(entry);
        await _db.SaveChangesAsync();
        return entry.Id;
    }

    [PostgresFact]
    public async Task Create_HashesPassword_BindsScope_AndAudits()
    {
        var dto = await _createDelegate.CreateAsync(
            new CreateDelegateRequest("delegate.one", "مندوب الوزارة", "TestPass1234", _groupId, null), "المدير");

        Assert.True(dto.IsActive);
        Assert.Equal(_groupId, dto.PortalGroupId);
        Assert.Equal("وزارة التعليم", dto.PortalGroupName);

        var stored = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "delegate.one");
        Assert.Equal(UserRole.EntityManager, stored.Role);
        Assert.Null(stored.BranchId);
        Assert.NotEqual("TestPass1234", stored.PasswordHash);
        Assert.Contains("create_delegate", _audit.Actions);
    }

    [PostgresFact]
    public async Task Create_RequiresExactlyOneScope()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("d1", "مندوب", "TestPass1234", null, null), "مدير"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("d1", "مندوب", "TestPass1234", _groupId, _entryId), "مدير"));

        Assert.Empty(_audit.Actions);
    }

    [PostgresFact]
    public async Task Create_DuplicateUsername_FailsFriendly()
    {
        await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.dup", "أول", "TestPass1234", _groupId, null), "مدير");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("DELEGATE.DUP", "ثانٍ", "TestPass1234", _groupId, null), "مدير"));

        // التطبيع يوحّد حالة الأحرف فيكشف التكرار.
        Assert.Contains("بنفس اسم الدخول", ex.Message);
        Assert.Single(await _list.ListAsync());
    }

    [PostgresFact]
    public async Task Create_UnknownEntry_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.x", "مندوب", "TestPass1234", null, 999), "مدير"));
    }

    [PostgresFact]
    public async Task Create_PendingEntry_Rejected()
    {
        var pendingId = await AddEntryAsync("فرع معلق", status: EntityStatusCatalog.Pending);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.pend", "مندوب", "TestPass1234", null, pendingId), "مدير"));

        Assert.Contains("بانتظار الاعتماد", ex.Message);
        Assert.Empty(await _list.ListAsync());
        Assert.Empty(_audit.Actions);
    }

    [PostgresFact]
    public async Task Create_NeedsReviewEntry_Rejected()
    {
        var reviewId = await AddEntryAsync("فرع مراجعة", needsReview: true);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.rev", "مندوب", "TestPass1234", null, reviewId), "مدير"));

        Assert.Contains("بانتظار المراجعة", ex.Message);
        Assert.Empty(await _list.ListAsync());
    }

    [PostgresFact]
    public async Task Create_InactiveEntry_Rejected()
    {
        var offId = await AddEntryAsync("فرع موقوف", isActive: false);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.stop", "مندوب", "TestPass1234", null, offId), "مدير"));

        Assert.Contains("غير نشط", ex.Message);
        Assert.Empty(await _list.ListAsync());
    }

    [PostgresFact]
    public async Task Create_EntryScope_WithUnloadedGroup_ResolvesLabel()
    {
        // يحاكي طلب الإنتاج: القيد مُتتبَّع بلا Include(Group) كما يحمّله
        // ResolveScopeAsync عبر GetEntryAsync، فيملأ EF fix-up navigation
        // user.PortalEntry بكيان مجموعته null — وكان يفجر NullReferenceException
        // في BuildDtoWithScopeAsync قبل الإصلاح (سطر entryLabel).
        _db.ChangeTracker.Clear();

        var dto = await _createDelegate.CreateAsync(
            new CreateDelegateRequest("delegate.entry", "مندوب القيد", "TestPass1234", null, _entryId), "مدير");

        Assert.Null(dto.PortalGroupId);
        Assert.Equal(_entryId, dto.PortalEntryId);
        Assert.Equal("وزارة التعليم / الفرع الرئيسي", dto.PortalEntryLabel);
    }

    [PostgresFact]
    public async Task Update_ToEntryScope_AfterDetach_ResolvesLabel()
    {
        var created = await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.move", "مندوب", "TestPass1234", _groupId, null), "مدير");
        _db.ChangeTracker.Clear();

        var updated = await _updateDelegate.UpdateAsync(created.Id,
            new UpdateDelegateRequest(null, null, null, PortalGroupId: null, PortalEntryId: _entryId),
            "المدير");

        Assert.NotNull(updated);
        Assert.Null(updated.PortalGroupId);
        Assert.Equal(_entryId, updated.PortalEntryId);
        Assert.Equal("وزارة التعليم / الفرع الرئيسي", updated.PortalEntryLabel);
    }

    [PostgresFact]
    public async Task Update_ToIneligibleEntry_Rejected()
    {
        var created = await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.keep", "مندوب", "TestPass1234", _groupId, null), "مدير");
        var pendingId = await AddEntryAsync("فرع معلق", status: EntityStatusCatalog.Pending);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _updateDelegate.UpdateAsync(created.Id,
                new UpdateDelegateRequest(null, null, null, PortalGroupId: null, PortalEntryId: pendingId),
                "المدير"));

        Assert.Contains("بانتظار الاعتماد", ex.Message);

        // الرفض قبل أي تعديل: النطاق القديم محفوظ.
        var dto = Assert.Single(await _list.ListAsync());
        Assert.Equal(_groupId, dto.PortalGroupId);
        Assert.Null(dto.PortalEntryId);
    }

    [PostgresFact]
    public async Task Update_RebindsScope_ResetsPassword_AndBumpsTokenVersion()
    {
        var created = await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.re", "مندوب", "TestPass1234", _groupId, null), "مدير");
        var hashBefore = (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id)).PasswordHash;

        var updated = await _updateDelegate.UpdateAsync(created.Id,
            new UpdateDelegateRequest("الاسم الجديد", IsActive: false, NewPassword: "TestPass5678", PortalGroupId: null, PortalEntryId: _entryId),
            "المدير");

        Assert.NotNull(updated);
        Assert.Equal("الاسم الجديد", updated.FullName);
        Assert.False(updated.IsActive);
        Assert.Null(updated.PortalGroupId);
        Assert.Equal(_entryId, updated.PortalEntryId);

        var stored = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id);
        Assert.NotEqual(hashBefore, stored.PasswordHash);
        Assert.True(stored.TokenVersion > 0);
        Assert.Contains("update_delegate", _audit.Actions);
    }

    [PostgresFact]
    public async Task Update_NonDelegate_ReturnsNull()
    {
        // الفرع لازم للمحامي (قيد القاعدة) — النية «غير مندوب» لا تتأثر بقيمته.
        var damascus = _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" }).Entity;
        await _db.SaveChangesAsync();
        _db.Users.Add(new User { Username = "plain", FullName = "محامي", Role = UserRole.Lawyer, BranchId = damascus.Id, PasswordHash = "x" });
        await _db.SaveChangesAsync();
        var lawyerId = _db.Users.Single(u => u.Username == "plain").Id;

        Assert.Null(await _updateDelegate.UpdateAsync(lawyerId,
            new UpdateDelegateRequest(null, false, null, _groupId, null), "مدير"));
    }

    [PostgresFact]
    public async Task Update_ShortPassword_Rejected()
    {
        var created = await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.pw", "مندوب", "TestPass1234", _groupId, null), "مدير");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _updateDelegate.UpdateAsync(created.Id,
                new UpdateDelegateRequest(null, null, "123", _groupId, null), "مدير"));

        Assert.Contains("10 أحرف", ex.Message);
    }

    [PostgresFact]
    public async Task Deactivate_WithoutPasswordChange_BumpsTokenVersion_ToRevokeSessions()
    {
        var created = await _createDelegate.CreateAsync(new CreateDelegateRequest("delegate.off", "مندوب", "TestPass1234", _groupId, null), "مدير");
        var before = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id);

        await _updateDelegate.UpdateAsync(created.Id,
            new UpdateDelegateRequest(null, IsActive: false, null, _groupId, null), "المدير");

        var after = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id);
        Assert.False(after.IsActive);
        Assert.True(after.TokenVersion > before.TokenVersion);
    }

    [PostgresFact]
    public async Task SubHead_GovernorateLock_ParityWithHead()
    {
        var branch = new Branch { Name = "دمشق", Code = "DAM", Governorate = "دمشق" };
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync();
        var aleppoGroup = new PublicEntityGroup { CanonicalName = "وزارة الصحة", EntityType = PublicEntityTypeCatalog.Ministry };
        aleppoGroup.Entries.Add(PublicEntityBuilder.Create().ForGroup(aleppoGroup).WithGovernorate("حلب").WithBranchName("فرع حلب").WithStatus(EntityStatusCatalog.Final).WithCreatedBy(1).Build());
        _db.PublicEntityGroups.Add(aleppoGroup);
        await _db.SaveChangesAsync();
        var aleppoEntryId = aleppoGroup.Entries.First().Id;

        var sub = new User { Username = "sub_dam", FullName = "رئيس شعبة", Role = UserRole.SubHead, BranchId = branch.Id, PasswordHash = "x" };
        _db.Users.Add(sub);
        await _db.SaveChangesAsync();
        var actor = new EntityRegistryActor(sub.Id, "رئيس شعبة", UserRole.SubHead, branch.Id);

        // خارج محافظة فرعه مرفوض إنشاءً...
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _createDelegate.CreateAsync(
            new CreateDelegateRequest("delegate.alp", "مندوب حلب", "TestPass1234", null, aleppoEntryId), "رئيس شعبة", default, actor));

        // ...وداخلها مسموح.
        var dto = await _createDelegate.CreateAsync(
            new CreateDelegateRequest("delegate.dam", "مندوب دمشق", "TestPass1234", null, _entryId), "رئيس شعبة", default, actor);
        Assert.Equal("delegate.dam", dto.Username);

        // والقائمة محجوبة عن خارج المحافظة.
        var list = await _list.ListAsync(default, actor);
        Assert.All(list, d => Assert.NotEqual("delegate.alp", d.Username));
    }
}
