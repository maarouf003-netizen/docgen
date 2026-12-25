using System.Text.Json;
using DocGenerator.Api.Controllers;
using DocGenerator.Application.Common.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace DocGenerator.Api.Tests;

/// <summary>
/// مفتاح تعطيل توليد Word: عند `Enabled=false` يرفض المتحكم الطلب قبل لمس أي خدمة
/// (503 + رسالة مفهومة)، فلا يمكن تجاوز التعطيل من الواجهة أو الـAPI.
/// </summary>
[Trait("Category", "Unit")]
public class DocumentGenerationDisabledTests
{
    private static DocumentsController ControllerWithGeneration(bool enabled) =>
        new(
            null!, null!,
            Options.Create(new DocumentGenerationOptions
            {
                Enabled = enabled,
                DisabledMessage = "الميزة معطلة حاليًا لحين توحيد النماذج المولدة",
            }),
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!);

    [Fact]
    public async Task Generate_WhenDisabled_Returns503WithConfiguredMessage()
    {
        var controller = ControllerWithGeneration(enabled: false);

        var result = await controller.Generate(1, "004");

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(503, objectResult.StatusCode);

        var json = JsonSerializer.Serialize(objectResult.Value);
        using var body = JsonDocument.Parse(json);
        Assert.Equal(
            "الميزة معطلة حاليًا لحين توحيد النماذج المولدة",
            body.RootElement.GetProperty("message").GetString());
    }

    /// <summary>
    /// قرار المالك (2026-12-25): التوليد مفعَّل افتراضيًا في `appsettings.json` لاختبار
    /// القوالب من الواجهة؛ حارس ضد إعادة التعطيل غير المقصود (والتعطيل الصريح يبقى
    /// ممكنًا عبر `DocumentGeneration__Enabled=false`).
    /// </summary>
    [Fact]
    public void AppSettings_EnableDocumentGenerationByDefault()
    {
        var path = FindApiAppSettings();
        using var document = JsonDocument.Parse(
            File.ReadAllText(path),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        Assert.True(
            document.RootElement.TryGetProperty(DocumentGenerationOptions.SectionName, out var section),
            "قسم DocumentGeneration مفقود من appsettings.json.");
        Assert.True(section.TryGetProperty(nameof(DocumentGenerationOptions.Enabled), out var enabled));
        Assert.True(enabled.GetBoolean(), "DocumentGeneration:Enabled يجب أن يكون true افتراضيًا.");
    }

    private static string FindApiAppSettings()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "src", "DocGenerator.Api", "appsettings.json");
            if (File.Exists(candidate))
                return candidate;
        }

        throw new InvalidOperationException(
            "appsettings.json غير موجود فوق مجلد مخرجات الاختبار — تعذّر التحقق من مفتاح التوليد.");
    }
}
