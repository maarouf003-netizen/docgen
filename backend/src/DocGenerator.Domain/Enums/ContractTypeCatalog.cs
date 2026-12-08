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
    /// «عادي/مصرفي» في الخلفية (والواجهة عبر `utils/contractType.ts`). يشذّب كل فراغ Unicode
    /// (مثل `string.Trim()`) فلا يتباعد مع مسار SQL (`btrim`).
    /// </summary>
    public static bool IsOrdinary(string? selector) =>
        string.Equals(selector?.Trim(), Ordinary, StringComparison.Ordinal);

    /// <summary>
    /// هل السند مصرفي؟ القيمة «عادي» (بعد التشذيب) فقط هي العادي؛ ما عداها مصرفي
    /// (بما فيها `null` والفارغ والقيم الخارجة عن الكتالوج).
    /// </summary>
    public static bool IsBanking(string? selector) => !IsOrdinary(selector);

    /// <summary>
    /// هل القيمة نص «مصرفي» صريحًا (بعد التشذيب)؟ يختلف عن `IsBanking` في أن الفارغ/`null`
    /// والقيم الخارجة عن الكتالوج ليست «مصرفيًا صريحًا» — يلزم للقواعد التي ترفض «مصرفي»
    /// دون أن ترفض القيم المجهولة (مثل اشتراط «منفذ عليه» بعقد عادي فقط).
    /// </summary>
    public static bool IsExplicitBanking(string? selector) =>
        string.Equals(selector?.Trim(), Banking, StringComparison.Ordinal);

    /// <summary>
    /// تطبيع قيمة نوع السند عند الكتابة: تشذيب الفراغ (مع الحفاظ على `null` كما هو، لا دمجه
    /// مع السلسلة الفارغة). يُوحّد دلالة SQL/C#/الواجهة للمستقبل. لا يرفض قيمًا خارج الكتالوج
    /// (تُعامل مصرفية كما ينص الكتالوج).
    /// </summary>
    public static string? Normalize(string? selector) => selector is null ? null : selector.Trim();
}
