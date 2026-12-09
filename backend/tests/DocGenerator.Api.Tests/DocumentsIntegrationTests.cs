using System.Net;
using System.Net.Http.Json;
using DocGenerator.Api.Tests.TestHelpers;
using static DocGenerator.Api.Tests.TestHelpers.ApiFixtureExtensions;
using System.Text.Json;
using DocGenerator.Application.Common;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocGenerator.Infrastructure.Persistence.MigrationsPostgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DocGenerator.Api.Tests;

[Collection(PostgresApiTestCollection.Name)]
public class DocumentsIntegrationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public DocumentsIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        await _factory.ResetAsync();
        // المستندات في هذه المجموعة تُنشأ بدوائر نصية؛ نُهيّئ الدائرتين المستخدمتين
        // في الفلترة كي يحلّهما ResolveCircuitForWriteAsync بدل رفض الطلب.
        await _factory.EnsureCircuitAsync("DAM", "دمشق");
        await _factory.EnsureCircuitAsync("DAM", "حلب");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresTheory]
    [InlineData("manager")]
    [InlineData("admin")]
    [InlineData("head1")]
    public async Task CreateDocument_AsNonLawyer_Forbidden(string username)
    {
        var client = _factory.AuthorizedClient(username);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task CreateDocument_AsLawyer_ReturnsCreated()
    {
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض اختبار",
            contractType = "تعهد",
            amountNumeric = 100,
            court = "دمشق",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [PostgresFact]
    public async Task CreateDocument_Registered_WithCircuit_Succeeds()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var id = await _factory.CreateDocumentAsync(token, registered: true);
        var response = await client.GetAsync($"/api/documents/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Create_FileNumberWithoutCircuit_ReturnsBadRequest_NotServerError()
    {
        // فرع حمص بلا دوائر مهيأة: رقم ملف بلا دائرة يجب أن يُرفض 400 قبل الكتابة،
        // لا أن يصل إلى قيد القاعدة ويُنتج 500.
        int hmsBranchId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            hmsBranchId = db.Branches.Single(b => b.Code == "HMS").Id;
        }
        await _factory.CreateUserAsync("lawyer_hms", UserRole.Lawyer, hmsBranchId);
        var token = (await _factory.LoginAsync("lawyer_hms", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض بلا دائرة",
            contractType = "تعهد",
            amountNumeric = 10,
            fileNumber = "321",
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("يتطلب دائرة تنفيذ", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Delete_AsManagerOrHead_Forbidden_AsOwnerLawyer_NoContent()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var createResponse = await lawyerClient.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "للحذف",
            contractType = "تعهد",
            amountNumeric = 50,
            court = "دمشق",
        });
        var doc = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var id = doc!.RootElement.GetProperty("id").GetInt32();

        var managerClient = _factory.AuthorizedClient("manager");
        var managerForbidden = await managerClient.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, managerForbidden.StatusCode);

        var headClient = _factory.AuthorizedClient("head1");
        var headForbidden = await headClient.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, headForbidden.StatusCode);

        var noContent = await lawyerClient.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NoContent, noContent.StatusCode);

        doc.Dispose();
    }

    [PostgresFact]
    public async Task Delete_SoftDeletesDocument_ThenRestore_Works()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var delete = await client.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        // مخفي من القراءة المباشرة بعد الحذف المنطقي
        var get = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);

        // الصف باقٍ في القاعدة موسوماً كمحذوف منطقياً (لا حذف فيزيائي)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var row = db.Documents.IgnoreQueryFilters().Single(d => d.Id == id);
            Assert.True(row.IsDeleted);
            Assert.NotNull(row.DeletedAt);
        }

        // الاستعادة تعيد ظهور المستند
        var restore = await client.PostAsync($"/api/documents/{id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        var getAfter = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, getAfter.StatusCode);
    }

    [PostgresFact]
    public async Task Restore_AsManager_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        await lawyerClient.DeleteAsync($"/api/documents/{id}");

        var managerClient = _factory.AuthorizedClient("manager");
        var response = await managerClient.PostAsync($"/api/documents/{id}/restore", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task GetDeleted_AsHead_ReturnsOnlyDeletedDocuments()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var activeId = await _factory.CreateDocumentAsync(token, "محذوفة - نشطة");
        var deletedId = await _factory.CreateDocumentAsync(token, "محذوفة - ستُحذف");
        await lawyerClient.DeleteAsync($"/api/documents/{deletedId}");

        var headClient = _factory.AuthorizedClient("head1");
        var response = await headClient.GetAsync("/api/documents/deleted?perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(deletedId, ids);
        Assert.DoesNotContain(activeId, ids);
    }

    [PostgresFact]
    public async Task GetDeleted_AsManager_Allowed()
    {
        // `BQ-001` (`RF-004`): المدير يرى المحذوفات كالمشرف (كان `403`).
        var managerClient = _factory.AuthorizedClient("manager");
        var response = await managerClient.GetAsync("/api/documents/deleted");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Restore_AsLawyerOfAnotherBranch_Forbidden()
    {
        var damascusToken = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var damascusClient = _factory.ClientWithToken(damascusToken);
        var id = await _factory.CreateDocumentAsync(damascusToken, "مستند محامي دمشق");
        await damascusClient.DeleteAsync($"/api/documents/{id}");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var aleppo = db.Branches.Single(b => b.Code == "ALP");
            await _factory.CreateUserAsync("lawyer_aleppo", UserRole.Lawyer, aleppo.Id);
        }

        var aleppoClient = _factory.AuthorizedClient("lawyer_aleppo");
        var response = await aleppoClient.PostAsync($"/api/documents/{id}/restore", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // يبقى المستند محذوفاً (لم تُستعد)
        var restored = await damascusClient.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NotFound, restored.StatusCode);
    }

    [PostgresFact]
    public async Task GetDeleted_Search_ByQuery_FiltersDeleted()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var id1 = await _factory.CreateDocumentAsync(token, "محذوفة - فحص");
        var id2 = await _factory.CreateDocumentAsync(token, "محذوفة - أخرى");
        await lawyerClient.DeleteAsync($"/api/documents/{id1}");
        await lawyerClient.DeleteAsync($"/api/documents/{id2}");

        var headClient = _factory.AuthorizedClient("head1");
        var response = await headClient.GetAsync("/api/documents/deleted?q=" + Uri.EscapeDataString("فحص") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(id1, ids);
        Assert.DoesNotContain(id2, ids);
    }

    [PostgresFact]
    public async Task SetStatus_ValidStatus_ReturnsOk()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "تريث", fields = new { tarithNumber = "5", tarithDate = "1/1/2024" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_InvalidStatus_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "حالة مزيفة" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_NegativeCollectedAmount_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ بالتسوية", fields = new { baraetNumber = "77", baraetDate = "1/1/2024", collectedAmount = "-5" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_InvalidExecSubStatus_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "غير معروف" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_Deferred_MissingTarithNumberDate_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "تريث", fields = new { tarithNumber = "5" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_Settlement_MissingBaraetNumberDate_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ بالتسوية", fields = new { baraetNumber = "77" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task SetStatus_ForcedComplete_PersistsSubStatusWithoutBaraet()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);
        var estateId = await FirstEstateIdAsync(token, id);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "منفذ كاملا", collectedAmount = "1000", soldAssetIds = estateId.ToString(), forcedExecutionDate = "1/1/2024" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var docResponse = await client.GetAsync($"/api/documents/{id}");
        var doc = await docResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("منفذ كاملا", doc!.RootElement.GetProperty("execSubStatus").GetString());
        Assert.Null(doc.RootElement.GetProperty("baraetNumber").GetString());
        Assert.Equal(1000m, doc.RootElement.GetProperty("collectedAmount").GetDecimal());
        Assert.Equal("1/1/2024", doc.RootElement.GetProperty("forcedExecutionDate").GetString());
        doc.Dispose();
    }

    [PostgresFact]
    public async Task SetStatus_ForcedExecution_PersistsSubStatusAndCollectedAmount()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);
        var estateId = await FirstEstateIdAsync(token, id);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "منفذ جزئيا", collectedAmount = "750", soldAssetIds = estateId.ToString(), forcedExecutionDate = "1/2/2024" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var docResponse = await client.GetAsync($"/api/documents/{id}");
        var doc = await docResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("منفذ جبريا", doc!.RootElement.GetProperty("execStatus").GetString());
        Assert.Equal("منفذ جزئيا", doc.RootElement.GetProperty("execSubStatus").GetString());
        Assert.Equal(750m, doc.RootElement.GetProperty("collectedAmount").GetDecimal());
        Assert.Equal("1/2/2024", doc.RootElement.GetProperty("forcedExecutionDate").GetString());
        doc.Dispose();
    }

    [PostgresFact]
    public async Task SetStatus_FromDraft_ForbidsForcibleExecution_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        // ملف تحت رفع (بلا رقم ملف): «منفذ جبريا» ممنوع من هذه الحالة.
        var draftResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض",
            applicant = "المدعي",
            contractType = "تعهد",
            amountNumeric = 500,
            court = "دمشق",
        });
        using var draftBody = await draftResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var draftId = draftBody!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsJsonAsync($"/api/documents/{draftId}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "منفذ كاملا" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task RevertStatus_WithSayerFields_ReturnsToCirculating()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var deferred = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "تريث", fields = new { tarithNumber = "5", tarithDate = "1/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, deferred.StatusCode);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/revert-status",
            new { fields = new { sayerNumber = "8", sayerDate = "2/2/2024", sayerRegNumber = "9", sayerRegDate = "3/3/2024" } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(string.Empty, doc!.RootElement.GetProperty("execStatus").GetString());
    }

    [PostgresFact]
    public async Task ReturnReferredToStart_FromCirculatingAdmission_ReturnsToCirculating()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var referred = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        var returned = await client.PostAsJsonAsync($"/api/documents/{id}/return-referred-to-start", new { });
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(string.Empty, doc!.RootElement.GetProperty("execStatus").GetString());
        Assert.True(doc.RootElement.GetProperty("execSubStatus").ValueKind == JsonValueKind.Null);
    }

    [PostgresFact]
    public async Task ReturnReferredToStart_FromPartialAdmission_RestoresForceFamily()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);
        var estateId = await FirstEstateIdAsync(token, id);

        var partial = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "منفذ جزئيا", collectedAmount = "750", soldAssetIds = estateId.ToString(), forcedExecutionDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, partial.StatusCode);

        var referred = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        var returned = await client.PostAsJsonAsync($"/api/documents/{id}/return-referred-to-start", new { });
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("منفذ جبريا", doc!.RootElement.GetProperty("execStatus").GetString());
        Assert.Equal("منفذ جزئيا", doc.RootElement.GetProperty("execSubStatus").GetString());
        Assert.Equal(750m, doc.RootElement.GetProperty("collectedAmount").GetDecimal());
    }

    [PostgresFact]
    public async Task ReturnReferredToStart_BindsFlatRenewalBody_WithRenewalAndStruckOffDate()
    {
        // يختبر عقد الربط عبر «السلك» تحديدًا: هذه النقطة تقبض جسمًا سطحيًا
        // (ReturnReferredToStartRequest : RenewalRequest) لا ملفوفًا بـ { fields } —
        // أي تغليف خاطئ يُسقِط التجديد وتاريخ الشطب صامتًا (خلل العقد الوصلي الذي
        // كان بين الواجهة والخلفية). سنة الإعادة رقمية لأن System.Text.Json الصارم
        // لا يحوّل نصًا إلى int؟.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var referred = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        var returned = await client.PostAsJsonAsync($"/api/documents/{id}/return-referred-to-start",
            new { renewalFileNumber = "777", renewalFileType = "تجديد", renewalDate = "3/3/2026", renewalYear = 2026, struckOffDate = "5/1/2024" });
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(string.Empty, doc!.RootElement.GetProperty("execStatus").GetString());
        Assert.Equal("777", doc.RootElement.GetProperty("renewalFileNumber").GetString());
        Assert.Equal("تجديد", doc.RootElement.GetProperty("renewalFileType").GetString());
        Assert.StartsWith("2026-03-03", doc.RootElement.GetProperty("renewalDate").GetString());
        Assert.StartsWith("2024-01-05", doc.RootElement.GetProperty("struckOffDate").GetString());
    }

    [PostgresFact]
    public async Task MainList_HidesReferredToStart_UnlessTextSearch()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var referred = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        // القائمة الافتراضية تخفي الملف المحال، ويظهر سجله في صفحة «محال الى البداية».
        var plain = await client.GetAsync("/api/documents?perPage=50");
        using var plainBody = await plain.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, plainBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var referredList = await client.GetAsync("/api/documents/referred-to-start?perPage=50");
        using var referredBody = await referredList.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, referredBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        // البحث النصي شامل: المحال يظهر في القائمة الرئيسية عند البحث عنه.
        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("مقترض") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
        // فلتر «متداول» (ExecStatus فارغ) لا يشمل الملف المحال.
        var circulatingList = await client.GetAsync("/api/documents?status=متداول&perPage=50");
        using var circulatingBody = await circulatingList.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, circulatingBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
        // فلتر «منفذ» غير مدعوم في القائمة العامة (لها صفحتها المستقلة) — لا يبتلع المحال
        // ولا أي صف؛ الرفض صريح بدل نتيجة فارغة مضلِّلة.
        var executedList = await client.GetAsync("/api/documents?status=منفذ&perPage=50");
        Assert.Equal(HttpStatusCode.BadRequest, executedList.StatusCode);
    }

    [PostgresFact]
    public async Task ListEndpoint_ReturnsProjectedCardShape()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var response = await client.GetAsync("/api/documents/list?perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetInt32() == id);

        Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("displayStatus").GetString()));
        Assert.True(item.TryGetProperty("executionActions", out _));
        Assert.True(item.TryGetProperty("executedPublicEntities", out _));
        // الشكل المُسقَط لا يحمل شجرة المستند الكاملة.
        Assert.False(item.TryGetProperty("guarantors", out _));
        Assert.False(item.TryGetProperty("assets", out _));
    }

    [PostgresFact]
    public async Task ListEndpoint_CursorPaginatesWithoutDuplicatesOrGaps()
    {
        // P3-05 (المرحلة الإضافية): المؤشر يُكمل الصفحة التالية بلا إزاحة، مع إبقاء
        // `page`/`perPage` كما هي. الفاصل `(CreatedAt, Id)` يمنع التكرار/الفقدان.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        for (var i = 0; i < 3; i++)
            await CreateCirculatingDocumentAsync(token);

        var first = await client.GetAsync("/api/documents/list?perPage=2");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var firstBody = await first.Content.ReadFromJsonAsync<JsonDocument>();
        var firstIds = firstBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(2, firstIds.Count);
        Assert.Equal(3, firstBody.RootElement.GetProperty("totalCount").GetInt32());
        var cursor = firstBody.RootElement.GetProperty("nextCursor").GetString();
        Assert.False(string.IsNullOrWhiteSpace(cursor));

        var second = await client.GetAsync(
            "/api/documents/list?perPage=2&cursor=" + Uri.EscapeDataString(cursor!));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        using var secondBody = await second.Content.ReadFromJsonAsync<JsonDocument>();
        var secondIds = secondBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Single(secondIds);
        Assert.Null(secondBody.RootElement.GetProperty("nextCursor").GetString());
        Assert.Empty(firstIds.Intersect(secondIds));
        Assert.Equal(3, firstIds.Concat(secondIds).Distinct().Count());
    }

    [PostgresFact]
    public async Task ListEndpoint_RejectsInvalidOrMismatchedCursor()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        await CreateCirculatingDocumentAsync(token);
        await CreateCirculatingDocumentAsync(token);

        var invalid = await client.GetAsync("/api/documents/list?cursor=not-a-cursor");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var first = await client.GetAsync("/api/documents/list?perPage=1");
        using var firstBody = await first.Content.ReadFromJsonAsync<JsonDocument>();
        var cursor = firstBody!.RootElement.GetProperty("nextCursor").GetString();
        // مؤشر قائمة رئيسية في قائمة محذوفات: النوع لا يطابق → 400 قبل أي استعلام.
        if (cursor is not null)
        {
            var mismatched = await client.GetAsync(
                "/api/documents/deleted/list?cursor=" + Uri.EscapeDataString(cursor));
            Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);
        }
    }

    [PostgresFact]
    public async Task ArchiveListEndpoints_ShareLegacyAuthorization()
    {
        // مسارات /list إضافية، فتكافؤ الصلاحيات يجب أن يبقى صريحًا: المحامي/رئيس
        // القسم/المدير يقرؤون القوائم الأربع (كما في المسارات القديمة).
        string[] paths =
        [
            "/api/documents/deleted/list",
            "/api/documents/struck-off/list",
            "/api/documents/executed/list",
            "/api/documents/referred-to-start/list",
        ];

        foreach (var username in new[] { "lawyer1", "head1", "manager" })
        {
            var client = _factory.AuthorizedClient(username);
            foreach (var path in paths)
            {
                var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
    }

    [PostgresFact]
    public async Task ArchiveListEndpoints_ReturnProjectedCardShape_WithListSpecificFields()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        // مشطوبة («طالبة تنفيذ»): تاريخ الشطب وحالة العرض.
        var struckId = await CreateCirculatingDocumentAsync(token);
        var strike = await client.PostAsJsonAsync($"/api/documents/{struckId}/status",
            new { status = "مشطوب", fields = new { struckOffDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, strike.StatusCode);

        // منفذة («منفذ عليه»): تاريخ التنفيذ وحالة المنفذ.
        var executedId = await CreateExecutedDocumentAsync(token);
        var run = await client.PostAsJsonAsync($"/api/documents/{executedId}/executed-status", new
        {
            status = "منفذ",
            executedExecutionDate = "2026-06-01",
            executedPaidAmount = 1000,
        });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        // محالة للبداية: تاريخ الإحالة.
        var referredId = await CreateCirculatingDocumentAsync(token);
        var referred = await client.PostAsJsonAsync($"/api/documents/{referredId}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        // محذوفة: تاريخ الحذف.
        var deletedId = await CreateCirculatingDocumentAsync(token);
        var delete = await client.DeleteAsync($"/api/documents/{deletedId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        async Task<JsonElement> ItemAsync(string path, int id)
        {
            var response = await client.GetAsync($"{path}?perPage=50");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
            return body!.RootElement.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("id").GetInt32() == id).Clone();
        }

        var struck = await ItemAsync("/api/documents/struck-off/list", struckId);
        Assert.Equal("مشطوب", struck.GetProperty("displayStatus").GetString());
        Assert.False(string.IsNullOrWhiteSpace(struck.GetProperty("struckOffDate").GetString()));
        Assert.False(struck.TryGetProperty("guarantors", out _));

        var executed = await ItemAsync("/api/documents/executed/list", executedId);
        Assert.Equal("منفذ", executed.GetProperty("displayStatus").GetString());
        Assert.Equal("منفذ", executed.GetProperty("executedStatus").GetString());
        Assert.False(string.IsNullOrWhiteSpace(executed.GetProperty("executedExecutionDate").GetString()));
        Assert.False(executed.TryGetProperty("assets", out _));

        var referredRow = await ItemAsync("/api/documents/referred-to-start/list", referredId);
        Assert.Equal("محال الى البداية", referredRow.GetProperty("displayStatus").GetString());
        Assert.Equal("2024-01-02", referredRow.GetProperty("startReferralDate").GetString());

        var deletedRow = await ItemAsync("/api/documents/deleted/list", deletedId);
        Assert.False(string.IsNullOrWhiteSpace(deletedRow.GetProperty("deletedAt").GetString()));
        Assert.Equal("مقترض", deletedRow.GetProperty("borrowerName").GetString());
    }

    [PostgresFact]
    public async Task ReferredToStartPage_ShowsReferred_AndExcludesOthers()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var referredId = await CreateCirculatingDocumentAsync(token);
        var plainId = await CreateCirculatingDocumentAsync(token);
        var partialId = await CreateCirculatingDocumentAsync(token);
        var estateId = await FirstEstateIdAsync(token, partialId);

        var referred = await client.PostAsJsonAsync($"/api/documents/{referredId}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, referred.StatusCode);

        // القادم من «منفذ جبريا» المنفذ جزئيًا يُحال بجزئيته ويبقى في الصفحة.
        var partial = await client.PostAsJsonAsync($"/api/documents/{partialId}/status",
            new { status = "منفذ جبريا", fields = new { execSubStatus = "منفذ جزئيا", collectedAmount = "750", soldAssetIds = estateId.ToString(), forcedExecutionDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, partial.StatusCode);
        var partialReferred = await client.PostAsJsonAsync($"/api/documents/{partialId}/status",
            new { status = "محال الى البداية", fields = new { noFundsDemandNumber = "5", noFundsDemandDate = "1/1/2024", startReferralNumber = "6", startReferralDate = "2/1/2024" } });
        Assert.Equal(HttpStatusCode.OK, partialReferred.StatusCode);

        var page = await client.GetAsync("/api/documents/referred-to-start?perPage=50");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        using var pageBody = await page.Content.ReadFromJsonAsync<JsonDocument>();
        var items = pageBody!.RootElement.GetProperty("items").EnumerateArray().ToList();
        var ids = items.Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(referredId, ids);
        Assert.Contains(partialId, ids);
        Assert.DoesNotContain(plainId, ids);
        var partialRow = items.Single(i => i.GetProperty("id").GetInt32() == partialId);
        Assert.Equal("محال الى البداية", partialRow.GetProperty("execStatus").GetString());
        Assert.Equal("منفذ جزئيا", partialRow.GetProperty("execSubStatus").GetString());
    }

    [PostgresFact]
    public async Task MainList_HidesApplicantSideStruckOff_UnlessTextSearch()
    {
        // «طالبة تنفيذ» مشطوبة تُخفى من القائمة الافتراضية، ويظهر سجلها عند البحث النصي
        // الشامل وفي صفحة «الملفات المشطوبة».
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var strike = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "مشطوب", fields = new { struckOffDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, strike.StatusCode);

        var plain = await client.GetAsync("/api/documents?perPage=50");
        using var plainBody = await plain.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, plainBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("مقترض") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task SetStatus_ToStruckOff_ThenRestore_ApplicantSide()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        // متداول → مشطوب: يتطلب تاريخ الشطب، ويختفي الملف من القائمة العامة (بلا بحث) ويظهر
        // في المشطوبة، ويبقى ظاهرًا في البحث النصي الشامل.
        var strike = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "مشطوب", fields = new { struckOffDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, strike.StatusCode);

        var after = await client.GetAsync("/api/documents?q=مقترض");
        using var afterBody = await after.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, afterBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var struckOff = await client.GetAsync("/api/documents/struck-off?q=مقترض");
        using var struckOffBody = await struckOff.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, struckOffBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        // الإعادة من صفحة المشطوبة برقم وسنة إلزاميين.
        var restore = await client.PostAsJsonAsync($"/api/documents/{id}/restore-struck-off",
            new { renewalFileNumber = "999", renewalYear = 2024, renewalFileType = "س" });
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        using var restored = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(string.Empty, restored!.RootElement.GetProperty("execStatus").GetString());
    }

    [PostgresFact]
    public async Task Search_ReturnsPagedResults()
    {
        var client = _factory.AuthorizedClient("manager");
        var response = await client.GetAsync("/api/documents?page=1&perPage=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(body!.RootElement.GetProperty("totalCount").GetInt32() >= 0);
        body.Dispose();
    }

    [PostgresFact]
    public async Task Search_UnknownStatus_ReturnsBadRequest()
    {
        // قيمة مجهولة تُرفض (400) بدل السقوط الصامت في فرع «متداول».
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.GetAsync("/api/documents?status=" + Uri.EscapeDataString("حالة مزيفة"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Search_RemovedReferredStatus_ReturnsBadRequest()
    {
        // «محال الى البداية» أُزيلت من القائمة قصدًا — توثيق صريح للإزالة عبر الرفض.
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.GetAsync("/api/documents?status=" + Uri.EscapeDataString("محال الى البداية"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Export_UnknownStatus_ReturnsBadRequest()
    {
        // البوابة الثانية (التصدير) تشترك في التحقق نفسه عبر ApplySearchFilters.
        var client = _factory.AuthorizedClient("manager");
        var response = await client.GetAsync("/api/documents/export?status=xyz");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task FilterOptions_UnknownStatus_ReturnsBadRequest()
    {
        // البوابة الرابعة (خيارات الفلاتر) تشترك في التحقق نفسه عبر ApplySearchFilters.
        var client = _factory.AuthorizedClient("manager");
        var response = await client.GetAsync("/api/documents/filter-options?status=xyz");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Search_PaddedValidStatus_Accepted()
    {
        // القيمة المبطَّنة تُقلَّم وتُقبل بدلالتها (إصلاح العيب المبطّن: كانت تسقط في «متداول»).
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.GetAsync("/api/documents?status=" + Uri.EscapeDataString(" متداول "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresTheory]
    [InlineData("متداول")]
    [InlineData("تريث")]
    [InlineData("تحت رفع")]
    [InlineData("")]
    public async Task Search_ValidStatuses_ReturnOk(string status)
    {
        // انحدار القيم الصالحة (والفارغة بلا فلتر): السلوك الحالي دون تغيير.
        // «منفذ» ليس من قيم القائمة العامة (لها صفحتها المستقلة) — مغطّى في
        // GeneralList_ExecutedStatusFilter_RejectedWithGuidance.
        var client = _factory.AuthorizedClient("lawyer1");
        var response = await client.GetAsync("/api/documents?status=" + Uri.EscapeDataString(status));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Lawyer_CannotAccessOtherBranchesDocuments()
    {
        var damascusToken = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(damascusToken, "مستند محامي دمشق");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var aleppo = db.Branches.Single(b => b.Code == "ALP");
            await _factory.CreateUserAsync("lawyer_halab", UserRole.Lawyer, aleppo.Id);
        }

        var aleppoClient = _factory.AuthorizedClient("lawyer_halab");
        var response = await aleppoClient.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task CreateAndGet_PersistsIncomingAndUnderFilingFields()
    {
        var client = _factory.AuthorizedClient("lawyer1");
        const string incoming = "قيد/2026/120";
        const string incomingDate = "05/02/2026";
        const string underFiling = "رفع-88";

        var createResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض فحص",
            contractType = "تعهد",
            court = "دمشق",
            fileNumber = "220",
            fileYear = "2026",
            fileRegistrationDate = "01/03/2026",
            fileIncoming = incoming,
            fileIncomingDate = incomingDate,
            underFilingNumber = underFiling,
            branchName = "الفرع الرئيسي - دمشق",
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var id = created!.RootElement.GetProperty("id").GetInt32();

        var getResponse = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var doc = await getResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Equal(incoming, doc!.RootElement.GetProperty("fileIncoming").GetString());
        Assert.Equal(incomingDate, doc.RootElement.GetProperty("fileIncomingDate").GetString());
        Assert.Equal(underFiling, doc.RootElement.GetProperty("underFilingNumber").GetString());
        Assert.Equal("الفرع الرئيسي - دمشق", doc.RootElement.GetProperty("branchName").GetString());

        created.Dispose();
        doc.Dispose();
    }

    [PostgresFact]
    public async Task Search_FiltersByMutadawalAndTahRafaa()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var draftResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "مرشح تحت رفع",
            contractType = "تعهد",
            amountNumeric = 10,
            court = "دمشق",
        });
        var draft = await draftResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var draftId = draft!.RootElement.GetProperty("id").GetInt32();

        var activeResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "مرشح متداول",
            contractType = "تعهد",
            amountNumeric = 20,
            court = "دمشق",
            fileNumber = "991",
            fileYear = "2026",
            fileRegistrationDate = "01/06/2026",
        });
        var active = await activeResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var activeId = active!.RootElement.GetProperty("id").GetInt32();

        var draftList = await client.GetAsync("/api/documents?status=تحت رفع&perPage=50");
        var draftBody = await draftList.Content.ReadFromJsonAsync<JsonDocument>();
        var draftIds = draftBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(draftId, draftIds);
        Assert.DoesNotContain(activeId, draftIds);

        var activeList = await client.GetAsync("/api/documents?status=متداول&perPage=50");
        var activeBody = await activeList.Content.ReadFromJsonAsync<JsonDocument>();
        var activeIds = activeBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(activeId, activeIds);
        Assert.DoesNotContain(draftId, activeIds);

        draft.Dispose();
        active.Dispose();
        draftBody.Dispose();
        activeBody.Dispose();
    }

    [PostgresFact]
    public async Task Update_AddingFileNumberAndYear_BecomesMutadawal()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var draftResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "مسودة متداول",
            contractType = "تعهد",
            amountNumeric = 200,
            court = "دمشق",
        });
        Assert.Equal(HttpStatusCode.Created, draftResponse.StatusCode);
        var draft = await draftResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var id = draft!.RootElement.GetProperty("id").GetInt32();
        Assert.True(draft.RootElement.GetProperty("isDraft").GetBoolean());
        Assert.Contains("تحت رفع", draft.RootElement.GetProperty("documentType").GetString());

        var updateResponse = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            borrowerName = "مسودة متداول",
            contractType = "تعهد",
            amountNumeric = 200,
            court = "دمشق",
            fileNumber = "777",
            fileYear = "2026",
            fileRegistrationDate = "01/05/2026",
        });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var doc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.False(doc!.RootElement.GetProperty("isDraft").GetBoolean());
        var type = doc.RootElement.GetProperty("documentType").GetString();
        Assert.StartsWith("متداول", type);
        Assert.DoesNotContain("تحت رفع", type);

        draft.Dispose();
        doc.Dispose();
    }


    [PostgresFact]
    public async Task Get_AsManager_ShowsPrintCounter()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);

        var generate = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);

        var response = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(1, doc!.RootElement.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task Get_AsLawyer_HidesPrintCounter()
    {
        // المحامي يولّد ملفه فيزيد عدّاد الطباعة فعليًا، ثم يُعقَّم في استجابة التفاصيل.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);

        var id = await _factory.CreateDocumentAsync(token, "مستند عدّاد طباعة محامي");
        var generate = await lawyerClient.PostAsync($"/api/documents/{id}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);

        var response = await lawyerClient.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(0, doc!.RootElement.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task Search_AsLawyer_HidesPrintCounter()
    {
        // نفس التعقيم على مسار القوائم (OkSanitized) لا التفاصيل فقط.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var managerClient = _factory.AuthorizedClient("manager");

        var id = await _factory.CreateDocumentAsync(token, "بحث عدّاد طباعة محامي");
        var generate = await managerClient.PostAsync($"/api/documents/{id}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);

        var url = "/api/documents?q=" + Uri.EscapeDataString("بحث عدّاد طباعة محامي") + "&perPage=50";
        var response = await lawyerClient.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal(0, item.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task GetStruckOff_AsLawyer_HidesPrintCounter()
    {
        // تعقيم القوائم يشمل «المشطوبة» أيضًا (OkSanitized على المسار نفسه)، لا البحث فقط.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var generate = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        var strike = await client.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "مشطوب", fields = new { struckOffDate = "1/2/2024" } });
        Assert.Equal(HttpStatusCode.OK, strike.StatusCode);

        var response = await client.GetAsync("/api/documents/struck-off?q=" + Uri.EscapeDataString("مقترض") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal(0, item.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task GetExecuted_AsLawyer_HidesPrintCounter()
    {
        // صفحة «المنفذة» مسار قوائم خامس يُعقَّم بالمساعد نفسه: المحامي يرى صفرًا.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        var run = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "منفذ",
            executedExecutionDate = "2026-06-01",
            executedPaidAmount = 1000,
        });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        // عدّاد حقيقي غير صفري (تحرير مستند منفذ لا يولّد قالبًا): يثبت أن التعقيم هو
        // ما يُصفّر القيمة، لا أن القيمة صفر أصلًا.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var stored = await db.Documents.SingleAsync(d => d.Id == id);
            stored.PrintCount = 1;
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/documents/executed?perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal(0, item.GetProperty("printCount").GetInt32());

        // والمدير يرى القيمة الحقيقية على المسار نفسه (لم يُكسر العرض المصرَّح).
        var managerClient = _factory.AuthorizedClient("manager");
        var managerResponse = await managerClient.GetAsync("/api/documents/executed?perPage=50");
        using var managerBody = await managerResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var managerItem = managerBody!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal(1, managerItem.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task GetDeleted_AsLawyer_HidesPrintCounter()
    {
        // تعقيم قائمة المحذوفات أيضًا: المحامي لا يرى عدّاد الطباعة في أي مسار قوائم.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token, "محذوفة عدّاد طباعة محامي");

        var generate = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        var deleted = await client.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var response = await client.GetAsync(
            "/api/documents/deleted?q=" + Uri.EscapeDataString("محذوفة عدّاد طباعة محامي") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal(0, item.GetProperty("printCount").GetInt32());
    }

    [PostgresFact]
    public async Task AddAction_AsLawyer_ReturnsActionAndPersists()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token, "مستند إجراءات");

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { text = "تم إشعار المنفذ عليه", actionDate = "1/8/2026" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var action = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("تم إشعار المنفذ عليه", action!.RootElement.GetProperty("text").GetString());

        var listResponse = await client.GetAsync($"/api/documents/{id}/actions");
        var list = await listResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(1, list!.RootElement.GetArrayLength());

        action.Dispose();
        list.Dispose();
    }

    [PostgresFact]
    public async Task AddAction_AsManager_Forbidden()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { text = "إجراء من مدير", actionDate = "1/8/2026" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task AddAction_EmptyText_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { text = "  ", actionDate = "1/8/2026" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task AddAction_AsLawyerOnOthersDocument_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var damascus = db.Branches.Single(b => b.Code == "DAM");
            await _factory.CreateUserAsync("lawyer_other_damascus", UserRole.Lawyer, damascus.Id);
        }
        var lawyer2Token = (await _factory.LoginAsync("lawyer_other_damascus", "123456"))!.Token!;
        var otherId = await _factory.CreateDocumentAsync(lawyer2Token, "مستند غيره");

        var response = await client.PostAsJsonAsync($"/api/documents/{otherId}/actions",
            new { text = "إجراء", actionDate = "1/8/2026" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task GetActions_IsEmptyInitially()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.GetAsync($"/api/documents/{id}/actions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var list = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(0, list!.RootElement.GetArrayLength());
    }

    [PostgresFact]
    public async Task Search_IncludesExecutionActions()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token, "مستند قائمة إجراءات");
        await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { text = "إجراء في القائمة", actionDate = "1/8/2026" });

        var url = "/api/documents?q=" + Uri.EscapeDataString("مستند قائمة إجراءات") + "&perPage=50";
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var item = body!.RootElement.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("id").GetInt32() == id);
        var actions = item.GetProperty("executionActions");
        Assert.Equal(1, actions.GetArrayLength());
        Assert.Equal("إجراء في القائمة", actions[0].GetProperty("text").GetString());
    }

    [PostgresFact]
    public async Task AddNote_WithoutDate_DefaultsToToday()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "note", text = "ملاحظة بلا تاريخ" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var action = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("note", action!.RootElement.GetProperty("type").GetString());
        // توقيت دمشق الجداري حصرًا (لا ApiTestClock.Today الخادمي): بين 21:00 و00:00 UTC
        // يكون تاريخ دمشق تاليًا لتاريخ الخادم فينكسر الادعاء — نفس مصدر الإنتاج.
        var damascusToday = ServerClock.TodayString(ApiTestClock.Provider, ServerClock.ResolveTimeZone("Asia/Damascus"), "yyyy-MM-dd");
        Assert.Equal(damascusToday, action.RootElement.GetProperty("actionDate").GetString());
    }

    [PostgresFact]
    public async Task AddAction_WithoutDate_ReturnsBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء بلا تاريخ" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task UpdateAction_AsLawyer_ReturnsUpdatedAction()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        var createResponse = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء قديم", actionDate = "1/1/2026" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PutAsJsonAsync($"/api/documents/{id}/actions/{actionId}",
            new { type = "note", text = "ملاحظة محدثة" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var updated = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("note", updated!.RootElement.GetProperty("type").GetString());
        Assert.Equal("ملاحظة محدثة", updated.RootElement.GetProperty("text").GetString());
    }

    [PostgresFact]
    public async Task UpdateAction_AsManager_Forbidden()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);
        var postClient = _factory.ClientWithToken(token);
        var createResponse = await postClient.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء", actionDate = "1/1/2026" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PutAsJsonAsync($"/api/documents/{id}/actions/{actionId}",
            new { type = "note", text = "تعديل مدير" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task DeleteAction_AsLawyer_RemovesAction()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        var createResponse = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء للحذف", actionDate = "1/1/2026" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.DeleteAsync($"/api/documents/{id}/actions/{actionId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var listResponse = await client.GetAsync($"/api/documents/{id}/actions");
        using var list = await listResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(0, list!.RootElement.GetArrayLength());
    }

    [PostgresFact]
    public async Task DeleteAction_AsManager_Forbidden()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);
        var postClient = _factory.ClientWithToken(token);
        var createResponse = await postClient.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء", actionDate = "1/1/2026" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.DeleteAsync($"/api/documents/{id}/actions/{actionId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task ClearReminder_AsLawyer_RemovesReminderKeepsAction()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        var createResponse = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء بموعد", actionDate = "1/8/2026", reminderDuration = "أسبوع", reminderColor = "أحمر" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.DeleteAsync($"/api/documents/{id}/actions/{actionId}/reminder");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var listResponse = await client.GetAsync($"/api/documents/{id}/actions");
        using var list = await listResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var action = Assert.Single(list!.RootElement.EnumerateArray());
        Assert.Equal("إجراء بموعد", action.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, action.GetProperty("reminderDuration").ValueKind);
        Assert.Equal(JsonValueKind.Null, action.GetProperty("reminderColor").ValueKind);
    }

    [PostgresFact]
    public async Task ClearReminder_AsManager_Forbidden()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);
        var postClient = _factory.ClientWithToken(token);
        var createResponse = await postClient.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء", actionDate = "1/1/2026", reminderDuration = "أسبوع", reminderColor = "أصفر" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.DeleteAsync($"/api/documents/{id}/actions/{actionId}/reminder");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task RescheduleReminder_AsLawyer_MovesReminderWithoutTouchingActionDate()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        var createResponse = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء بموعد", actionDate = "1/8/2026", reminderDuration = "3 أيام", reminderColor = "أحمر" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions/{actionId}/reschedule",
            new { newDueDate = "10/8/2026" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var rescheduled = await response.Content.ReadFromJsonAsync<JsonDocument>();
        // تاريخ الإجراء يبقى كما أُدخل حرفيًا (لا قيمةً ولا صيغةً) — والاستحقاق هو المتحرك.
        Assert.Equal("1/8/2026", rescheduled!.RootElement.GetProperty("actionDate").GetString());
        Assert.Equal("3 أيام", rescheduled.RootElement.GetProperty("reminderDuration").GetString());
        Assert.Equal("أحمر", rescheduled.RootElement.GetProperty("reminderColor").GetString());
    }

    [PostgresFact]
    public async Task RescheduleReminder_AsManager_Forbidden()
    {
        var client = _factory.AuthorizedClient("manager");
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);
        var postClient = _factory.ClientWithToken(token);
        var createResponse = await postClient.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء", actionDate = "1/1/2026", reminderDuration = "أسبوع", reminderColor = "أصفر" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions/{actionId}/reschedule",
            new { newDueDate = "10/8/2026" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task RescheduleReminder_InvalidDate_ReturnsFriendlyBadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);
        var createResponse = await client.PostAsJsonAsync($"/api/documents/{id}/actions",
            new { type = "action", text = "إجراء بموعد", actionDate = "1/8/2026", reminderDuration = "أسبوع", reminderColor = "أحمر" });
        using var created = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var actionId = created!.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsJsonAsync($"/api/documents/{id}/actions/{actionId}/reschedule",
            new { newDueDate = "31/2/2026" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("اليوم الجديد", body);
    }

    [PostgresFact]
    public async Task Search_ByApplicantFilter_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id1 = await _factory.CreateDocumentAsync(token, "مستند فلتر طالب", applicant: "المدعي");
        var id2 = await _factory.CreateDocumentAsync(token, "مستند آخر", applicant: "مدعي آخر");

        var response = await client.GetAsync("/api/documents?applicant=" + Uri.EscapeDataString("المدعي") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32());
        Assert.Contains(id1, ids);
        Assert.DoesNotContain(id2, ids);
    }

    [PostgresFact]
    public async Task Search_ByCourtFilter_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id1 = await _factory.CreateDocumentAsync(token, "مستند دائرة دمشق", court: "دمشق");
        var id2 = await _factory.CreateDocumentAsync(token, "مستند دائرة حلب", court: "حلب");

        var response = await client.GetAsync("/api/documents?court=" + Uri.EscapeDataString("حلب") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32());
        Assert.Contains(id2, ids);
        Assert.DoesNotContain(id1, ids);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsApplicantsAndCourts()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        await _factory.CreateDocumentAsync(token, "مستند خيارات فلترة", applicant: "المدعي", court: "دمشق");

        var response = await client.GetAsync("/api/documents/filter-options");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var applicants = body!.RootElement.GetProperty("applicants").EnumerateArray().Select(a => a.GetString());
        var courts = body.RootElement.GetProperty("courts").EnumerateArray().Select(c => c.GetString());
        Assert.Contains("المدعي", applicants);
        Assert.Contains("دمشق", courts);
    }

    [PostgresFact]
    public async Task Search_ByPublicEntityBranch_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var executedId = await CreateExecutedDocumentAsync(token);
        var plainId = await _factory.CreateDocumentAsync(token, "مستند بلا جهة عامة");

        var response = await client.GetAsync(
            "/api/documents?publicEntityBranch=" + Uri.EscapeDataString("فرع المزة") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32());
        Assert.Contains(executedId, ids);
        Assert.DoesNotContain(plainId, ids);
    }

    [PostgresFact]
    public async Task GetFilterOptions_ReturnsPublicEntityBranches()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        await CreateExecutedDocumentAsync(token);

        var response = await client.GetAsync("/api/documents/filter-options");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var branches = body!.RootElement.GetProperty("publicEntityBranches").EnumerateArray().Select(b => b.GetString());
        Assert.Contains("فرع المزة", branches);
    }

    [PostgresFact]
    public async Task Search_ByLawyerFilter_AsLawyer_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var response = await client.GetAsync("/api/documents?lawyer=" + Uri.EscapeDataString("محامي"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Search_ByLawyerFilter_AsHead_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id1 = await _factory.CreateDocumentAsync(token, "مستند محامي دمشق");

        var damId = await _factory.GetBranchIdAsync("DAM");
        await _factory.CreateUserAsync("lawyer_filter_other", UserRole.Lawyer, damId);
        var otherToken = (await _factory.LoginAsync("lawyer_filter_other", "123456"))!.Token!;
        var id2 = await _factory.CreateDocumentAsync(otherToken, "مستند محامي آخر");

        var headClient = _factory.AuthorizedClient("head1");
        var response = await headClient.GetAsync("/api/documents?lawyer=" + Uri.EscapeDataString("محامي دمشق") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32());
        Assert.Contains(id1, ids);
        Assert.DoesNotContain(id2, ids);
    }

    [PostgresFact]
    public async Task GetFilterOptions_AsManager_ReturnsLawyers()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        await _factory.CreateDocumentAsync(token, "مستند خيارات محام");

        var managerClient = _factory.AuthorizedClient("manager");
        var response = await managerClient.GetAsync("/api/documents/filter-options");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var lawyers = body!.RootElement.GetProperty("lawyers").EnumerateArray().Select(l => l.GetString());
        Assert.Contains("محامي دمشق", lawyers);
    }

    [PostgresFact]
    public async Task Search_ReturnsAdministrativeBranchName_AsManager()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token, "مستند فرع الإدارة");

        var managerClient = _factory.AuthorizedClient("manager");
        var response = await managerClient.GetAsync($"/api/documents?perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var items = body!.RootElement.GetProperty("items").EnumerateArray();
        var doc = Assert.Single(items, i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal("الفرع الرئيسي - دمشق", doc.GetProperty("administrativeBranchName").GetString());
    }

    [PostgresFact]
    public async Task Search_ByTripleName_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token, "أحمد", borrowerFather: "خالد", borrowerFamily: "الخطيب");

        var response = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("أحمد خالد الخطيب") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var items = body!.RootElement.GetProperty("items").EnumerateArray();
        Assert.Contains(items, i => i.GetProperty("id").GetInt32() == id);
    }

    [PostgresFact]
    public async Task Search_ByBorrowerHeirName_FiltersResults()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var createResponse = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            court = "دمشق",
            contractType = "تعهد",
            amountNumeric = 500,
            borrowerHeirs = new[]
            {
                new { name = "محمود", father = "خالد", family = "الحلبي", addressType = "عنوان", address = "المزة" },
            },
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createBody = await createResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var id = createBody!.RootElement.GetProperty("id").GetInt32();

        var response = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("محمود الحلبي") + "&perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var items = body!.RootElement.GetProperty("items").EnumerateArray();
        Assert.Contains(items, i => i.GetProperty("id").GetInt32() == id);
    }

    [PostgresFact]
    public async Task Create_WithRepresentativesAndHeirCapacity_RoundTrips()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            court = "دمشق",
            contractType = "تعهد",
            amountNumeric = 500,
            borrowerRepresentativeName = "الولي",
            borrowerRepresentativeFather = "أب",
            borrowerRepresentativeFamily = "نسبة",
            borrowerRepresentativeCapacity = "ولي",
            borrowerRepresentativeAddressType = "وكيل قانوني",
            borrowerRepresentativeAddress = "المحامي سامر",
            guarantors = new object[]
            {
                new
                {
                    guarantorNumber = 1,
                    name = "سمير",
                    father = "حسن",
                    family = "علي",
                    representativeName = "الوصي",
                    representativeCapacity = "وصي",
                    representativeAddressType = "موطن مختار",
                    representativeAddress = "دمشق",
                },
                new
                {
                    guarantorNumber = 2,
                    name = "كفيل ثانٍ",
                    father = "أب",
                    family = "عائلة",
                    heirs = new[]
                    {
                        new { name = "محمود", father = "خالد", family = "الحلبي", capacity = "إضافة لتركة", addressType = "موطن مختار", address = "المزة" },
                    },
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var root = body!.RootElement;

        Assert.Equal("الولي", root.GetProperty("borrowerRepresentativeName").GetString());
        Assert.Equal("ولي", root.GetProperty("borrowerRepresentativeCapacity").GetString());
        Assert.Equal("وكيل قانوني", root.GetProperty("borrowerRepresentativeAddressType").GetString());
        Assert.Equal("المحامي سامر", root.GetProperty("borrowerRepresentativeAddress").GetString());

        var guarantor = root.GetProperty("guarantors")[0];
        Assert.Equal("الوصي", guarantor.GetProperty("representativeName").GetString());
        Assert.Equal("وصي", guarantor.GetProperty("representativeCapacity").GetString());
        Assert.Equal("موطن مختار", guarantor.GetProperty("representativeAddressType").GetString());
        Assert.Equal("دمشق", guarantor.GetProperty("representativeAddress").GetString());

        var heir = root.GetProperty("guarantors")[1].GetProperty("heirs")[0];
        Assert.Equal("إضافة لتركة", heir.GetProperty("capacity").GetString());
        Assert.Equal("موطن مختار", heir.GetProperty("addressType").GetString());
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WithRepresentativeAndCombinedCapacity_RoundTrips()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            documentType = "الجهة العامة منفذ عليها",
            fileNumber = "998",
            fileYear = "2024",
            contractTypeSelector = "عادي",
            court = "دمشق",
            applicant = "المدعي",
            executionApplicants = new object[]
            {
                new
                {
                    name = "أحمد",
                    father = "خالد",
                    family = "الخطيب",
                    representationType = "أصالة وإضافة",
                    deceasedName = "المورث",
                    deceasedFather = "أب المورث",
                    deceasedFamily = "نسبة المورث",
                },
                new
                {
                    name = "طالب",
                    father = "ثانٍ",
                    family = "العائلة",
                    representationType = "أصالة",
                    legalRepresentative = "وكيل قديم",
                    representativeName = "القيم",
                    representativeCapacity = "قيم",
                    representativeLegalRepresentative = "المحامي القانوني",
                },
            },
            executedNaturalPersons = new[]
            {
                new
                {
                    name = "سامر",
                    father = "حسن",
                    family = "علي",
                    addressType = "عنوان",
                    addressOrRepresentative = "دمشق",
                    representationType = "أصالة",
                    representativeName = "ولي الشخص",
                    representativeCapacity = "ولي",
                    representativeAddressType = "عنوان",
                    representativeAddress = "حلب",
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var root = body!.RootElement;

        var applicant = root.GetProperty("executionApplicants")[0];
        Assert.Equal("أصالة وإضافة", applicant.GetProperty("representationType").GetString());
        Assert.Equal("المورث", applicant.GetProperty("deceasedName").GetString());
        Assert.Null(applicant.GetProperty("representativeName").GetString());

        var representativeApplicant = root.GetProperty("executionApplicants")[1];
        Assert.Equal("أصالة", representativeApplicant.GetProperty("representationType").GetString());
        Assert.Equal("القيم", representativeApplicant.GetProperty("representativeName").GetString());
        Assert.Equal("قيم", representativeApplicant.GetProperty("representativeCapacity").GetString());
        Assert.Equal("المحامي القانوني", representativeApplicant.GetProperty("representativeLegalRepresentative").GetString());
        Assert.Equal(JsonValueKind.Null, representativeApplicant.GetProperty("legalRepresentative").ValueKind);

        var person = root.GetProperty("executedNaturalPersons")[0];
        Assert.Equal("ولي الشخص", person.GetProperty("representativeName").GetString());
        Assert.Equal("ولي", person.GetProperty("representativeCapacity").GetString());
        Assert.Equal("عنوان", person.GetProperty("representativeAddressType").GetString());
        Assert.Equal("حلب", person.GetProperty("representativeAddress").GetString());
    }

    [PostgresFact]
    public async Task Create_AssetCaseNumberAndRightType_RoundTrips()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"77{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            fileNumber = number,
            fileYear = "2024",
            fileRegistrationDate = "1/1/2024",
            court = "دمشق",
            applicant = "المدعي",
            assets = new object[]
            {
                new
                {
                    assetKind = "عقار",
                    propertyNumber = "12",
                    propertyDistrict = "المزة",
                    landRegistry = "الصالحية",
                    shareType = "تمام العقار",
                    owners = new[] { "المدعى عليه" },
                    seizureDate = "1/8/2026",
                    caseNumber = "45/2026",
                    rightType = "حق انتفاع",
                },
                new
                {
                    assetKind = "مركبة",
                    vehicleType = "سيارة",
                    vehicleClass = "خاصة",
                    plateNumber = "12345",
                    vehicleGovernorate = "دمشق",
                    shareType = "تمام المركبة",
                    owners = new[] { "المدعى عليه" },
                    seizureDate = "1/8/2026",
                    rightType = "حق رقبة",
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var assets = body!.RootElement.GetProperty("assets");

        var estate = assets[0];
        Assert.Equal("45/2026", estate.GetProperty("caseNumber").GetString());
        Assert.Equal("حق انتفاع", estate.GetProperty("rightType").GetString());

        var vehicle = assets[1];
        Assert.Equal("حق رقبة", vehicle.GetProperty("rightType").GetString());
        Assert.Equal(JsonValueKind.Null, vehicle.GetProperty("caseNumber").ValueKind);
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_AllowsRepresentativeWithEstate()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"76{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            documentType = "الجهة العامة منفذ عليها",
            fileNumber = number,
            fileYear = "2024",
            contractTypeSelector = "عادي",
            court = "دمشق",
            applicant = "المدعي",
            executionApplicants = new[]
            {
                new
                {
                    name = "علي",
                    father = "محمد",
                    family = "معروف",
                    representationType = "أصالة وإضافة",
                    deceasedName = "محمد",
                    deceasedFather = "نديم",
                    deceasedFamily = "معروف",
                    representativeName = "الممثل",
                    representativeCapacity = "ولي",
                },
            },
            executedNaturalPersons = new[]
            {
                new
                {
                    name = "سامر",
                    father = "حسن",
                    family = "علي",
                    addressType = "عنوان",
                    representationType = "إضافة لتركة",
                    deceasedName = "المورث",
                    deceasedFather = "أب المورث",
                    deceasedFamily = "نسبة المورث",
                    representativeName = "ولي",
                    representativeCapacity = "ولي",
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var root = body!.RootElement;

        var applicant = root.GetProperty("executionApplicants")[0];
        Assert.Equal("الممثل", applicant.GetProperty("representativeName").GetString());
        Assert.Equal("محمد", applicant.GetProperty("deceasedName").GetString());

        var person = root.GetProperty("executedNaturalPersons")[0];
        Assert.Equal("ولي", person.GetProperty("representativeName").GetString());
        Assert.Equal("المورث", person.GetProperty("deceasedName").GetString());
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WithoutApplicant_Returns400()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"76{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            fileNumber = number,
            fileYear = "2024",
            contractTypeSelector = "عادي",
            executedNaturalPersons = new[]
            {
                new { name = "سامر", father = "حسن", family = "علي", addressType = "عنوان", representationType = "أصالة" },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("طالب تنفيذ", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Create_ExecutedSide_WithoutExecuted_Returns400()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"76{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            fileNumber = number,
            fileYear = "2024",
            contractTypeSelector = "عادي",
            executionApplicants = new[]
            {
                new { name = "طالب", father = "محمد", family = "معروف", representationType = "أصالة" },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("منفذ عليه", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Update_ExecutedSide_RemovingApplicant_Returns400()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"76{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            fileNumber = number,
            fileYear = "2024",
            contractTypeSelector = "عادي",
            court = "دمشق",
            executionApplicants = new[]
            {
                new { name = "طالب", father = "محمد", family = "معروف", representationType = "أصالة" },
            },
            executedNaturalPersons = new[]
            {
                new { name = "سامر", father = "حسن", family = "علي", addressType = "عنوان", representationType = "أصالة" },
            },
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdBody = await create.Content.ReadFromJsonAsync<JsonDocument>();
        var id = createdBody!.RootElement.GetProperty("id").GetInt32();
        var version = createdBody.RootElement.GetProperty("version").GetInt64();

        var update = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            generalEntitySide = "executed",
            version,
            fileNumber = number,
            fileYear = "2024",
            contractTypeSelector = "عادي",
            court = "دمشق",
            executionApplicants = Array.Empty<object>(),
            executedNaturalPersons = new[]
            {
                new { name = "سامر", father = "حسن", family = "علي", addressType = "عنوان", representationType = "أصالة" },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Contains("طالب تنفيذ", await update.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task SetStatus_AsHeadOrManager_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);

        var headClient = _factory.AuthorizedClient("head1");
        var headForbidden = await headClient.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "متداول" });
        Assert.Equal(HttpStatusCode.Forbidden, headForbidden.StatusCode);

        var managerClient = _factory.AuthorizedClient("manager");
        var managerForbidden = await managerClient.PostAsJsonAsync($"/api/documents/{id}/status",
            new { status = "متداول" });
        Assert.Equal(HttpStatusCode.Forbidden, managerForbidden.StatusCode);
    }

    [PostgresFact]
    public async Task Update_AsHeadOrManager_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);

        var headClient = _factory.AuthorizedClient("head1");
        var headForbidden = await headClient.PutAsJsonAsync($"/api/documents/{id}",
            new { borrowerName = "تعديل رئيس" });
        Assert.Equal(HttpStatusCode.Forbidden, headForbidden.StatusCode);

        var managerClient = _factory.AuthorizedClient("manager");
        var managerForbidden = await managerClient.PutAsJsonAsync($"/api/documents/{id}",
            new { borrowerName = "تعديل مدير" });
        Assert.Equal(HttpStatusCode.Forbidden, managerForbidden.StatusCode);
    }

    [PostgresFact]
    public async Task GetDeleted_AsLawyer_ReturnsOwnDeletedDocuments()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var ownId = await _factory.CreateDocumentAsync(token, "محذوفة - خاصتي");
        await lawyerClient.DeleteAsync($"/api/documents/{ownId}");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var damascus = db.Branches.Single(b => b.Code == "DAM");
            await _factory.CreateUserAsync("lawyer_other_damascus2", UserRole.Lawyer, damascus.Id);
        }
        var lawyer2Token = (await _factory.LoginAsync("lawyer_other_damascus2", "123456"))!.Token!;
        var otherId = await _factory.CreateDocumentAsync(lawyer2Token, "محذوفة - محامٍ آخر");
        await _factory.ClientWithToken(lawyer2Token).DeleteAsync($"/api/documents/{otherId}");

        var response = await lawyerClient.GetAsync("/api/documents/deleted?perPage=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(ownId, ids);
        Assert.DoesNotContain(otherId, ids);
    }

    [PostgresFact]
    public async Task BaseNumbersHistory_AfterRotation_ReturnsYearsAndDisplayFileNumber()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await _factory.CreateDocumentAsync(token);

        // قيد الملف (رقم + سنة + تاريخ قيد) في سنة سابقة حتى يخرج من «تحت رفع» ويصبح مؤهلًا
        // للتدوير في السنة الحالية (الملف المقيد في السنة الحالية لا يُدوَّر لأن رقمه هو رقم أساسه).
        var previousYear = ApiTestClock.Today.Year - 1;
        var update = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض",
            contractType = "تعهد",
            amountNumeric = 500,
            fileNumber = "520",
            fileYear = previousYear.ToString(),
            fileRegistrationDate = "1/8/" + previousYear,
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        // تدوير: إدخال رقم أساس للسنة الحالية.
        var rotate = await client.PutAsJsonAsync("/api/documents/rotate", new
        {
            entries = new[] { new { documentId = id, baseNumber = "1500" } },
        });
        Assert.Equal(HttpStatusCode.NoContent, rotate.StatusCode);

        // تاريخ أرقام الأساس.
        var historyResponse = await client.GetAsync($"/api/documents/{id}/base-numbers");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<BaseNumberYearDto>>();
        // سجلان: رقم القيد السابق (520 لسنة القيد) + رقم الأساس المدوَّر (1500 للسنة الحالية).
        Assert.Equal(2, history!.Count);
        Assert.Contains(history, h =>
            h.Year == ApiTestClock.Today.Year && h.BaseNumber == "1500");
        Assert.Contains(history, h =>
            h.Year == previousYear && h.BaseNumber == "520");

        // الرقم الفعّال في العرض التفصيلي يحل محل رقم الملف، والأصلي يبقى للتاريخ.
        var detail = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var detailJson = await detail.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1500", detailJson!.RootElement.GetProperty("displayFileNumber").GetString());
        Assert.Equal("520", detailJson.RootElement.GetProperty("fileNumber").GetString());
    }

    [PostgresFact]
    public async Task BaseNumbersHistory_AnotherLawyer_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var id = await _factory.CreateDocumentAsync(token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var damascus = db.Branches.Single(b => b.Code == "DAM");
            await _factory.CreateUserAsync("lawyer_other_bn", UserRole.Lawyer, damascus.Id);
        }
        var otherToken = (await _factory.LoginAsync("lawyer_other_bn", "123456"))!.Token!;
        var otherClient = _factory.ClientWithToken(otherToken);

        var response = await otherClient.GetAsync($"/api/documents/{id}/base-numbers");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task GetRotationList_ExcludesFilesRegisteredInCurrentYear()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var currentYear = ApiTestClock.Today.Year;

        // ملف مقيد في السنة الحالية → لا يظهر في جدول التدوير (رقمه الأصلي هو رقم أساس سنته).
        var currentRegistered = await _factory.CreateDocumentAsync(token);
        var updateCurrent = await client.PutAsJsonAsync($"/api/documents/{currentRegistered}", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض حال",
            contractType = "تعهد",
            amountNumeric = 500,
            fileNumber = "60",
            fileYear = currentYear.ToString(),
            fileRegistrationDate = "1/8/" + currentYear,
        });
        Assert.Equal(HttpStatusCode.OK, updateCurrent.StatusCode);

        // ملف مقيد في سنة سابقة → يظهر ويستحق التدوير.
        var previousRegistered = await _factory.CreateDocumentAsync(token);
        var updatePrevious = await client.PutAsJsonAsync($"/api/documents/{previousRegistered}", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض سابق",
            contractType = "تعهد",
            amountNumeric = 500,
            fileNumber = "61",
            fileYear = (currentYear - 1).ToString(),
            fileRegistrationDate = "1/8/" + (currentYear - 1),
        });
        Assert.Equal(HttpStatusCode.OK, updatePrevious.StatusCode);

        var list = await client.GetAsync("/api/documents/rotate?perPage=50");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var body = await list.Content.ReadFromJsonAsync<JsonDocument>();
        var ids = body!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("documentId").GetInt32()).ToList();
        Assert.DoesNotContain(currentRegistered, ids);
        Assert.Contains(previousRegistered, ids);
    }

    [PostgresFact]
    public async Task SaveBaseNumbers_FileRegisteredInCurrentYear_Rejected()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var currentYear = ApiTestClock.Today.Year;

        // قيد ملف في السنة الحالية ثم محاولة تدويره → تُرفض.
        var id = await _factory.CreateDocumentAsync(token);
        var update = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مقترض",
            contractType = "تعهد",
            amountNumeric = 500,
            fileNumber = "70",
            fileYear = currentYear.ToString(),
            fileRegistrationDate = "1/8/" + currentYear,
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var rotate = await client.PutAsJsonAsync("/api/documents/rotate", new
        {
            entries = new[] { new { documentId = id, baseNumber = "1500" } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, rotate.StatusCode);

        // لا يُحفظ أي رقم أساس للملف.
        var historyResponse = await client.GetAsync($"/api/documents/{id}/base-numbers");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<BaseNumberYearDto>>();
        // لا رقم أساس مدوَّر؛ يبقى رقم القيد الأصلي لسنة القيد الحالية.
        var entry = Assert.Single(history!);
        Assert.Equal(currentYear, entry.Year);
        Assert.Equal("70", entry.BaseNumber);
    }


    /// إنشاء ملف «طالبة تنفيذ» مقيد (متداول) مع عقار واحد — للاختبارات التي تحتاج انتقالات
    /// الحالة المتاحة من المتداول فقط (مثل «منفذ جبريا» الذي يتطلب عقارات مباعة بالمزاد).
    private static int CirculatingNumberSeq;

    private async Task<int> CreateCirculatingDocumentAsync(string token)
    {
        var client = _factory.ClientWithToken(token);
        // رقم فريد لكل استدعاء (RF-009): القاعدة المشتركة تمنع تكرار المفتاح.
        var number = $"520{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض",
            applicant = "المدعي",
            court = "دمشق",
            contractType = "تعهد",
            amountNumeric = 500,
            fileNumber = number,
            fileYear = "2024",
            fileRegistrationDate = "1/1/2024",
            branchName = "الفرع الرئيسي - دمشق",
            assets = new[]
            {
                new { assetKind = "عقار", property = "بيت", propertyNumber = "12345", propertyDistrict = "المزة", landRegistry = "الصالحية", shareType = "تمام العقار", owners = new[] { "المدعى عليه" } },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return body!.RootElement.GetProperty("id").GetInt32();
    }

    [PostgresFact]
    public async Task UpdateExecutedDocument_WithoutSide_RejectedAndAmountsPreserved()
    {
        // W1/B2: PUT بلا generalEntitySide كان يُطبَّع إلى applicant فيتخطى تحقق
        // «منفذ عليه» ثم يمسح المبالغ/التواريخ. الآن يُرفض قبل أي إسناد.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        using var before = await (await client.GetAsync($"/api/documents/{id}")).Content
            .ReadFromJsonAsync<JsonDocument>();
        var fileNumber = before!.RootElement.GetProperty("fileNumber").GetString();
        var fileYear = before.RootElement.GetProperty("fileYear").GetString();

        var response = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            documentType = "الجهة العامة منفذ عليها",
            fileNumber,
            fileYear,
            contractTypeSelector = "عادي",
            borrowerName = "حقن طرف لا يخص الصفة",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("generalEntitySide", await response.Content.ReadAsStringAsync());

        using var after = await (await client.GetAsync($"/api/documents/{id}")).Content
            .ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("executed", after!.RootElement.GetProperty("generalEntitySide").GetString());
        Assert.Equal(1000m, after.RootElement.GetProperty("executedRequiredAmount").GetDecimal());
        Assert.Equal(JsonValueKind.Null, after.RootElement.GetProperty("borrowerName").ValueKind);
    }

    [PostgresFact]
    public async Task UpdateExecutedDocument_WithDifferentSide_Rejected()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        var response = await client.PutAsJsonAsync($"/api/documents/{id}", new
        {
            generalEntitySide = "applicant",
            documentType = "الجهة العامة منفذ عليها",
            borrowerName = "بدل صفة",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("لا يمكن تغيير صفة الملف", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Deposit_CreatedAsExecuted_SetsWasDepositExecutedFlag()
    {
        // W1/B1: الضبط من النموذج (لا من مسار تغيير الحالة) يجب أن يثبّت العلامة
        // الدائمة كي لا يسقط المبلغ من إحصاءات المدير بعد الإرجاع إلى متداول.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var number = $"777{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";

        var created = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "deposit",
            documentType = "عرض وايداع",
            fileNumber = number,
            fileYear = "2024",
            fileRegistrationDate = (string?)null,
            fileReceiptDate = "2024-01-05",
            executedStatus = "منفذ",
            executedPaidAmount = 1250,
            contractTypeSelector = "عادي",
            court = "دمشق",
            applicant = "معروض",
            executionApplicants = new[]
            {
                new { name = "هاني", father = "سامر", family = "النجار", representationType = "أصالة" },
            },
            executedPublicEntities = new[]
            {
                new { entityName = "المصرف التجاري", entityBranch = "فرع دمشق" },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var body = await created.Content.ReadFromJsonAsync<JsonDocument>();
        var id = body!.RootElement.GetProperty("id").GetInt32();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var doc = await db.Documents.AsNoTracking().SingleAsync(d => d.Id == id);
            Assert.True(doc.WasDepositExecuted);

            // أثر الهجرة (W1): صف منفذ بعلامة false يُصلَح، وإعادة التشغيل لا تغيّر شيئًا.
            await db.Documents.Where(d => d.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.WasDepositExecuted, false));
            await db.Database.ExecuteSqlRawAsync(W1_DepositExecutedBackfill.BackfillSql);
            Assert.True((await db.Documents.AsNoTracking().SingleAsync(d => d.Id == id)).WasDepositExecuted);
            await db.Database.ExecuteSqlRawAsync(W1_DepositExecutedBackfill.BackfillSql);
            Assert.True((await db.Documents.AsNoTracking().SingleAsync(d => d.Id == id)).WasDepositExecuted);
        }

        var revert = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "",
            sayerNumber = "90",
            sayerDate = "1/8/2026",
            sayerRegNumber = "91",
            sayerRegDate = "2/8/2026",
        });
        Assert.Equal(HttpStatusCode.OK, revert.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
            var doc = await db.Documents.AsNoTracking().SingleAsync(d => d.Id == id);
            Assert.Equal(ExecutedStatusCatalog.None, doc.ExecutedStatus);
            // العلامة تبقى صحيحة بعد الإرجاع (مال الإيداع محسوب تاريخيًا).
            Assert.True(doc.WasDepositExecuted);
        }

        // الإحصاء الفعلي (لا الراية وحدها): المبلغ يبقى في «منفذ» بعد الإرجاع.
        var manager = _factory.AuthorizedClient("manager");
        using var stats = await (await manager.GetAsync("/api/stats/manager?period=yearly&year=2024"))
            .Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(stats!.RootElement.GetProperty("depositExecutedCount").GetInt32() >= 1);
        Assert.True(stats.RootElement.GetProperty("depositExecutedAmount").GetDecimal() >= 1250m);
    }

    [PostgresFact]
    public async Task ExecutedStatus_FractionalPaidAmount_RejectedNotRounded()
    {
        // W1/B3: أكثر من منزلتين عشريتين في مسار الحالة يُرفض (كان يُقرَّب صامتًا).
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateDepositDocumentAsync(token);

        var fractional = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "منفذ",
            executedPaidAmount = 10.555m,
        });
        Assert.Equal(HttpStatusCode.BadRequest, fractional.StatusCode);

        var valid = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "منفذ",
            executedPaidAmount = 10.55m,
        });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
    }

    private async Task<int> FirstEstateIdAsync(string token, int documentId)
    {
        var client = _factory.ClientWithToken(token);
        using var doc = await (await client.GetAsync($"/api/documents/{documentId}")).Content.ReadFromJsonAsync<JsonDocument>();
        return doc!.RootElement.GetProperty("assets")[0].GetProperty("id").GetInt32();
    }

    private async Task<int> CreateExecutedDocumentAsync(string token)
    {
        var client = _factory.ClientWithToken(token);
        var number = $"999{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "executed",
            documentType = "الجهة العامة منفذ عليها",
            fileNumber = number,
            fileYear = "2024",
            fileRegistrationDate = (string?)null,
            fileReceiptDate = "2024-01-05",
            executedRequiredAmount = 1000,
            contractTypeSelector = "عادي",
            court = "دمشق",
            applicant = "المدعي",
            executionApplicants = new[]
            {
                new { name = "أحمد", father = "خالد", family = "الخطيب", representationType = "أصالة" },
            },
            executedPublicEntities = new[]
            {
                new { entityName = "المصرف العقاري", entityBranch = "فرع المزة" },
            },
            executedNaturalPersons = new[]
            {
                new { name = "سامر", father = "حسن", family = "علي", addressType = "عنوان", addressOrRepresentative = "دمشق", representationType = "أصالة" },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return body!.RootElement.GetProperty("id").GetInt32();
    }

    private async Task<int> CreateDepositDocumentAsync(string token)
    {
        var client = _factory.ClientWithToken(token);
        var number = $"888{System.Threading.Interlocked.Increment(ref CirculatingNumberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "deposit",
            documentType = "عرض وايداع",
            fileNumber = number,
            fileYear = "2024",
            fileRegistrationDate = (string?)null,
            fileReceiptDate = "2024-01-05",
            executedRequiredAmount = 1500,
            contractTypeSelector = "عادي",
            court = "دمشق",
            applicant = "معروض",
            executionApplicants = new[]
            {
                new { name = "هاني", father = "سامر", family = "النجار", representationType = "أصالة" },
            },
            executedPublicEntities = new[]
            {
                new { entityName = "المصرف التجاري", entityBranch = "فرع دمشق" },
            },
            executedNaturalPersons = new[]
            {
                new { name = "رامي", father = "سالم", family = "عبد", addressType = "عنوان", addressOrRepresentative = "دمشق", representationType = "أصالة" },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return body!.RootElement.GetProperty("id").GetInt32();
    }

    [PostgresFact]
    public async Task ExecutedSide_FromExecuted_IsTerminal()
    {
        // صفة «الجهة العامة منفذ عليها»: حالة «منفذ» نهائية؛ لا إرجاع إلى متداول ولا شطب.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);
        await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "منفذ" });

        var toTrading = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "" });
        Assert.Equal(HttpStatusCode.BadRequest, toTrading.StatusCode);
        var toStruckOff = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "مشطوب" });
        Assert.Equal(HttpStatusCode.BadRequest, toStruckOff.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("منفذ", doc!.RootElement.GetProperty("executedStatus").GetString());
    }

    [PostgresFact]
    public async Task Deposit_FromExecutedToStruckOff_Forbidden()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateDepositDocumentAsync(token);
        await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "منفذ" });

        var toStruckOff = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "مشطوب" });
        Assert.Equal(HttpStatusCode.BadRequest, toStruckOff.StatusCode);
    }

    [PostgresFact]
    public async Task Deposit_FromExecutedToCirculating_RequiresSayerAndKeepsAmount()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateDepositDocumentAsync(token);
        await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "منفذ",
            executedPaidAmount = 1250,
            executedDepositDate = "10/6/2024",
        });

        // دون كتاب السير بالملف يُرفض.
        var without = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "" });
        Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);

        // بالكتاب يُقبل: يعود إلى متداول مع بقاء المبلغ المودع وتاريخه، وتُضبط العلامة الدائمة.
        var with = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "",
            sayerNumber = "44",
            sayerDate = "1/8/2026",
            sayerRegNumber = "55",
            sayerRegDate = "2/8/2026",
        });
        Assert.Equal(HttpStatusCode.OK, with.StatusCode);

        using var doc = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("", doc!.RootElement.GetProperty("executedStatus").GetString());
        Assert.Equal(1250m, doc.RootElement.GetProperty("executedPaidAmount").GetDecimal());
        Assert.Equal("44", doc.RootElement.GetProperty("sayerNumber").GetString());
        Assert.Equal("1/8/2026", doc.RootElement.GetProperty("sayerDate").GetString());
        Assert.Equal("55", doc.RootElement.GetProperty("sayerRegNumber").GetString());
        Assert.Equal("2/8/2026", doc.RootElement.GetProperty("sayerRegDate").GetString());
    }

    [PostgresFact]
    public async Task ExecutedSide_Create_ThenStrikeOff_ThenRestore_AndSearch()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        // إنشاء ملف وضع «الجهة العامة منفذ عليها» يحمل الصفة والكيانات الفرعية.
        var id = await CreateExecutedDocumentAsync(token);
        var created = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var createdBody = await created.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("الجهة العامة منفذ عليها", createdBody!.RootElement.GetProperty("generalEntitySideLabel").GetString());
        Assert.Equal("المصرف العقاري", createdBody.RootElement.GetProperty("executedPublicEntities")[0].GetProperty("entityName").GetString());
        Assert.Equal(1000m, createdBody.RootElement.GetProperty("executedRequiredAmount").GetDecimal());

        // ظاهر في البحث العام قبل الشطب.
        var before = await client.GetAsync("/api/documents?q=المصرف العقاري");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        using var beforeBody = await before.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, beforeBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        // شطب الملف → يختفي من القائمة الافتراضية، ويبقى ظاهرًا في البحث النصي
        // (بحث شامل لكل الملفات غير المحذوفة) ويظهر في صفحة المشطوبة.
        var strike = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "مشطوب" });
        Assert.Equal(HttpStatusCode.OK, strike.StatusCode);

        var after = await client.GetAsync("/api/documents?q=المصرف العقاري");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        using var afterBody = await after.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, afterBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var struckOff = await client.GetAsync("/api/documents/struck-off?q=المصرف العقاري");
        Assert.Equal(HttpStatusCode.OK, struckOff.StatusCode);
        using var struckOffBody = await struckOff.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, struckOffBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        // إعادة الشطب: يعود إلى البحث العام، ويبقى تاريخ الشطب محفوظًا، ويُطبق التجديد
        // برقم ملف جديد إلزامي لسنة الإعادة.
        var restore = await client.PostAsJsonAsync($"/api/documents/{id}/restore-struck-off", new
        {
            renewalFileNumber = "2026/555",
            renewalFileType = "قضية تنفيذ",
            renewalFileReceiptNumber = "33",
            renewalFileReceiptDate = "1/3/2026",
            renewalDate = "10/3/2026",
        });
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        var restored = await client.GetAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        using var restoredBody = await restored.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("", restoredBody!.RootElement.GetProperty("executedStatus").GetString());
        Assert.NotNull(restoredBody.RootElement.GetProperty("struckOffDate").GetString());
        Assert.Equal("2026/555", restoredBody.RootElement.GetProperty("renewalFileNumber").GetString());
        Assert.Equal("قضية تنفيذ", restoredBody.RootElement.GetProperty("renewalFileType").GetString());
        Assert.Equal("2026/555", restoredBody.RootElement.GetProperty("displayFileNumber").GetString());
    }

    [PostgresFact]
    public async Task RestoreStruckOff_WithoutRenewalFileNumber_BadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "مشطوب" });
        var restore = await client.PostAsJsonAsync($"/api/documents/{id}/restore-struck-off", new { });

        Assert.Equal(HttpStatusCode.BadRequest, restore.StatusCode);
    }

    [PostgresFact]
    public async Task ExecutedPage_ListExecutedLike_FullyExecuted_WithExecutionDate()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        // تنفيذ الملف بوضع «منفذ» مع تاريخ التنفيذ → يظهر في صفحة «الملفات المنفذة».
        var run = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new
        {
            status = "منفذ",
            executedExecutionDate = "2026-06-01",
            executedDescription = "دفع كامل",
            executedPaidAmount = 1000,
        });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        var page = await client.GetAsync("/api/documents/executed");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        using var pageBody = await page.Content.ReadFromJsonAsync<JsonDocument>();
        var items = pageBody!.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, i => i.GetProperty("id").GetInt32() == id);
        var mine = items.Single(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal("منفذ", mine.GetProperty("executedStatus").GetString());
        Assert.NotNull(mine.GetProperty("executedExecutionDate").GetString());
    }

    [PostgresFact]
    public async Task ExecutedPage_ExcludesTradingAndStruckOff()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        // قبل التنفيذ (متداول) لا يظهر في صفحة «الملفات المنفذة».
        var before = await client.GetAsync("/api/documents/executed");
        using var beforeBody = await before.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, beforeBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        // بعد الشطب لا يظهر أيضًا (لا منفذ ولا مشطوب).
        await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "مشطوب" });
        var after = await client.GetAsync("/api/documents/executed");
        using var afterBody = await after.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, afterBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task MainList_HidesExecutedFamily_UnlessTextSearch()
    {
        // عائلة «منفذ عليها/عرض وايداع» بحالة «منفذ» تُخفى من القائمة العامة، وتظهر فقط عند البحث النصي.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        var run = await client.PostAsJsonAsync($"/api/documents/{id}/executed-status", new { status = "منفذ" });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        var plain = await client.GetAsync("/api/documents?perPage=50");
        using var plainBody = await plain.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, plainBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("المصرف العقاري") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task MainList_HidesApplicantSideExecuted_UnlessTextSearch()
    {
        // «طالبة تنفيذ» منفذة (بالتسوية) تُخفى من القائمة العامة، وتظهر فقط عند البحث النصي.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateCirculatingDocumentAsync(token);

        var run = await client.PostAsJsonAsync($"/api/documents/{id}/status", new
        {
            status = "منفذ بالتسوية",
            fields = new { baraetNumber = "1/1", baraetDate = "1/3/2026" },
        });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        var plain = await client.GetAsync("/api/documents?perPage=50");
        using var plainBody = await plain.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(id, plainBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));

        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("مقترض") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task Annexes_MultipleRoundTripAndAreSearchable()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض الملاحق المتعددة",
            applicant = "المصرف",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            contractNumber = "C-999",
            annexes = new[]
            {
                new { annexType = "تعديل", annexNumber = "A-901", annexDate = "1/1/2026" },
                new { annexType = "تمديد", annexNumber = "A-902", annexDate = "2/2/2026" },
            },
            amountNumeric = 500,
            branchName = "الفرع الرئيسي - دمشق",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdBody = await create.Content.ReadFromJsonAsync<JsonDocument>();
        var id = createdBody!.RootElement.GetProperty("id").GetInt32();

        using var fetched = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        var annexes = fetched!.RootElement.GetProperty("annexes").EnumerateArray().ToList();
        Assert.Equal(2, annexes.Count);
        Assert.Equal("A-901", annexes[0].GetProperty("annexNumber").GetString());
        Assert.Equal("A-902", annexes[1].GetProperty("annexNumber").GetString());

        // البحث النصي برقم الملحق الثاني يجد الملف.
        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("A-902") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task Annexes_MoreThanFive_BadRequest()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض تجاوز الملاحق",
            applicant = "المصرف",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            contractNumber = "C-1000",
            annexes = Enumerable.Range(1, 6)
                .Select(i => new { annexType = "تعديل", annexNumber = $"A-{i}", annexDate = "1/1/2026" })
                .ToArray(),
            amountNumeric = 500,
            branchName = "الفرع الرئيسي - دمشق",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("الحد الأقصى", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Annex_ForBankingDocument_RoundTripsAndIsSearchable()
    {
        // ملحق العقد (للعقد المصرفي): يُحفظ ويُعاد عرضه، ويمكن البحث برقمه (مُضمّن في SearchText).
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);

        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            generalEntitySide = "applicant",
            borrowerName = "مقترض الملحق",
            applicant = "المصرف",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            contractNumber = "C-777",
            annexType = "تعديل",
            annexNumber = "A-888",
            annexDate = "15/3/2026",
            amountNumeric = 500,
            branchName = "الفرع الرئيسي - دمشق",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdBody = await create.Content.ReadFromJsonAsync<JsonDocument>();
        var id = createdBody!.RootElement.GetProperty("id").GetInt32();

        using var fetched = await (await client.GetAsync($"/api/documents/{id}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("تعديل", fetched!.RootElement.GetProperty("annexType").GetString());
        Assert.Equal("A-888", fetched.RootElement.GetProperty("annexNumber").GetString());
        Assert.Equal("15/3/2026", fetched.RootElement.GetProperty("annexDate").GetString());

        // البحث النصي برقم الملحق يجد الملف (AnnexNumber ضمن SearchText).
        var searched = await client.GetAsync("/api/documents?q=" + Uri.EscapeDataString("A-888") + "&perPage=50");
        using var searchedBody = await searched.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(id, searchedBody!.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32()));
    }

    [PostgresFact]
    public async Task Generate_ForExecutedSideDocument_Rejected()
    {
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        var response = await client.PostAsync($"/api/documents/{id}/generate?template=basic_docs", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task StruckOff_Page_AsManager_Allowed()
    {
        // الملفات المشطوبة بنفس صلاحيات المحذوفات: المدير يراها (`BQ-001`, كان `403`).
        var managerClient = _factory.AuthorizedClient("manager");
        var response = await managerClient.GetAsync("/api/documents/struck-off");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Occurrences_ManualEndpoints_Removed_Return404()
    {
        // إلغاء محرر الوقوعات اليدوي: نقاط (POST/PUT/DELETE /occurrences) لم تعد موجودة — عقد
        // الإدارة اليدوية أُلغي نهائيًا، فلا تُستجيب إلا بـ 404 (لا 403 ولا 400) لأي دور كان.
        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var client = _factory.ClientWithToken(token);
        var id = await CreateExecutedDocumentAsync(token);

        var add = await client.PostAsJsonAsync($"/api/documents/{id}/occurrences", new
        {
            occurrenceType = "struck-off",
            eventDate = "1/8/2026",
        });
        Assert.Equal(HttpStatusCode.NotFound, add.StatusCode);

        var update = await client.PutAsJsonAsync($"/api/documents/{id}/occurrences/1", new
        {
            occurrenceType = "struck-off",
            eventDate = "1/8/2026",
        });
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);

        var delete = await client.DeleteAsync($"/api/documents/{id}/occurrences/1");
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [PostgresFact]
    public async Task GeneralList_ExecutedStatusFilter_RejectedWithGuidance()
    {
        // W5-F2: «منفذ» ليس فلترًا في القائمة العامة (لها صفحتها المستقلة)؛ كان يرجع
        // صفرًا مضلِّلًا. نرفضه برسالة توجّه للصفحة الصحيحة في المسارين.
        var client = _factory.AuthorizedClient("lawyer1");
        var executed = Uri.EscapeDataString("منفذ");
        foreach (var path in new[]
                 {
                     $"/api/documents?status={executed}",
                     $"/api/documents/list?status={executed}",
                 })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Contains("الملفات المنفذة", body.RootElement.GetProperty("message").GetString());
        }
    }

    private sealed class BaseNumberYearDto
    {
        public int Year { get; set; }
        public string BaseNumber { get; set; } = string.Empty;
    }
}
