using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Auth;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.Extensions.Options;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// بوابة الدخول للحساب الفرعي بلا فرع (رئيس قسم/رئيس شعبة/محامٍ): حالة محرّمة تُرفض بلا
/// جلسة أصلًا. تُختبر هنا بمستودع مزيف لأن قيد القاعدة يجعل تجسيد الحالة عبر
/// EF مستحيلًا — وهذا مقصود: معالج الدخول يحرس منطق القرار، والقاعدة تحرس التخزين.
/// </summary>
public class AuthServiceBranchGateTests
{
    private sealed class CannedUserRepository : IUserRepository
    {
        private readonly List<User> _users;
        public CannedUserRepository(List<User> users) => _users = users;

        public Task<List<User>> FindByUsernameAllAsync(string username, CancellationToken ct = default)
            => Task.FromResult(_users.Where(u => u.Username == username).ToList());
        public Task<bool> ExistsActiveHeadAsync(UserRole role, int? branchId, int? sectionId, int? excludeUserId, CancellationToken ct = default)
            => Task.FromResult(role is (UserRole.Head or UserRole.SubHead)
                && _users.Any(u => u.IsActive && u.Role == role && u.BranchId == branchId
                    && u.SectionId == sectionId && (excludeUserId == null || u.Id != excludeUserId.Value)));
        public Task<List<User>> ListUsersBySectionAsync(int sectionId, CancellationToken ct = default)
            => Task.FromResult(_users.Where(u => u.SectionId == sectionId).OrderBy(u => u.FullName).ToList());
        public Task<User?> FindActiveHeadAsync(UserRole role, int? branchId, int? sectionId, CancellationToken ct = default)
            => Task.FromResult(role is (UserRole.Head or UserRole.SubHead)
                ? _users.Where(u => u.IsActive && u.Role == role && u.BranchId == branchId && u.SectionId == sectionId).OrderBy(u => u.Id).FirstOrDefault()
                : null);
        public Task<List<User>> ListByCreatorAsync(int creatorId, CancellationToken ct = default)
            => Task.FromResult(_users.Where(u => u.CreatedById == creatorId).OrderBy(u => u.FullName).ToList());

