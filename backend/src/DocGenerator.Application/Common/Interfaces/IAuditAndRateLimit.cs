using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;

namespace DocGenerator.Application.Common.Interfaces;

/// <summary>
/// البحث الترحّلي للمستندات على مستوى قاعدة البيانات (بدل تحميل الكل في الذاكرة).
/// </summary>
public interface IDocumentRepository : IRepository<Document>
{
    /// <summary>هل يوجد ملف (غير محذوف منطقيًا) بمعرف معين؟ — فحص وجود رخيص.</summary>
    Task<bool> ExistsAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// إسقاط خفيف (F-01) لفحص وصول المستند: الحقول الخمسة التي تعتمد عليها قاعدة
    /// <c>DocumentsController.CanAccessAsync</c> فقط، بلا شجرة <c>Include</c> الكاملة.
    /// قراءة فقط (<c>AsNoTracking</c>)؛ تُعاد <c>null</c> للملف غير الموجود/المحذوف.
    /// </summary>
    Task<DocumentAccessInfo?> GetAccessInfoAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// قراءة رخيصة لعمود <c>SourceDelegationId</c> وحده (بلا شجرة <c>Include</c>) —
    /// تُستدعى بعد <see cref="ExistsAsync"/> الذي يفحص الوجود، فالقيمة <c>null</c> هنا
    /// تعني «الملف منيب أصلًا» (بلا إنابة مصدر) لا «غير موجود». يستبدل بها المسار
    /// السابق الذي كان يقرأ المستند كاملًا لمجرّد هذا العمود (إزالة قراءة مكرّرة).
    /// </summary>
    Task<int?> GetSourceDelegationIdAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// قراءة مخصصة لتوليد المستندات (متتبَّعة لأن المولّد يزيد PrintCount ويحدّث UpdatedAt):
    /// تحمّل بدقة علاقات السياق اللازمة فقط، بما فيها Registry على الجهات الطالبة لقراءة
    /// صيغة المناداة (CitationFormula) بلا توسيع شجرة Include العامة.
    /// </summary>
    Task<Document?> GetForGenerationAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// قراءة المستند داخل معاملة مع قفل صف في PostgreSQL (`FOR UPDATE`) لمنع سباق
    /// العدّ/الإضافة (مثل حد المتدخلين). SQLite يعتمد قفل الكتابة في المعاملة.
    /// </summary>
    Task<Document?> GetByIdForUpdateAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// قراءة طازجة للمنيب مع أصوله وإناباته ولقطاتها ومناباتها — بلا تتبع (B2):
    /// تُستخدم داخل معاملة فحص الحجب لتجاوز تجمّد الهوية في السياق المتتبَّع،
    /// فترى الملتزَم حديثًا من معاملة منافسة. لا تُعدَّل الكيانات المعادة أبدًا.
    /// </summary>
    Task<Document?> GetByIdWithDelegationsNoTrackingAsync(int id, CancellationToken ct = default);

    Task<(int TotalCount, List<Document> Items)> SearchAsync(
        string? query,
        string? status,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        string? executedEntity,
        string? publicEntityBranch,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        string? contractTypeSelector = null);

    /// <summary>قائمة الملفات بإسقاط صف القائمة (P3-04b) — بلا شجرة تحميل كاملة.</summary>
    Task<(int TotalCount, List<DocumentListRow> Items, bool HasMore)> SearchListAsync(
        string? query,
        string? status,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        string? executedEntity,
        string? publicEntityBranch,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null,
        string? generalEntitySide = null,
        string? contractTypeSelector = null);

    /// <summary>
    /// الصفوف المُسقَطة لمجموعة معرّفات محمَّلة سلفًا (P3-04c) — تُستخدم في «تذكيرات
    /// الشطب» حيث تُختار المعرّفات والترتيب في SQL ثم تُحمَّل بطاقاتها بإسقاط خفيف.
    /// </summary>
    Task<List<DocumentListRow>> GetListRowsByIdsAsync(List<int> ids, CancellationToken ct = default);

