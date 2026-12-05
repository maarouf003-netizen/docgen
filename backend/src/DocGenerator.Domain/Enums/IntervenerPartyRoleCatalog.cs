namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لدور الطرف في ملف «الجهة العامة متدخلة» (طالب التنفيذ الأصلي أو
/// المنفذ عليه الأصلي). تُخزَّن القيم بالإنكليزية في القاعدة.
/// </summary>
public static class IntervenerPartyRoleCatalog
{
    public const string Applicant = "applicant";
    public const string Executed = "executed";

    /// <summary>ترتيب ثابت لبناء قيد `CHECK` — لا يعتمد على ترتيب `HashSet` غير الحتمي.</summary>
    public static readonly IReadOnlyList<string> OrderedRoles = new[]
    {
        Applicant, Executed,
    };

    public static readonly IReadOnlySet<string> ValidRoles = new HashSet<string>(OrderedRoles);

    /// <summary>التسمية العربية للدور — المجهول يُعرض خامه.</summary>
    public static string ToLabel(string role) => role switch
    {
        Executed => "منفذ عليه",
        Applicant => "طالب تنفيذ",
        _ => role,
    };
}
