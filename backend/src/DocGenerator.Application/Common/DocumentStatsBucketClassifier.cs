using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>حالة ملف الإنابة من منظور الإحصاء (تفصيل إلزامي — خطة §2.7).</summary>
public enum DelegationStatsState
{
    /// <summary>ليس ملف إنابة.</summary>
    NotDelegated,

    /// <summary>إنابة جارية (بلا حالة): يُحتسب «متداولًا» بالعدد دون مبالغ.</summary>
    Active,

    /// <summary>مناب أُتمّت إنابته («منفذ إنابة»): يظهر في «إنابة منفذة» فقط.</summary>
    Executed,

    /// <summary>مناب مسترد («مسترد»): لا يضيف عدّادًا جديدًا.</summary>
    Recovered,

    /// <summary>تريث موروث من المنيب: لا يُحتسب في الإحصاء الرئيسي (المنيب هو المتريث).</summary>
    InheritedDeferred,

    /// <summary>حالة غير متوقعة على ملف مناب (محال/تسوية/جبري/غير معروفة) — وسم مراجعة.</summary>
    Anomalous,
}

/// <summary>
/// نتيجة تصنيف ملف واحد: السلّة + حالة الإنابة + هل يُحتسب في إحصائية نهاية الفترة.
/// </summary>
public readonly record struct DocumentStatsClassification(
    DocumentStatsBucket Bucket,
    DelegationStatsState Delegation,
    bool CountsInMainStats,
    bool IsAnomaly,
    bool IsLegacySide = false)
{
    public bool IsDelegation => Delegation != DelegationStatsState.NotDelegated;
}

/// <summary>
/// مصنّف سلّات الإحصاء الوحيد (خطة إحصاءات نهاية الفترة §1.3) — مصدر الحقيقة لكل
/// العدّادات والحركات. يُستدعى أيضًا من <see cref="PortalBucketClassifier"/> فلا تتفرّع
/// قواعد التصنيف بين البوابة والإحصاءات.
/// <para>
/// قواعد الأسبقية: المشطوب ← المناب ← جهة منفذ عليها/إيداع ← طالبة تنفيذ/ترميم/متدخلة.
/// لا سقوط صامت إلى «متداول»: أي قيمة حالة غير معروفة تُرجع <see cref="DocumentStatsBucket.Unknown"/>.
/// </para>
/// </summary>
public static class DocumentStatsBucketClassifier
{
    public static DocumentStatsClassification Classify(
        bool isDraft,
        string? execStatus,
        string? execSubStatus,
        string? generalEntitySide,
        string? executedStatus,
        int? sourceDelegationId = null)
    {
        var result = ClassifyCore(
            isDraft, execStatus, execSubStatus, generalEntitySide, executedStatus, sourceDelegationId);

        // صفوف قديمة بلا صفة: تُعامل «طالبة تنفيذ» مع وسم legacy (خطة §1.3 بند 0).
        return string.IsNullOrWhiteSpace(generalEntitySide)
            ? result with { IsLegacySide = true }
            : result;
    }

