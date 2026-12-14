namespace DocGenerator.Domain.Enums;

/// <summary>
/// سلّة إحصاء الملف الوحيدة (خطة إحصاءات نهاية الفترة — `DocumentStatsBucketClassifier`).
/// كل ملف يقع في سلّة واحدة عند لحظة معيّنة، والمعدّلات تُبنى عليها:
/// <list type="bullet">
/// <item><see cref="Draft"/> = تحت الرفع (مسودة بلا حالة).</item>
/// <item><see cref="Circulating"/> = متداول (يشمل المناب الجاري والمنفذ جزئيًا).</item>
/// <item><see cref="Deferred"/> = تريث.</item>
/// <item><see cref="Executed"/> = منفذ (تسوية/جبري كامل/منفذ عليها/إيداع/إنابة/مسترد).</item>
/// <item><see cref="ReferredToStart"/> = محال الى البداية.</item>
/// <item><see cref="StruckOff"/> = مشطوب.</item>
/// <item><see cref="Unknown"/> = حالة غير معروفة — لا تدخل الإجمالي ولا تُسقط صامتة إلى «متداول».</item>
/// </list>
/// </summary>
public enum DocumentStatsBucket
{
    Draft,
    Circulating,
    Deferred,
    Executed,
    ReferredToStart,
    StruckOff,
    Unknown,
}

/// <summary>مفاتيح التخزين والعرض لسلّات الإحصاء — مصدر واحد لاسم السلّة في القاعدة والتقارير.</summary>
public static class DocumentStatsBucketCatalog
{
    /// <summary>قيمة تخزين السلّة (اسم Enum) — تُستخدم في <c>FromBucket/ToBucket</c>.</summary>
    public static string Key(DocumentStatsBucket bucket) => bucket.ToString();

    /// <summary>هل تعدّ السلّة ضمن «إحصائية نهاية الفترة» (إجمالي/متداول/تحت رفع/تريث)؟</summary>
    public static bool CountsInEndOfPeriod(DocumentStatsBucket bucket) => bucket
        is DocumentStatsBucket.Circulating
        or DocumentStatsBucket.Draft
        or DocumentStatsBucket.Deferred;
}
