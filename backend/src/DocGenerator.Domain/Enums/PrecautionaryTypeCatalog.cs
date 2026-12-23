namespace DocGenerator.Domain.Enums;

/// <summary>
/// المصدر الوحيد لقيم «نوع الحجز الاحتياطي» (`PrecautionaryType`): يُملأ حصرًا عند
/// `ContractTypeSelector = «احتياطي»`، وإلا يبقى `null`.
/// </summary>
public static class PrecautionaryTypeCatalog
{
    public const string Ordinary = "عادي";
    public const string Banking = "مصرفي";

    public static readonly IReadOnlyList<string> AllValues = new[] { Ordinary, Banking };

    private static readonly IReadOnlySet<string> ValidValues = new HashSet<string>(AllValues);

    private static bool IsTrimmable(char c) => char.IsWhiteSpace(c) || c == '\uFEFF';

    /// <summary>يشذّب أطراف القيمة بمجموعة فراغ Unicode الكاملة + `U+FEFF`؛ والفراغ/الأبيض → `null`.</summary>
    public static string? Normalize(string? value)
    {
        if (value is null) return null;
        var start = 0;
        var end = value.Length;
        while (start < end && IsTrimmable(value[start])) start++;
        while (end > start && IsTrimmable(value[end - 1])) end--;
        return start == end ? null : value[start..end];
    }

    /// <summary>هل القيمة (بعد التشذيب) إحدى القيمتين الصالحتين «عادي» أو «مصرفي»؟</summary>
    public static bool IsValid(string? value) => Normalize(value) is { } normalized && ValidValues.Contains(normalized);
}