    /// <summary>
    /// صفوف التصدير بالإسقاط العمودي: كل المستندات المطابقة لفلاتر البحث (دون
    /// ترقيم) لكن بأعمدة الورقة فقط (بلا `Include` للشجرة الكاملة) — يخفض ذاكرة
    /// التصدير الكبير جذريًا. نفس الفلاتر والترتيب، والاختلاف في الأعمدة فقط.
    /// يحل محل `ExportAsync` (كيانات كاملة) الذي أُسقط مع آخر مناديه.
    /// </summary>
    Task<List<DocumentExportRow>> ExportRowsAsync(
        string? query,
        string? status,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        string? executedEntity,
        string? publicEntityBranch,
        int? visibleBranchId,
        int? visibleUserId,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        string? generalEntitySide = null,
        string? contractTypeSelector = null);

    /// <summary>
    /// عدد المستندات المطابقة لفلاتر التصدير نفسها — يُستخدم للتحقق من سقف الصفوف
    /// قبل جلب أي بيانات إلى الذاكرة.
    /// </summary>
    Task<int> CountExportAsync(
        string? query,
        string? status,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        string? executedEntity,
        string? publicEntityBranch,
        int? visibleBranchId,
        int? visibleUserId,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        string? generalEntitySide = null,
        string? contractTypeSelector = null);

    /// <summary>
    /// خيارات فلترة «الملفات التنفيذية» بأسلوب إكسل. كل قائمة مُقيَّدة بباقي الفلاتر
    /// النشطة ما عدا فلتر الحقل نفسه، فيلتزم الاختيار اللاحق بنتائج الفلتر السابق تلقائيًا.
    /// </summary>
    Task<DocumentFilterOptions> GetFilterOptionsAsync(
        string? status,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        string? executedEntity,
        string? publicEntityBranch,
        int? visibleBranchId,
        int? visibleUserId,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        string? contractTypeSelector = null);

    /// <summary>
    /// وحدانية الدوائر (البند 28): التوقيع الموحد بمطابقة FK مباشرة (circuitId)
    /// بدل المقارنة المعيارية بالنص. صفوف circuitId=NULL (المناب الخارجي) تُفحص
    /// بالفرع النصي داخل التنفيذ نفسه (CourtNorm fallback).
    /// </summary>
    // ملاحظة (M12): التوقيع النصي القديم ExistsActiveWithNumberAsync أُسقط مع ترحيل
    // آخر مناديه — تاريخه في Git فقط.
    Task<bool> ExistsActiveWithNumberByCircuitAsync(
        int? excludeDocumentId,
        int? circuitId,
        string? courtNormFallback,
        string? number,
        string? type,
        string? year,
        CancellationToken ct = default);

    /// <summary>
    /// يجلب مستنداً محذوفاً منطقياً متجاوزاً Query Filter، لخدمة الاستعادة.
    /// </summary>
    Task<Document?> GetDeletedByIdAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// RF-010: يثبّت القيمة الأصلية المتوقعة لعدّاد التزامن (`OriginalValue`) على الكيان
    /// المتتبَّع، لتكشف `EF` السباق عند الحفظ (`DbUpdateConcurrencyException ← 409`).
    /// </summary>
    void SetVersionOriginal(Document doc, long expected);

