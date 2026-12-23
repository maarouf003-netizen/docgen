namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لقيم «نوع السند» (`ContractTypeSelector`) وقاعدة اختيار مجموعة المبالغ.
/// المصرفي يقرأ `Amount*`، والعادي والاحتياطي يقرآن `InclusionAmount*` — لا تُجمع المجموعتان.
/// أي قيمة غير «عادي» وغير «احتياطي» (بما فيها الفارغ/المجهول) تُعامل مصرفيًا، توافقًا مع السلوك القائم.
/// </summary>
public static class ContractTypeCatalog
{
    public const string Banking = "مصرفي";
    public const string Ordinary = "عادي";

    /// <summary>نوع سند «احتياطي» (قرار حجز احتياطي) — لصفة «الجهة العامة طالبة التنفيذ» فقط.</summary>
    public const string Precautionary = "احتياطي";

    /// <summary>قيم فلتر «نوع السند» الصالحة في البحث/القائمة/التصدير/الخيارات.</summary>
    public static readonly IReadOnlySet<string> ValidSelectors = new HashSet<string>
    {
        Banking, Ordinary, Precautionary,
    };

    /// <summary>
    /// محارف التشذيب: كل فراغ Unicode (`char.IsWhiteSpace`، ويشمل `U+0085` الذي لا يشمله
    /// `\s` في JavaScript) **زائد** `U+FEFF` (BOM/ZWNBSP) الذي يزيله `trim()` في JavaScript.
    /// بهذا تتطابق دلالة الخلفية حرفيًا مع `frontend/src/utils/contractType.ts` في الاتجاهين.
    /// </summary>
    private static bool IsTrimmable(char c) => char.IsWhiteSpace(c) || c == '\uFEFF';

    /// <summary>يشذّب أطراف القيمة من محارف التشذيب المتكافئة في C#/JS، ويحافظ على `null`.</summary>
    private static string? TrimSelector(string? value)
    {
        if (value is null) return null;
        var start = 0;
        var end = value.Length;
        while (start < end && IsTrimmable(value[start])) start++;
        while (end > start && IsTrimmable(value[end - 1])) end--;
        return value[start..end];
    }

    /// <summary>
    /// هل السند عادي؟ القيمة «عادي» (بعد التشذيب) فقط هي العادي — المصدر الوحيد لتصنيف
    /// «عادي/مصرفي/احتياطي» في الخلفية (والواجهة عبر `utils/contractType.ts`). التشذيب يطابق مجموعة
    /// JavaScript فلا يتباعد مع مسار SQL (`btrim`) بعد تطبيع الكتابة.
    /// </summary>
    public static bool IsOrdinary(string? selector) =>
        string.Equals(TrimSelector(selector), Ordinary, StringComparison.Ordinal);

    /// <summary>هل السند «احتياطي»؟ القيمة «احتياطي» (بعد التشذيب) فقط.</summary>
    public static bool IsPrecautionary(string? selector) =>
        string.Equals(TrimSelector(selector), Precautionary, StringComparison.Ordinal);

    /// <summary>
    /// هل يتبع السند قواعد وحقول «العادي» (بما فيها الاحتياطي)؟ — لاستخدامها في المواضع التي
    /// تعني «حقول العادي ومبالغه وتسمياته» مع بقاء الاحتياطي نوعًا مستقلاً.
    /// </summary>
    public static bool IsOrdinaryLike(string? selector) => IsOrdinary(selector) || IsPrecautionary(selector);

    /// <summary>
    /// هل السند مصرفي؟ القيمتان «عادي» و«احتياطي» (بعد التشذيب) فقط هما غير المصرفي؛ ما عداهما مصرفي
    /// (بما فيها `null` والفارغ والقيم الخارجة عن الكتالوج) — توافق مع السلوك القائم.
    /// </summary>
    public static bool IsBanking(string? selector) =>
        !IsOrdinary(selector) && !IsPrecautionary(selector);

    /// <summary>
    /// هل القيمة نص «مصرفي» صريحًا (بعد التشذيب)؟ يختلف عن `IsBanking` في أن الفارغ/`null`
    /// والقيم الخارجة عن الكتالوج ليست «مصرفيًا صريحًا» — يلزم للقواعد التي ترفض «مصرفي»
    /// دون أن ترفض القيم المجهولة (مثل اشتراط «منفذ عليه» بعقد عادي فقط).
    /// </summary>
    public static bool IsExplicitBanking(string? selector) =>
        string.Equals(TrimSelector(selector), Banking, StringComparison.Ordinal);

    /// <summary>
    /// تطبيع قيمة نوع السند عند الكتابة: تشذيب الفراغ (مع الحفاظ على `null` كما هو، لا دمجه
    /// مع السلسلة الفارغة). يُوحّد دلالة SQL/C#/الواجهة للمستقبل. لا يرفض قيمًا خارج الكتالوج
    /// (تُعامل مصرفية كما ينص الكتالوج).
    /// </summary>
    public static string? Normalize(string? selector) => TrimSelector(selector);

    /// <summary>
    /// قيمة عمود «نوع السند» في تصدير Excel: «احتياطي»/«عادي»/«مصرفي» — المجهول/الفارغ → «مصرفي»
    /// (توافق `normalizeContractType` في الواجهة)، ولا تُطبع «قرار حجز احتياطي» في الورقة.
    /// </summary>
    public static string ToExportLabel(string? selector)
    {
        var normalized = TrimSelector(selector);
        if (string.Equals(normalized, Precautionary, StringComparison.Ordinal)) return Precautionary;
        if (string.Equals(normalized, Ordinary, StringComparison.Ordinal)) return Ordinary;
        return Banking;
    }

    /// <summary>تسمية عرض المستخدم لنوع السند — «احتياطي» يُعرض «قرار حجز احتياطي».</summary>
    public static string ToDisplayLabel(string? selector)
    {
        var normalized = TrimSelector(selector);
        if (string.Equals(normalized, Precautionary, StringComparison.Ordinal)) return "قرار حجز احتياطي";
        if (string.Equals(normalized, Ordinary, StringComparison.Ordinal)) return Ordinary;
        return Banking;
    }
}
