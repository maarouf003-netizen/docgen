namespace DocGenerator.Application.DTOs;

/// <summary>
/// فرع للإدارة والعرض: مع الهاتف والمحافظة وحالة التفعيل وأعداد الاستخدام
/// (المستخدمون/المستندات المرتبطة) لاتخاذ قرار الحذف/التعطيل بصورة مطلعة.
/// </summary>
public record BranchDto(
    int Id,
    string Name,
    string Code,
    string? Address,
    string? Phone,
    string? Governorate,
    bool IsActive,
    int UserCount,
    int DocumentCount,
    long Version = 0);

/// <summary>
/// إحصاء اللوحة القديم (`GET /api/dashboard` — غير مستهلك من الواجهة الحالية التي تستخدم
/// `/stats/manager`): `TotalAmount`/`TotalCollectedAmount` يجمعان كل العملات في رقم واحد
/// (دلالة قديمة مختلطة العملات — تُبقى للتوافق حتى قرار الإزالة/الإصلاح). العدادات متوافقة
/// مع دلالات القوائم (`ExecSubStatus` الفارغ = منفذ كامل).
/// </summary>
public record DashboardStatsDto(
    int TotalDocuments,
    int TotalDrafts,
    int TotalExecuted,
    int TotalDeferred,
    int TotalActive,
    int TotalBorrowers,
    decimal TotalAmount,
    decimal TotalCollectedAmount);

/// <summary>
/// تذكير إجراء/ملاحظة مرتبط بمستند، مع تاريخ الاستحقاق المحسوب
/// (تاريخ أساس التذكير، وإن غاب فتاريخ الإجراء، وإن غاب فتاريخ الإنشاء — زائد المدة).
/// `DueDateSuspect` وسم جودة: تاريخ/مدة قديمة لا تُحلَّل فسقط الحساب إلى احتياط —
/// يُعرض للمستخدم موسومًا لا تاريخًا عاديًا.
/// </summary>
public record ReminderDto(
    int ActionId,
    int DocumentId,
    string? DocumentType,
    string? BorrowerName,
    string? BorrowerFather,
    string? BorrowerFamily,
    string ActionText,
    string? ActionDate,
    string? ReminderDuration,
    string? ReminderColor,
    DateTime DueDate,
    bool DueDateSuspect,
    /// <summary>اسم عرض الملف الموحّد (يشمل عائلة «منفذ عليها/عرض وايداع») — الواجهة تفضّله.</summary>
    string? DocumentLabel = null);

/// <summary>شهر إحصائي (تاريخ القيد، وإن غاب أو تعذّر تحليله فشهر الإدخال).</summary>
public record MonthlyStatDto(int Year, int Month, int Count);

/// <summary>
/// نطاق الفترة الزمنية في إحصاءات المدير:
/// عام = السنة الحالية، ربعي = الربع الحالي، شهري = الشهر الحالي.
/// </summary>
public enum StatsPeriod
{
    Yearly = 1,
    Quarterly = 2,
    Monthly = 3,
}

/// <summary>مبلغ مجمّع بعملة محددة (ليرة سورية / دولار أمريكي / يورو / «أخرى» لغير المعروفة)، بقيمة غير صفرية.</summary>
public record CurrencyAmountDto(string Currency, decimal Amount);

/// <summary>
/// توزيع حالة على نوعَي العقد (مصرفي/عادي) مع مبالغ كل نوع مجمّعة حسب العملة الفعلية.
/// كل ملف ذو مبلغين (المطالب به بعمله والمبلغ الثاني بعمله) يُسجَّل كل مبلغ في سلة عملته،
/// والسلات مرتبة ترتيبًا ثابتًا: ليرة سورية، دولار أمريكي، يورو (تُستبعد العملات صفرية القيمة).
/// </summary>
public record ManagerContractSplitDto(
    int BankingCount,
    int OrdinaryCount,
    List<CurrencyAmountDto> BankingAmounts,
    List<CurrencyAmountDto> OrdinaryAmounts);

