using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocGenerator.Api.Tests.TestHelpers;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Api.Tests;

[Collection(PostgresApiTestCollection.Name)]
public class ManagerStatsIntegrationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public ManagerStatsIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task ManagerStats_Endpoints_ForbiddenForLawyer()
    {
        var client = _factory.AuthorizedClient("lawyer1");

        var stats = await client.GetAsync("/api/stats/manager?period=monthly");
        Assert.Equal(HttpStatusCode.Forbidden, stats.StatusCode);

        var lawyers = await client.GetAsync("/api/stats/manager/lawyers?period=monthly&branchId=1");
        Assert.Equal(HttpStatusCode.Forbidden, lawyers.StatusCode);
    }

    [PostgresFact]
    public async Task ManagerStats_Head_SeesOwnBranchStatsAndLawyers()
    {
        var head = _factory.AuthorizedClient("head1");

        var statsResponse = await head.GetAsync("/api/stats/manager?period=monthly");
        statsResponse.EnsureSuccessStatusCode();
        var stats = await statsResponse.Content.ReadFromJsonAsync<ManagerStatsDto>();
        Assert.NotNull(stats);

        // دون تمرير branchId: يُحتسب رئيس القسم على فرعه تلقائيًا.
        var lawyersResponse = await head.GetAsync("/api/stats/manager/lawyers?period=monthly");
        lawyersResponse.EnsureSuccessStatusCode();
        var lawyers = await lawyersResponse.Content.ReadFromJsonAsync<List<ManagerLawyerStatDto>>();
        Assert.NotNull(lawyers);
    }

    [PostgresFact]
    public async Task ManagerStats_SpecificMonth_ReturnsSelectedPeriod()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager?period=monthly&year=2026&month=5");
        response.EnsureSuccessStatusCode();
        var stats = await response.Content.ReadFromJsonAsync<ManagerStatsDto>();

        Assert.NotNull(stats);
        Assert.Equal(2026, stats.PeriodYear);
        Assert.Equal(5, stats.PeriodMonth);
        Assert.Null(stats.PeriodQuarter);
    }

    [PostgresFact]
    public async Task ManagerStats_SpecificQuarter_ReturnsSelectedQuarter()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager?period=quarterly&year=2026&quarter=2");
        response.EnsureSuccessStatusCode();
        var stats = await response.Content.ReadFromJsonAsync<ManagerStatsDto>();

        Assert.NotNull(stats);
        Assert.Equal(2026, stats.PeriodYear);
        Assert.Equal(2, stats.PeriodQuarter);
        Assert.Null(stats.PeriodMonth);
    }

    [PostgresFact]
    public async Task ManagerStats_InvalidPeriodParams_ReturnBadRequest()
    {
        var manager = _factory.AuthorizedClient("manager");

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/stats/manager?period=monthly&year=1800")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/stats/manager?period=monthly&month=13")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/stats/manager?period=quarterly&quarter=5")).StatusCode);
    }

    [PostgresFact]
    public async Task PersonalStats_Lawyer_SeesOwnStatsForSelectedPeriod()
    {
        var lawyer = _factory.AuthorizedClient("lawyer1");
        var response = await lawyer.GetAsync("/api/stats/me?period=monthly&year=2026&month=5");
        response.EnsureSuccessStatusCode();
        var stats = await response.Content.ReadFromJsonAsync<ManagerStatsDto>();

        Assert.NotNull(stats);
        Assert.Equal(2026, stats.PeriodYear);
        Assert.Equal(5, stats.PeriodMonth);
    }

    [PostgresFact]
    public async Task AvailablePeriods_ReturnsMonthsWithRegisteredFiles()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/periods");
        response.EnsureSuccessStatusCode();
        var periods = await response.Content.ReadFromJsonAsync<List<MonthlyStatDto>>();

        Assert.NotNull(periods);
        Assert.All(periods, p => Assert.True(p.Count >= 1));
        Assert.Equal(periods.OrderBy(p => p.Year).ThenBy(p => p.Month), periods);
    }

    // ملاحظة طبقية: «رئيس بلا فرع» غير قابل للتجسيد عبر EF (قيد القاعدة) —
    // تغطية الحارس في `StatisticsBranchGuardTests` بهوية مطالبات مصنوعة.

    // رئيس بفرع: نجاح فقط — إثبات النطاق (عدم التسريب) في
    // `StatisticsTests.AvailablePeriods_ScopesByBranch` على مستوى الخدمة.
    [PostgresFact]
    public async Task AvailablePeriods_HeadWithBranch_Succeeds()
    {
        var head = _factory.AuthorizedClient("head1");
        var response = await head.GetAsync("/api/stats/periods");
        response.EnsureSuccessStatusCode();
        var periods = await response.Content.ReadFromJsonAsync<List<MonthlyStatDto>>();

        Assert.NotNull(periods);
    }

    [PostgresFact]
    public async Task ManagerStats_CountsRegisteredDocumentsInCurrentMonth()
    {
        var today = ApiTestClock.Today;
        var regDate = $"{today.Day}/{today.Month}/{today.Year}";

        var token = (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;
        var lawyerClient = _factory.ClientWithToken(token);
        var create = await lawyerClient.PostAsJsonAsync("/api/documents", new
        {
            documentType = "بيان دعوى",
            borrowerName = "مدير إحصاء",
            contractType = "تعهد",
            amountNumeric = 100,
            fileRegistrationDate = regDate,
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager?period=monthly");
        response.EnsureSuccessStatusCode();
        var stats = await response.Content.ReadFromJsonAsync<ManagerStatsDto>();

        Assert.NotNull(stats);
        Assert.True(stats.TotalFiles >= 1);
    }

    [PostgresFact]
    public async Task ManagerStats_WireContract_ExposesFallbackSourceKeys()
    {
        // يثبت اسمي مفتاحي وسم المصدر سلكيًا (camelCase) — فالواجهة تقرأهما حرفيًا، وأي
        // انحراف تسمية يُخفي الحاشية بصمت عبر `?? 0` بدل أن يفشل بصوت.
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager?period=monthly&year=2026&month=5");
        response.EnsureSuccessStatusCode();
        using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.NotNull(doc);
        Assert.True(doc.RootElement.TryGetProperty("periodDateFallbackCount", out _));
        Assert.True(doc.RootElement.TryGetProperty("periodDateFromReceiptCount", out _));
    }

    [PostgresFact]
    public async Task ManagerStats_InvalidPeriod_ReturnsBadRequest()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager?period=weekly");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_RequiresBranchId()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/manager/lawyers?period=monthly");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_InvalidMetric_ReturnsBadRequest()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync(
            "/api/stats/manager/lawyers?period=monthly&branchId=1&metric=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Trend_InvalidMetric_ReturnsBadRequest()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/trend?metric=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Trend_ReturnsTwelveMonthlyPoints()
    {
        var manager = _factory.AuthorizedClient("manager");
        var response = await manager.GetAsync("/api/stats/trend?metric=registered&year=2026");
        response.EnsureSuccessStatusCode();
        var points = await response.Content.ReadFromJsonAsync<List<MonthPointDto>>();
        Assert.NotNull(points);
        Assert.Equal(12, points.Count);
        Assert.Equal(Enumerable.Range(1, 12), points.Select(p => p.Month));
    }

    [PostgresFact]
    public async Task ManagerLawyerStats_ReturnsBranchLawyers()
    {
        var manager = _factory.AuthorizedClient("manager");
        var summary = await manager.GetAsync("/api/branches/summary");
        summary.EnsureSuccessStatusCode();
        var branches = await summary.Content.ReadFromJsonAsync<List<BranchSummaryDto>>();
        Assert.NotNull(branches);
        var damascus = Assert.Single(branches.Where(b => b.BranchName.Contains("دمشق")));

        var response = await manager.GetAsync($"/api/stats/manager/lawyers?period=monthly&branchId={damascus.BranchId}");
        response.EnsureSuccessStatusCode();
        var lawyers = await response.Content.ReadFromJsonAsync<List<ManagerLawyerStatDto>>();

        Assert.NotNull(lawyers);
        Assert.Contains(lawyers, l => l.LawyerName == "محامي دمشق");
    }
}
