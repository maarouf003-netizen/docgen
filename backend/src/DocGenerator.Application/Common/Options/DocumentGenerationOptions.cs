namespace DocGenerator.Application.Common.Options;

/// <summary>
/// مفتاح تعطيل/تفعيل توليد مستندات Word. مُفعَّل افتراضيًا في `appsettings.json`
/// (قرار المالك 2026-12-25 لاختبار التوليد من الواجهة على بيئة Render التجريبية)،
/// ويمكن تعطيله صراحةً بالإعداد (`DocumentGeneration__Enabled=false`).
/// </summary>
public class DocumentGenerationOptions
{
    public const string SectionName = "DocumentGeneration";

    public bool Enabled { get; set; }

    public string DisabledMessage { get; set; } =
        "الميزة معطلة حاليًا لحين توحيد النماذج المولدة";
}