/// <summary>
/// بطاقات إحصاءات المدير على الملفات المقيَّدة في نطاق الفترة.
/// إجمالي الملفات = متداول + تحت رفع + تريث (دون المنفذ).
/// مبالغ كل حالة (للصالح/تحت رفع/تريث) مجمّعة حسب العملة الفعلية ومفصولة مصرفي/عادي:
/// المتداول بطاقة مركبة عددها الكبير = Circulating + TradingAgainstCount وداخلها صفّا
/// «متداول للصالح» (CirculatingSplit) و«متداول للضد» (TradingAgainstCount + TradingAgainstAmounts
/// حيث المبالغ المطلوبة الثلاثة كلٌّ بعملتها)، وبطاقة «التريث» مفصولة مصرفي/عادي (DeferredSplit).
/// بطاقتا وضع «الجهة العامة منفذ عليها» معزولتان عن نظام «طالبة التنفيذ»:
/// «متداول للضد» = ملفات متداول فقط (المنفذ/المشطوب مستبعدان)،
/// «منفذ للضد» = ملفات منفذ فقط ومبلغها الذي دفعته الجهة العامة، وفترة البطاقتين من تاريخ ورود الاخطار.
/// صفة «عرض وايداع» تُحتسب «للصالح» كأسطر فرعية داخل بطاقتي متداول/منفذ:
/// DepositTradingCount = عدد ملفات العرض المتداولة، DepositExecutedCount + DepositExecutedAmount
/// = عدد ملفات العرض المنفذة ومجموع المبالغ المودعة بالليرة (وDepositExecutedAmounts فصلها لكل عملة)،
/// وفترة العرض من تاريخ ورود الاخطار أيضًا.
/// «منفذ للضد» مفصول لكل عملة (ExecutedAgainstAmounts) بموجب `BQ-029`؛ وحقلا `ExecutedAgainstAmount`
/// و`DepositExecutedAmount` هما سلة «ليرة سورية» فقط للتوافق (لا مجموعًا مختلطًا).
/// العملات خارج الثلاث المعروفة تُجمَّع في سلة «أخرى» مع تنبيه مراجعة بموجب `BQ-030`.
/// حقول الفترة توضح النطاق المعروض فعليًا على الخادم:
/// شهريًا: PeriodMonth مع PeriodYear، ربعيًا: PeriodQuarter مع PeriodYear، سنويًا: PeriodYear فقط.
/// </summary>
public record ManagerStatsDto(
    int TotalFiles,
    int Circulating,
    int Drafts,
    int Deferred,
    ManagerContractSplitDto CirculatingSplit,
    ManagerContractSplitDto DraftsSplit,
    ManagerContractSplitDto DeferredSplit,
    List<CurrencyAmountDto> TotalAmounts,
    List<CurrencyAmountDto> TradingAgainstAmounts,
    int SettledCount,
    decimal SettledCollected,
    List<CurrencyAmountDto> SettledCollectedAmounts,
    int ForcibleCount,
    decimal ForcibleCollected,
    List<CurrencyAmountDto> ForcibleCollectedAmounts,
    int TradingAgainstCount,
    int ExecutedAgainstCount,
    decimal ExecutedAgainstAmount,
    List<CurrencyAmountDto> ExecutedAgainstAmounts,
    int DepositTradingCount,
    int DepositExecutedCount,
    decimal DepositExecutedAmount,
    List<CurrencyAmountDto> DepositExecutedAmounts,
    int PeriodYear,
    int? PeriodQuarter,
    int? PeriodMonth,
    /// <summary>
    /// عدّاد «الملفات المسجلة» (حدث قيد خلال الفترة، غير المناب وغير المسودة) ومبالغها
    /// موزّعة حسب العملة وصفة الملف (خطة §2.2/§2.3).
    /// </summary>
    int RegisteredFiles,
    List<CurrencyAmountDto> RegisteredAmounts,
    ManagerRegisteredSplitDto? RegisteredSplit,
    /// <summary>الإنابات التي أُتمّت إنابتها داخل الفترة (عدد فقط بلا مبالغ — خطة §2.7).</summary>
    int DelegationExecutedCount,
    /// <summary>مجموع حركة التنفيذ الرئيسية (تسوية/جبري/للضد/إيداع) — لا يشمل المناب.</summary>
    int ExecutedTotal,
    /// <summary>كوهورت الدخول: كل الملفات غير المشطوبة التي دخلت الفترة (مثل «ملفاتي هذه السنة»).</summary>
    int AllFilesInPeriod,
    /// <summary>كل الملفات غير المشطوبة عند نهاية الفترة (حالة نهاية الفترة، بما فيها المناب والمنفذ).</summary>
    int InventoryFiles,
    /// <summary>عدد الملفات التي حُسبت حالتها تقديريًا لنقص التاريخ الفعّال.</summary>
    int ApproximateStateCount,
    /// <summary>هل الفترة تقديرية كليًا أو جزئيًا؟ (قبل تاريخ التفعيل أو لوجود حالات تقديرية).</summary>
    bool ApproximatePeriod,
    /// <summary>عدد الملفات بحالة غير معروفة عند نهاية الفترة (لا تدخل الإجمالي ولا المتداول).</summary>
    int UnknownStatusCount,
    /// <summary>
    /// إحصاء استئنافات المحامي في نطاق الفترة (للمحامي فقط عبر /stats/me):
    /// المنظورة حتى نهاية الفترة، والمحسومة للصالح/للضد والمشطوبة خلال الفترة.
    /// null عند غياب أي استئناف لِيُخفى البطاقة من اللوحة.
    /// </summary>
    AppealsStatsDto? Appeals = null,
    /// <summary>
    /// ملفات «محال الى البداية» (حركة الفترة): عدد + توزيع مصرفي/عادي (ReferredSplit)
    /// ومبالغها. خارج TotalFiles (خطة §1.2: الإجمالي = المتداول + تحت الرفع + التريث).
    /// </summary>
    int ReferredToStartCount = 0,
    ManagerContractSplitDto? ReferredSplit = null,
    /// <summary>
    /// وسم مصدر الفترة (سبب القيد فقط): عدد ملفات النطاق التي حُسبت بتاريخ إدخالها (CreatedAt)
    /// لغياب تاريخ قيدها أو تعذّر تحليله (DateParsed) — يُعرض معلنًا لا مدمجًا بصمت.
    /// لا يشمل جهتي «منفذ عليها/إيداع» عند غياب إخطار ورودهما (راجع `PeriodDateFromReceiptCount`).
    /// </summary>
    int PeriodDateFallbackCount = 0,
    /// <summary>
    /// وسم مصدر الفترة (سبب الإخطار فقط): عدد ملفات جهتي «منفذ عليها/إيداع» التي حُسبت بتاريخ
    /// إدخالها لغياب تاريخ ورود الإخطار (`FileReceiptDate`) — تاريخ القيد ليس تاريخهما المعتمد
    /// أصلًا، فيُفصل عدّاده وتصريحه عن سبب القيد أعلاه.
    /// </summary>
    int PeriodDateFromReceiptCount = 0,
    /// <summary>مبالغ «عرض وايداع» المتداولة (المعروض = ExecutedRequiredAmount ×3) حسب العملة.</summary>
    List<CurrencyAmountDto>? DepositTradingAmounts = null,
    /// <summary>
    /// تفصيل «المتداول» حسب الصفات الخمس (طالبة تنفيذ/طالبة ترميم/متدخلة/منفذ عليها/عرض وايداع)
    /// مع عدد كل صفة ومبالغها حسب العملة (خطة §2.1/§5.1؛ المناب بلا مبالغ).
    /// </summary>
    ManagerCirculatingSplitDto? CirculatingSideSplit = null,
    /// <summary>إحصاء «حجوز احتياطية» المستقل (null من خادم أقدم — توافق).</summary>
    ManagerPrecautionaryStatsDto? Precautionary = null);

