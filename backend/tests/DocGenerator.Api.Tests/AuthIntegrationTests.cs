using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocGenerator.Api.Tests.TestHelpers;
using static DocGenerator.Api.Tests.TestHelpers.ApiFixtureExtensions;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DocGenerator.Api.Tests;

public class AuthIntegrationTests : IClassFixture<PostgresApiFactory>, IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public AuthIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    /// <summary>
    /// كل اختبار يبدأ من قاعدة معاد ضبطها عبر Respawn (جداول فارغة + بذر ثابت)،
    /// فلا تعتمد النتائج على ترتيب التنفيذ أو بقايا اختبار سابق.
    /// </summary>
    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Login_WithValidCredentials_ReturnsTokenWithLowercaseRole()
    {
        var result = await _factory.LoginAsync("manager", "123456");

        Assert.Equal((int)HttpStatusCode.OK, result!.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));

        var claims = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(result.Token!);
        var role = claims.Claims.First(c => c.Type.EndsWith("role", StringComparison.Ordinal))
            .Value;
        Assert.Equal("manager", role);
    }

    [PostgresFact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var result = await _factory.LoginAsync("lawyer1", "wrong-password");

        Assert.Equal((int)HttpStatusCode.Unauthorized, result!.StatusCode);
    }

    // ملاحظة طبقية: تجسيد «بلا فرع» لرئيس/محامٍ عبر EF أصبح مستحيلًا (قيد
    // القاعدة يرفض الإدراج)، فانتقلت تغطية البوابة إلى `AuthServiceBranchGateTests`
    // (قرار الخدمة بمستودع مزيف) و`AuthControllerBranchRequiredTests` (الترجمة
    // إلى 400 والرسالة العامة) — والدخول الشرعي بفرع مغطى أدناه وفي كل الاختبارات.

    [PostgresFact]
    public async Task Login_AfterMaxFailedAttempts_ReturnsTooManyRequests()
    {
        var username = $"rl_{Guid.NewGuid():N}"[..16];
        await _factory.CreateUserAsync(username, UserRole.Lawyer, branchId: await _factory.GetBranchIdAsync("DAM"));

        var statuses = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            var result = await _factory.LoginAsync(username, "bad");
            statuses.Add(result!.StatusCode);
        }

        Assert.Equal(5, statuses.Count(s => s == (int)HttpStatusCode.Unauthorized));
        Assert.Equal((int)HttpStatusCode.TooManyRequests, statuses[5]);
    }

    [PostgresFact]
    public async Task ChangePassword_FullFlow_Works()
    {
        var username = $"cp_{Guid.NewGuid():N}"[..16];
        await _factory.CreateUserAsync(username, UserRole.Lawyer, branchId: await _factory.GetBranchIdAsync("DAM"), password: "123456");

        var client = _factory.AuthorizedClient(username);
        var changeBody = JsonSerializer.Serialize(new { oldPassword = "123456", newPassword = "TestPass1234" });
        var change = await client.PostAsync("/api/auth/change-password",
            new StringContent(changeBody, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        var oldLogin = await _factory.LoginAsync(username, "123456");
        Assert.Equal(HttpStatusCode.Unauthorized, (HttpStatusCode)oldLogin!.StatusCode);

        var newLogin = await _factory.LoginAsync(username, "TestPass1234");
        Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)newLogin!.StatusCode);
    }

    [PostgresFact]
    public async Task ChangePassword_EntityManager_FullFlow_Works()
    {
        // M-08 (2026-10-17): مسار تغيير الكلمة مفتوح للمندوب عبر حارس البوابة —
        // يُختبر هنا الطرف الكامل (بوابة الدخول + CSRF + الحارس + Authorize + الخدمة)
        // لحماية العقد لو تغيّرت قائمة أدوار النقطة لاحقًا.
        var username = $"cpe_{Guid.NewGuid():N}"[..16];
        // المندوب بلا فرع بالتصميم (قيد القاعدة يشترط الفرع لأدوار الفروع فقط).
        await _factory.CreateUserAsync(username, UserRole.EntityManager);

        var client = _factory.AuthorizedClient(username);
        var changeBody = JsonSerializer.Serialize(new { oldPassword = "123456", newPassword = "TestPass1234" });
        var change = await client.PostAsync("/api/auth/change-password",
            new StringContent(changeBody, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        var oldLogin = await _factory.LoginAsync(username, "123456");
        Assert.Equal(HttpStatusCode.Unauthorized, (HttpStatusCode)oldLogin!.StatusCode);

        var newLogin = await _factory.LoginAsync(username, "TestPass1234");
        Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)newLogin!.StatusCode);
    }

    [PostgresFact]
    public async Task ChangePassword_WithShortPassword_ReturnsBadRequest()
    {
        var client = _factory.AuthorizedClient("head1");
        var body = JsonSerializer.Serialize(new { oldPassword = "123456", newPassword = "123" });
        var response = await client.PostAsync("/api/auth/change-password",
            new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Logout_RevokesIssuedToken_ServerSide()
    {
        // W2/F3: حذف الكوكي وحده كان يترك الرمز صالحًا حتى انتهاء عمره (4 ساعات).
        var login = await _factory.LoginAsync("lawyer1", "123456");
        var token = login!.Token!;

        var before = await _factory.ClientWithToken(token).GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        var logout = await login.Client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        // نفس الرمز (كأنه سُرق قبل الخروج) يجب أن يُرفض بعد رفع نسخة التوكن.
        var stale = await _factory.ClientWithToken(token).GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
    }

    [PostgresFact]
    public async Task MutatingRequest_WithoutCsrfHeader_ReturnsForbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        // عميل يحمل Cookie المصادقة فقط دون ترويسة CSRF (محاكاة طلب مزيّف لم يقرأ الـ Cookie)
        var bare = _factory.CreateClient();
        bare.DefaultRequestHeaders.Add("Cookie", $"docgen_token={token}");

        var response = await bare.PostAsJsonAsync("/api/auth/change-password",
            new { oldPassword = "123456", newPassword = "TestPass1234" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task MutatingRequest_WithMismatchedCsrfHeader_ReturnsForbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var bare = _factory.CreateClient();
        bare.DefaultRequestHeaders.Add("Cookie", $"docgen_token={token}; docgen_csrf=cookie-value");
        bare.DefaultRequestHeaders.Add("X-CSRF-Token", "different-value");

        var response = await bare.PostAsJsonAsync("/api/auth/change-password",
            new { oldPassword = "123456", newPassword = "TestPass1234" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Login_SetsCsrfCookie_WithSameLifetimeAsAuthCookie()
    {
        // كان الـ CSRF Cookie جلسةً قصيرة تُحذف عند إغلاق المتصفح بينما يبقى Cookie الجلسة ساريًا،
        // فيستمر الدخول بعد إعادة فتح المتصفح لكن كل طلب يغيّر الحالة (تعديل/حفظ) يُرفض بـ 403.
        // العقدة الحاسمة: يجب أن يتزامن عمراهما بالضبط ليبقى التعديل يعمل ما دامت الجلسة حيّة.
        var client = _factory.CreateClient();
        var body = JsonSerializer.Serialize(new { username = "lawyer1", password = "123456" });
        var response = await client.PostAsync("/api/auth/login",
            new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var authMaxAge = MaxAgeOf(response, "docgen_token");
        var csrfMaxAge = MaxAgeOf(response, "docgen_csrf");

        Assert.NotNull(authMaxAge);
        Assert.NotNull(csrfMaxAge);
        Assert.Equal(authMaxAge, csrfMaxAge);
    }

    [PostgresFact]
    public async Task Me_WithValidToken_ReturnsUser()
    {
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("lawyer1", doc.RootElement.GetProperty("username").GetString());
    }

    [PostgresFact]
    public async Task ProtectedEndpoints_WithoutToken_ReturnUnauthorized()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/documents");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task Login_DuplicateTripartiteNameAcrossBranches_ReturnsBranchSelection()
    {
        var branch1 = await _factory.GetBranchIdAsync("DAM");
        var branch2 = await _factory.GetBranchIdAsync("ALP");
        await _factory.CreateUserAsync("محمد أحمد علي", UserRole.Lawyer, branch1);
        await _factory.CreateUserAsync("محمد أحمد علي", UserRole.Lawyer, branch2);

        var result = await _factory.LoginAsync("محمد أحمد علي", "123456");
        Assert.Equal((int)HttpStatusCode.OK, result!.StatusCode);

        using var doc = JsonDocument.Parse(result.Content);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("requiresBranchSelection").GetBoolean());
        var branches = root.GetProperty("branches").EnumerateArray()
            .Select(b => b.GetProperty("branchId").GetInt32())
            .OrderBy(x => x)
            .ToArray();
        Assert.Equal(new[] { branch1, branch2 }, branches);
    }

    [PostgresFact]
    public async Task Login_DuplicateTripartiteName_WrongPassword_ReturnsUnauthorizedWithoutBranchDisclosure()
    {
        // M-8: كانت كلمة المرور الخاطئة تعيد قائمة الفروع (تعداد أسماء). الآن تُرفض قبل
        // كشف أي فرع، والاستجابة مطابقة لاسم غير موجود.
        var branch1 = await _factory.GetBranchIdAsync("DAM");
        var branch2 = await _factory.GetBranchIdAsync("ALP");
        await _factory.CreateUserAsync("ناصر محمد سالم", UserRole.Lawyer, branch1);
        await _factory.CreateUserAsync("ناصر محمد سالم", UserRole.Lawyer, branch2);

        var result = await _factory.LoginAsync("ناصر محمد سالم", "wrong-password");

        Assert.Equal((int)HttpStatusCode.Unauthorized, result!.StatusCode);
        using var doc = JsonDocument.Parse(result.Content);
        Assert.False(doc.RootElement.TryGetProperty("requiresBranchSelection", out _));
        Assert.False(doc.RootElement.TryGetProperty("branches", out _));
    }

    [PostgresFact]
    public async Task Login_DuplicateTripartiteName_SelectingBranch_LogsIntoCalledBranch()
    {
        var branch1 = await _factory.GetBranchIdAsync("DAM");
        var branch2 = await _factory.GetBranchIdAsync("ALP");
        await _factory.CreateUserAsync("خالد علي حسن", UserRole.Lawyer, branch1);
        await _factory.CreateUserAsync("خالد علي حسن", UserRole.Lawyer, branch2);

        var result = await _factory.LoginAsync("خالد علي حسن", "123456", branch2);
        Assert.Equal((int)HttpStatusCode.OK, result!.StatusCode);

        using var doc = JsonDocument.Parse(result.Content);
        var root = doc.RootElement;
        Assert.Equal("lawyer", root.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal(branch2, root.GetProperty("user").GetProperty("branchId").GetInt32());
    }

    [PostgresFact]
    public async Task Login_DuplicateTripartiteName_WrongBranch_ReturnsUnauthorized()
    {
        var branch1 = await _factory.GetBranchIdAsync("DAM");
        var branch2 = await _factory.GetBranchIdAsync("ALP");
        await _factory.CreateUserAsync("سامر أحمد محمود", UserRole.Lawyer, branch1);
        await _factory.CreateUserAsync("سامر أحمد محمود", UserRole.Lawyer, branch2);

        var result = await _factory.LoginAsync("سامر أحمد محمود", "123456", 9999);
        Assert.Equal((int)HttpStatusCode.Unauthorized, result!.StatusCode);
    }

    [PostgresFact]
    public async Task Login_DuplicateNameWithInactiveAccount_NoBranchSelectionNeeded()
    {
        var branch1 = await _factory.GetBranchIdAsync("DAM");
        var branch2 = await _factory.GetBranchIdAsync("ALP");
        await _factory.CreateUserAsync("حسن عمر فارس", UserRole.Lawyer, branch1);
        await _factory.CreateUserAsync("حسن عمر فارس", UserRole.Lawyer, branch2, isActive: false);

        var result = await _factory.LoginAsync("حسن عمر فارس", "123456");
        Assert.Equal((int)HttpStatusCode.OK, result!.StatusCode);

        using var doc = JsonDocument.Parse(result.Content);
        var root = doc.RootElement;
        Assert.False(root.TryGetProperty("requiresBranchSelection", out _));
        Assert.Equal(branch1, root.GetProperty("user").GetProperty("branchId").GetInt32());
    }

    [PostgresFact]
    public async Task Login_WithLegacyUnsaltedSha256_IsRejectedUntilPasswordReset()
    {
        // M-9: الترقية الشفافة تُطبَّق على الصيغ **المملّحة** فقط. صيغة SHA-256 بلا ملح
        // مرفوضة (لا تصل إلى مسار الترقية)، والحساب يبقى بحاجة لإعادة تعيين من المشرف.
        var username = $"lg_{Guid.NewGuid():N}"[..16];
        await _factory.CreateUserAsync(username, UserRole.Lawyer, branchId: await _factory.GetBranchIdAsync("DAM"));

        string legacyHash;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<DocGenerator.Application.Common.Interfaces.IPasswordHasher>();
            var user = await db.Users.FirstAsync(u => u.Username == username);
            legacyHash = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("123456")))
                .ToLowerInvariant();
            user.PasswordHash = legacyHash;
            await db.SaveChangesAsync();
            Assert.True(hasher.NeedsUpgrade(legacyHash));
        }

        var login = await _factory.LoginAsync(username, "123456");
        Assert.Equal(HttpStatusCode.Unauthorized, (HttpStatusCode)login!.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<DocGenerator.Application.Common.Interfaces.IPasswordHasher>();
            var user = await db.Users.FirstAsync(u => u.Username == username);
            // لا ترقية صامتة بعد رفض التحقق: الهاش القديم كما هو (إعادة التعيين إلزامية).
            Assert.Equal(legacyHash, user.PasswordHash);
            Assert.True(hasher.NeedsUpgrade(user.PasswordHash));

            // إعادة تعيين من المشرف إلى الصيغة المعيارية تُعيد الدخول الطبيعي.
            user.PasswordHash = hasher.Hash("123456");
            await db.SaveChangesAsync();
        }

        var afterReset = await _factory.LoginAsync(username, "123456");
        Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)afterReset!.StatusCode);
    }

    [PostgresFact]
    public async Task Login_WithCanonicalFormat_DoesNotRehash()
    {
        var username = $"cn_{Guid.NewGuid():N}"[..16];
        await _factory.CreateUserAsync(username, UserRole.Lawyer, branchId: await _factory.GetBranchIdAsync("DAM"));

        string canonical;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var user = await db.Users.FirstAsync(u => u.Username == username);
            canonical = user.PasswordHash;
        }

        var login = await _factory.LoginAsync(username, "123456");
        Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)login!.StatusCode);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Username == username);
            Assert.Equal(canonical, user.PasswordHash);
        }
    }

    private static long? MaxAgeOf(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            return null;
        foreach (var value in setCookies)
        {
            if (value.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            var match = Regex.Match(value, @"Max-Age=(\d+)", RegexOptions.IgnoreCase);
            return match.Success ? long.Parse(match.Groups[1].Value) : null;
        }
        return null;
    }

}
