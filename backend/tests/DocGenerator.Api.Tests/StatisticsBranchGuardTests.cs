using System.Net;
using System.Security.Claims;
using DocGenerator.Api.Controllers;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.UseCases.Statistics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DocGenerator.Api.Tests;

/// <summary>
/// حراس النقاط الإحصائية (`RequireOwnBranch`): الدور المقيَّد بلا فرع (رئيس/محامٍ)
/// يُرفض صراحة بدل تمرير `null` (كل الفروع) إلى المستودع. تُختبر هنا بهوية
/// مطالبات مصنوعة ومعالجات استعلام مزيفة، لأن قيد القاعدة يجعل تجسيد الصف الشاذ عبر
/// EF مستحيلًا — وهذا مقصود: المتحكم يحرس قرار الرفض، والقاعدة تحرس التخزين.
/// </summary>
public sealed class StatisticsBranchGuardTests
{
    private sealed class StubQueryHandler<TQuery, TResult> : IQueryHandler<TQuery, TResult>
        where TQuery : IQuery<TResult>
    {
        private readonly TResult _result;

        public StubQueryHandler(TResult result) => _result = result;

        public Task<TResult> HandleAsync(TQuery query, CancellationToken ct = default)
            => Task.FromResult(_result);
    }

    private sealed class ThrowingQueryHandler<TQuery, TResult> : IQueryHandler<TQuery, TResult>
        where TQuery : IQuery<TResult>
    {
        public Task<TResult> HandleAsync(TQuery query, CancellationToken ct = default)
            => throw new NotImplementedException();
    }

    private sealed class CapturingTrendHandler : IQueryHandler<GetTrendQuery, List<MonthPointDto>>
    {
        public GetTrendQuery? Query { get; private set; }

        public Task<List<MonthPointDto>> HandleAsync(GetTrendQuery query, CancellationToken ct = default)
        {
            Query = query;
            return Task.FromResult(new List<MonthPointDto>());
        }
    }

    private static StatisticsController ControllerFor(
        string role, int? branchId,
        IQueryHandler<GetTrendQuery, List<MonthPointDto>>? trend = null,
        int? sectionId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "7"),
            new(ClaimTypes.Name, "tester"),
            new(ClaimTypes.Role, role),
        };
        if (branchId.HasValue)
            claims.Add(new Claim("branch_id", branchId.Value.ToString()));
        if (sectionId.HasValue)
            claims.Add(new Claim("section_id", sectionId.Value.ToString()));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var controller = new StatisticsController(
            new StubQueryHandler<GetMonthlyStatsQuery, List<MonthlyStatDto>>(new List<MonthlyStatDto>()),
            new ThrowingQueryHandler<GetBranchesSummaryQuery, List<BranchSummaryDto>>(),
            new ThrowingQueryHandler<GetUserActivityQuery, List<UserActivityDto>>(),
            new ThrowingQueryHandler<GetRemindersQuery, List<ReminderDto>>(),
            new ThrowingQueryHandler<GetManagerStatsQuery, ManagerStatsDto>(),
            new ThrowingQueryHandler<GetManagerLawyerStatsQuery, List<ManagerLawyerStatDto>>(),
            new ThrowingQueryHandler<GetPersonalStatsQuery, ManagerStatsDto>(),
            new StubQueryHandler<GetAvailablePeriodsQuery, List<MonthlyStatDto>>(new List<MonthlyStatDto>()),
            trend ?? new StubQueryHandler<GetTrendQuery, List<MonthPointDto>>(new List<MonthPointDto>()),
            new DocGenerator.Api.Authorization.UserCapabilities());
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal },
        };
        return controller;
    }

    private static void AssertForbiddenWithBranchMessage<T>(ActionResult<T> result)
    {
        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal((int)HttpStatusCode.Forbidden, forbidden.StatusCode);
        // يُقرأ النص بعد فكّ التسلسل: المسرِّع الافتراضي يهرّب العربية (`\uXXXX`).
        using var json = System.Text.Json.JsonDocument.Parse(
            System.Text.Json.JsonSerializer.Serialize(forbidden.Value));
        Assert.Equal("branch_required", json.RootElement.GetProperty("code").GetString());
        Assert.Contains("غير مرتبط بفرع", json.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("head")]
    [InlineData("lawyer")]
    public async Task MonthlyStats_BranchlessBranchRole_Forbidden(string role)
    {
        var result = await ControllerFor(role, branchId: null).Monthly(CancellationToken.None);

        AssertForbiddenWithBranchMessage(result);
    }

    [Theory]
    [InlineData("head")]
    [InlineData("lawyer")]
    public async Task AvailablePeriods_BranchlessBranchRole_Forbidden(string role)
    {
        var result = await ControllerFor(role, branchId: null).AvailablePeriods(null, CancellationToken.None);

        AssertForbiddenWithBranchMessage(result);
    }

    [Theory]
    [InlineData("head")]
    [InlineData("subhead")]
    public async Task Trend_RestrictedRole_ForcesOwnBranchAndScope(string role)
    {
        var trend = new CapturingTrendHandler();
        var result = await ControllerFor(role, branchId: 5, trend: trend, sectionId: 7)
            .Trend("circulating", 2026, branchId: 99, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.NotNull(trend.Query);
        Assert.Equal(5, trend.Query!.BranchId);
        Assert.False(trend.Query.FullAccess);
        Assert.Equal(role == "subhead" ? 7 : null, trend.Query.OwnerSectionId);
        Assert.Equal(StatsTrendMetric.Circulating, trend.Query.Metric);
    }

    [Fact]
    public async Task Trend_InvalidMetric_ReturnsBadRequest()
    {
        var result = await ControllerFor("manager", branchId: 5)
            .Trend("bogus", 2026, branchId: null, CancellationToken.None);

        var bad = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal((int)HttpStatusCode.BadRequest, bad.StatusCode);
    }

}
