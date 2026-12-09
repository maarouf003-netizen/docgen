namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لصفات الملف الثابتة (GeneralEntitySide).
/// تُثبَّت الصفة عند إنشاء الملف ولا تتغير أثناء التعديل:
/// Applicant = ملف «الجهة العامة طالبة التنفيذ»، Executed = وضع «الجهة العامة منفذ عليها»،
/// Deposit = وضع «عرض وايداع»، Intervener = «الجهة العامة متدخلة»،
/// Restoration = «الجهة العامة طالبة ترميم» (نسخة طبق الأصل من Applicant في الحقول
/// والحالات والمنطق كله).
/// تُخزَّن القيم بالإنكليزية في قاعدة البيانات لتجنب اعتماد البحث والتصفية على النصوص العربية.
/// </summary>
public static class GeneralEntitySideCatalog
{
    public const string Applicant = "applicant";
    public const string Executed = "executed";
    public const string Deposit = "deposit";
    public const string Intervener = "intervener";
    public const string Restoration = "restoration";

    /// <summary>
    /// ترتيب ثابت لبناء قيد `CHECK` — لا تعتمد على ترتيب `HashSet` غير الحتمي بين العمليات.
    /// يجب أن يبقى مطابقًا لترتيب القيد في الهجرة/اللقطة
    /// (`applicant, executed, deposit, intervener, restoration`).
    /// </summary>
    public static readonly IReadOnlyList<string> OrderedSides = new[]
    {
        Applicant, Executed, Deposit, Intervener, Restoration,
    };

    /// <summary>مجموعة الصفات الصالحة — مشتقة من الترتيب الثابت كمصدر وحيد.</summary>
    public static readonly IReadOnlySet<string> ValidSides = new HashSet<string>(OrderedSides);

    /// <summary>العنوان العربي الظاهر للمستخدم للصفة المحددة — المجهول يُعرض خامه.</summary>
    public static string ToLabel(string side) => side switch
    {
        Executed => "الجهة العامة منفذ عليها",
        Deposit => "عرض وايداع",
        Intervener => "الجهة العامة متدخلة",
        Restoration => "الجهة العامة طالبة ترميم",
        Applicant => "الجهة العامة طالبة التنفيذ",
        _ => side,
    };

    /// <summary>هل الصفة من عائلة «منفذ عليه» (Executed أو Deposit)؟ فالصفتان تشتركان في نفس
    /// البنية والحقول (السند التنفيذي، طالبو العرض/التنفيذ، الجهات، حالة الوضع المتداول/
    /// منفذ/مشطوب) معزولة عن نظام «طالبة تنفيذ».</summary>
    public static bool IsExecutedLike(string? side) => side == Executed || side == Deposit;

    /// <summary>هل الصفة «الجهة العامة متدخلة»؟ ملف مستقل يتعامل معاملة «طالبة تنفيذ» في
    /// الحالة والإحصاء والبحث والتصدير، لكن ببنية أطراف خاصة وآلة حالة مُقيّدة.</summary>
    public static bool IsIntervener(string? side) => side == Intervener;

    /// <summary>هل الصفة «الجهة العامة طالبة ترميم»؟ نسخة طبق الأصل من «طالبة تنفيذ»
    /// (نفس الحقول والحالات والمنطق) باختلاف تسمية قسم الجهات الطالبة والتوليد المؤجَّل.</summary>
    public static bool IsRestoration(string? side) => side == Restoration;

    /// <summary>
    /// عائلة «طالبة تنفيذ» (Applicant + Intervener + Restoration): مساعد دلالي للاستهلاك
    /// في C# والاختبارات فقط (مرجعية توثيقية — لا يُستهلك في كود C# الإنتاجي اليوم). أما
    /// مجموعات EF `Where` فمصدرها الوحيد `DocumentSidePredicates.ApplicantFamily` /
    /// `ApplicantOrRestoration` (مجموعات نصية تُترجم `IN`)، ويُستثنى `intervener` حيث يلزم
    /// (ورود الملف/قائمة الجهات/«محال الى البداية») عبر `ApplicantOrRestoration`.
    /// </summary>
    public static bool IsApplicantLike(string? side) => side is Applicant or Intervener or Restoration;

    /// <summary>
    /// تعقيم فلتر صفة الجهة العامة: الفارغ/الأبيض = بلا فلتر (null)، وغير الصالح = 400 صريح
    /// (لا سقوط صامت). مصدر واحد لطبقتَي الفلترة (الملفات والبوابة) — لا تكرار للرسالة.
    /// </summary>
    public static string? NormalizeFilter(string? side)
    {
        var value = side?.Trim();
        if (string.IsNullOrEmpty(value))
            return null;
        if (!ValidSides.Contains(value))
            throw new ArgumentException("قيمة فلتر صفة الجهة العامة غير صالح");
        return value;
    }
}
