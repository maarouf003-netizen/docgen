using DocGenerator.TestSupport.Builders;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static DocGenerator.Api.Tests.TestHelpers.ApiFixtureExtensions;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DocGenerator.Api.Tests.TestHelpers;

namespace DocGenerator.Api.Tests;

/// <summary>
/// اختبارات RF-011 (INT-007): مفتاح عدم التكرار — الإرسال المزدوج بنفس المفتاح
/// أثر واحد ونتيجة مخزنة. تفشل قبل الإصلاح (أثر مكرر/نتائج مختلفة) وتخضر بعده.
/// عزل الاسماء: مستخدمون بأسماء `GUID` فريدة (عرف `PostgresApiTestCollection`) فلا تتداخل
/// صفوف التدقيق مع فلاتر الفئات الأخرى (فاعل مشترك = تلوث Count).
/// </summary>
[Collection(PostgresApiTestCollection.Name)]
public class RF011IdempotencyTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public RF011IdempotencyTests(PostgresApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<HttpResponseMessage> PostWithKeyAsync(
        HttpClient client, string url, object body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body),
        };
        if (key is not null)
            request.Headers.Add("X-Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static object CreatePayload(string borrower) => new
    {
        documentType = "بيان دعوى",
        borrowerName = borrower,
        applicant = "المدعي",
        court = "دمشق",
        contractType = "تعهد",
        amountNumeric = 100,
    };

    [PostgresFact]
    public async Task DoubleCreate_SameKey_SingleDocument()
    {
        // نقرة مزدوجة بنفس المفتاح: اليوم ملفّان؛ بعد RF-011 ملف واحد والثانية `200` بنفس الجسم.
        var (_, token) = await _factory.NewLawyerAsync();
        var client = _factory.ClientWithToken(token);
        var key = Guid.NewGuid().ToString();
        var name = UniqueName("توأم");

        var first = await PostWithKeyAsync(client, "/api/documents", CreatePayload(name), key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var body1 = await first.Content.ReadFromJsonAsync<JsonDocument>();
        var id1 = body1!.RootElement.GetProperty("id").GetInt32();

        var second = await PostWithKeyAsync(client, "/api/documents", CreatePayload(name), key);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var text1 = await first.Content.ReadAsStringAsync();
        var text2 = await second.Content.ReadAsStringAsync();
        Assert.Equal(text1, text2);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        Assert.Equal(1, await db.Documents.CountAsync(d => d.Id == id1));
        Assert.Equal(1, await db.Documents.CountAsync(d => d.BorrowerName == name));
    }

    [PostgresFact]
    public async Task SameKey_DifferentPayload_ExecutesFresh()
    {
        // مفتاح مستعمل لحمولة مختلفة (تصحيح-ثم-إعادة-إرسال): نية جديدة تُنفَّذ
        // طازجة — لا تُعاد نتيجة الأولى ولا يُرفَض التصحيح (يخضر قبل/بعد).
        var (_, token) = await _factory.NewLawyerAsync();
        var client = _factory.ClientWithToken(token);
        var key = Guid.NewGuid().ToString();

        var first = await PostWithKeyAsync(client, "/api/documents", CreatePayload(UniqueName("أول")), key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await PostWithKeyAsync(client, "/api/documents", CreatePayload(UniqueName("مختلف")), key);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var text1 = await first.Content.ReadAsStringAsync();
        var text2 = await second.Content.ReadAsStringAsync();
        Assert.NotEqual(text1, text2);
    }

    [PostgresFact]
    public async Task MissingKey_LegacyDoubleCreate()
    {
        // توصيف (يخضر قبل/بعد): بلا مفتاح يبقى السلوك القديم — ملفّان.
        var (_, token) = await _factory.NewLawyerAsync();
        var client = _factory.ClientWithToken(token);
        var name = UniqueName("قديم");

        var first = await PostWithKeyAsync(client, "/api/documents", CreatePayload(name), null);
        var second = await PostWithKeyAsync(client, "/api/documents", CreatePayload(name), null);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        Assert.Equal(2, await db.Documents.CountAsync(d => d.BorrowerName == name));
    }

    [PostgresFact]
    public async Task DoubleTransferAll_SameKey_SameCount()
    {
        // النقل الثاني اليوم يعيد `0`؛ بعد RF-011 يعيد العدد المخزن نفسه.
        // فرع معزول برئيسه (لا `head1` المشترك — عزل التدقيق).
        var branchId = await _factory.CreateBranchAsync("فرع عدم التكرار");
        var freshHead = await _factory.CreateUserAsync(UniqueName("idemhead"), UserRole.Head, branchId, "123456");
        var headToken = (await _factory.LoginAsync(freshHead.Username, "123456"))!.Token!;
        var (sourceId, sourceToken) = await _factory.NewLawyerAsync(branchId);
        var (targetId, _) = await _factory.NewLawyerAsync(branchId);
        await _factory.CreateDocumentAsync(sourceToken, borrowerName: UniqueName("منقول"));

        var client = _factory.ClientWithToken(headToken);
        var key = Guid.NewGuid().ToString();
        var body = new { sourceLawyerId = sourceId, targetLawyerId = targetId };

        var first = await PostWithKeyAsync(client, "/api/documents/transfer-all", body, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var json1 = await first.Content.ReadFromJsonAsync<JsonDocument>();
        var count1 = json1!.RootElement.GetProperty("transferredCount").GetInt32();
        Assert.True(count1 >= 1);

        var second = await PostWithKeyAsync(client, "/api/documents/transfer-all", body, key);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var text1 = await first.Content.ReadAsStringAsync();
        var text2 = await second.Content.ReadAsStringAsync();
        Assert.Equal(text1, text2);
    }

    [PostgresFact]
    public async Task DoubleMerge_SameKey_SameResult()
    {
        // الدمج الثاني اليوم `400` (غير نشطة)؛ بعد RF-011 يعيد نتيجة الدمج المخزنة.
        var adminName = UniqueName("idemadm");
        await _factory.CreateUserAsync(adminName, UserRole.Admin, null, "123456");
        var adminToken = (await _factory.LoginAsync(adminName, "123456"))!.Token!;
        int survivor, absorbed, adminId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            adminId = (await db.Users.SingleAsync(u => u.Username == adminName)).Id;
            var g1 = new PublicEntityGroup { CanonicalName = UniqueName("ناجية"), EntityType = PublicEntityTypeCatalog.Ministry, IsActive = true, CreatedAt = DateTime.UtcNow };
            var g2 = new PublicEntityGroup { CanonicalName = UniqueName("ممتصة"), EntityType = PublicEntityTypeCatalog.Ministry, IsActive = true, CreatedAt = DateTime.UtcNow };
            db.PublicEntityGroups.AddRange(g1, g2);
            await db.SaveChangesAsync();
            db.PublicEntities.AddRange(
                PublicEntityBuilder.Create()
                    .WithGroup(g1.Id)
                    .WithGovernorate("دمشق")
                    .WithBranchName("الفرع الرئيسي")
                    .WithStatus(EntityStatusCatalog.Final)
                    .WithCreatedBy(adminId)
                    .Active()
                    .CreatedAt(DateTime.UtcNow)
                    .Build(),
                PublicEntityBuilder.Create()
                    .WithGroup(g2.Id)
                    .WithGovernorate("حلب")
                    .WithBranchName("فرع حلب")
                    .WithStatus(EntityStatusCatalog.Final)
                    .WithCreatedBy(adminId)
                    .Active()
                    .CreatedAt(DateTime.UtcNow)
                    .Build());
            await db.SaveChangesAsync();
            survivor = g1.Id;
            absorbed = g2.Id;
        }

        var client = _factory.ClientWithToken(adminToken);
        var key = Guid.NewGuid().ToString();
        var body = new
        {
            survivorGroupId = survivor,
            absorbedGroupIds = new[] { absorbed },
            decreeKind = "قرار",
            decreeNumber = "7",
            decreeDate = "1/8/2026",
        };

        var first = await PostWithKeyAsync(client, "/api/entity-registry/merge-commit", body, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await PostWithKeyAsync(client, "/api/entity-registry/merge-commit", body, key);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var text1 = await first.Content.ReadAsStringAsync();
        var text2 = await second.Content.ReadAsStringAsync();
        Assert.Equal(text1, text2);
    }
}
