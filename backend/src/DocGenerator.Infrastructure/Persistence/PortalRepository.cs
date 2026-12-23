using System.Linq.Expressions;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>
/// تنفيذ استعلامات بوابة مندوب الجهة: قاعدة الرؤية «أي تطابق طرفي بقيد نهائي»
/// (د1/د4) — قيود الانتظار لا تُدرج في النطاق حتى يعتمدها رئيس القسم.
/// فلاتر الحالة تحاكي قائمة الملفات (منفذ/تريث/تحت رفع) مع استبعاد المشطوب دائمًا.
/// </summary>
public class PortalRepository : IPortalRepository
{
    private readonly DocGeneratorDbContext _db;

    public PortalRepository(DocGeneratorDbContext db) => _db = db;

    /// <summary>
    /// قاعدة الرؤية الموحّدة (مصدر حقيقة واحد): ملف داخل النطاق إذا كان فيه أي
    /// طرف مرتبط بقيد نهائي ضمن معرّفات نطاق المندوب — تُستخدم في القائمة
    /// والتصدير وفحص التفاصيل معًا فلا يمكن أن يظهر ملف في القائمة ثم يُعاد 404 له.
    /// </summary>
    private static Expression<Func<Document, bool>> ScopePredicate(List<int> ids) => d =>
        d.ApplicantPublicEntities.Any(a => a.RegistryId != null
            && a.Registry != null
            && a.Registry.Status == EntityStatusCatalog.Final
            && !a.Registry.NeedsReview
            && ids.Contains(a.RegistryId.Value))
        || d.ExecutedPublicEntities.Any(e => e.EntityNature == PartyNatureCatalog.PublicEntity
            && e.RegistryId != null
            && e.Registry != null
            && e.Registry.Status == EntityStatusCatalog.Final
            && !e.Registry.NeedsReview
            && ids.Contains(e.RegistryId.Value))
        || d.IntervenerPublicEntities.Any(i => i.RegistryId != null
            && i.Registry != null
            && i.Registry.Status == EntityStatusCatalog.Final
            && !i.Registry.NeedsReview
            && ids.Contains(i.RegistryId.Value))
        || d.IntervenerParties.Any(p => p.PartyNature == PartyNatureCatalog.PublicEntity
            && p.RegistryId != null
            && p.Registry != null
            && p.Registry.Status == EntityStatusCatalog.Final
            && !p.Registry.NeedsReview
            && ids.Contains(p.RegistryId.Value));

    public Task<bool> IsDocumentInScopeAsync(int documentId, IReadOnlyCollection<int> entryIds, CancellationToken ct = default)
    {
        var ids = entryIds.ToList();
        return _db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Where(ScopePredicate(ids))
            .AnyAsync(ct);
    }

    /// <summary>
    /// قيود الملف النهائية النشطة (نفس فلتر ScopePredicate مضافًا إليه IsActive ليطابق
    /// نطاق المندوب المحلول) مع هوياتها الأم — يُستخدم لعكس النطاق: أي مناديب مؤهلون؟
    /// </summary>
    public async Task<DocumentScopeKeys> GetDocumentScopeKeysAsync(
        int documentId, CancellationToken ct = default)
    {
        var entryIds = await _db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .SelectMany(d => d.ApplicantPublicEntities
                .Where(a => a.RegistryId != null && a.Registry != null
                    && a.Registry.Status == EntityStatusCatalog.Final
                    && !a.Registry.NeedsReview && a.Registry.IsActive)
                .Select(a => a.RegistryId!.Value))
            .Union(_db.Documents.Where(d => d.Id == documentId)
                .SelectMany(d => d.ExecutedPublicEntities
                    .Where(e => e.EntityNature == PartyNatureCatalog.PublicEntity
                        && e.RegistryId != null && e.Registry != null
                        && e.Registry.Status == EntityStatusCatalog.Final
                        && !e.Registry.NeedsReview && e.Registry.IsActive)
                    .Select(e => e.RegistryId!.Value)))
            .Union(_db.Documents.Where(d => d.Id == documentId)
                .SelectMany(d => d.IntervenerPublicEntities
                    .Where(i => i.RegistryId != null && i.Registry != null
                        && i.Registry.Status == EntityStatusCatalog.Final
                        && !i.Registry.NeedsReview && i.Registry.IsActive)
                    .Select(i => i.RegistryId!.Value)))
            .Union(_db.Documents.Where(d => d.Id == documentId)
                .SelectMany(d => d.IntervenerParties
                    .Where(p => p.PartyNature == PartyNatureCatalog.PublicEntity
                        && p.RegistryId != null && p.Registry != null
                        && p.Registry.Status == EntityStatusCatalog.Final
                        && !p.Registry.NeedsReview && p.Registry.IsActive)
                    .Select(p => p.RegistryId!.Value)))
            .Distinct()
            .ToListAsync(ct);

        if (entryIds.Count == 0)
            return new DocumentScopeKeys(entryIds, Array.Empty<int>());

        var groupIds = await _db.PublicEntities.AsNoTracking()
            .Where(e => entryIds.Contains(e.Id))
            .Select(e => e.GroupId)
            .Distinct()
            .ToListAsync(ct);

        return new DocumentScopeKeys(entryIds, groupIds);
    }

