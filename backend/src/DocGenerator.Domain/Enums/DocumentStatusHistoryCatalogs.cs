namespace DocGenerator.Domain.Enums;

/// <summary>
/// كتالوجات سجل حالات الملف (<c>DocumentStatusHistory</c>): من كتب السجل، وما مدى
/// دقة تاريخه الفعّال. تُخزَّن القيم بالإنكليزية (كما في مصادر الوقائع) لتجنّب اعتماد
/// الاستعلامات على نصوص عربية.
/// </summary>
public static class DocumentStatusHistorySourceCatalog
{
    /// <summary>انتقال سجّله مستخدم من واجهة تغيير الحالة/التحرير.</summary>
    public const string Manual = "manual";

    /// <summary>انتقال سجّله النظام آليًا داخل إجراء (إنابة/توريث/تصحيح).</summary>
    public const string System = "system";

    /// <summary>صف ولّدته أداة التعبئة الرجعية (ليست هجرة EF).</summary>
    public const string Backfill = "backfill";

    public static readonly IReadOnlySet<string> ValidSources = new HashSet<string>
    {
        Manual, System, Backfill,
    };
}

/// <summary>دقة التاريخ الفعّال للسجل: تاريخ قانوني مؤكد أم احتياطي تقديري.</summary>
public static class DocumentStatusHistoryConfidenceCatalog
{
    /// <summary>تاريخ قانوني (أو تاريخ إنشاء/دخول مؤكد).</summary>
    public const string Exact = "exact";

    /// <summary>احتياطي: تاريخ التسجيل/الإنشاء المحلي لغياب تاريخ قانوني أو تعذّر تحليله.</summary>
    public const string Approximate = "approximate";

    public static readonly IReadOnlySet<string> ValidConfidences = new HashSet<string>
    {
        Exact, Approximate,
    };
}