    private static DocumentStatsClassification ClassifyCore(
        bool isDraft,
        string? execStatus,
        string? execSubStatus,
        string? generalEntitySide,
        string? executedStatus,
        int? sourceDelegationId)
    {
        var side = string.IsNullOrWhiteSpace(generalEntitySide)
            ? GeneralEntitySideCatalog.Applicant
            : generalEntitySide!.Trim();
        var isDelegation = sourceDelegationId is not null;
        var delegated = isDelegation ? DelegationStatsState.Active : DelegationStatsState.NotDelegated;

        // القيم غير المعروفة للصفة: Unknown بلا محاولة تخمين عائلة.
        if (!GeneralEntitySideCatalog.ValidSides.Contains(side))
        {
            return new DocumentStatsClassification(
                DocumentStatsBucket.Unknown,
                isDelegation ? DelegationStatsState.Anomalous : DelegationStatsState.NotDelegated,
                CountsInMainStats: false,
                IsAnomaly: true);
        }

        // (1) المشطوب أولًا — بأي من حقلي الحالة، وقبل أي اعتبار آخر.
        if (ExecutedStatusCatalog.IsStruckOff(executedStatus)
            || execStatus == ExecutionStatusCatalog.StateStruckOff)
        {
            return new DocumentStatsClassification(
                DocumentStatsBucket.StruckOff,
                isDelegation ? DelegationStatsState.Anomalous : DelegationStatsState.NotDelegated,
                CountsInMainStats: false,
                IsAnomaly: false);
        }

        // (2) ملف الإنابة: حالته لا تُصنَّف كحالة المنيب.
        if (isDelegation)
        {
            if (string.IsNullOrWhiteSpace(execStatus))
            {
                // إنابة جارية: عمل قائم يُعدّ «متداولًا» بالعدد، ومبالغه مستبعدة من المجاميع.
                return Result(DocumentStatsBucket.Circulating, DelegationStatsState.Active, true);
            }

            if (execStatus == ExecutionStatusCatalog.DelegationExecuted)
                return Result(DocumentStatsBucket.Executed, DelegationStatsState.Executed, false);

            if (execStatus == ExecutionStatusCatalog.Recovered)
                return Result(DocumentStatsBucket.Executed, DelegationStatsState.Recovered, false);

            if (execStatus == ExecutionStatusCatalog.Deferred)
                return Result(DocumentStatsBucket.Deferred, DelegationStatsState.InheritedDeferred, false);

            if (execStatus == ExecutionStatusCatalog.ReferredToStart)
                return Result(DocumentStatsBucket.ReferredToStart, DelegationStatsState.Anomalous, false, anomaly: true);

            // أي حالة معروفة أخرى (تسوية/جبري/جزئي): تُصنَّف بسلّتها المقابلة مع وسم شذوذ،
            // ولا تدخل الإجمالي إن كانت سلّتها خارج الإجمالي أصلًا.
            var anomalous = ClassifyApplicantFamily(isDraft, execStatus, execSubStatus);
            return new DocumentStatsClassification(
                anomalous,
                DelegationStatsState.Anomalous,
                DocumentStatsBucketCatalog.CountsInEndOfPeriod(anomalous),
                IsAnomaly: true);
        }

        // (3) جهة منفذ عليها/عرض وايداع: حالتها من ExecutedStatus حصرًا.
        if (GeneralEntitySideCatalog.IsExecutedLike(side))
        {
            if (string.IsNullOrWhiteSpace(executedStatus))
                return Result(DocumentStatsBucket.Circulating, delegated, true);
            if (executedStatus == ExecutedStatusCatalog.Executed)
                return Result(DocumentStatsBucket.Executed, delegated, false);

            // أي قيمة أخرى غير فارغة (غير المشطوب المعالَج أعلاه) = Unknown، لا «متداول» صامت.
            return new DocumentStatsClassification(
                DocumentStatsBucket.Unknown, delegated, false, IsAnomaly: true);
        }

        // (4) عائلة طالبة التنفيذ (applicant/intervener/restoration).
        var bucket = ClassifyApplicantFamily(isDraft, execStatus, execSubStatus);
        return new DocumentStatsClassification(
            bucket,
            delegated,
            DocumentStatsBucketCatalog.CountsInEndOfPeriod(bucket),
            IsAnomaly: bucket == DocumentStatsBucket.Unknown);

        static DocumentStatsClassification Result(
            DocumentStatsBucket bucket, DelegationStatsState delegation, bool counts, bool anomaly = false)
            => new(bucket, delegation, counts, anomaly);
    }