    /// <summary>
    /// بحث ترحّلي عن المستندات المحذوفة منطقياً فقط (متجاوزاً Query Filter)،
    /// ليُعرض سجل المحذوفات قبل الاستعادة.
    /// </summary>
    Task<(int TotalCount, List<Document> Items)> SearchDeletedAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null);

    /// <summary>
    /// قائمة المحذوفات بإسقاط صف القائمة (P3-04c) — نفس النطاق/الفلترة/الترتيب
    /// حرفيًا بلا `WithStandardIncludes`.
    /// </summary>
    Task<(int TotalCount, List<DocumentListRow> Items, bool HasMore)> SearchDeletedListAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null);

    /// <summary>
    /// نقل ذرّي آمن للتفاؤلية: يحدّث المحامي المختص للملف بشرط أن يكون المحامي المختص
    /// الحالي ما زال هو المتوقع (WHERE على CreatedById)، فيرجع المستند المحدّث،
    /// أو null إن تغيّر المحامي أثناء العملية (تعارض متزامن).
    /// يسجّل مصدر الإحالة ووقتها على الملف (ReferredFromLawyer/ReferredAt) ليَظهر
    /// الناقل باسمه في «بيانات الملف» للمحامي المستلم.
    /// </summary>
    Task<Document?> TransferOwnerAsync(
        int id,
        int expectedCreatedById,
        int targetId,
        string targetFullName,
        string referredFromLawyer,
        CancellationToken ct = default);

    /// <summary>
    /// تسجيل سجل تعاقب على الملف (منشئ create أو إحالة transfer) في جدول
    /// DocumentAssignments، ليبقى تاريخ كامل لمن تعاقبوا على الملف مع تواريخ الإحالة.
    /// </summary>
    Task AddAssignmentAsync(int documentId, string kind, string lawyerName, string? assignedByName, DateTime assignedAt, CancellationToken ct = default);

    /// <summary>
    /// عدد ملفات المحامي غير المحذوفة (بجميع الحالات) — يُستخدم لمعاينة
    /// العدد قبل تنفيذ النقل الجماعي (لا يشمل المحذوف تلقائياً عبر Query Filter).
    /// </summary>
    Task<int> CountByOwnerAsync(int ownerId, CancellationToken ct = default);

    /// <summary>
    /// ملفات المحامي غير المحذوفة ببياناتها الأساسية (رقم/نوع/اسم المنفذ عليه)
    /// لكتابة سجل تدقيق لكل ملف بعد النقل الجماعي.
    /// </summary>
    Task<List<Document>> ListByOwnerAsync(int ownerId, CancellationToken ct = default);

    /// <summary>
    /// نقل جماعي ذرّي: يحدّث المحامي المختص لكل ملفات المصدر غير المحذوفة
    /// (WHERE على CreatedById) ويُرجع عدد الصفوف المتأثرة، فيمكن التحقق من
    /// تطابق العدد المتوقع مع ما نُقل فعلياً.
    /// يسجّل مصدر الإحالة ووقتها على كل ملف (ReferredFromLawyer/ReferredAt).
    /// </summary>
    Task<int> TransferAllOwnerAsync(
        int sourceOwnerId,
        int targetId,
        string targetFullName,
        string referredFromLawyer,
        int? scopeBranchId,
        int? ownerSectionId,
        CancellationToken ct = default);

    /// <summary>
    /// ملفات محامٍ بالنطاق (§5.5 للمعاينة والتدقيق) + عدّها — المعاينة تطابق المنقول فعلًا.
    /// </summary>
    Task<List<Document>> ListByOwnerInScopeAsync(
        int ownerId,
        int? scopeBranchId,
        int? ownerSectionId,
        CancellationToken ct = default);

    Task<int> CountByOwnerInScopeAsync(
        int ownerId,
        int? scopeBranchId,
        int? ownerSectionId,
        CancellationToken ct = default);

    /// <summary>
    /// جلب عدة مستندات بمعرفاتها مع أرقام الأساس (Include BaseNumbers)،
    /// لخدمة حفظ التدوير ذرّيًا داخل المعاملة.
    /// </summary>
    Task<List<Document>> GetByIdsAsync(List<int> ids, CancellationToken ct = default);

    /// <summary>
    /// معرفات مالكي الملفات غير المحذوفة في دوائر معينة — لقائمة `mine` (§5.4:
    /// له ملف في دوائري). فارغة عند غياب الدوائر.
    /// </summary>
    Task<List<int>> ListOwnerIdsByCircuitIdsAsync(
        IReadOnlyCollection<int> circuitIds,
        CancellationToken ct = default);

    /// <summary>
    /// ملفات دائرة واحدة (متتبعة مع أرقام الأساس) لعمليات الإفراغ/التسمية الجماعية داخل المعاملة.
    /// </summary>
    Task<List<Document>> ListByCircuitAsync(int circuitId, bool includeDeleted, CancellationToken ct = default);

    /// <summary>
    /// ملفات الدائرة غير المحذوفة بترتيب ثابت (للعرض فقط — بلا شمول ولا تتبع).
    /// نافذة الإفراغ تعرض كل الحالات أيًا كانت — فلتر البحث العام يُلتفّ عليه (حزمة A).
    /// </summary>
    Task<List<Document>> ListCircuitFileSummariesAsync(int circuitId, CancellationToken ct = default);

    /// <summary>
    /// ملفات بمعرفاتها (متتبعة مع أرقام الأساس) لعمليات الإحالة/إعادة القيد داخل المعاملة.
    /// </summary>
    Task<List<Document>> ListByIdsForUpdateAsync(List<int> ids, CancellationToken ct = default);

    /// <summary>
    /// ملفات المحامي بانتظار إعادة القيد (مع الدائرة) — صفحة معلقاته مجموعةً بالدوائر.
    /// </summary>
    Task<List<Document>> ListPendingForLawyerAsync(int lawyerId, int? circuitId, CancellationToken ct = default);

    /// <summary>
    /// عدادات الدوائر (ملفات + معلقات + محذوفات) — الاستعلام بـ IgnoreQueryFilters
    /// دفعة واحدة يصنّف الصفوف: حية/معلقة/محذوفة — لقائمتي الإدارة والإحصاءات
    /// ولنافذة الإفراغ (عدد سلة المحذوفات يُطهَّر نهائيًا عند حذف الدائرة).
    /// </summary>
    Task<Dictionary<int, (int FileCount, int PendingCount, int DeletedCount)>> CountByCircuitsAsync(List<int> circuitIds, CancellationToken ct = default);

    /// <summary>
    /// صفوف سلة المحذوفات لدائرة (المتتبَّعة قصدًا لتحذف عبر Remove — بلا نوافيجيشن:
    /// الحذف التسلسلي تكفله قيود FK نفسها).
    /// </summary>
    Task<List<Document>> ListDeletedByCircuitAsync(int circuitId, CancellationToken ct = default);

    /// <summary>
    /// خريطة «معرّف الإنابة → معرّف الملف المناب» عبر SourceDelegationId (فريد 1:1
    /// — فهرس وحيد). تُستخدم عند نقل ملف منيب لإبلاغ مناباته؛ إنابة بلا مناب
    /// مسجّل بعد تُتخطى طبيعيًا (غي الخريطة).
    /// </summary>
    Task<Dictionary<int, int>> MapMirrorsBySourceDelegationIdsAsync(List<int> delegationIds, CancellationToken ct = default);

    /// <summary>
    /// آخر وقوعّة إحالة (circuit-referred) لكل ملف — لعرض «المعروض حاليًا (قديم)» دفعة واحدة بلا N+1.
    /// </summary>
    Task<List<DocumentOccurrence>> ListLastCircuitReferralsAsync(List<int> documentIds, CancellationToken ct = default);

    /// <summary>
    /// عدد المحامين المميزين (≥ ملف واحد غير محذوف) لكل دائرة — لإحصاءات الدوائر
    /// باستعلام تجميعي واحد بدل تحميل الكيانات (N+1).
    /// </summary>
    Task<Dictionary<int, int>> CountLawyersByCircuitsAsync(List<int> circuitIds, CancellationToken ct = default);

    /// <summary>
    /// عدادات ملفات بلا دائرة (`ExecutionCircuitId == null`) غير المحذوفة ضمن فرع
    /// (أو الكل عند `null`) — للصف الاصطناعي «بلا دائرة» في إحصاءات الدوائر (F4).
    /// </summary>
    Task<(int FileCount, int PendingCount, int LawyerCount)> CountWithoutCircuitAsync(int? branchId, CancellationToken ct = default);

    /// <summary>
    /// ملفات المحامي المؤهلة لتدوير أرقام الأساس (بحث ترحّلي): غير محذوفة (Query Filter)،
    /// مقيدة برقم ملف (ليست تحت رفع)، وغير منفَّذة — مع أرقام الأساس الخاصة بها.
    /// سنة التدوير تُمرَّر صراحة من الخدمة (سنة قرار السنة من ساعة النظام ومنطقته).
    /// </summary>
    Task<(int TotalCount, List<Document> Items)> GetRotationCandidatesAsync(
        int userId, int currentYear, int page, int perPage,
        bool allowCircuitlessLegacy = false, CancellationToken ct = default,
        string? generalEntitySide = null);

    /// <summary>
    /// بحث ترحّلي عن ملفات وضع «منفذ عليه» المشطوبة فقط (متجاوزاً Query Filter
    /// الخاص بالشطب): تُستثنى تلقائيًا من البحث العادي والتصدير، ويُعرض سجلها
    /// في صفحة «الملفات المشطوبة» قبل إعادة الشطب أو الاستعادة.
    /// </summary>
    Task<(int TotalCount, List<Document> Items)> SearchStruckOffAsync(
        string? query,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null);

    /// <summary>قائمة المشطوبة بإسقاط صف القائمة (P3-04c).</summary>
    Task<(int TotalCount, List<DocumentListRow> Items, bool HasMore)> SearchStruckOffListAsync(
        string? query,
        string? applicant,
        string? court,
        string? lawyer,
        string? branch,
        string? administrativeBranch,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null,
        string? generalEntitySide = null);

    /// <summary>
    /// معرّفات ملفات «تذكيرات الشطب» المستحقة (نشطة، «طالبة تنفيذ»، مضى على آخر إجراء فيها
    /// ≥ عتبة الأشهر، وغير مُلغاة التذكير) مع تاريخ آخر نشاط UTC محسوبًا في SQL — مرتبةً
    /// بالأقدم ركودًا. تُستكمل بتحميل الكتبة بـ`WithStandardIncludes` في الخدمة (خطوتان).
    /// </summary>
    Task<(int TotalCount, List<(int Id, DateTime LastActivityUtc)> Items, bool HasMore)> SearchStrikeOffReminderIdsAsync(
        DateTime cutoffUtc,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null,
        string? generalEntitySide = null);

    /// <summary>
    /// بحث ترحّلي عن الملفات المنفذة: ملفات وضع «منفذ عليه»/«عرض وايداع» بحالة «منفذ» فقط،
    /// وملفات «طالبة تنفيذ» المنفذة (بالتسوية أو الجبري الكامل) — يُعرض سجلها في صفحة
    /// «الملفات المنفذة». غير المحذوفة (Query Filter مطبق تلقائيًا) وتُستبعد المشطوبة.
    /// </summary>
    Task<(int TotalCount, List<Document> Items)> SearchExecutedAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null);

    /// <summary>قائمة المنفذة بإسقاط صف القائمة (P3-04c).</summary>
    Task<(int TotalCount, List<DocumentListRow> Items, bool HasMore)> SearchExecutedListAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null,
        string? generalEntitySide = null);

    /// <summary>
    /// بحث ترحّلي عن ملفات «طالبة تنفيذ» بحالة «محال الى البداية» فقط (ومنها القادم من
    /// «منفذ جبريا» المحال بجزئيته) — يُعرض سجلها في صفحة «محال الى البداية». غير المحذوفة
    /// (Query Filter مطبق تلقائيًا) وتُستبعد المشطوبة (حالتها خارج شرط «محال»).
    /// </summary>
    Task<(int TotalCount, List<Document> Items)> SearchReferredToStartAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null);

    /// <summary>قائمة «محال الى البداية» بإسقاط صف القائمة (P3-04c).</summary>
    Task<(int TotalCount, List<DocumentListRow> Items, bool HasMore)> SearchReferredToStartListAsync(
        string? query,
        int? visibleBranchId,
        int? visibleUserId,
        int page,
        int perPage,
        CancellationToken ct = default,
        int? ownerSectionId = null,
        KeysetCursor? cursor = null,
        string? generalEntitySide = null);

    /// <summary>
    /// تحميل مجموعة معرّفات بشجرة التحميل المعتمدة (`WithStandardIncludes`) لعرض
    /// `DocumentResponse` كاملًا بعد تصفية/ترقيم في SQL (الترتيب يُعاد في الخدمة).
    /// </summary>
    Task<List<Document>> GetByIdsWithStandardIncludesAsync(List<int> ids, CancellationToken ct = default);
}