    public async Task<(int TotalCount, List<PortalListRow> Items)> SearchScopedAsync(
        IReadOnlyCollection<int> entryIds, string? query, string? status,
        int page, int perPage, CancellationToken ct = default,
        string? generalEntitySide = null)
    {
        var baseQuery = ApplyGeneralEntitySideFilter(
            ScopedQuery(entryIds, query, status), generalEntitySide);
        var total = await baseQuery.CountAsync(ct);
        var items = await baseQuery
            .OrderByDescending(d => d.CreatedAt)
            // فاصل حتمي لحدود الصفحات الإزاحية عند تساوي `CreatedAt`.
            .ThenByDescending(d => d.Id)
            .Skip((page - 1) * perPage)
            .Take(perPage)
            // P3-04: إسقاط أعمدة بطاقة القائمة فقط — لا `Include` ولا كيان كامل.
            .Select(d => new PortalListRow(
                d.Id,
                d.DocumentType,
                d.IsDraft,
                d.BorrowerName,
                d.Applicant,
                d.AmountNumeric,
                d.Currency,
                d.ExecStatus,
                d.ExecSubStatus,
                d.ExecutedStatus,
                d.GeneralEntitySide,
                d.CreatedAt,
                d.UpdatedAt,
                d.BorrowerFather,
                d.BorrowerFamily,
                d.FileType,
                d.Court,
                d.FileNumber,
                d.FileYear,
                d.ExecutionCircuitId))
            .ToListAsync(ct);

        if (items.Count > 0)
        {
            var ids = items.Select(i => i.Id).ToList();
            // ثلاث قراءات مفهرسة بـ`DocumentId` بدل خمسة `Include` على الكيان الكامل.
            var baseNumbers = await _db.BaseNumbers.AsNoTracking()
                .Where(b => ids.Contains(b.DocumentId))
                .ToListAsync(ct);
            var applicantRefs = await _db.ApplicantPublicEntities.AsNoTracking()
                .Where(a => ids.Contains(a.DocumentId))
                .Select(a => new PortalRegistryRef(a.DocumentId, a.RegistryId))
                .ToListAsync(ct);
            var executedRefs = await _db.ExecutedPublicEntities.AsNoTracking()
                .Where(e => ids.Contains(e.DocumentId))
                .Select(e => new PortalRegistryRef(
                    e.DocumentId, e.RegistryId, e.EntityNature, e.EntityName, e.EntityBranch))
                .ToListAsync(ct);
            // صفة «الجهة العامة متدخلة»: الجهة المتدخلة تُعرض ضمن جهات الملف في البوابة.
            var intervenerRefs = await _db.IntervenerPublicEntities.AsNoTracking()
                .Where(i => ids.Contains(i.DocumentId))
                .Select(i => new PortalRegistryRef(
                    i.DocumentId, i.RegistryId, PartyNatureCatalog.PublicEntity, i.Name, i.Branch))
                .ToListAsync(ct);

            var baseLookup = baseNumbers.ToLookup(b => b.DocumentId);
            var applicantLookup = applicantRefs.ToLookup(a => a.DocumentId);
            var executedLookup = executedRefs.ToLookup(e => e.DocumentId);
            var intervenerLookup = intervenerRefs.ToLookup(e => e.DocumentId);
            items = items
                .Select(i => i with
                {
                    BaseNumbers = baseLookup[i.Id].ToList(),
                    ApplicantEntities = applicantLookup[i.Id].Concat(intervenerLookup[i.Id]).ToList(),
                    ExecutedEntities = executedLookup[i.Id].ToList(),
                })
                .ToList();
        }

        return (total, items);
    }

