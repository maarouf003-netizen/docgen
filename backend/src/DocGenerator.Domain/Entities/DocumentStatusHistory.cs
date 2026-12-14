namespace DocGenerator.Domain.Entities;

/// <summary>
/// سجل انتقال حالة الملف الزمني (خطة إحصاءات نهاية الفترة §3): يُتيح إعادة بناء
/// حالة الملف عند نهاية أي فترة بـ«آخر صف فعّال ≤ النهاية»، بدل تجميد أرقام مجمّعة.
/// <para>
/// الصفوف **إلحاقية** في الاستخدام العادي؛ التصحيح يُسجَّل بصف جديد يشير إلى الصف
/// المصحَّح عبر <see cref="SupersedesId"/> (فلا يبقى الأثر القديم حاكمًا). يُكتب داخل
/// معاملة تغيير الحالة نفسها — لا سجل بلا تغيير ولا تغيير بلا سجل.
/// </para>
/// <para>
/// <see cref="EffectiveDate"/> تاريخ تقويمي محلي (دمشق) بلا وقت — يُقارن حدود الفترة
/// المحلية مباشرة، و<see cref="RecordedAt"/> طابع UTC لحظة الكتابة (فاصل حتمي عند
/// تساوي تاريخين فعّالين: <c>EffectiveDate DESC, RecordedAt DESC, Id DESC</c>).
/// </para>
/// </summary>
public class DocumentStatusHistory
{
    public int Id { get; set; }

    public int DocumentId { get; set; }

    /// <summary>التاريخ الفعّال (قانوني أو احتياطي) — تاريخ محلي بلا وقت.</summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>لحظة الكتابة (UTC) — فاصل الترتيب الحتمي عند تساوي التاريخ الفعّال.</summary>
    public DateTime RecordedAt { get; set; }

    /// <summary>سلّة «قبل» (اسم <see cref="Enums.DocumentStatsBucket"/>) — فارغة للصف الابتدائي.</summary>
    public string? FromBucket { get; set; }

    /// <summary>سلّة «بعد» (اسم <see cref="Enums.DocumentStatsBucket"/>).</summary>
    public string? ToBucket { get; set; }

    public string? FromExecStatus { get; set; }
    public string? ToExecStatus { get; set; }
    public string? FromExecSubStatus { get; set; }
    public string? ToExecSubStatus { get; set; }
    public string? FromExecutedStatus { get; set; }
    public string? ToExecutedStatus { get; set; }

    /// <summary>صفة الملف عند الحدث (applicant/executed/deposit/intervener/restoration).</summary>
    public string? Side { get; set; }

    /// <summary>الإنابة المصدر إن كان الملف منابًا — تُستبعد مبالغه من المجاميع.</summary>
    public int? SourceDelegationId { get; set; }

    /// <summary>من كتب السجل: manual / system / backfill (<see cref="Enums.DocumentStatusHistorySourceCatalog"/>).</summary>
    public string Source { get; set; } = Enums.DocumentStatusHistorySourceCatalog.System;

    /// <summary>دقة التاريخ: exact / approximate (<see cref="Enums.DocumentStatusHistoryConfidenceCatalog"/>).</summary>
    public string Confidence { get; set; } = Enums.DocumentStatusHistoryConfidenceCatalog.Exact;

    /// <summary>الوقعة المرتبطة (اختياري) — لتفادي التكرار في التعبئة وربط العرض بسجل الوقوعات.</summary>
    public int? OccurrenceId { get; set; }

    /// <summary>الصف المصحَّح (اختياري) — صف التصحيح يُلغي حكم الصف القديم في as-of.</summary>
    public int? SupersedesId { get; set; }

    /// <summary>سبب الانتقال/التصحيح (نص حر للتدقيق).</summary>
    public string? Reason { get; set; }

    /// <summary>
    /// لقطة مبسطة اختيارية (JSON) لمبالغ الحدث: مبالغ الدين/المطلوب/المعروض أو المحصّل —
    /// تُعرض مبالغ الفترة كما كانت ولا تتبدل بتعديل لاحق (خطة §2.8).
    /// </summary>
    public string? Details { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Document Document { get; set; } = null!;
    public DocumentOccurrence? Occurrence { get; set; }
    public DocumentStatusHistory? Supersedes { get; set; }
}
