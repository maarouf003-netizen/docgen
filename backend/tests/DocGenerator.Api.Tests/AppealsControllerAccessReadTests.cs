using System.Security.Claims;
using DocGenerator.Api.Authorization;
using DocGenerator.Api.Controllers;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Appeals;
using DocGenerator.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DocGenerator.Api.Tests;

/// <summary>
/// إثبات أن <c>AppealsController.ListForDocument</c> يفحص الوصول عبر الإسقاط
/// الرخيص (<see cref="IDocumentAccessReader.GetAccessInfoAsync"/>) بدل القراءة الكاملة،
/// وأن استثناء الإحالة القرائي (22′) ووصول المتابع محفوظان كما هما.
/// </summary>
public sealed class AppealsControllerAccessReadTests
{
    [Fact]
    public async Task ListForDocument_UnknownDocument_ReturnsNotFound_WithoutQueryingAppeals()
    {
        var reader = new StubAccessReader(null);
        var service = new StubAppealService();
        var handler = new StubAppealListHandler();
        var controller = Build(service, reader, handler);
        SetUser(controller, Principal("lawyer"));

        var result = await controller.ListForDocument(1, CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result);
        Assert.Equal(404, problem.StatusCode);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_OtherLawyersFile_ReturnsForbidden_WithoutQueryingAppeals()
    {
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 99, BranchId: 3, null, null));
        var service = new StubAppealService();
        var handler = new StubAppealListHandler();
        var controller = Build(service, reader, handler);
        SetUser(controller, Principal("lawyer", userId: "7"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_AssignedFollower_ReturnsOk_AndQueriesAppeals()
    {
        // المتابع المُسند يملك وصولًا قرائيًا موسّعًا (RF-003) حتى لو لم يكن مالك الملف.
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 99, BranchId: 3, null, null));
        var service = new StubAppealService(follower: true);
        var handler = new StubAppealListHandler();
        var controller = Build(service, reader, handler);
        SetUser(controller, Principal("lawyer", userId: "7"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_HeadWithForwardedAppeal_ReturnsOk_AndQueriesAppeals()
    {
        // استثناء الإحالة القرائي (22′): رئيس القسم يرى استئنافات ملف في دائرة ذات شعبة
        // إذا كان محالًا إليه (بخلاف قاعدة الإنابات الأضيق).
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 99, BranchId: 3, ExecutionCircuitId: 5, SectionId: 2));
        var service = new StubAppealService(forwarded: true);
        var handler = new StubAppealListHandler();
        var controller = Build(service, reader, handler);
        SetUser(controller, Principal("head", branchId: "3"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(1, handler.Calls);
    }

    private static AppealsController Build(
        StubAppealService service, StubAccessReader reader, StubAppealListHandler handler)
        => new(
            service,
            reader,
            new UserCapabilities(),
            handler,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!);

    private static ClaimsPrincipal Principal(string role, string userId = "7", string? branchId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Name, "tester"),
            new(ClaimTypes.Role, role),
        };
        if (branchId is not null)
            claims.Add(new Claim("branch_id", branchId));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static void SetUser(ControllerBase controller, ClaimsPrincipal principal)
        => controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal },
        };

    private sealed class StubAccessReader(DocumentAccessInfo? info) : IDocumentAccessReader
    {
        public Task<DocumentAccessInfo?> GetAccessInfoAsync(int documentId, CancellationToken ct = default)
            => Task.FromResult(info);

        public Task<bool> HasForwardedAppealAsync(int documentId, CancellationToken ct = default)
            => Task.FromResult(false);

        public Task<bool> IsAssignedFollowerAsync(int documentId, int userId, CancellationToken ct = default)
            => Task.FromResult(false);
    }

    private sealed class StubAppealService(bool forwarded = false, bool follower = false) : IDocumentAppealService
    {
        public Task<DocumentAppeal?> GetEntityAsync(int appealId, CancellationToken ct = default)
            => Task.FromResult<DocumentAppeal?>(null);

        public Task<bool> IsAssignedFollowerAsync(int documentId, int userId, CancellationToken ct = default)
            => Task.FromResult(follower);

        public Task<bool> HasForwardedAppealAsync(int documentId, CancellationToken ct = default)
            => Task.FromResult(forwarded);
    }

    private sealed class StubAppealListHandler : IQueryHandler<ListAppealsForDocumentQuery, List<AppealDto>>
    {
        public int Calls { get; private set; }
        public List<AppealDto> Result { get; init; } = new();

        public Task<List<AppealDto>> HandleAsync(ListAppealsForDocumentQuery query, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }
}