        public Task<User?> GetByIdAsync(int id, CancellationToken ct = default)
            => Task.FromResult(_users.FirstOrDefault(u => u.Id == id));
        public Task<List<User>> ListAsync(CancellationToken ct = default) => Task.FromResult(_users.ToList());
        public Task<List<User>> ListNoTrackingAsync(CancellationToken ct = default) => ListAsync(ct);
        public Task AddAsync(User entity, CancellationToken ct = default) { _users.Add(entity); return Task.CompletedTask; }
        public void Update(User entity) { }
        public void Remove(User entity) => _users.Remove(entity);
        public Task<List<User>> ListLawyersAsync(int? branchId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> ListAllUsersAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> UsernameExistsAsync(string username, int? branchId, int? excludeUserId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> ListEntityManagersAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> ListEntityManagersByGroupIdsAsync(IReadOnlyCollection<int> groupIds, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> ListEntityManagersByEntryIdAsync(int entryId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> SearchCorrespondenceTargetsAsync(int excludeUserId, string? q, int limit, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> SearchForumMentionTargetsAsync(int excludeUserId, string? q, int limit, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> SearchDocumentLawyerTargetsAsync(int documentId, int? ownerUserId, int excludeUserId, string? q, int limit, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<User>> SearchScopeDelegateTargetsAsync(IReadOnlyCollection<int> entryIds, IReadOnlyCollection<int> groupIds, int excludeUserId, string? q, int limit, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> IsDocumentLawyerTargetAsync(int documentId, int? ownerUserId, int userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> IsScopeDelegateTargetAsync(IReadOnlyCollection<int> entryIds, IReadOnlyCollection<int> groupIds, int userId, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
        public void ClearChanges() { }
    }

    private sealed class FakeTransactionRunner : ITransactionRunner
    {
        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
            => action(ct);
        public Task RunAsync(Func<CancellationToken, Task> action, CancellationToken ct = default)
            => action(ct);
        public Task<T> RunAsync<T>(
            Func<IUnitOfWork, CancellationToken, Task<T>> action,
            bool retryable,
            CancellationToken ct = default)
            => throw new NotSupportedException("FakeTransactionRunner لا يدعم مسار النطاق الجديد.");
    }

    private readonly PasswordHasher _hasher = new();
    private readonly FakeAuditLogger _audit = new();
    private readonly FakeTokenService _tokens = new();

    private ICommandHandler<LoginCommand, LoginResult> CreateService(List<User> users) => new LoginCommandHandler(
        new CannedUserRepository(users),
        new FakeUnitOfWork(),
        _hasher,
        _tokens,
        new FakeTransactionRunner(),
        _audit,
        Options.Create(new LockoutOptions()),
        Array.Empty<IPipelineBehavior<LoginCommand, LoginResult>>());

    private User BranchlessUser(int id, string username, UserRole role) => new()
    {
        Id = id,
        Username = username,
        FullName = username,
        Role = role,
        BranchId = null,
        IsActive = true,
        PasswordHash = _hasher.Hash("123456"),
    };

    [Theory]
    [InlineData(UserRole.Head)]
    [InlineData(UserRole.SubHead)]
    [InlineData(UserRole.Lawyer)]
    public async Task Login_BranchlessBranchRole_ReturnsBranchRequiredWithoutSession(UserRole role)
    {
        var service = CreateService(new List<User> { BranchlessUser(1, "شاذ بلا فرع", role) });

        var result = await service.LoginAsync(new LoginRequest("شاذ بلا فرع", "123456"));

        Assert.Equal(LoginStatus.BranchRequired, result.Status);
        Assert.Null(result.Response);
        Assert.Contains("login_branch_required", _audit.Actions);
    }

    [Fact]
    public async Task Login_BranchlessLawyer_DoesNotCountFailureOrLock()
    {
        var user = BranchlessUser(1, "محام شاذ", UserRole.Lawyer);
        var service = CreateService(new List<User> { user });

        // كلمة خاطئة عمدًا: الرفض يسبق التحقق منها فلا عدّ إخفاق ولا قفل
        // (عيب إداري لا تخمين) — والثانية تثبت عدم تراكم العدّاد.
        await service.LoginAsync(new LoginRequest("محام شاذ", "خطأ"));
        var result = await service.LoginAsync(new LoginRequest("محام شاذ", "خطأ"));

        Assert.Equal(LoginStatus.BranchRequired, result.Status);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutEndUtc);
    }

    [Fact]
    public async Task Login_LawyerWithBranch_Succeeds()
    {
        // الضابط الإيجابي: البوابة الموسعة لا تمسّ المحامي الشرعي بفرع.
        var user = BranchlessUser(1, "محامي دمشق", UserRole.Lawyer);
        user.BranchId = 7;
        var service = CreateService(new List<User> { user });

        var result = await service.LoginAsync(new LoginRequest("محامي دمشق", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.NotNull(result.Response);
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.EntityManager)]
    public async Task Login_BranchlessNonBranchRole_Succeeds(UserRole role)
    {
        // الضابط الحدودي: الأدوار بلا فرع بالتصميم لا تشملها البوابة.
        var user = BranchlessUser(1, "بلا فرع شرعي", role);
        var service = CreateService(new List<User> { user });

        var result = await service.LoginAsync(new LoginRequest("بلا فرع شرعي", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
    }

    [Fact]
    public async Task Login_UsernameWithBidiIsolate_Succeeds()
    {
        // U+2069 يلتصق عند نسخ اسم من واجهة RTL؛ يجب ألا يمنع المطابقة.
        var user = BranchlessUser(1, "recoveryadmin", UserRole.Admin);
        var service = CreateService(new List<User> { user });

        var result = await service.LoginAsync(new LoginRequest("recoveryadmin\u2069", "123456"));

        Assert.Equal(LoginStatus.Success, result.Status);
        Assert.NotNull(result.Response);
    }

    [Fact]
    public async Task Login_DuplicateName_WrongPassword_DoesNotDiscloseBranches()
    {
        // M-8: كلمة الخاطئة لا تعيد قائمة فروع (تعداد أسماء)، بل فشلًا عامًا واحدًا.
        var branch1 = new Branch { Id = 1, Name = "دمشق" };
        var branch2 = new Branch { Id = 2, Name = "حلب" };
        var first = BranchlessUser(1, "اسم مكرر", UserRole.Lawyer);
        first.BranchId = branch1.Id;
        first.Branch = branch1;
        var second = BranchlessUser(2, "اسم مكرر", UserRole.Lawyer);
        second.BranchId = branch2.Id;
        second.Branch = branch2;
        var service = CreateService(new List<User> { first, second });

        var result = await service.LoginAsync(new LoginRequest("اسم مكرر", "خطأ"));

        Assert.Equal(LoginStatus.InvalidCredentials, result.Status);
        Assert.Null(result.Branches);
        // العدّ محسوب على المرشحين رغم عدم كشفهم.
        Assert.Equal(1, first.FailedLoginCount);
        Assert.Equal(1, second.FailedLoginCount);
    }

    [Fact]
    public async Task Login_DuplicateName_CorrectPassword_ReturnsOnlyMatchingBranches()
    {
        // الضابط الإيجابي: كلمة صحيحة تُظهر فروع الحسابات التي تطابقها فقط،
        // فلا تُكشف فروع حسابات بكلمات مرور أخرى تحمل الاسم نفسه.
        var branch1 = new Branch { Id = 1, Name = "دمشق" };
        var branch2 = new Branch { Id = 2, Name = "حلب" };
        var matching = BranchlessUser(1, "اسم مكرر", UserRole.Lawyer);
        matching.BranchId = branch1.Id;
        matching.Branch = branch1;
        var other = BranchlessUser(2, "اسم مكرر", UserRole.Lawyer);
        other.BranchId = branch2.Id;
        other.Branch = branch2;
        other.PasswordHash = _hasher.Hash("كلمة أخرى مختلفة");
        var service = CreateService(new List<User> { matching, other });

        var result = await service.LoginAsync(new LoginRequest("اسم مكرر", "123456"));

        Assert.Equal(LoginStatus.BranchSelectionRequired, result.Status);
        Assert.NotNull(result.Branches);
        var branch = Assert.Single(result.Branches!);
        Assert.Equal(branch1.Id, branch.BranchId);
        Assert.Equal(0, matching.FailedLoginCount);
        Assert.Equal(0, other.FailedLoginCount);
    }
}