    public async Task<List<DocumentListRow>> ExportScopedAsync(
        IReadOnlyCollection<int> entryIds, string? query, string? status, CancellationToken ct = default,
        string? generalEntitySide = null)
    {
        // إسقاط صف القائمة نفسه (P3-04d) بدل تحميل الشجرة الكاملة: السقف يحكم عدد
        // الصفوف، لكن الذاكرة لكل صف تنخفض من عشرات الكيلوبايتات إلى حقول البطاقة،
        // وتُستكمل الأطراف/الإجراءات بقراءات دفعية مفهرسة.
        var rows = await ApplyGeneralEntitySideFilter(
                ScopedQuery(entryIds, query, status), generalEntitySide)
            .OrderByDescending(d => d.CreatedAt)
            .Select(DocumentListRowProjection.Selector)
            .ToListAsync(ct);

        await DocumentListRowProjection.LoadChildrenAsync(_db, rows, ct);
        return rows;
    }

    public Task<int> CountScopedAsync(
        IReadOnlyCollection<int> entryIds, string? query, string? status, CancellationToken ct = default,
        string? generalEntitySide = null)
        => ApplyGeneralEntitySideFilter(ScopedQuery(entryIds, query, status), generalEntitySide)
            .CountAsync(ct);

    /// <summary>
    /// فلتر صفة الجهة العامة (اختياري — فلتر «مرمم» في بوابة المندوبين): الفارغ/الأبيض =
    /// بلا فلتر، وأي قيمة خارج <see cref="GeneralEntitySideCatalog.ValidSides"/> تُرفض
    /// (400 عبر معالج الأخطاء العام) بدل السقوط الصامت. شرط مساوة قابل للترجمة في EF.
    /// </summary>
    private static IQueryable<Document> ApplyGeneralEntitySideFilter(
        IQueryable<Document> q, string? generalEntitySide)
    {
        var side = GeneralEntitySideCatalog.NormalizeFilter(generalEntitySide);
        return side is null ? q : q.Where(d => d.GeneralEntitySide == side);
    }

    /// <inheritdoc />
    public async Task<PortalScopeResolution?> ResolveForUserAsync(int userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking()
            .Include(u => u.PortalGroup).ThenInclude(g => g!.Entries)
            .Include(u => u.PortalEntry).ThenInclude(e => e!.Group)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null || user.Role != UserRole.EntityManager)
            return null;

        // أسبقية القيد على الهوية: أي مستخدم يحمل الحقلين (بيانات قديمة/ترحيل سابق)
        // يُقيَّد بأضيق نطاق — لا يتوسّع إلى كل قيود الهوية. الكتابة الجديدة تمنع
        // الجمع أصلًا (`EntityDelegateService`: نطاق واحد فقط).
        if (user.PortalEntryId.HasValue && user.PortalEntry is not null)
        {
            var entry = user.PortalEntry;
            var active = entry.Status == EntityStatusCatalog.Final
                && !entry.NeedsReview && entry.IsActive;
            return new PortalScopeResolution(
                "entry", entry.GroupId, entry.Group.CanonicalName, entry.Group.EntityType,
                active
                    ? new List<(int, string, string, bool)> { (entry.Id, entry.Governorate, entry.BranchName, true) }
                    : Array.Empty<(int, string, string, bool)>());
        }

        if (user.PortalGroupId.HasValue && user.PortalGroup is not null)
        {
            var group = user.PortalGroup;
            return new PortalScopeResolution(
                "group", group.Id, group.CanonicalName, group.EntityType,
                group.Entries
                    .Where(e => e.Status == EntityStatusCatalog.Final && !e.NeedsReview && e.IsActive)
                    .OrderBy(e => e.Governorate, PortalScopeOrdering.ArabicDisplay)
                    .ThenBy(e => e.BranchName, PortalScopeOrdering.ArabicDisplay)
                    .Select(e => (e.Id, e.Governorate, e.BranchName, e.IsActive))
                    .ToList());
        }