/// <summary>
/// يحدّ عدد محاولات تسجيل الدخول الفاشلة لكل مفتاح (IP + اسم مستخدم) خلال نافذة زمنية.
/// تنفيذ يعتمد على قاعدة البيانات ليكون مشتركاً بين عقد النشر المتعددة —
/// يعادل LoginRateLimiter في نسخة Flask.
/// </summary>
public interface ILoginRateLimiter
{
    Task<bool> IsAllowedAsync(string key, CancellationToken ct = default);

    /// <summary>
    /// يسجّل محاولة فاشلة ذرّيًا: يُدرج السطر فقط إذا كان عدد المحاولات الفاشلة ضمن النافذة
    /// أقل من الحد، ويعيد <c>true</c> إن سُجّلت المحاولة و<c>false</c> إن كان الحد قد بلغه.
    /// الفحص والتسجيل في جملة واحدة يزيل سباق TOCTOU بين التحقق الأولي (IsAllowedAsync)
    /// والتسجيل اللاحق — فلا يتجاوز عددُ المحاولات الفعلية الحدَّ حتى تحت التزامن.
    /// </summary>
    Task<bool> TryRecordFailureAsync(string key, CancellationToken ct = default);

    Task ResetAsync(string key, CancellationToken ct = default);
}

/// <summary>
/// إدخال سجل تدقيق يُجمَّع ليُحفظ دفعةً واحدة — لعمليات كبيرة العدد مثل تدوير الأرقام.
/// </summary>
public record AuditLogEntry(
    string? UserName,
    string ActionType,
    int? DocumentId = null,
    string? DocumentType = null,
    string? Details = null);

