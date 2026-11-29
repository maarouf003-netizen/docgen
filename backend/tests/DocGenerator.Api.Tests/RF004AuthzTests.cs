using DocGenerator.TestSupport.Builders;
using System.Net;
using System.Net.Http.Json;
using static DocGenerator.Api.Tests.TestHelpers.ApiFixtureExtensions;
using System.Reflection;
using System.Text.Json;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DocGenerator.Api.Tests.TestHelpers;

namespace DocGenerator.Api.Tests;

/// <summary>
/// اختبارات RF-004 (`ARC-002` + `BQ-001…007`): تضييق إعلاني + تثبيت المصفوفة.
/// تفشل سطور التغيير قبل الإصلاح (`403`/غياب القيد) وتخضر بعده؛ التثبيت أخضر دائمًا.
/// عزل الأسماء: مستخدمون وكيانات بأسماء فريدة (عرف `PostgresApiTestCollection`).
/// </summary>
[Collection(PostgresApiTestCollection.Name)]
public class RF004AuthzTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public RF004AuthzTests(PostgresApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;


    [PostgresFact]
    public async Task ManagerDeleted_SeesDeleted()
    {
        // `BQ-001`: المدير يرى المحذوفات (كان `403`).
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token, borrowerName: UniqueName("محذوف"));
        var lawyer = _factory.ClientWithToken(token);
        Assert.Equal(HttpStatusCode.NoContent, (await lawyer.DeleteAsync($"/api/documents/{id}")).StatusCode);

        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/documents/deleted");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var page = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(page!.RootElement.GetProperty("items").EnumerateArray(),
            e => e.GetProperty("id").GetInt32() == id);
    }

    [PostgresFact]
    public async Task ManagerSuggestions_SeesAll()
    {
        // `BQ-001`: المدير يرى كل الاقتراحات (كان يرى ملكه فقط).
        var lawyer = _factory.AuthorizedClient("lawyer1");
        var message = UniqueName("اقتراح");
        var created = await lawyer.PostAsJsonAsync("/api/app-suggestions", new { message });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/app-suggestions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task ManagerSuggestions_MarkRead()
    {
        // `BQ-001`: المدير يعلّم الاقتراح مقروءًا (كان `403`).
        var lawyer = _factory.AuthorizedClient("lawyer1");
        var created = await lawyer.PostAsJsonAsync("/api/app-suggestions", new { message = UniqueName("قراءة") });
        using var body = await created.Content.ReadFromJsonAsync<JsonDocument>();
        var id = body!.RootElement.GetProperty("id").GetInt32();

        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.PatchAsync($"/api/app-suggestions/{id}/read",
            new StringContent(string.Empty));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [PostgresFact]
    public async Task ManagerCreateLawyer_Allowed()
    {
        // `BQ-001د`: المدير يدير المستخدمين عدا دور المشرف (كان `403`).
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.PostAsJsonAsync("/api/users", new
        {
            username = UniqueName("محام"),
            fullName = UniqueName("محام"),
            role = "Lawyer",
            branchId = await _factory.GetBranchIdAsync("DAM"),
            password = "TestPass1234",
        });
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created,
            $"unexpected {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    [PostgresFact]
    public async Task ManagerCreateAdmin_Forbidden()
    {
        // حد المشرف: إنشاء مشرف مشرف فقط (قبل/بعد `403` — تثبيت الحد).
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.PostAsJsonAsync("/api/users", new
        {
            username = UniqueName("مشرف"),
            fullName = UniqueName("مشرف"),
            role = "Admin",
            branchId = (int?)null,
            password = "TestPass1234",
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task ManagerUpdateAdmin_Forbidden()
    {
        // حد المشرف: تعديل حساب مشرف مشرف فقط (قبل/بعد `403` — تثبيت الحد).
        int adminId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            adminId = (await db.Users.FirstAsync(u => u.Role == UserRole.Admin)).Id;
        }
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.PutAsJsonAsync($"/api/users/{adminId}", new
        {
            fullName = "مشرف معدل",
            role = (string?)null,
            branchId = (int?)null,
            isActive = true,
            password = (string?)null,
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task HeadDelegateCrossGovernorate_Forbidden()
    {
        // `BQ-002`: رئيس دمشق لا يدير مندوبي حلب (كان يُنشأ بلا قيد).
        var entryId = await SeedEntryAsync("حلب", "فرع حلب");
        var head = _factory.AuthorizedClient("head1");
        var response = await head.PostAsJsonAsync("/api/entity-portal/delegates", new
        {
            username = UniqueName("مندوب"),
            fullName = UniqueName("مندوب"),
            password = "TestPass1234",
            portalGroupId = (int?)null,
            portalEntryId = entryId,
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task HeadDelegateOwnGovernorate_Allowed()
    {
        // `BQ-002`: رئيس دمشق يدير مندوبي دمشق (قبل/بعد نجاح — تثبيت عدم الكسر).
        var entryId = await SeedEntryAsync("دمشق", "الفرع الرئيسي");
        var head = _factory.AuthorizedClient("head1");
        var response = await head.PostAsJsonAsync("/api/entity-portal/delegates", new
        {
            username = UniqueName("مندوب"),
            fullName = UniqueName("مندوب"),
            password = "TestPass1234",
            portalGroupId = (int?)null,
            portalEntryId = entryId,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public void NoBareAuthorizeOnApiControllers()
    {
        // حارس الفشل المغلق: كل أكشن يُصرَّح بأدوار صريحة أو سياسة مسماة (من
        // التابع أو الصنف)، عدا مجهولية البنية المعلنة أدناه — أي `[Authorize]`
        // عارٍ جديد يُفشل هذا الاختبار.
        var anonymousAllow = new HashSet<(string Controller, string Action)>
        {
            ("AuthController", "Login"),
            ("AuthController", "Logout"),
            ("MetaController", "CurrentYear"),
            // W1: جامع تقارير CSP يرسله المتصفح تلقائيًا بلا جلسة (محدود المعدل
            // وبسقف حجم، ومسار CSRF مستثنى صراحةً في `CsrfMiddleware`).
            ("CspReportsController", "Report"),
        };
        var bare = new List<string>();
        var controllers = typeof(Program).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract
                && t.IsSubclassOf(typeof(ControllerBase))
                && t.Name.EndsWith("Controller", StringComparison.Ordinal));
        foreach (var controller in controllers)
        {
            var classRoles = string.Join(",", controller
                .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
                .SelectMany(a => new[] { a.Roles, a.Policy })
                .Where(r => !string.IsNullOrWhiteSpace(r)));
            var classAnon = controller.GetCustomAttribute<AllowAnonymousAttribute>(inherit: false) is not null;
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName
                    && m.GetCustomAttribute<NonActionAttribute>() is null
                    && m.GetCustomAttributes().OfType<HttpMethodAttribute>().Any());
            foreach (var action in actions)
            {
                var methodAnon = action.GetCustomAttribute<AllowAnonymousAttribute>(inherit: false) is not null;
                if (methodAnon || classAnon)
                {
                    if (!anonymousAllow.Contains((controller.Name, action.Name)))
                        bare.Add($"{controller.Name}.{action.Name} (مجهول غير معلن)");
                    continue;
                }
                var methodRoles = string.Join(",", action
                    .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
                    .SelectMany(a => new[] { a.Roles, a.Policy })
                    .Where(r => !string.IsNullOrWhiteSpace(r)));
                var effective = string.IsNullOrWhiteSpace(methodRoles) ? classRoles : methodRoles;
                if (string.IsNullOrWhiteSpace(effective))
                    bare.Add($"{controller.Name}.{action.Name}");
            }
        }
        Assert.True(bare.Count == 0, "نقاط عارية:\n" + string.Join("\n", bare));
    }

    [PostgresFact]
    public async Task LawyerCreate_Unaffected()
    {
        // تثبيت: إنشاء المحامي يعمل قبل/بعد (لا تضييق زائد).
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = UniqueName("عادي"),
            applicant = "المدعي",
            court = "دمشق",
            contractType = "تعهد",
            amountNumeric = 100,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [PostgresFact]
    public async Task EntityManagerDocuments_Blocked()
    {
        // تثبيت: المندوب محجوب عن نقاط المستندات قبل/بعد.
        User manager;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            manager = new User
            {
                Username = UniqueName("مندوب"),
                FullName = UniqueName("مندوب"),
                Role = UserRole.EntityManager,
                PasswordHash = "x",
                IsActive = true,
            };
            db.Users.Add(manager);
            await db.SaveChangesAsync();
        }
        var client = _factory.ClientForUser(manager);
        var response = await client.GetAsync("/api/documents");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }


    private async Task<int> SeedEntryAsync(string governorate, string branchName)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        var adminId = (await db.Users.FirstAsync(u => u.Role == UserRole.Admin)).Id;
        var group = new PublicEntityGroup
        {
            CanonicalName = UniqueName("جهة"),
            EntityType = PublicEntityTypeCatalog.Ministry,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.PublicEntityGroups.Add(group);
        await db.SaveChangesAsync();
        var entry = PublicEntityBuilder.Create()
            .WithGroup(group.Id)
            .WithGovernorate(governorate)
            .WithBranchName(branchName)
            .WithStatus(EntityStatusCatalog.Final)
            .WithCreatedBy(adminId)
            .Active()
            .CreatedAt(DateTime.UtcNow)
            .Build();
        db.PublicEntities.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    [PostgresFact]
    public void HeadImpliesSubHead_OnApiControllers()
    {
        // حارس مصفوفة التخويل (المرحلة 9 — بند 1): أي سمة فعّالة تذكر `head`
        // يجب أن تذكر `subhead` (أو سياسة `HeadOrSubHead`) — وإلا تسربت بوابة
        // جديدة/معدلة من التماثل (§2.1/§2.21). الاستثناءات المعللة أدناه فقط
        // (فارغة حاليًا — كل البوابات متماثلة بعد F6).
        var exclusions = new HashSet<(string Controller, string Action)>
        {
        };
        var expand = new Func<string, IEnumerable<string>>(roles =>
            roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .SelectMany(r => r.Equals("HeadOrSubHead", StringComparison.OrdinalIgnoreCase)
                    ? new[] { "head", "subhead" }
                    : new[] { r.ToLowerInvariant() }));
        var violations = new List<string>();
        var controllers = typeof(Program).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract
                && t.IsSubclassOf(typeof(ControllerBase))
                && t.Name.EndsWith("Controller", StringComparison.Ordinal));
        foreach (var controller in controllers)
        {
            // سمات الصنف والتابع تتراكم (`AND`) — فيُفحص كل مستوى مستقلًا:
            // أي مستوى يذكر `head` بلا `subhead` تسريب (عدا الاستثناءات).
            var classRoles = controller
                .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
                .SelectMany(a => new[] { a.Roles, a.Policy })
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .SelectMany(r => expand(r!));
            var classSet = new HashSet<string>(classRoles);
            if (classSet.Contains("head") && !classSet.Contains("subhead")
                && !exclusions.Contains((controller.Name, "*")))
                violations.Add($"{controller.Name}.* [{string.Join(",", classSet)}]");
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName
                    && m.GetCustomAttribute<NonActionAttribute>() is null
                    && m.GetCustomAttributes().OfType<HttpMethodAttribute>().Any());
            foreach (var action in actions)
            {
                var methodSet = new HashSet<string>(action
                    .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
                    .SelectMany(a => new[] { a.Roles, a.Policy })
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .SelectMany(r => expand(r!)));
                if (methodSet.Contains("head") && !methodSet.Contains("subhead")
                    && !exclusions.Contains((controller.Name, action.Name))
                    && !exclusions.Contains((controller.Name, "*")))
                    violations.Add($"{controller.Name}.{action.Name} [{string.Join(",", methodSet)}]");
            }
        }
        Assert.True(violations.Count == 0, "بوابات تذكر head بلا subhead:\n" + string.Join("\n", violations));
    }
}
