using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// لقطة حقول الحالة الخمسة للملف (قبل/بعد) — أساس مقارنة الانتقال وتسجيله.
/// تُلتقط قبل أي إسناد ثم تُقارن بعد اكتمال التغيير داخل معاملة الحفظ نفسها.
/// </summary>
public readonly record struct DocumentStatusSnapshot(
    bool IsDraft,
    string? ExecStatus,
    string? ExecSubStatus,
    string? ExecutedStatus,
    string? Side,
    int? SourceDelegationId)
{
    public static DocumentStatusSnapshot Capture(Document document) => new(
        document.IsDraft,
        document.ExecStatus,
        document.ExecSubStatus,
        document.ExecutedStatus,
        document.GeneralEntitySide,
        document.SourceDelegationId);

    public DocumentStatsClassification Classify() => DocumentStatsBucketClassifier.Classify(
        IsDraft, ExecStatus, ExecSubStatus, Side, ExecutedStatus, SourceDelegationId);

    /// <summary>هل تغيّر أي حقل من حقول الحالة (بما فيه المسودة والصفة والإنابة)؟</summary>
    public bool HasStatusChange(DocumentStatusSnapshot after) =>
        IsDraft != after.IsDraft
        || !string.Equals(ExecStatus ?? string.Empty, after.ExecStatus ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(ExecSubStatus ?? string.Empty, after.ExecSubStatus ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(ExecutedStatus ?? string.Empty, after.ExecutedStatus ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(Side ?? string.Empty, after.Side ?? string.Empty, StringComparison.Ordinal)
        || SourceDelegationId != after.SourceDelegationId;
}

/// <summary>خيارات كتابة صف تاريخ الحالة الواحد.</summary>
public sealed record DocumentStatusHistoryWrite(
    DateTime? EffectiveDate,
    string Source = DocumentStatusHistorySourceCatalog.System,
    string Confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
    string? Reason = null,
    int? OccurrenceId = null,
    string? Details = null,
    int? SupersedesId = null)
{
    public static DocumentStatusHistoryWrite System(
        DateTime? effectiveDate,
        string confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
        string? reason = null,
        int? occurrenceId = null,
        string? details = null,
        int? supersedesId = null)
        => new(effectiveDate, DocumentStatusHistorySourceCatalog.System, confidence,
            reason, occurrenceId, details, supersedesId);

    public static DocumentStatusHistoryWrite Manual(
        DateTime? effectiveDate,
        string confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
        string? reason = null,
        int? occurrenceId = null,
        string? details = null)
        => new(effectiveDate, DocumentStatusHistorySourceCatalog.Manual, confidence,
            reason, occurrenceId, details);
}
