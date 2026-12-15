namespace DocGenerator.Application.Common;

/// <summary>
/// إعدادات الوضع التاريخي للإحصاءات (خطة إحصاءات نهاية الفترة §F18):
/// <list type="bullet">
/// <item><see cref="HistoricalMode"/>: مفتاح التفعيل/التراجع — لا يُفعَّل إلا بعد نجاح
/// التعبئة والتحقق (المرحلة 2).</item>
/// <item><see cref="ActivationDate"/>: تاريخ التفعيل الحر (مثال: 1/8/2026) الذي تُقاس منه
/// دقة التاريخية؛ ما قبله يُوسم تقديريًا.</item>
/// </list>
/// </summary>
public sealed class StatisticsOptions
{
    public const string SectionName = "Statistics";

    public bool HistoricalMode { get; set; }

    /// <summary>تاريخ التفعيل بصيغة حرة معتمدة (يوم/شهر/سنة) — فارغ يعني غير محدد.</summary>
    public string? ActivationDate { get; set; }
}
