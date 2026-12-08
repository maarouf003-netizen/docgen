namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لقيم «نوع السند» (`ContractTypeSelector`) وقاعدة اختيار مجموعة المبالغ.
/// المصرفي يقرأ `Amount*`، والعادي يقرأ `InclusionAmount*` — لا تُجمع المجموعتان.
/// أي قيمة غير «عادي» (بما فيها الفارغ/المجهول) تُعامل مصرفيًا، توافقًا مع السلوك القائم.
/// </summary>
public static class ContractTypeCatalog
{
    public const string Banking = "مصرفي";
    public const string Ordinary = "عادي";

    /// <summary>
    /// هل السند عادي؟ القيمة «عادي» (بعد التشذيب) فقط هي العادي — المصدر الوحيد لتصنيف
    /// «عادي/مصرفي» في الخلفية (الواجهة تُوحَّد في `F3-B`). يشذّب كل فراغ Unicode
    /// (مثل `string.Trim()`) فلا يتباعد مع مسار SQL (`btrim`).
    /// </summary>
    public static bool IsOrdinary(string? selector) =>
        string.Equals(selector?.Trim(), Ordinary, StringComparison.Ordinal);

    /// <summary>
    /// هل السند مصرفي؟ القيمة «عادي» (بعد التشذيب) فقط هي العادي؛ ما عداها مصرفي.
    /// </summary>
    public static bool IsBanking(string? selector) => !IsOrdinary(selector);

    /// <summary>
    /// تطبيع قيمة نوع السند عند الكتابة: تشذيب الفراغ (مع الحفاظ على `null` كما هو، لا دمجه
    /// مع السلسلة الفارغة). يُوحّد دلالة SQL/C#/الواجهة للمستقبل. لا يرفض قيمًا خارج الكتالوج
    /// (تُعامل مصرفية كما ينص الكتالوج).
    /// </summary>
    public static string? Normalize(string? selector) => selector is null ? null : selector.Trim();
}
