using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// تحويلات الزمن المحلي (دمشق) اللازمة لسجل الحالات والإحصاءات: العمود الزمني يُخزَّن
/// UTC، والحدود والتاريخ الفعّال يُقارنان محليًا (خطة §3.3). تُوحَّد هنا فلا يُعاد
/// اختراع تحويل UTC→محلي في كل مسار.
/// </summary>
public static class DocumentTemporal
{
    /// <summary>توحيد الطابع إلى UTC مع احترام <c>Kind</c> (كـ<c>UtcDateTimeConverter</c> عند القراءة).</summary>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    /// <summary>تاريخ محلي (بلا وقت) من طابع UTC — لحدود اليوم المحلي.</summary>
    public static DateTime ToLocalDate(DateTime value, TimeZoneInfo timeZone)
        => TimeZoneInfo.ConvertTimeFromUtc(AsUtc(value), timeZone).Date;

    /// <summary>
    /// تاريخ فعّال محلي: التواريخ القانونية المحلولة نصيًا (Unspecified) تُحفظ كتقويمها،
    /// والقيم القادمة من القاعدة (UTC) تُحوَّل إلى تاريخ دمشق المحلي. الغياب = اليوم المحلي.
    /// </summary>
    public static DateOnly EffectiveLocalDate(DateTime? value, TimeProvider clock, TimeZoneInfo timeZone)
    {
        if (value is null)
            return DateOnly.FromDateTime(ToLocalDate(clock.GetUtcNow().UtcDateTime, timeZone));

        return value.Value.Kind == DateTimeKind.Utc
            ? DateOnly.FromDateTime(ToLocalDate(value.Value, timeZone))
            : DateOnly.FromDateTime(value.Value);
    }

    /// <summary>
    /// يحلّل تاريخًا نصيًا حرًا بلا رمي: النص الفارغ أو غير الصالح يعني «لا تاريخ قانوني»
    /// (فيُستخدم الاحتياط التقديري في سجل الحالات)، لا فشل الإجراء القائم.
    /// </summary>
    public static DateTime? TryParseFreeDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        try
        {
            return FreeDateParser.Parse(raw, "تاريخ الحالة");
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// تاريخ «دخول الملف إلى الإحصاء» (خطة §1.4): تاريخ قيد الطالبة/الترميم، أو تاريخ التدخل،
/// أو ورود الإخطار لجهة منفذ عليها/إيداع، وإلا لحظة الإنشاء — محوَّلًا إلى تاريخ دمشق المحلي.
/// </summary>
public static class DocumentStatsEntryDate
{
    public static DateOnly Resolve(Document document, TimeZoneInfo timeZone)
    {
        DateTime? value;
        if (GeneralEntitySideCatalog.IsExecutedLike(document.GeneralEntitySide))
            value = document.FileReceiptDate ?? document.CreatedAt;
        else if (GeneralEntitySideCatalog.IsIntervener(document.GeneralEntitySide))
            value = document.InterventionDate ?? document.CreatedAt;
        else
            value = document.RegistrationDate?.DateParsed ?? document.CreatedAt;

        return DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(value.Value, timeZone));
    }
}
