using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;

namespace DocGenerator.Application.Common.Interfaces;

/// <summary>
/// الكاتب المركزي لسجل حالات الملف (<c>DocumentStatusHistory</c>). كل مسار يغيّر
/// <c>ExecStatus/ExecSubStatus/ExecutedStatus/IsDraft</c> يلتقط لقطة قبل التغيير ثم
/// يستدعي <see cref="RecordTransitionAsync"/> **داخل معاملة العملية نفسها** بعد نجاح الحفظ
/// — فلا سجل بلا تغيير ولا تغيير بلا سجل.
/// </summary>
public interface IDocumentStatusHistoryWriter
{
    /// <summary>التقاط لقطة حقول الحالة (قبل أي إسناد).</summary>
    DocumentStatusSnapshot Capture(Document document);

    /// <summary>
    /// يسجّل صف انتقال واحد إن تغيّرت الحالة فعلًا. يعيد الصف المكتوب أو <c>null</c> عند
    /// عدم وجود تغيير. التاريخ الفعّال يُقصّ إلى تاريخ الدخول عند الشذوذ ويُوسم approximate.
    /// <para>يُستدعى بعد <c>SaveChangesAsync</c> للملف داخل المعاملة — ولا يفتح معاملة.</para>
    /// </summary>
    Task<DocumentStatusHistory?> RecordTransitionAsync(
        Document document,
        DocumentStatusSnapshot before,
        DocumentStatusHistoryWrite write,
        CancellationToken ct = default);

    /// <summary>
    /// يولّد الخط الزمني الابتدائي عند إنشاء ملف (ملحق أ): صف المسودة/الدخول ثم انتقالات
    /// الحالة القانونية المدفوعة بالحقول، فلا يظهر ملف أُنشئ منفذًا في آب كأنه منفذ منذ حزيران.
    /// يكتب ما يلزم فقط؛ لا يفتح معاملة.
    /// </summary>
    Task RecordInitialTimelineAsync(Document document, CancellationToken ct = default);
}