/// <summary>
/// تسجيل أحداث التدقيق (دخول، إنشاء/تعديل/حذف، تغيير حالة).
/// </summary>
public interface IAuditLogger
{
    Task LogAsync(string? userName, string actionType, int? documentId = null,
        string? documentType = null, string? details = null, CancellationToken ct = default);

    /// <summary>
    /// يحفظ دفعة سجلات التدقيق بحفظ واحد في نهاية المعاملة — تفاديًا لاستدعاء
    /// حفظ منفصل لكل إدخال في العمليات الكبيرة (مثل تدوير آلاف الملفات).
    /// </summary>
    Task LogManyAsync(IReadOnlyList<AuditLogEntry> entries, CancellationToken ct = default);

    /// <summary>
    /// تسجيل تعديل ملف على مستوى الحقول: يُنشئ إدخال التدقيق ثم تُربط به صفوف
    /// التغييرات (حقل/قيمة قبل/قيمة بعد) — ضمن معاملة المستدعي نفسها. حين تكون
    /// القائمة فارغة يتصرف كـ LogAsync عادي دون صفوف.
    /// </summary>
    Task LogDocumentChangeAsync(string? userName, string actionType, int documentId,
        string? documentType, string details, IReadOnlyList<DocumentFieldChange> changes,
        CancellationToken ct = default);
}