/// <summary>عدد + مبالغ بعملاتها لنوع حجز احتياطي واحد (مصرفي/عادي).</summary>
public record PrecautionaryTypeStatsDto(int Count, List<CurrencyAmountDto> Amounts);

/// <summary>
/// إحصاء الحجوز الاحتياطية: المسجلة خلال الفترة (الرقم الكبير + تفصيل النوعين والمبالغ)،
/// وحالة الرصيد عند نهاية الفترة (تحت رفع/متداول/منفذ).
/// </summary>
public record ManagerPrecautionaryStatsDto(
    int RegisteredCount,
    PrecautionaryTypeStatsDto RegisteredBanking,
    PrecautionaryTypeStatsDto RegisteredOrdinary,
    int DraftCount,
    int CirculatingCount,
    int ExecutedCount);

/// <summary>عدادات بطاقة «الاستئنافات» في لوحة المحامي وفق فلاتر الفترة.</summary>
public record AppealsStatsDto(
    int PendingCount,
    int DecidedInFavor,
    int DecidedAgainst,
    /// <summary>الاستئنافات المشطوبة خلال الفترة (خطة §4.2).</summary>
    int StruckOffCount = 0);

/// <summary>توزيع «الملفات المسجلة» حسب الصفة الخمس: عدد + مبالغ كل صفة بعملاتها.</summary>
public record ManagerRegisteredSideDto(int Count, List<CurrencyAmountDto> Amounts);