        // بلا نطاق مضبوط: نطاق فارغ صريح — لا يرى المندوب شيئًا.
        return new PortalScopeResolution("group", 0, string.Empty, PublicEntityTypeCatalog.Ministry,
            Array.Empty<(int, string, string, bool)>());
    }

    /// <summary>
    /// تفويض إلى <see cref="DocumentPartySearch"/> (المصدر الوحيد لبحث الأطراف) مع بقاء
    /// نطاق المندوب في <see cref="ScopedQuery"/>. لا يعتمد على `SearchText` وحده لأنه
    /// يُقصّ عند 1000 حرف. لقطات الاستئناف لا تُبحث مباشرة هنا (`includeAppeals: false`):
    /// `SearchText` يغطيها في البوابة، بخلاف قوائم المحامين.
    /// </summary>
    private IQueryable<Document> ApplyScopedPersonNameSearch(IQueryable<Document> q, string term)
        => DocumentPartySearch.Apply(q, _db, term, includeExecutedFamily: true, includeAppeals: false);

    // ── مساعدات خاصة ──

    /// <summary>
    /// بناء الاستعلام المقيّد بالفلاتر — يُترجم إلى SQL كاملًا.
    /// صرامة فلتر الحالة ضد المصدر الوحيد (`ExecutionStatusCatalog.IsValidPortalFilter`):
    /// التقليم أولًا ثم رفض الغريب (`ArgumentException` → `400`) بدل السقوط الصامت.
    /// الفروع الخمسة مرآة حرفية للمصنّف `GetPortalStatsQueryHandler.ClassifyPortalBucket` (عبر ثوابت
    /// الكتالوج نفسها — التركيب مكرر لتعذّر ترجمة استدعاءات الدوال في SQL):
    /// - «منفذ» = `IsExecuted` (تسوية/إنابة/مسترد/جبريا غير جزئي) — «منفذ جبريا +
    ///   منفذ جزئيا» متداول دائمًا بقرار المالك (كلوحة المدير وآلة الحالات).
    /// - «تحت رفع» = مسودة بلا حالة فقط.
    /// - «متداول» = مقيد بلا حالة، أو جبريا-جزئي، أو أي حالة غير مصنّفة (إرثية) —
    ///   الطيّ هنا وفي المصنّف معًا (قرار المالك) فلا عدّاد بلا فلتر مطابق.
    /// </summary>
    private IQueryable<Document> ScopedQuery(IReadOnlyCollection<int> entryIds, string? query, string? status)
    {
        // نسخة محلية ليُترجم Contains ضمن شجرة التعبير.
        var ids = entryIds.ToList();

        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        if (!ExecutionStatusCatalog.IsValidPortalFilter(status))
            throw new ArgumentException("قيمة فلتر الحالة غير صالحة");

        var q = _db.Documents.AsNoTracking()
            .Where(d => !d.IsDeleted)
            // الشطب في النظامين معًا: `ExecStatus` لطالبة التنفيذ و`ExecutedStatus`
            // لعائلة «منفذ عليه/عرض وايداع» (H1) — مطابقة قائمة المحامين حرفيًا.
            .Where(d => d.ExecStatus != ExecutionStatusCatalog.StateStruckOff
                && d.ExecutedStatus != ExecutedStatusCatalog.StruckOff)
            .Where(ScopePredicate(ids));

        var term = query?.Trim();
        // `PB-001`: البلوب مطبَّع — تُطبَّع الكلمة (البند الوحيد هنا).
        if (!string.IsNullOrWhiteSpace(term))
            q = ApplyScopedPersonNameSearch(q, term);

        if (status != null)
        {
            // طرف «منفذ عليه/إيداع» تُشتق حالته من `ExecutedStatus` لا `ExecStatus`
            // (نفس أسبقية `DocumentStatusResolver`) — وإلا ظهر شاره «منفذ» تحت «متداول».
            if (status == ExecutionStatusCatalog.ExecutedFilter)
                q = q.Where(d => d.ExecStatus == ExecutionStatusCatalog.ExecutedBySettlement
                    || d.ExecStatus == ExecutionStatusCatalog.DelegationExecuted
                    || d.ExecStatus == ExecutionStatusCatalog.Recovered
                    || d.ExecStatus == ExecutionStatusCatalog.PrecautionaryExecuted
                    || (d.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                        && (d.ExecSubStatus == null
                            || d.ExecSubStatus != ExecutionStatusCatalog.SubPartiallyExecuted))
                    || ((d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                            || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
                        && d.ExecutedStatus == ExecutedStatusCatalog.Executed));
            else if (status == ExecutionStatusCatalog.Deferred)
                q = q.Where(d => d.ExecStatus == ExecutionStatusCatalog.Deferred
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Executed
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Deposit);
            else if (status == ExecutionStatusCatalog.ReferredToStart)
                q = q.Where(d => d.ExecStatus == ExecutionStatusCatalog.ReferredToStart
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Executed
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Deposit);
            else if (status == ExecutionStatusCatalog.DraftFilter)
                q = q.Where(d => d.IsDraft && string.IsNullOrEmpty(d.ExecStatus)
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Executed
                    && d.GeneralEntitySide != GeneralEntitySideCatalog.Deposit);
            else if (status == ExecutionStatusCatalog.StateCirculating)
                q = q.Where(d =>
                    !((d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                            || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
                        && d.ExecutedStatus == ExecutedStatusCatalog.Executed)
                    && (((d.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                            || d.GeneralEntitySide == GeneralEntitySideCatalog.Deposit)
                        && string.IsNullOrWhiteSpace(d.ExecutedStatus))
                        || (!d.IsDraft && string.IsNullOrEmpty(d.ExecStatus))
                        || (d.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                            && d.ExecSubStatus == ExecutionStatusCatalog.SubPartiallyExecuted)
                        || (!string.IsNullOrEmpty(d.ExecStatus)
                            && d.ExecStatus != ExecutionStatusCatalog.ExecutedBySettlement
                            && d.ExecStatus != ExecutionStatusCatalog.DelegationExecuted
                            && d.ExecStatus != ExecutionStatusCatalog.Recovered
                            && d.ExecStatus != ExecutionStatusCatalog.ExecutedForcibly
                            && d.ExecStatus != ExecutionStatusCatalog.Deferred
                            && d.ExecStatus != ExecutionStatusCatalog.PrecautionaryExecuted
                            && d.ExecStatus != ExecutionStatusCatalog.ReferredToStart)));
        }

        return q;
    }

    // ── إحصاءات الجهة (المرحلة 4) — قاعدة أساس موحّدة لكل الاستعلامات الإحصائية ──

    /// <summary>
    /// نقطة انطلاق الاستعلامات الإحصائية: يستبعد المشطوب دائمًا في النظامين
    /// (`ExecStatus` و`ExecutedStatus` — مطابقًا للقائمة) فوق مسند الرؤية الموحد؛
    /// والحذف المنطقي يُستبعد آليًا بعامل الاستعلام العام.
    /// </summary>
    private IQueryable<Document> StatsBase(List<int> ids)
        => _db.Documents.AsNoTracking()
            .Where(d => d.ExecStatus != ExecutionStatusCatalog.StateStruckOff
                && d.ExecutedStatus != ExecutedStatusCatalog.StruckOff)
            .Where(ScopePredicate(ids));

    /// <inheritdoc />
    public Task<List<DateTime>> ListCreatedDatesAsync(IReadOnlyCollection<int> entryIds, CancellationToken ct = default)
    {
        var ids = entryIds.ToList();
        return StatsBase(ids)
            .Select(d => d.CreatedAt)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<List<PortalAmountRow>> ListAmountRowsAsync(IReadOnlyCollection<int> entryIds, CancellationToken ct = default)
    {
        var ids = entryIds.ToList();
        return await StatsBase(ids)
            .Select(d => new PortalAmountRow(
                d.Id,
                d.IsDraft,
                d.ExecStatus,
                d.ExecSubStatus,
                d.SourceDelegationId,
                d.ContractTypeSelector,
                d.Currency,
                d.AmountNumeric,
                d.Currency2,
                d.Amount2Numeric,
                d.Currency3,
                d.Amount3Numeric,
                d.InclusionCurrency,
                d.InclusionAmountNumeric,
                d.InclusionCurrency2,
                d.InclusionAmount2Numeric,
                d.InclusionCurrency3,
                d.InclusionAmount3Numeric,
                d.GeneralEntitySide,
                d.ExecutedStatus))
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<Dictionary<int, int>> CountDocsPerEntryAsync(IReadOnlyCollection<int> entryIds, CancellationToken ct = default)
    {
        var ids = entryIds.ToList();

        // ارتباطات طرف الطالب: قيد نهائي ضمن النطاق على ملف داخل النطاق.
        var applicantPairs = await StatsBase(ids)
            .SelectMany(d => d.ApplicantPublicEntities
                .Where(a => a.RegistryId != null && a.Registry != null
                    && a.Registry.Status == EntityStatusCatalog.Final
                    && !a.Registry.NeedsReview
                    && ids.Contains(a.RegistryId.Value))
                .Select(a => new { DocId = a.DocumentId, EntryId = a.RegistryId!.Value }))
            .ToListAsync(ct);

        // ارتباطات طرف المنفذ (جهة عامة فقط).
        var executedPairs = await StatsBase(ids)
            .SelectMany(d => d.ExecutedPublicEntities
                .Where(e => e.EntityNature == PartyNatureCatalog.PublicEntity
                    && e.RegistryId != null && e.Registry != null
                    && e.Registry.Status == EntityStatusCatalog.Final
                    && !e.Registry.NeedsReview
                    && ids.Contains(e.RegistryId.Value))
                .Select(e => new { DocId = e.DocumentId, EntryId = e.RegistryId!.Value }))
            .ToListAsync(ct);

        // ارتباطات صفة «الجهة العامة متدخلة»: الجهة المتدخلة والأطراف الأصلية العامة.
        var intervenerEntityPairs = await StatsBase(ids)
            .SelectMany(d => d.IntervenerPublicEntities
                .Where(i => i.RegistryId != null && i.Registry != null
                    && i.Registry.Status == EntityStatusCatalog.Final
                    && !i.Registry.NeedsReview
                    && ids.Contains(i.RegistryId.Value))
                .Select(i => new { DocId = i.DocumentId, EntryId = i.RegistryId!.Value }))
            .ToListAsync(ct);

        var intervenerPartyPairs = await StatsBase(ids)
            .SelectMany(d => d.IntervenerParties
                .Where(p => p.PartyNature == PartyNatureCatalog.PublicEntity
                    && p.RegistryId != null && p.Registry != null
                    && p.Registry.Status == EntityStatusCatalog.Final
                    && !p.Registry.NeedsReview
                    && ids.Contains(p.RegistryId.Value))
                .Select(p => new { DocId = p.DocumentId, EntryId = p.RegistryId!.Value }))
            .ToListAsync(ct);

        // تمييز أزواج (ملف×قيد): الملف نفسه بتكرار صفوف لنفس القيد يُعدّ مرة واحدة،
        // بينما يُحتسب تحت كل قيد مختلف ارتبط به فعليًا (توزيع ارتباط لا تجزئة حصرية).
        var distinctPairs = applicantPairs.Concat(executedPairs)
            .Concat(intervenerEntityPairs).Concat(intervenerPartyPairs).Distinct();
        var counts = new Dictionary<int, int>();
        foreach (var pair in distinctPairs)
            counts[pair.EntryId] = counts.TryGetValue(pair.EntryId, out var n) ? n + 1 : 1;
        return counts;
    }

    /// <inheritdoc />
    public async Task<(int Pending, int Closed)> AppealsBreakdownAsync(IReadOnlyCollection<int> entryIds, CancellationToken ct = default)
    {
        var ids = entryIds.ToList();
        // لا توجد مجموعة تنقل من الملف إلى استئنافاته؛ الجمع يدوي بفاصل صريح يُترجم إلى SQL.
        var statuses = await
            (from appeal in _db.DocumentAppeals.AsNoTracking()
             join document in StatsBase(ids)
                 on appeal.DocumentId equals document.Id
             select appeal.Status)
            .ToListAsync(ct);

        // المغلق بمجموعة صريحة (محسوم/مشطوب) — أي قيمة مستقبلية غير معروفة
        // تُحتسب معلّقة (ظاهرة تستدعي المعالجة) بدل دفنها صامتًا في المغلق.
        int pending = 0, closed = 0;
        foreach (var status in statuses)
        {
            if (status == AppealStatusCatalog.Decided || status == AppealStatusCatalog.StruckOff) closed++;
            else pending++;
        }
        return (pending, closed);
    }
}
