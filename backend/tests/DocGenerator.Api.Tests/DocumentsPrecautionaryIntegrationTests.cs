using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocGenerator.Api.Tests.TestHelpers;

namespace DocGenerator.Api.Tests;

/// <summary>تكامل نوع السند «احتياطي» عبر HTTP: التحقق، الفلاتر، الحالات، والتراجع.</summary>
[Collection(PostgresApiTestCollection.Name)]
public class DocumentsPrecautionaryIntegrationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public DocumentsPrecautionaryIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        await _factory.ResetAsync();
        await _factory.EnsureCircuitAsync("DAM", "دمشق");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(HttpClient Client, string Token, int CircuitId)> LoginAsync()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var circuitId = await _factory.EnsureCircuitAsync("DAM", "دمشق");
        return (_factory.ClientWithToken(token), token, circuitId);
    }

    private async Task<(HttpClient Client, int Id, JsonElement Doc)> CreatePrecautionaryRegisteredAsync(
        string precautionaryType = "عادي", string? borrowerName = null)
    {
        var (client, _, circuitId) = await LoginAsync();
        var name = borrowerName ?? $"مقترض احتياطي {Guid.NewGuid():N}"[..24];
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "احتياطي",
            precautionaryType,
            documentType = "قرار حجز احتياطي",
            borrowerName = name,
            borrowerFather = "والد",
            borrowerFamily = "عائلة",
            court = "دمشق",
            executionCircuitId = circuitId,
            fileNumber = $"P-{Guid.NewGuid():N}"[..10],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
        });
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, content);
        using var doc = JsonDocument.Parse(content);
        var element = doc.RootElement.Clone();
        return (client, element.GetProperty("id").GetInt32(), element);
    }

    [PostgresFact]
    public async Task Create_Precautionary_Validation_And_Persistence()
    {
        var (client, _, circuitId) = await LoginAsync();
        var missingKind = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "احتياطي",
            documentType = "قرار حجز احتياطي",
            borrowerName = "مقترض تجريبي",
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingKind.StatusCode);
        Assert.Contains("اختر نوع الحجز الاحتياطي", await missingKind.Content.ReadAsStringAsync());

        var wrongSide = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "restoration",
            contractTypeSelector = "احتياطي",
            precautionaryType = "عادي",
            documentType = "قرار حجز احتياطي",
            borrowerName = "مقترض تجريبي",
        });
        Assert.Equal(HttpStatusCode.BadRequest, wrongSide.StatusCode);
        Assert.Contains("متاح فقط", await wrongSide.Content.ReadAsStringAsync());

        var extraKind = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "عادي",
            precautionaryType = "عادي",
            documentType = "قرار حجز احتياطي",
            borrowerName = "مقترض تجريبي",
        });
        Assert.Equal(HttpStatusCode.BadRequest, extraKind.StatusCode);
        Assert.Contains("يُحدَّد فقط", await extraKind.Content.ReadAsStringAsync());

        var extraLawsuitBase = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "عادي",
            documentType = "قرار حجز احتياطي",
            borrowerName = "مقترض تجريبي",
            lawsuitBaseNumber = "123/2026",
        });
        Assert.Equal(HttpStatusCode.BadRequest, extraLawsuitBase.StatusCode);
        Assert.Contains("رقم أساس الدعوى يُحدَّد فقط", await extraLawsuitBase.Content.ReadAsStringAsync());

        var valid = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "احتياطي",
            precautionaryType = "مصرفي",
            lawsuitBaseNumber = " 123/2026 ",
            documentType = "قرار حجز احتياطي",
            borrowerName = "مقترض تجريبي",
            court = "دمشق",
            executionCircuitId = circuitId,
            fileNumber = $"PP-{Guid.NewGuid():N}"[..10],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
        });
        var content = await valid.Content.ReadAsStringAsync();
        Assert.True(valid.IsSuccessStatusCode, content);
        using var created = JsonDocument.Parse(content);
        var id = created.RootElement.GetProperty("id").GetInt32();
        Assert.Equal("احتياطي", created.RootElement.GetProperty("contractTypeSelector").GetString());
        Assert.Equal("مصرفي", created.RootElement.GetProperty("precautionaryType").GetString());
        Assert.Equal("123/2026", created.RootElement.GetProperty("lawsuitBaseNumber").GetString());

        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        Assert.Equal("احتياطي", stored.GetProperty("contractTypeSelector").GetString());
        Assert.Equal("مصرفي", stored.GetProperty("precautionaryType").GetString());
        Assert.Equal("123/2026", stored.GetProperty("lawsuitBaseNumber").GetString());
    }

    [PostgresFact]
    public async Task Update_AllowsKindChange_ButLocksContractTypeConversions()
    {
        var (client, precautionaryId, _) = await CreatePrecautionaryRegisteredAsync("عادي");
        var doc = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{precautionaryId}");

        var payload = JsonNode.Parse(doc.GetRawText())!.AsObject();
        payload["precautionaryType"] = "مصرفي";
        var changed = await client.PutAsync($"/api/documents/{precautionaryId}", JsonContent.Create(payload));
        var changedContent = await changed.Content.ReadAsStringAsync();
        Assert.True(changed.IsSuccessStatusCode, changedContent);
        Assert.Contains("مصرفي", changedContent);

        var docAfter = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{precautionaryId}");
        var leavePayload = JsonNode.Parse(docAfter.GetRawText())!.AsObject();
        leavePayload["contractTypeSelector"] = "عادي";
        leavePayload["precautionaryType"] = null;
        var leave = await client.PutAsync($"/api/documents/{precautionaryId}", JsonContent.Create(leavePayload));
        Assert.Equal(HttpStatusCode.BadRequest, leave.StatusCode);
        Assert.Contains("لا يمكن تغيير نوع السند لملف «احتياطي»", await leave.Content.ReadAsStringAsync());

        var (_, _, circuitId) = await LoginAsync();
        var ordinaryResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "عادي",
            documentType = "قرار",
            borrowerName = "مقترض عادي",
            court = "دمشق",
            executionCircuitId = circuitId,
            fileNumber = $"O-{Guid.NewGuid():N}"[..10],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
        });
        Assert.True(ordinaryResponse.IsSuccessStatusCode, await ordinaryResponse.Content.ReadAsStringAsync());
        var ordinary = await ordinaryResponse.Content.ReadFromJsonAsync<JsonElement>();
        var ordinaryId = ordinary.GetProperty("id").GetInt32();
        var convertPayload = JsonNode.Parse(ordinary.GetRawText())!.AsObject();
        convertPayload["contractTypeSelector"] = "احتياطي";
        convertPayload["precautionaryType"] = "عادي";
        var convert = await client.PutAsync($"/api/documents/{ordinaryId}", JsonContent.Create(convertPayload));
        Assert.Equal(HttpStatusCode.BadRequest, convert.StatusCode);
        Assert.Contains("لا يمكن تحويل ملف قائم إلى نوع السند «احتياطي»", await convert.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task List_DefaultExcludesPrecautionary_UnlessSearchedOrFiltered()
    {
        var (client, precautionaryId, _) = await CreatePrecautionaryRegisteredAsync(
            "عادي", "باحث احتياطي فريد");
        var (_, _, circuitId) = await LoginAsync();
        var ordinaryResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            contractTypeSelector = "مصرفي",
            documentType = "قرار",
            borrowerName = "مقترض عادي مميز",
            court = "دمشق",
            executionCircuitId = circuitId,
            fileNumber = $"N-{Guid.NewGuid():N}"[..10],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
        });
        Assert.True(ordinaryResponse.IsSuccessStatusCode, await ordinaryResponse.Content.ReadAsStringAsync());
        var ordinaryId = (await ordinaryResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        static List<int> IdsOf(JsonElement page) => page.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();

        var defaultList = await client.GetFromJsonAsync<JsonElement>("/api/documents/list?perPage=100");
        Assert.DoesNotContain(precautionaryId, IdsOf(defaultList));
        Assert.Contains(ordinaryId, IdsOf(defaultList));

        var filtered = await client.GetFromJsonAsync<JsonElement>(
            "/api/documents/list?contractTypeSelector=احتياطي&perPage=100");
        Assert.Contains(precautionaryId, IdsOf(filtered));
        Assert.DoesNotContain(ordinaryId, IdsOf(filtered));

        var searched = await client.GetFromJsonAsync<JsonElement>("/api/documents/list?q=باحث&perPage=100");
        Assert.Contains(precautionaryId, IdsOf(searched));

        var invalid = await client.GetAsync("/api/documents/list?contractTypeSelector=غير-صالح");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [PostgresFact]
    public async Task Status_PrecautionaryExecuted_DateOnly_NoRevertStateLeak()
    {
        var (client, id, created) = await CreatePrecautionaryRegisteredAsync("عادي");
        var version = created.GetProperty("version").GetInt64();

        var beforeExecution = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        var missingDate = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ",
            fields = new { },
            version
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingDate.StatusCode);
        Assert.Contains("تاريخ التنفيذ", await missingDate.Content.ReadAsStringAsync());

        var unexpectedFamily = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ",
            fields = new { precautionaryExecutionDate = "2/8/2026", forcedExecutionDate = "1/8/2026" },
            version,
        });
        Assert.Equal(HttpStatusCode.BadRequest, unexpectedFamily.StatusCode);
        Assert.Contains("تقبل تاريخ التنفيذ فقط", await unexpectedFamily.Content.ReadAsStringAsync());

        var executed = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ",
            fields = new { precautionaryExecutionDate = "٢/٨/٢٠٢٦" },
            version,
        });
        Assert.True(executed.IsSuccessStatusCode, await executed.Content.ReadAsStringAsync());

        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        Assert.Equal("منفذ", stored.GetProperty("execStatus").GetString());
        Assert.Equal("2026-08-02", stored.GetProperty("precautionaryExecutionDate").GetString());
        Assert.Equal("منفذ", stored.GetProperty("displayStatus").GetString());
        var occurrences = stored.GetProperty("occurrences");
        Assert.Contains(occurrences.EnumerateArray(),
            o => o.GetProperty("occurrenceType").GetString() == "executed");

        var forbidden = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "تريث",
            fields = new { tarithNumber = "1", tarithDate = "1/8/2026" },
            version = stored.GetProperty("version").GetInt64(),
        });
        Assert.Equal(HttpStatusCode.BadRequest, forbidden.StatusCode);

        var settled = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ بالتسوية",
            fields = new { baraetNumber = "1", baraetDate = "1/8/2026" },
            version = stored.GetProperty("version").GetInt64(),
        });
        Assert.Equal(HttpStatusCode.BadRequest, settled.StatusCode);

        // حارس «منفذ» الاحتياطي: لا يُفرَّغ رقم/سنة الملف عبر نموذج التعديل (فلا يعود «تحت رفع»).
        var editPayload = JsonNode.Parse(stored.GetRawText())!.AsObject();
        editPayload["fileNumber"] = "";
        var clearIdentity = await client.PutAsync(
            $"/api/documents/{id}", JsonContent.Create(editPayload));
        Assert.Equal(HttpStatusCode.BadRequest, clearIdentity.StatusCode);
        Assert.Contains("لا يمكن تفريغ رقم أو سنة", await clearIdentity.Content.ReadAsStringAsync());

        var reverted = await client.PostAsJsonAsync($"/api/documents/{id}/revert-status", new
        {
            fields = new
            {
                sayerNumber = "1",
                sayerDate = "3/8/2026",
                sayerRegNumber = "2",
                sayerRegDate = "3/8/2026",
            },
            version = stored.GetProperty("version").GetInt64(),
        });
        Assert.True(reverted.IsSuccessStatusCode, await reverted.Content.ReadAsStringAsync());
        var afterRevert = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}");
        Assert.Equal("", afterRevert.GetProperty("execStatus").GetString());
        Assert.Equal(JsonValueKind.Null, afterRevert.GetProperty("precautionaryExecutionDate").ValueKind);
    }

    [PostgresFact]
    public async Task Executed_AllowsExecutionAction_AndIsExcludedFromExecutedPage()
    {
        var (client, id, created) = await CreatePrecautionaryRegisteredAsync("عادي");
        var executed = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ",
            fields = new { precautionaryExecutionDate = "2/8/2026" },
            version = created.GetProperty("version").GetInt64(),
        });
        Assert.True(executed.IsSuccessStatusCode, await executed.Content.ReadAsStringAsync());

        // إضافة إجراء تنفيذي بعد «منفذ» الاحتياطية متاحة (لا حارس حالة يمنعها).
        var action = await client.PostAsJsonAsync($"/api/documents/{id}/actions", new
        {
            text = "إجراء تنفيذي بعد التنفيذ الاحتياطي",
            actionDate = "4/8/2026",
        });
        Assert.True(action.IsSuccessStatusCode, await action.Content.ReadAsStringAsync());
        var actions = await client.GetFromJsonAsync<JsonElement>($"/api/documents/{id}/actions");
        Assert.Contains(actions.EnumerateArray(),
            a => a.GetProperty("text").GetString() == "إجراء تنفيذي بعد التنفيذ الاحتياطي");

        // صفحة «الملفات المنفذة» لا تعرضه؛ وصفحة/فلتر الاحتياطي تعرضانه.
        var executedPage = await client.GetFromJsonAsync<JsonElement>(
            "/api/documents/executed/list?perPage=100");
        Assert.DoesNotContain(id, executedPage.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var precautionaryPage = await client.GetFromJsonAsync<JsonElement>(
            "/api/documents/list?contractTypeSelector=" + Uri.EscapeDataString("احتياطي") + "&perPage=100");
        Assert.Contains(id, precautionaryPage.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task Export_DefaultExcludesPrecautionary_AndExplicitFilterIncludesWithTypeColumn()
    {
        await CreatePrecautionaryRegisteredAsync("مصرفي", "مقترض تصدير احتياطي");
        var manager = _factory.AuthorizedClient("manager");

        // تصدير بفلتر نشط (حالة متداول) بلا نوع سند: يستبعد الاحتياطي افتراضيًا.
        var defaultResponse = await manager.GetAsync(
            "/api/documents/export?status=" + Uri.EscapeDataString("متداول"));
        Assert.True(defaultResponse.IsSuccessStatusCode, await defaultResponse.Content.ReadAsStringAsync());
        var defaultRows = ReadWorkbookRows(await defaultResponse.Content.ReadAsByteArrayAsync());
        var precautionaryCol = defaultRows[0].IndexOf("نوع السند");
        Assert.True(precautionaryCol >= 0);
        Assert.DoesNotContain(defaultRows.Skip(1), row =>
            row.Count > precautionaryCol && row[precautionaryCol] == "احتياطي");

        // التصدير الصريح بفلتر «احتياطي» يضمه ويطبع القيمة الخام «احتياطي» في العمود الجديد.
        var filteredResponse = await manager.GetAsync(
            "/api/documents/export?contractTypeSelector=" + Uri.EscapeDataString("احتياطي"));
        Assert.True(filteredResponse.IsSuccessStatusCode, await filteredResponse.Content.ReadAsStringAsync());
        var filteredRows = ReadWorkbookRows(await filteredResponse.Content.ReadAsByteArrayAsync());
        Assert.Contains(filteredRows.Skip(1), row =>
            row.Count > precautionaryCol && row[precautionaryCol] == "احتياطي");
    }

    private static List<List<string>> ReadWorkbookRows(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var workbook = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(stream, false);
        var sheetData = workbook.WorkbookPart!.WorksheetParts.First().Worksheet!
            .GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.SheetData>()!;
        return sheetData.Elements<DocumentFormat.OpenXml.Spreadsheet.Row>()
            .Select(row => row.Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(cell => cell.InlineString?.Text?.Text ?? string.Empty)
                .ToList())
            .ToList();
    }
}