/// <summary>تفصيل «الملفات المسجلة» حسب الصفة الخمس (خطة §2.3).</summary>
public record ManagerRegisteredSplitDto(
    ManagerRegisteredSideDto Applicant,
    ManagerRegisteredSideDto Restoration,
    ManagerRegisteredSideDto Intervener,
    ManagerRegisteredSideDto Executed,
    ManagerRegisteredSideDto Deposit);

/// <summary>تفصيل «المتداول» عند نهاية الفترة حسب الصفة الخمس (خطة §2.1/§5.1).</summary>
public record ManagerCirculatingSplitDto(
    ManagerRegisteredSideDto Applicant,
    ManagerRegisteredSideDto Restoration,
    ManagerRegisteredSideDto Intervener,
    ManagerRegisteredSideDto Executed,
    ManagerRegisteredSideDto Deposit);

/// <summary>مقياس الرسم الزمني (خطة §2.9): المسجلة/المنفذة/المتداولة شهريًا.</summary>
public enum StatsTrendMetric
{
    Registered = 1,
    Executed = 2,
    Circulating = 3,
}

/// <summary>نقطة شهرية في الرسم الزمني (`GET /api/stats/trend`).</summary>
public record MonthPointDto(int Year, int Month, int Count);

/// <summary>خيارات قائمة «إحصائيات محامي الفرع» (خطة §4.3).</summary>
public enum ManagerLawyerMetric
{
    All = 0,
    Circulating = 1,
    Draft = 2,
    Deferred = 3,
    Executed = 4,
    Appeals = 5,
}

/// <summary>نقطة زمنية داخل نطاق الفترة (شهر) لجدول محامي الفرع، مع وسم المصدر: ملفات النقطة المحسوبة بتاريخ إدخالها لغياب تاريخ قيدها أو تعذّر تحليله.</summary>
public record ManagerPeriodPointDto(int Year, int Month, int Count, int FromCreatedAtCount = 0);

/// <summary>
/// إحصاء محامي الفرع في نطاق الفترة،
/// مع توزيعه الشهري داخل النطاق (شهر واحد للفترة الشهرية، وثلاثة للربعية، واثنا عشر للسنوية).
/// </summary>
public record ManagerLawyerStatDto(
    int LawyerId,
    string LawyerName,
    int TotalCount,
    List<ManagerPeriodPointDto> Points);

public record BranchSummaryDto(
    int BranchId,
    string BranchName,
    int TotalDocuments,
    int TotalDrafts,
    decimal TotalAmount);

public record UserActivityDto(
    string Username,
    string FullName,
    int DocumentCount);
