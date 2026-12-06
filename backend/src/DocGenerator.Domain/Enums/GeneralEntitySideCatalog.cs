namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لصفات الملف الثابتة (GeneralEntitySide).
/// تُثبَّت الصفة عند إنشاء الملف ولا تتغير أثناء التعديل:
/// Applicant = ملف «الجهة العامة طالبة التنفيذ»، Executed = وضع «الجهة العامة منفذ عليها»،
/// Deposit = وضع «عرض وايداع».
/// تُخزَّن القيم بالإنكليزية في قاعدة البيانات لتجنب اعتماد البحث والتصفية على النصوص العربية.
/// </summary>
public static class GeneralEntitySideCatalog
{
    public const string Applicant = "applicant";
    public const string Executed = "executed";
    public const string Deposit = "deposit";
    public const string Intervener = "intervener";

    /// <summary>
    /// ترتيب ثابت لبناء قيد `CHECK` — لا تعتمد على ترتيب `HashSet` غير الحتمي بين العمليات.
    /// يجب أن يبقى مطابقًا لترتيب القيد في الهجرة/اللقطة (`applicant, executed, deposit, intervener`).
    /// </summary>
    public static readonly IReadOnlyList<string> OrderedSides = new[]
    {
        Applicant, Executed, Deposit, Intervener,
    };

    /// <summary>مجموعة الصفات الصالحة — مشتقة من الترتيب الثابت كمصدر وحيد.</summary>
    public static readonly IReadOnlySet<string> ValidSides = new HashSet<string>(OrderedSides);

    /// <summary>العنوان العربي الظاهر للمستخدم للصفة المحددة — المجهول يُعرض خامه.</summary>
    public static string ToLabel(string side) => side switch
    {
        Executed => "الجهة العامة منفذ عليها",
        Deposit => "عرض وايداع",
        Intervener => "الجهة العامة متدخلة",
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

    /// <summary>
    /// عائلة «طالبة تنفيذ» (Applicant + Intervener): تُستخدم في المواضع التي تفحص الصفة
    /// صراحةً بـ`== Applicant` ولا بد أن تشمل «الجهة العامة متدخلة» (القوائم/الأرشيف/البحث
    /// وتذكيرات الشطب)؛ لا تخلط بينها وبين `IsExecutedLike`.
    /// </summary>
    public static bool IsApplicantLike(string? side) => side is Applicant or Intervener;
}
