using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.Extensions.Options;

namespace DocGenerator.Application.UseCases.Auth;

/// <summary>
/// محاولة دخول واحدة: اختيار الحساب، فحص القفل، التحقق من كلمة المرور، العدّاد/القفل،
/// وترقية صيغة الهاش الشفافة — كل حفظ داخل معاملته الخاصة في المعالج.
/// </summary>
public sealed record LoginCommand(LoginRequest Request) : ICommand<LoginResult>;

internal sealed class LoginCommandHandler : CommandHandlerBase<LoginCommand, LoginResult>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _hasher;
    private readonly ITokenService _tokenService;
    private readonly ITransactionRunner _tx;
    private readonly IAuditLogger _audit;
    private readonly LockoutOptions _lockout;

    public LoginCommandHandler(
        IUserRepository users,
        IUnitOfWork uow,
        IPasswordHasher hasher,
        ITokenService tokenService,
        ITransactionRunner tx,
        IAuditLogger audit,
        IOptions<LockoutOptions> lockout,
        IEnumerable<IPipelineBehavior<LoginCommand, LoginResult>> behaviors)
        : base(behaviors)
    {
        _users = users;
        _uow = uow;
        _hasher = hasher;
        _tokenService = tokenService;
        _tx = tx;
        _audit = audit;
        _lockout = lockout.Value;
    }

    protected override async Task<LoginResult> HandleCoreAsync(LoginCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var username = UsernameInput.Normalize(request.Username);
        var now = DateTime.UtcNow;
        var matches = await _users.FindByUsernameAllAsync(username, ct);
        var candidates = matches.Where(m => m.IsActive).ToList();

        User? user;
        if (candidates.Count == 1)
        {
            user = candidates[0];
        }
        else if (candidates.Count > 1)
        {
            if (request.BranchId.HasValue)
            {
                // 0 يُرسل عند اختيار الحساب الذي لا يتبع فرعاً؛ والقيمة الموجبة تطابق معرّف الفرع.
                user = request.BranchId == 0
                    ? candidates.FirstOrDefault(m => m.BranchId is null)
                    : candidates.FirstOrDefault(m => m.BranchId == request.BranchId);
            }
            else
            {
                // M-8: لا يُكشَف وجود الحساب في عدة فروع قبل التحقق من كلمة المرور. كان
                // الطلب يعيد قائمة الفروع لأي كلمة مرور (حتى الخاطئة)، فيُستخدم الاسم للتحقق
                // من وجود حسابات به (تعداد). الآن: استثناء القفل الكامل أولًا (تجربة مستخدم)،
                // ثم التحقق من كلمة المرور مقابل **كل** المرشحين؛ لا مطابقة ⇒ فشل عام واحد
                // مع عدّ المحاولة على المرشحين (لهم الاسم نفسه فلا يُفصح العدّ عن أي حساب).
                if (candidates.All(m => m.LockoutEndUtc is DateTime end && end > now))
                {
                    // RF-005: إعادة المحاولة على المقفل كانت صامتة — توثَّق الآن (مقيّدة أصلًا
                    // بمحدد المحاولات لكل IP:مستخدم فلا فيض).
                    await _audit.LogAsync(username, "login_locked_retry",
                        details: "إعادة محاولة دخول على حساب مقفل", ct: ct);
                    return new LoginResult(LoginStatus.LockedOut, null);
                }

                var passwordMatches = candidates
                    .Where(m => _hasher.Verify(request.Password, m.PasswordHash))
                    .ToList();

                if (passwordMatches.Count == 0)
                {
                    var failed = candidates.ToList();
                    await _tx.RunAsync(async token =>
                    {
                        var lockedCount = 0;
                        foreach (var candidate in failed)
                        {
                            // قفل منتهٍ يُحرَّر قبل احتساب المحاولة (نفس مسار الحساب الواحد)،
                            // مع إبقاء العدّاد لبناء التراجع الأسّي عند قفل متتالٍ.
                            candidate.LockoutEndUtc = null;
                            if (RegisterFailedAttempt(candidate, now) > 0) lockedCount++;
                            _users.Update(candidate);
                        }
                        await _uow.SaveChangesAsync(token);
                        await _audit.LogAsync(username, "login_failed",
                            details: "محاولة دخول فاشلة", ct: token);
                        if (lockedCount > 0)
                        {
                            await _audit.LogAsync(username, "login_locked",
                                details: $"قفل {lockedCount} حساب/حسابات مؤقتًا بعد محاولات فاشلة متتالية",
                                ct: token);
                        }
                    }, ct);
                    return new LoginResult(LoginStatus.InvalidCredentials, null);
                }

                var branches = passwordMatches
                    .Select(m => new LoginBranchChoiceDto(m.BranchId, m.Branch?.Name))
                    .ToList();
                // RF-005: طلب اختيار الفرع يكشف أسماء الفروع — يُوثَّق بالعدد فقط (مقيّد بالمحدد).
                await _audit.LogAsync(username, "login_branch_choices",
                    details: $"طلب اختيار فرع بين {branches.Count} حسابات", ct: ct);
                return new LoginResult(LoginStatus.BranchSelectionRequired, null, branches);
            }
        }
        else
        {
            user = null;
        }

        if (user is null)
        {
            // W2/F6: لا يُسجَّل إخفاق لاسم لا وجود له في القاعدة. اسم المستخدم نص يتحكم
            // به المهاجم، وتسجيله لكل محاولة ينفخ `AuditLogs` (بلا سياسة احتفاظ بعد)
            // ويسمح بحقن محتوى في السجل. الخنق لكل IP والمحاولات على الحسابات القائمة
            // يبقيان مسجّلين أدناه وفي فرع كلمة المرور الخاطئة.
            if (matches.Count > 0)
                await _audit.LogAsync(username, "login_failed", details: "محاولة دخول فاشلة", ct: ct);
            return new LoginResult(LoginStatus.InvalidCredentials, null);
        }

        if (user.LockoutEndUtc is DateTime lockoutEnd && lockoutEnd > now)
        {
            // RF-005: انظر أعلاه — إعادة المحاولة على المقفل تُوثَّق (كانت صامتة).
            await _audit.LogAsync(username, "login_locked_retry",
                details: "إعادة محاولة دخول على حساب مقفل", ct: ct);
            return new LoginResult(LoginStatus.LockedOut, null);
        }

        // انتهت مدة القفل: تحرير الحساب قبل معالجة المحاولة مع الاحتفاظ بعدّاد الإخفاقات
        // عمدًا — تصفيره هنا كان يمحو أثر تكرار القفل، وبقاؤه يبني التراجع الأسّي (S6)
        // عند قفل متتالٍ دون نجاح بينهما (النجاح وحده هو ما يصفّر).
        if (user.LockoutEndUtc is not null)
        {
            user.LockoutEndUtc = null;
            user.UpdatedAt = now;
            // FR-007: التحرير والتدقيق في معاملة واحدة — لا تحرير صامت خارج المعاملة.
            await _tx.RunAsync(async token =>
            {
                _users.Update(user);
                await _uow.SaveChangesAsync(token);
                await _audit.LogAsync(username, "lockout_released",
                    details: "انتهاء مدة القفل — تحرير الحساب", ct: token);
            }, ct);
        }

        // رئيس القسم أو رئيس الشعبة أو المحامي بلا فرع: حالة محرّمة — تُرفض الجلسة أصلًا بدل
        // دخول ناقص يُنتج أخطاء مضللة لاحقًا (محامٍ بلا فرع كان يرى إحصاءات كل
        // الفروع ضمنيًا لأن `branchId == null` تعني الكل في المستودع). قبل التحقق
        // من كلمة المرور عمدًا: لا عدّ إخفاق ولا قفل لحساب لا يملك صاحبه إصلاحه
        // (عيب إداري لا تخمين)، وبعد فحص القفل حتى لا تُخفى حالة القفل القائمة.
        if (user.BranchId is null && user.Role is UserRole.Head or UserRole.Lawyer or UserRole.SubHead)
        {
            await _audit.LogAsync(username, "login_branch_required",
                details: $"رفض دخول {RoleLabel(user.Role)} بلا فرع محدد", ct: ct);
            return new LoginResult(LoginStatus.BranchRequired, null);
        }

        if (!_hasher.Verify(request.Password, user.PasswordHash))
        {
            var lockoutMinutes = RegisterFailedAttempt(user, now);
            var locked = lockoutMinutes > 0;
            // RF-012: العدّاد والتدقيق والقفل في معاملة واحدة — عطل بينها (خصوصًا فشل
            // التدقيق) يتراجع عن الكل فلا يثبت عدّاد بلا سجل ولا سجل بلا عدّاد.
            // حساب التراجع الأسّي أعلاه حسابٌ خالص بلا حفظ عمدًا (يُحفَظ مرة واحدة داخل المعاملة).
            await _tx.RunAsync(async token =>
            {
                _users.Update(user);
                await _uow.SaveChangesAsync(token);
                await _audit.LogAsync(username, "login_failed", details: "محاولة دخول فاشلة", ct: token);
                if (locked)
                {
                    await _audit.LogAsync(username, "login_locked",
                        details: $"قفل الحساب مؤقتاً لـ {lockoutMinutes} دقيقة بعد {user.FailedLoginCount} محاولات فاشلة متتالية", ct: token);
                }
            }, ct);
            return new LoginResult(LoginStatus.InvalidCredentials, null);
        }

        return await _tx.RunAsync(async token =>
        {
            // ترقية شفافة لصيغة كلمة المرور: أي هاش ليس بالصيغة المعيارية يُعاد تجزئته
            // بنفس الكلمة الصحيحة داخل معاملة الدخول نفسها، فلا تبقى حسابات على صيغ
            // تاريخية أضعف بعد أول دخول ناجح. لا يُلمس token_version فلا خروج قسري.
            var passwordFormatUpgraded = _hasher.NeedsUpgrade(user.PasswordHash);
            if (passwordFormatUpgraded)
                user.PasswordHash = _hasher.Hash(request.Password);

            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
            user.LastLogin = DateTime.UtcNow;
            user.UpdatedAt = DateTime.UtcNow;
            _users.Update(user);
            await _uow.SaveChangesAsync(token);
            await _audit.LogAsync(user.Username, "login", details: "تسجيل دخول ناجح", ct: token);
            if (passwordFormatUpgraded)
            {
                await _audit.LogAsync(user.Username, "upgrade_password_format",
                    details: "ترقية تلقائية لصيغة كلمة المرور إلى الصيغة المعيارية", ct: token);
            }
            return new LoginResult(LoginStatus.Success,
                new LoginResponse(_tokenService.CreateToken(user), UserDtoMapper.ToDto(user)));
        }, ct);
    }

    /// <summary>
    /// يحتسب محاولة فاشلة على الحساب ويعيد مدة القفل بالدقائق (0 = لم يُقفل).
    /// تراجع أسّي (S6): القفل الأول بالمدة الأساسية، وكل قفل متتالٍ دون نجاح يضاعفها
    /// (×2، ×4، ×8) حتى السقف — والعدّاد لا يُصفَّر إلا بنجاح.
    /// </summary>
    private int RegisterFailedAttempt(User user, DateTime now)
    {
        user.FailedLoginCount++;
        user.UpdatedAt = now;
        var threshold = Math.Max(1, _lockout.MaxFailedAttempts);
        if (user.FailedLoginCount < threshold)
            return 0;

        var extra = user.FailedLoginCount - threshold;
        var lockoutMinutes = Math.Max(1, _lockout.LockoutMinutes) * (1 << Math.Min(extra, 3));
        lockoutMinutes = Math.Min(lockoutMinutes, Math.Max(1, _lockout.MaxLockoutMinutes));
        user.LockoutEndUtc = now.AddMinutes(lockoutMinutes);
        return lockoutMinutes;
    }

    private static string RoleLabel(UserRole role) => role switch
    {
        UserRole.Head => "رئيس قسم",
        UserRole.SubHead => "رئيس شعبة",
        UserRole.Lawyer => "محامٍ",
        _ => role.ToString(),
    };
}
