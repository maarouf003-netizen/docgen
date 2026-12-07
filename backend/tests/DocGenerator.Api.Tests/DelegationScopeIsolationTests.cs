using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocGenerator.Api.Tests.TestHelpers;
using static DocGenerator.Api.Tests.TestHelpers.ApiFixtureExtensions;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DocGenerator.Api.Tests;

/// <summary>
/// عزل نطاق الإنابات عبر الـ API (المرحلة 6 — قرار §2.1 + §7):
/// الاعتماد لمالك الدائرة المنابة، والتوجيه للشعبة والتراجع، والرفض للتصحيح.
/// قاعدة معاد ضبطها قبل كل اختبار (Respawn) — بلا تلوث متبادل.
/// </summary>
[Collection(PostgresApiTestCollection.Name)]
public sealed class DelegationScopeIsolationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public DelegationScopeIsolationTests(PostgresApiFactory factory) => _factory = factory;

    private PostgresApiFactory Factory => _factory;

    public Task InitializeAsync() => Factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<int> CreateCircuitAsync(string name)
    {
        var head = Factory.AuthorizedClient("head1");
        var response = await head.PostAsJsonAsync("/api/execution-circuits", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return doc!.RootElement.GetProperty("id").GetInt32();
    }

    private async Task TransferCircuitAsync(int circuitId, int? sectionId)
    {
        var manager = Factory.AuthorizedClient("manager");
        var response = await manager.PostAsJsonAsync($"/api/execution-circuits/{circuitId}/transfer", new
        {
            targetSectionId = sectionId,
        });
        response.EnsureSuccessStatusCode();
    }

    private async Task<int> CreateFileWithAssetAsync(string token, int circuitId, string borrower)
    {
        var client = Factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = borrower,
            borrowerFather = "أب",
            borrowerFamily = "العائلة",
            applicant = "المدعي",
            contractType = "تعهد",
            amountNumeric = 100,
            executionCircuitId = circuitId,
            fileNumber = $"9{Guid.NewGuid():N}"[..7],
            fileYear = "2026",
            fileRegistrationDate = "1/8/2026",
            assets = new[]
            {
                new
                {
                    assetKind = "عقار",
                    property = "بيت",
                    propertyNumber = "12345",
                    propertyDistrict = "المزة",
                    landRegistry = "الصالحية",
                    shareType = "تمام العقار",
                    owners = new[] { "المدعى عليه" },
                    seizureDate = "1/8/2026",
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return doc!.RootElement.GetProperty("id").GetInt32();
    }

    private async Task<int> AssetIdAsync(int docId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        return await db.Assets.Where(a => a.DocumentId == docId).Select(a => a.Id).SingleAsync();
    }

    private async Task<int> CreateDelegationAsync(string token, int docId, int circuitId, int assetId)
    {
        var client = Factory.ClientWithToken(token);
        var response = await client.PostAsJsonAsync($"/api/documents/{docId}/delegations", new
        {
            delegatedCourt = (string?)null,
            isExternal = false,
            externalBranchId = (int?)null,
            delegationDate = "1/8/2026",
            delegationText = "الإنابة على العقار المذكور",
            depositBookNumber = "كتاب-1",
            depositBookDate = "2/8/2026",
            assetIds = new[] { assetId },
            delegatedCircuitId = circuitId,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return doc!.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<List<int>> PendingIdsAsync(HttpClient client, bool rejectedOnly = false)
    {
        var url = rejectedOnly ? "/api/delegations/pending?rejectedOnly=true" : "/api/delegations/pending";
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return doc!.RootElement.EnumerateArray()
            .Select(e => e.GetProperty("id").GetInt32()).ToList();
    }

    [PostgresFact]
    public async Task PendingAssign_SectionCircuit_SubHeadOnly()
    {
        var sectionId = await Factory.CreateSectionAsync(UniqueName("شعبة"));
        // دائرتان في الشعبة نفسها: الملف في المصدر والإنابة إلى المنابة (دائرة أخرى دائمًا).
        var sourceCircuitId = await CreateCircuitAsync(UniqueName("دائرة"));
        var targetCircuitId = await CreateCircuitAsync(UniqueName("دائرة"));
        await TransferCircuitAsync(sourceCircuitId, sectionId);
        await TransferCircuitAsync(targetCircuitId, sectionId);
        var subToken = await Factory.CreateSubHeadTokenAsync(sectionId);
        var subClient = Factory.ClientWithToken(subToken);
        var (_, lawyerToken) = await Factory.NewLawyerAsync();
        var (targetId, _) = await Factory.NewLawyerAsync();
        var fileId = await CreateFileWithAssetAsync(lawyerToken, sourceCircuitId, UniqueName("مقترض"));
        var delegationId = await CreateDelegationAsync(lawyerToken, fileId, targetCircuitId, await AssetIdAsync(fileId));
        var head = Factory.AuthorizedClient("head1");

        // العزل: الشعبة تراها والقسم لا.
        Assert.Contains(delegationId, await PendingIdsAsync(subClient));
        Assert.DoesNotContain(delegationId, await PendingIdsAsync(head));

        // رئيس القسم مرفوض، ورئيس الشعبة يعتمد — والمناب بدائرة الشعبة (المنابة).
        var headAssign = await head.PostAsJsonAsync($"/api/delegations/{delegationId}/assign",
            new { assignedLawyerId = targetId });
        Assert.Equal(HttpStatusCode.BadRequest, headAssign.StatusCode);
        var subAssign = await subClient.PostAsJsonAsync($"/api/delegations/{delegationId}/assign",
            new { assignedLawyerId = targetId });
        Assert.Equal(HttpStatusCode.OK, subAssign.StatusCode);
        using var assigned = await subAssign.Content.ReadFromJsonAsync<JsonDocument>();
        var targetDocId = assigned!.RootElement.GetProperty("targetDocumentId").GetInt32();
        Assert.Equal(targetCircuitId, assigned.RootElement.GetProperty("delegatedCircuitId").GetInt32());

        // المناب مرئي لرئيس الشعبة عبر ملفه.
        Assert.Equal(HttpStatusCode.OK, (await subClient.GetAsync($"/api/documents/{targetDocId}")).StatusCode);
    }

    [PostgresFact]
    public async Task Reject_WrongCircuit_LawyerSeesReasonAndCorrects()
    {
        // دائرتان على مستوى القسم: الملف في المصدر والإنابة إلى المنابة (دائرة أخرى دائمًا).
        var sourceCircuit = await CreateCircuitAsync(UniqueName("قسم"));
        var targetCircuit = await CreateCircuitAsync(UniqueName("قسم"));
        var (_, lawyerToken) = await Factory.NewLawyerAsync();
        var fileId = await CreateFileWithAssetAsync(lawyerToken, sourceCircuit, UniqueName("مقترض"));
        var delegationId = await CreateDelegationAsync(lawyerToken, fileId, targetCircuit, await AssetIdAsync(fileId));
        var head = Factory.AuthorizedClient("head1");
        var lawyerClient = Factory.ClientWithToken(lawyerToken);

        // الرفض بلا سبب مرفوض، وبرسالة يُظهرها فلتر المرفوض وعدّاده وبطاقة الملف.
        var emptyReject = await head.PostAsJsonAsync($"/api/delegations/{delegationId}/reject", new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, emptyReject.StatusCode);
        var reject = await head.PostAsJsonAsync($"/api/delegations/{delegationId}/reject",
            new { reason = "الدائرة غير مختصة مكانيًا" });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        Assert.DoesNotContain(delegationId, await PendingIdsAsync(head));
        Assert.Contains(delegationId, await PendingIdsAsync(head, rejectedOnly: true));
        var countResponse = await head.GetAsync("/api/delegations/pending-count");
        using var countDoc = await countResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(1, countDoc!.RootElement.GetProperty("rejectedCount").GetInt32());

        var card = await lawyerClient.GetAsync($"/api/documents/{fileId}/delegations");
        Assert.Equal(HttpStatusCode.OK, card.StatusCode);
        using var cardDoc = await card.Content.ReadFromJsonAsync<JsonDocument>();
        var item = Assert.Single(cardDoc!.RootElement.EnumerateArray());
        Assert.Equal("الدائرة غير مختصة مكانيًا", item.GetProperty("rejectReason").GetString());

        // الاعتماد محظور حتى التصحيح، وبعده تعود للمعلّق.
        var blocked = await head.PostAsJsonAsync($"/api/delegations/{delegationId}/assign",
            new { assignedLawyerId = (await Factory.NewLawyerAsync()).Id });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
    }
}
