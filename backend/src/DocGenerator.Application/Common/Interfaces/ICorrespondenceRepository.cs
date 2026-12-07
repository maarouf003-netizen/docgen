using DocGenerator.Domain.Entities;

namespace DocGenerator.Application.Common.Interfaces;

/// <summary>
/// استعلامات المراسلات على مستوى قاعدة البيانات:
/// قوائم الطرف/الفرع (المحافظة)/الوصول الكامل (محافظة إجبارية) مع البحث والترقيم،
/// عدّاد غير المؤكَّد المشاهدة، وقراءة مراسلة برسائلها وتوثيق مشاهداتها، ومراسلات ملف محدد.
/// </summary>
public interface ICorrespondenceRepository : IRepository<Correspondence>
{
    /// <summary>مراسلات المستخدم كطرف (منشئ أو مستلم معيَّن)، الأحدث تحديثًا أولاً.</summary>
    Task<(List<Correspondence> Items, int TotalCount)> SearchForPartyAsync(
        int userId, string? q, string? importance, int page, int perPage,
        CancellationToken ct = default);

    /// <summary>
    /// مراسلات محافظة رئيس القسم: المرتبطة بفرعه (BranchId) أو العامة من مندوبي
    /// محافظته (BranchId فارغ + Governorate مطابقة)، أو الموجَّهة إليه مباشرةً
    /// (TargetUserId = هو) حتى لو كان مُرسِلُها من محافظة أخرى — فلا تسليم صامت.
    /// </summary>
    Task<(List<Correspondence> Items, int TotalCount)> SearchForBranchAsync(
        int userId, int branchId, string governorate, string? q, string? importance,
        int page, int perPage, CancellationToken ct = default);

    /// <summary>
    /// بحث نطاق الشعبة (§10): طرفٌ فيها (منشئ/مستلم) أو ملك دائرة شعبته —
    /// بلا ملف بالشعبة المستلمة، وبملف بشعبة دائرته (بلا دائرة للقسم وحده).
    /// </summary>
    Task<(List<Correspondence> Items, int TotalCount)> SearchForScopeAsync(
        int userId, int branchId, int sectionId, string? q, string? importance,
        int page, int perPage, CancellationToken ct = default);

    /// <summary>
    /// مراسلات محافظة منتقاة (مدير/مشرف)؛ فراغ governorate يُنفَّذ بلا عناصر
    /// (الحجب قبل اختيار المحافظة).
    /// </summary>
    Task<(List<Correspondence> Items, int TotalCount)> SearchAllAsync(
        string? governorate, string? q, string? importance, int page, int perPage,
        CancellationToken ct = default);

    /// <summary>المحافظات المميزة (خيارات فلتر المدير/المشرف).</summary>
    Task<List<string>> GetGovernoratesAsync(CancellationToken ct = default);

    /// <summary>مراسلة برسائلها وتوثيق مشاهداتها وأطرافها وملفها وفرعها.</summary>
    Task<Correspondence?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default);

    /// <summary>مراسلات ملف محدد (بطاقة تفاصيل الملف)، الأحدث أولاً.</summary>
    Task<List<Correspondence>> ListByDocumentAsync(int documentId, CancellationToken ct = default);

    /// <summary>هل رقم المراسلة مستخدم سابقًا؟ (ضمان تفرّد التوليد العشوائي).</summary>
    Task<bool> NumberExistsAsync(string correspondenceNumber, CancellationToken ct = default);

    /// <summary>
    /// عدد المراسلات (بأي أهمية) التي وصلت للمستخدم كمستلم معيَّن ولم يؤكد مشاهدتها
    /// بعد — عدّاد الجرس والشارة. المنشئ مستثنى عمدًا: التنبيه للمستلم لا للكاتب،
    /// والمراسلة التي وُثّقت مشاهدتها (أو رُدّ عليها) تخرج من العدّاد.
    /// </summary>
    Task<int> CountUnseenForTargetAsync(int userId, CancellationToken ct = default);

    /// <summary>توثيق مشاهدة مستخدم لمراسلة — قراءة احتياطية عند تعارض الإدراج المتزامن.</summary>
    Task<CorrespondenceReceipt?> FindReceiptAsync(int correspondenceId, int userId,
        CancellationToken ct = default);

    /// <summary>مراسلة متتبَّعة مع رسائلها وتوثيق مشاهداتها — للكتابة داخل معاملة.</summary>
    Task<Correspondence?> GetTrackedWithDetailsAsync(int id, CancellationToken ct = default);
}
