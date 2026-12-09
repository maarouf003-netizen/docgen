using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocGenerator.Api.Tests.TestHelpers;

namespace DocGenerator.Api.Tests;

/// <summary>
/// تكامل صفة «الجهة العامة طالبة ترميم» عبر HTTP: الإنشاء يحفظ الصفة/الجهات/ورود الملف،
/// فلتر «مرمم» في القائمة يعمل ويُقصي غير الترميم ويرفض القيمة غير الصالحة، وحارس التوليد
/// يمنعها، وتعديل الصفة أو غيابها مرفوض — كما في بقية الصفات الجديدة.
/// </summary>
[Collection(PostgresApiTestCollection.Name)]
public class DocumentsRestorationIntegrationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public DocumentsRestorationIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        await _factory.ResetAsync();
        await _factory.EnsureCircuitAsync("DAM", "دمشق");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(HttpClient Client, int Id)> CreateRestorationAsync(string token)
    {
        var circuitId = await _factory.EnsureCircuitAsync("DAM", "دمشق");
        var client = _factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "restoration",
            documentType = "بيان دعوى",
            borrowerName = "مقترض ترميم",
            contractTypeSelector = "مصرفي",
            court = "دمشق",
            executionCircuitId = circuitId,
            fileNumber = $"R-{Guid.NewGuid():N}"[..10],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
            applicantPublicEntities = new[]
            {
                new { name = "وزارة المالية", branch = "دمشق", governorate = "دمشق" },
            },
            fileArrivalNumber = "55",
            fileArrivalDate = "2/8/2026",
            restoredFileNumber = "900",
            restoredFileType = "صلح",
            restoredFileYear = "2020",
        });
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, content);
        using var doc = JsonDocument.Parse(content);
        return (client, doc.RootElement.GetProperty("id").GetInt32());
    }

    [PostgresFact]
    public async Task Create_Restoration_Persists_Side_Entities_And_FileArrival()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);

        var doc = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");

        Assert.Equal("restoration", doc.GetProperty("generalEntitySide").GetString());
        Assert.Equal("الجهة العامة طالبة ترميم", doc.GetProperty("generalEntitySideLabel").GetString());
        Assert.Equal("55", doc.GetProperty("fileArrivalNumber").GetString());
        // حقول «الملف المرمم» تُحفظ وتُعاد في الاستجابة (قراءة النموذج/العرض).
        Assert.Equal("900", doc.GetProperty("restoredFileNumber").GetString());
        Assert.Equal("صلح", doc.GetProperty("restoredFileType").GetString());
        Assert.Equal("2020", doc.GetProperty("restoredFileYear").GetString());
        var entities = doc.GetProperty("applicantPublicEntities");
        Assert.Equal(1, entities.GetArrayLength());
        Assert.Equal("وزارة المالية", entities[0].GetProperty("name").GetString());
    }

    [PostgresFact]
    public async Task List_Filters_By_Restoration_And_Rejects_Invalid_Side()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, restorationId) = await CreateRestorationAsync(token);
        var applicantId = await _factory.CreateDocumentAsync(token, "مقترض عادي", registered: true);

        var filtered = await client.GetFromJsonAsync<JsonElement>(
            "/api/documents/list?generalEntitySide=restoration&perPage=50");
        var ids = filtered.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();
        Assert.Contains(restorationId, ids);
        Assert.DoesNotContain(applicantId, ids);

        var applicantFiltered = await client.GetFromJsonAsync<JsonElement>(
            "/api/documents/list?generalEntitySide=applicant&perPage=50");
        var applicantIds = applicantFiltered.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();
        Assert.Contains(applicantId, applicantIds);
        Assert.DoesNotContain(restorationId, applicantIds);

        var invalid = await client.GetAsync("/api/documents/list?generalEntitySide=bogus-side");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_Restoration_Returns_BadRequest_With_Pending_Message()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);

        var response = await client.PostAsync($"/api/documents/{id}/generate?template=005", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("قيد الإعداد", body);
    }

    [PostgresFact]
    public async Task Status_Transition_To_Deferred_Is_Allowed_For_Restoration()
    {
        // إثبات موضع الاستدعاء الفعلي في `DocumentStatusCommands`: «تريث» مسموح للترميم
        // (آلة الطالبة الكاملة) — لو استُخدمت مجموعة التدخل المقيدة لفشل الطلب 400.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);
        var doc = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        var version = doc.GetProperty("version").GetInt64();

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "تريث",
            fields = new { tarithNumber = "5", tarithDate = "1/8/2026" },
            version,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Update_Restoration_Without_Source_Fields_Returns_BadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);
        var doc = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");

        // حمولة تعديل كاملة من الاستجابة نفسها، مع حذف حقول «الملف المرمم» فقط —
        // فيُرفض الطلب من التحقق قبل أي حفظ (لا يُصفّر المخزَّن).
        var payload = System.Text.Json.Nodes.JsonNode.Parse(doc.GetRawText())!.AsObject();
        payload.Remove("restoredFileNumber");
        payload.Remove("restoredFileType");
        payload.Remove("restoredFileYear");

        var response = await client.PutAsync($"/api/documents/{id}", JsonContent.Create(payload));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("رقم الملف المرمم مطلوب", await response.Content.ReadAsStringAsync());

        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        Assert.Equal("900", stored.GetProperty("restoredFileNumber").GetString());
    }

    [PostgresFact]
    public async Task Update_Without_Side_Returns_BadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);

        var response = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            borrowerName = "مقترض ترميم",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("صفة الملف صراحةً", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Update_With_Different_Side_Returns_BadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var (client, id) = await CreateRestorationAsync(token);

        var response = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض ترميم",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("لا يمكن تغيير صفة الملف", await response.Content.ReadAsStringAsync());
    }
}
