using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public partial class StatisticsRepository
{
    /// <summary>عدّادات حالة الرصيد لحجوز «احتياطية» عند نهاية الفترة (تحت رفع/متداول/منفذ).</summary>
    private readonly record struct PrecautionaryStatusCounts(int Draft, int Circulating, int Executed);

    public async Task<DashboardStatsDto> GetDashboardStatsAsync(int? branchId, CancellationToken ct = default,
        int? ownerSectionId = null, bool fullAccess = true)
    {
        // الملفات المشطوبة (وضع «منفذ عليه») مستثناة من الإحصائيات كما هي مستثناة من
        // القوائم والتصدير؛ سجلها الوحيد هو صفحة «الملفات المشطوبة».
        var q = InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff);

        // كل العدادات والمبالغ تُجمَّع في SQL (W8b): لا تُحمَّل صفوف المستندات إلى
        // الذاكرة للجمع، فتاريخ اللوحة غير محدود بعدد الملفات. الدلالات مطابقة حرفيًا
        // للنسخة السابقة: المصرفي من Amount* والعادي من Inclusion*، والمسودة والمناب
        // مستثنيان من المبالغ، والمحصّل يستثني المناب فقط.
        var totals = await q
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Drafts = g.Count(d => d.IsDraft && string.IsNullOrEmpty(d.ExecStatus)),
                Executed = g.Count(d => d.ExecStatus == ExecutionStatusCatalog.ExecutedBySettlement
                    || d.ExecStatus == ExecutionStatusCatalog.DelegationExecuted
                    || d.ExecStatus == ExecutionStatusCatalog.Recovered
                    // «منفذ» الاحتياطية حالة ختامية: تدخل «المنفذ» هنا كي يبقى تفريق اللوحة
                    // (المجموع = تحت رفع + منفذ + تريث + متداول) تامًّا؛ وتفصيل بطاقتها في
                    // إحصاءات نهاية الفترة (ManagerStatsDto) مستقل.
                    || d.ExecStatus == ExecutionStatusCatalog.PrecautionaryExecuted
                    || (d.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                        // FR-004: صيغة صريحة آمنة لـ NULL (مرآة القوائم H4) — الجزئي مطابقة
                        // تامة فقط، وNULL منفذ كامل؛ بلا اعتماد على منطق SQL الثلاثي المتفاوت بين المزودين.
                        && (d.ExecSubStatus == null
                            || d.ExecSubStatus != ExecutionStatusCatalog.SubPartiallyExecuted))),
                Deferred = g.Count(d => d.ExecStatus == ExecutionStatusCatalog.Deferred),
                Active = g.Count(d => (string.IsNullOrEmpty(d.ExecStatus) && !d.IsDraft)
                    || (d.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                        && d.ExecSubStatus == ExecutionStatusCatalog.SubPartiallyExecuted)),
                TotalAmount = g.Sum(d => d.IsDraft || d.SourceDelegationId != null
                    ? 0m
                    : d.ContractTypeSelector != null && (d.ContractTypeSelector.Trim() == ContractTypeCatalog.Ordinary
                            || d.ContractTypeSelector.Trim() == ContractTypeCatalog.Precautionary)
                        ? d.InclusionAmountNumeric
                        : d.AmountNumeric),
                TotalCollectedAmount = g.Sum(d => d.SourceDelegationId != null
                    ? 0m
                    : d.CollectedAmount ?? 0m),
            })
            .FirstOrDefaultAsync(ct);

        // عدّ المقترضين المتميزين في SQL بنفس دلالة الدمج السابقة: الاسم غير الفارغ،
        // والعائلة الفارغة/الغائبة تُعامل "" فلا ينهار كل الصفوف في تجميع NULL واحد.
        var borrowers = await q
            .Where(d => d.BorrowerName != null && d.BorrowerName != string.Empty)
            .Select(d => (d.BorrowerName ?? string.Empty) + "-" + (d.BorrowerFamily ?? string.Empty))
            .Distinct()
            .CountAsync(ct);

        return new DashboardStatsDto(
            TotalDocuments: totals?.Total ?? 0,
            TotalDrafts: totals?.Drafts ?? 0,
            TotalExecuted: totals?.Executed ?? 0,
            TotalDeferred: totals?.Deferred ?? 0,
            TotalActive: totals?.Active ?? 0,
            TotalBorrowers: borrowers,
            TotalAmount: totals?.TotalAmount ?? 0m,
            TotalCollectedAmount: totals?.TotalCollectedAmount ?? 0m);
    }

    public async Task<List<MonthlyStatDto>> GetMonthlyStatsAsync(int? branchId, CancellationToken ct = default,
        int? ownerSectionId = null, bool fullAccess = true)
    {
        // شهر الملف هو تاريخ قيده؛ وإن لم يُقيد بعد (تحت رفع) فيُحسب بشهر إدخاله.
        // الملفات المشطوبة مستثناة لتوافق الشهري مع القوائم والتصدير.
        // قراءة عمودين فقط ثم تجميع محلي — قياس W8b أثبت أن تجميع SQL هنا يبطئ
        // (استعلامان ومسح احتياطي إضافي)، بخلاف اللوحة والفروع حيث الأثر كبير.
        var dates = await InOwnerScope(_db.Documents.AsNoTracking(), ownerSectionId, fullAccess)
            .Where(d => branchId == null || d.BranchId == branchId)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .Select(d => new
            {
                RegDateParsed = d.RegistrationDate != null ? d.RegistrationDate.DateParsed : null,
                InterventionDate = d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener ? d.InterventionDate : null,
                d.CreatedAt,
            })
            .ToListAsync(ct);

        return GroupMonths(dates.Select(x => x.InterventionDate ?? x.RegDateParsed ?? LocalDateOf(x.CreatedAt)));
    }

    public async Task<List<BranchSummaryDto>> GetBranchesSummaryAsync(CancellationToken ct = default)
    {
        // تجميع الفروع في SQL (W8b): العدد والمسودات والمبلغ لكل فرع تُحسب في القاعدة
        // بدل تحميل كل صفوف المستندات إلى الذاكرة. المبلغ يقرأ مجموعة واحدة حسب نوع
        // السند (مصرفي = Amount*، عادي = Inclusion*) ويستثني المسودة والمناب — كما كان.
        var grouped = await _db.Documents.AsNoTracking()
            .Where(d => d.BranchId != null)
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .GroupBy(d => d.BranchId!.Value)
            .Select(g => new
            {
                BranchId = g.Key,
                Total = g.Count(),
                Drafts = g.Count(d => d.IsDraft),
                Amount = g.Sum(d => d.IsDraft || d.SourceDelegationId != null
                    ? 0m
                    : d.ContractTypeSelector != null && (d.ContractTypeSelector.Trim() == ContractTypeCatalog.Ordinary
                            || d.ContractTypeSelector.Trim() == ContractTypeCatalog.Precautionary)
                        ? d.InclusionAmountNumeric
                        : d.AmountNumeric),
            })
            .ToListAsync(ct);

        var branches = await _db.Branches.AsNoTracking()
            .Select(b => new { b.Id, b.Name })
            .ToListAsync(ct);

        return branches
            .Select(b =>
            {
                var stat = grouped.FirstOrDefault(g => g.BranchId == b.Id);
                return new BranchSummaryDto(
                    b.Id,
                    b.Name,
                    stat?.Total ?? 0,
                    stat?.Drafts ?? 0,
                    stat?.Amount ?? 0);
            })
            .ToList();
    }

    public async Task<List<UserActivityDto>> GetUserActivityAsync(CancellationToken ct = default)
    {
        var grouped = await _db.Documents.AsNoTracking()
            .Where(d => d.ExecutedStatus != ExecutedStatusCatalog.StruckOff && d.ExecStatus != ExecutionStatusCatalog.StateStruckOff)
            .GroupBy(d => d.CreatedById)
            .Select(g => new
            {
                UserId = g.Key,
                Count = g.Count(),
            })
            .ToListAsync(ct);

        var users = await _db.Users.AsNoTracking()
            .Select(u => new { u.Id, u.Username, u.FullName })
            .ToListAsync(ct);

        return users
            .Select(u => new UserActivityDto(
                u.Username,
                u.FullName,
                grouped.FirstOrDefault(g => g.UserId == u.Id)?.Count ?? 0))
            .OrderByDescending(a => a.DocumentCount)
            .ToList();
    }

    /// <summary>
    /// صف خام لإحصاءات المدير/المحامي. فترة الملف تُحسب في SQL عبر PeriodDate:
    /// تاريخ القيد المحلول (DateParsed) أو تاريخ الإدخال عند غيابه،
    /// ولعائلة وضع «الجهة العامة منفذ عليها» (Executed + Deposit) من تاريخ ورود الاخطار.
    /// </summary>
    private sealed class ManagerStatRow
    {
        public bool IsDraft { get; set; }
        public string? ExecStatus { get; set; }
        public string? ExecSubStatus { get; set; }
        public string? GeneralEntitySide { get; set; }
        public string? ExecutedStatus { get; set; }
        public bool WasDepositExecuted { get; set; }
        public string? ContractTypeSelector { get; set; }
        /// <summary>نوع الحجز الاحتياطي (عادي/مصرفي) لتصنيف بطاقة «حجوز احتياطية».</summary>
        public string? PrecautionaryType { get; set; }
        public decimal AmountNumeric { get; set; }
        public string? Currency { get; set; }
        public decimal Amount2Numeric { get; set; }
        public string? Currency2 { get; set; }
        public decimal Amount3Numeric { get; set; }
        public string? Currency3 { get; set; }
        public decimal InclusionAmountNumeric { get; set; }
        public string? InclusionCurrency { get; set; }
        public decimal InclusionAmount2Numeric { get; set; }
        public string? InclusionCurrency2 { get; set; }
        public decimal InclusionAmount3Numeric { get; set; }
        public string? InclusionCurrency3 { get; set; }
        public decimal? CollectedAmount { get; set; }
        public decimal? CollectedAmount2 { get; set; }
        public decimal? CollectedAmount3 { get; set; }
        public string? CollectedCurrency { get; set; }
        public string? CollectedCurrency2 { get; set; }
        public string? CollectedCurrency3 { get; set; }
        public decimal? ExecutedRequiredAmount { get; set; }
        public string? ExecutedRequiredCurrency { get; set; }
        public decimal? ExecutedRequiredAmount2 { get; set; }
        public string? ExecutedRequiredCurrency2 { get; set; }
        public decimal? ExecutedRequiredAmount3 { get; set; }
        public string? ExecutedRequiredCurrency3 { get; set; }
        public decimal? ExecutedPaidAmount { get; set; }
        public string? ExecutedPaidCurrency { get; set; }
        public decimal? ExecutedPaidAmount2 { get; set; }
        public string? ExecutedPaidCurrency2 { get; set; }
        public decimal? ExecutedPaidAmount3 { get; set; }
        public string? ExecutedPaidCurrency3 { get; set; }
        /// <summary>المناب: يُعدّ في العدادات بلا مبالغ (نسخة من المنيب لا تُحسب مرتين).</summary>
        public int? SourceDelegationId { get; set; }
        /// <summary>مجموع بدل المبيع لإنابات الملف المنفذة (تُضاف لسلة «منفذ جبريا» عند اعتباره منفذًا).</summary>
        public decimal? DelegationSalesAmount { get; set; }
        public DateTime PeriodDate { get; set; }
        /// <summary>حُسبت فترة الملف بتاريخ إدخاله لسقوط تاريخه المعتمد (وسم المصدر).</summary>
        public bool PeriodDateFromCreatedAt { get; set; }
        /// <summary>
        /// سبب الاحتياط لجهتي «منفذ عليها/إيداع»: غياب تاريخ ورود الإخطار (لا تعذّر تحليل تاريخ القيد —
        /// تاريخ القيد ليس التاريخ المعتمد لهاتين الجهتين أصلًا). يُستخدم لفصل العدّاد والتصريح الدقيق.
        /// </summary>
        public bool PeriodDateReceiptMissing { get; set; }
    }

}
