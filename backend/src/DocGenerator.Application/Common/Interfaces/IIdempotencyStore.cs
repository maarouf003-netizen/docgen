namespace DocGenerator.Application.Common.Interfaces;

/// <summary>
/// نتيجة بدء مفتاح عدم تكرار (RF-011): إما حجز جديد (`Ticket` بلا رد)، أو رد
/// مخزن يُعاد، أو عملية قيد المعالجة (يُعاد الانتظار والمحاولة).
/// </summary>
/// <param name="Ticket">الحجز المحتفظ به لإتمامه/تحريره لاحقًا — null عند الرد المخزن أو الانشغال.</param>
/// <param name="ReplayBody">لقطة الاستجابة المخزنة — تُعاد حرفيًا عند التكرار.</param>
/// <param name="Busy">صحيح عندما يوجد حجز قيد المعالجة بنفس البصمة.</param>
/// <param name="ReplayStatusCode">رمز الحالة الأصلي المخزن (200 افتراضيًا للصفوف القديمة).</param>
/// <param name="ReplayContentType">نوع محتوى الاستجابة الأصلية إن خُزّن.</param>
/// <param name="ReplayLocation">ترويسة `Location` الأصلية لاستجابات الإنشاء إن خُزّنت.</param>
public sealed record IdempotencyBegin(
    IdempotencyTicket? Ticket,
    string? ReplayBody,
    bool Busy,
    int ReplayStatusCode = 200,
    string? ReplayContentType = null,
    string? ReplayLocation = null);

/// <summary>حجز مفتاح محتفظ به — يُتمَّم بالنتيجة أو يُحرَّر عند الفشل.</summary>
/// <param name="ReservationId">هوية صف الحجز — تمنع إتمام/تحرير حجز استُبدل بعد استيلاء.</param>
public sealed record IdempotencyTicket(string Key, string Operation, int UserId, int ReservationId);

/// <summary>
/// مخزن مفاتيح عدم التكرار (RF-011): حجز/إتمام/تحرير + كنس انتهازي للمنتهية.
/// الحجز التزام مستقل خارج معاملة العملية (فلا تعشيش معاملات).
/// <para>
/// حجز «قيد المعالجة» يُعدّ راكدًا بعد <see cref="IdempotencyGuard.ProcessingLease"/>
/// (انهيار العملية)؛ عندها تُقبل محاولة لاحقة بنفس البصمة عبر استيلاء يحذف الصف ويُدرج
/// حجزًا جديدًا بهوية <c>Id</c> جديدة. و<see cref="CompleteAsync"/>/<see cref="ReleaseAsync"/>
/// مقيّدان بهوية الحجز، فلا يمسّ طلب قديم متأخر حجزًا استُبدل.
/// </para>
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// بدء المفتاح: مخزن مكتمل وطازج ← ردّه؛ قيد المعالجة بنفس البصمة داخل مهلة المعالجة ←
    /// انشغال؛ راكد/منتهٍ/غائب ← حجز جديد (يُستبدَل الصف بهوية جديدة). السباق المتزامن
    /// يُحسَم بالقيد الفريد (الخاسر يقرأ الفائز: رد أو انشغال).
    /// <para>
    /// سباقان متزامنان ببصمتين مختلفتين قد ينتهي أحدهما بـ<c>Busy</c> بدل «نية جديدة»
    /// (سلوك آمن: لا تنفيذ مكرر)؛ العميل يعيد المحاولة بمفتاح جديد عند الحاجة.
    /// </para>
    /// <para>
    /// <paramref name="expiresAt"/> بتوقيت UTC ويجب أن يكون مستقبلًا؛ الماضي أو المساوي
    /// للحظة الحالية يُرفض بـ<c>ArgumentOutOfRangeException</c> قبل أي مساس بالمخزن
    /// (وإلا أُنشئت «تذكرة شبح» منتهية فورًا). <c>Local</c> يُرفض صراحةً
    /// (<c>ArgumentException</c>)، و<c>Unspecified</c> يُعامل UTC وفق عقد المستدعين.
    /// </para>
    /// </summary>
    Task<IdempotencyBegin> BeginAsync(
        string key, string operation, int userId, string fingerprint, DateTime expiresAt,
        CancellationToken ct = default);

    /// <summary>إتمام الحجز بلقطة الاستجابة (تُعاد حرفيًا عند التكرار).</summary>
    Task CompleteAsync(
        IdempotencyTicket ticket,
        string responseBody,
        int statusCode = 200,
        string? contentType = null,
        string? responseLocation = null,
        CancellationToken ct = default);

    /// <summary>تحرير الحجز عند فشل العملية (لتُعاد المحاولة طازجة) — متسامح.</summary>
    Task ReleaseAsync(IdempotencyTicket ticket, CancellationToken ct = default);
}