    /// <summary>تصنيف عائلة «طالبة التنفيذ/الترميم/المتدخلة» — حالة التنفيذ أولًا ثم المسودة.</summary>
    private static DocumentStatsBucket ClassifyApplicantFamily(
        bool isDraft, string? execStatus, string? execSubStatus)
    {
        if (string.IsNullOrWhiteSpace(execStatus))
            return isDraft ? DocumentStatsBucket.Draft : DocumentStatsBucket.Circulating;

        if (execStatus == ExecutionStatusCatalog.ReferredToStart)
            return DocumentStatsBucket.ReferredToStart;

        if (execStatus == ExecutionStatusCatalog.Deferred)
            return DocumentStatsBucket.Deferred;

        if (execStatus == ExecutionStatusCatalog.ExecutedBySettlement)
            return DocumentStatsBucket.Executed;

        if (execStatus == ExecutionStatusCatalog.ExecutedForcibly)
        {
            if (execSubStatus == ExecutionStatusCatalog.SubPartiallyExecuted)
                return DocumentStatsBucket.Circulating;
            if (string.IsNullOrWhiteSpace(execSubStatus)
                || execSubStatus == ExecutionStatusCatalog.SubFullyExecuted)
                return DocumentStatsBucket.Executed;
            return DocumentStatsBucket.Unknown;
        }

        if (execStatus == ExecutionStatusCatalog.PrecautionaryExecuted)
            return DocumentStatsBucket.Executed;

        // «منفذ إنابة»/«مسترد» على غير المناب = شذوذ بيانات (لا سقوط إلى منفذ أو متداول).
        return DocumentStatsBucket.Unknown;
    }

    /// <summary>
    /// إسقاط عرض البوابة (سلاسل الفلاتر الحالية) فوق المصنّف نفسه، مع إبقاء سلوك البوابة
    /// القائم للحالات الشاذة (شارات العرض خارج نطاق هذه الخطة — §9): الحالة غير المعروفة
    /// على جهة منفذ عليها تبقى «منفذ»، وعلى عائلة الطالبة تبقى «متداول».
    /// </summary>
    public static string ClassifyPortalDisplay(
        bool isDraft,
        string? execStatus,
        string? execSubStatus,
        string? generalEntitySide = null,
        string? executedStatus = null,
        int? sourceDelegationId = null)
    {
        var classification = Classify(
            isDraft, execStatus, execSubStatus, generalEntitySide, executedStatus, sourceDelegationId);

        if (classification.Bucket != DocumentStatsBucket.Unknown)
            return ToPortalFilter(classification.Bucket);

        var side = string.IsNullOrWhiteSpace(generalEntitySide)
            ? GeneralEntitySideCatalog.Applicant
            : generalEntitySide!.Trim();
        if (GeneralEntitySideCatalog.IsExecutedLike(side))
            return ExecutionStatusCatalog.ExecutedFilter;

        // الحالات الشاذة على عائلة الطالبة: تُبقي شارة البوابة القائمة (منفذ) إن كانت
        // `IsExecuted` القديمة تعدّها منفذة (منفذ إنابة/مسترد على غير المناب) — لا تغيير
        // لشارات العرض في القوائم (خارج نطاق الخطة §9)؛ الإحصاءات وحدها تستخدم Unknown.
        if (ExecutionStatusCatalog.IsExecuted(execStatus, execSubStatus))
            return ExecutionStatusCatalog.ExecutedFilter;

        return ExecutionStatusCatalog.StateCirculating;
    }

    private static string ToPortalFilter(DocumentStatsBucket bucket) => bucket switch
    {
        DocumentStatsBucket.Draft => ExecutionStatusCatalog.DraftFilter,
        DocumentStatsBucket.Deferred => ExecutionStatusCatalog.Deferred,
        DocumentStatsBucket.Executed => ExecutionStatusCatalog.ExecutedFilter,
        DocumentStatsBucket.ReferredToStart => ExecutionStatusCatalog.ReferredToStart,
        DocumentStatsBucket.StruckOff => ExecutionStatusCatalog.StateStruckOff,
        _ => ExecutionStatusCatalog.StateCirculating,
    };
}
