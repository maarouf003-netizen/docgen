using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// التاريخ الفعّال القانوني لانتقال حالة (خطة §3.3): يُمرَّر إلى كاتب سجل الحالات.
/// الغياب/تعذّر التحليل يعيد <c>null</c> فيستخدم الكاتب تاريخ اليوم المحلي بوسم
/// <c>approximate</c> — لا يُفشل الإجراء القائم.
/// </summary>
public static class DocumentStatusEffectiveDates
{
    /// <summary>تاريخ فعّال لحالة نظام «طالبة تنفيذ/ترميم/متدخلة».</summary>
    public static DateTime? ForApplicantStatus(Document document, string? status) => status switch
    {
        ExecutionStatusCatalog.ExecutedBySettlement
            => DocumentTemporal.TryParseFreeDate(document.BaraetDate),
        ExecutionStatusCatalog.ExecutedForcibly
            => DocumentTemporal.TryParseFreeDate(document.ForcedExecutionDate),
        ExecutionStatusCatalog.Deferred
            => DocumentTemporal.TryParseFreeDate(document.TarithDate),
        ExecutionStatusCatalog.ReferredToStart
            => document.StartReferralDate ?? document.NoFundsDemandDate,
        ExecutionStatusCatalog.StateStruckOff
            => document.StruckOffDate,
        ExecutionStatusCatalog.PrecautionaryExecuted
            => document.PrecautionaryExecutionDate,
        ExecutionStatusCatalog.None
            => DocumentTemporal.TryParseFreeDate(document.SayerDate),
        _ => null,
    };

    /// <summary>تاريخ فعّال لحالة وضع «منفذ عليها/عرض وايداع».</summary>
    public static DateTime? ForExecutedLikeStatus(Document document, string? status) => status switch
    {
        ExecutedStatusCatalog.Executed => document.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
            ? document.ExecutedDepositDate
            : document.ExecutedExecutionDate,
        ExecutedStatusCatalog.StruckOff => document.StruckOffDate,
        ExecutedStatusCatalog.None => DocumentTemporal.TryParseFreeDate(document.SayerDate),
        _ => null,
    };

    /// <summary>
    /// التاريخ الفعّال لعودة ملف من «محال الى البداية»:
    /// العودة الجزئية حدث يقع الآن (لا تاريخ قرار الإحالة القديم السابق للإحالة — وإلا انقلب
    /// ترتيب as-of وبقي «محال» آخر صف)، وغير الجزئية تأخذ تاريخ التجديد/الشطب المقدَّم مع
    /// العودة إن وُجد، وإلا لحظة العودة.
    /// </summary>
    public static DateTime ForReturnFromReferredToStart(
        bool returnsToPartiallyExecuted,
        DateTime? renewalDate,
        DateTime? struckOffDate,
        DateTime returnEventUtc)
        => returnsToPartiallyExecuted
            ? returnEventUtc
            : renewalDate ?? struckOffDate ?? returnEventUtc;
}
