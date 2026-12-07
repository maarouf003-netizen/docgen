using System.Security.Claims;
using DocGenerator.Api.Authorization;
using DocGenerator.Api.Controllers;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.UseCases.Delegations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DocGenerator.Api.Tests;

/// <summary>
/// إثبات أن <c>DelegationsController.ListForDocument</c> يفحص الوصول عبر الإسقاط
/// الرخيص (<see cref="IDocumentAccessReader.GetAccessInfoAsync"/>) بدل القراءة الكاملة
/// للمستند، وأن قاعدة الوصول الضيّقة (بلا استثناء الإحالة 22′ وبلا المتابع) محفوظة.
/// </summary>
public sealed class DelegationsControllerAccessReadTests
{
    [Fact]
    public async Task ListForDocument_UnknownDocument_ReturnsNotFound_WithoutQueryingDelegations()
    {
        var reader = new StubAccessReader(null);
        var handler = new StubDelegationsHandler();
        var controller = Build(reader, handler);
        SetUser(controller, Principal("lawyer"));

        var result = await controller.ListForDocument(1, CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result);
        Assert.Equal(404, problem.StatusCode);
        Assert.Equal(1, reader.GetAccessInfoCalls);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_OtherLawyersFile_ReturnsForbidden_WithoutQueryingDelegations()
    {
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 99, BranchId: 3, null, null));
        var handler = new StubDelegationsHandler();
        var controller = Build(reader, handler);
        SetUser(controller, Principal("lawyer", userId: "7"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_HeadWithForwardedAppealFileInSectionedCircuit_IsForbidden()
    {
        // قاعدة الإنابات أضيق من قاعدة الاستئنافات: رئيس القسم لا يرى تشعبات ملف في دائرة
        // ذات شعبة حتى لو كان محالًا إليه (الاستثناء القرائي 22′ يخص الاستئنافات لا الإنابات).
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 99, BranchId: 3, ExecutionCircuitId: 5, SectionId: 2));
        var handler = new StubDelegationsHandler();
        var controller = Build(reader, handler);
        SetUser(controller, Principal("head", branchId: "3"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ListForDocument_OwnerLawyer_ReturnsOk_AndQueriesDelegations()
    {
        var reader = new StubAccessReader(new DocumentAccessInfo(10, CreatedById: 7, BranchId: 3, null, null));
        var handler = new StubDelegationsHandler { Result = new List<DelegationDto>() };
        var controller = Build(reader, handler);
        SetUser(controller, Principal("lawyer", userId: "7"));

        var result = await controller.ListForDocument(10, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(1, handler.Calls);
    }

    private static DelegationsController Build(StubAccessReader reader, StubDelegationsHandler handler)
        => new(
            reader,
            new UserCapabilities(),
            handler,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);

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
        public int GetAccessInfoCalls { get; private set; }

        public Task<DocumentAccessInfo?> GetAccessInfoAsync(int documentId, CancellationToken ct = default)
        {
            GetAccessInfoCalls++;
            return Task.FromResult(info);
        }

        public Task<bool> HasForwardedAppealAsync(int documentId, CancellationToken ct = default)
            => Task.FromResult(false);

        public Task<bool> IsAssignedFollowerAsync(int documentId, int userId, CancellationToken ct = default)
            => Task.FromResult(false);
    }

    private sealed class StubDelegationsHandler : IQueryHandler<GetDocumentDelegationsQuery, List<DelegationDto>>
    {
        public int Calls { get; private set; }
        public List<DelegationDto> Result { get; init; } = new();

        public Task<List<DelegationDto>> HandleAsync(GetDocumentDelegationsQuery query, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }
}
