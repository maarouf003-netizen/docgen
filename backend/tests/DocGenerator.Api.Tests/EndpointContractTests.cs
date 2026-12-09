using System.Reflection;
using DocGenerator.Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocGenerator.Api.Tests;

/// <summary>
/// عقود سطح API الحاسمة التي لا تحتاج قاعدة بيانات: طريقة HTTP لنقطة التوليد (`M-11`)
/// وغياب نقطة لوحة العملات المختلطة (`M-13`). تحرس الانحدار حتى لو تخطّت اختبارات
/// اللقطة/التكامل (PostgresFact) في بيئة محلية بلا قاعدة.
/// </summary>
[Trait("Category", "Unit")]
public class EndpointContractTests
{
    [Fact]
    public void Generate_IsPostOnly_WithExpensivePolicyAndRoute()
    {
        var method = typeof(DocumentsController)
            .GetMethod(nameof(DocumentsController.Generate));

        Assert.NotNull(method);
        var post = method!.GetCustomAttribute<HttpPostAttribute>();
        Assert.NotNull(post);
        Assert.Equal("{id:int}/generate", post!.Template);
        Assert.Null(method.GetCustomAttribute<HttpGetAttribute>());

        var rateLimit = method.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(rateLimit);
        Assert.Equal("expensive", rateLimit!.PolicyName);
    }

    [Theory]
    [InlineData("dashboard")]
    public void StatisticsController_ExposesNoRemovedDashboardEndpoint(string route)
    {
        // M-13: نقطة `/dashboard` أُزيلت؛ أي طريقة ترجعها بـHttpGet تعني عودة العيب.
        var endpoints = typeof(StatisticsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method
                .GetCustomAttributes<HttpGetAttribute>()
                .Any(attribute => string.Equals(attribute.Template, route, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        Assert.Empty(endpoints);
        Assert.DoesNotContain(
            typeof(StatisticsController).GetMethods(BindingFlags.Public | BindingFlags.Instance),
            method => string.Equals(method.Name, "Dashboard", StringComparison.Ordinal));
    }
}
