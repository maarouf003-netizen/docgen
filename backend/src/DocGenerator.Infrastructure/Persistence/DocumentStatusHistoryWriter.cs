using System.Globalization;
using System.Text.Json;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>
/// الكاتب المركزي لسجل حالات الملف. يبني الصفوف من لقطات الحالة الخمسة، ويحوّل التاريخ
/// القانوني إلى تاريخ دمشق المحلي، ويقصّه إلى تاريخ دخول الملف عند الشذوذ (خطة ملحق أ.1).
/// <para>
/// لا يفتح معاملة ولا يستدعي <c>SaveChanges</c>: يُدرَج الصف داخل معاملة العملية، فيرى
/// المتصل الصف بعد حفظه أو يرتد مع ارتداد العملية. الاستعلامات تفلتر الصفوف المصحَّحة
/// (<c>SupersedesId IS NULL</c>) عند حساب الحالة as-of.
/// </para>
/// </summary>
public sealed class DocumentStatusHistoryWriter : IDocumentStatusHistoryWriter
{
    private readonly IRepository<DocumentStatusHistory> _history;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _timeZone;

    public DocumentStatusHistoryWriter(
        IRepository<DocumentStatusHistory> history,
        TimeProvider clock,
        TimeZoneInfo timeZone)
    {
        _history = history;
        _clock = clock;
        _timeZone = timeZone;
    }

    public DocumentStatusSnapshot Capture(Document document) => DocumentStatusSnapshot.Capture(document);

    public async Task<DocumentStatusHistory?> RecordTransitionAsync(
        Document document,
        DocumentStatusSnapshot before,
        DocumentStatusHistoryWrite write,
        CancellationToken ct = default)
    {
        var after = DocumentStatusSnapshot.Capture(document);
        if (!before.HasStatusChange(after))
            return null;

        return await InsertAsync(document, before, after, write, clampToEntry: true, ct);
    }

    public async Task RecordInitialTimelineAsync(Document document, CancellationToken ct = default)
    {
        var current = DocumentStatusSnapshot.Capture(document);
        var createdDate = DateOnly.FromDateTime(
            DocumentTemporal.ToLocalDate(document.CreatedAt, _timeZone));
        var hasStatus = !string.IsNullOrWhiteSpace(current.ExecStatus)
            || !string.IsNullOrWhiteSpace(current.ExecutedStatus);
        var empty = current with
        {
            IsDraft = document.IsDraft,
            ExecStatus = null,
            ExecSubStatus = null,
            ExecutedStatus = null,
        };

        if (document.IsDraft)
        {
            // مسودة بلا حالة أو مسودة ثم حالتها الأخرى: الصف الابتدائي عند الإنشاء.
            await InsertAsync(
                document, empty, empty with { IsDraft = true },
                DocumentStatusHistoryWrite.System(
                    document.CreatedAt, reason: "إنشاء الملف (مسودة)"),
                clampToEntry: false, ct);

            if (!hasStatus)
                return;
        }
        else
        {
            // الفترة الأساسية: متداول عند تاريخ الدخول (أو الإنشاء للمناب).
            var entryDate = current.SourceDelegationId is not null
                ? createdDate
                : DocumentStatsEntryDate.Resolve(document, _timeZone);
            await InsertAsync(
                document, empty, ActiveBase(current),
                DocumentStatusHistoryWrite.System(
                    entryDate.ToDateTime(TimeOnly.MinValue), reason: "دخول الملف إلى الإحصاء"),
                clampToEntry: false, ct);

            if (!hasStatus)
                return;
        }

        var legalDate = ResolveInitialStatusDate(document, current);
        await InsertAsync(
            document,
            document.IsDraft ? empty with { IsDraft = true } : ActiveBase(current),
            current,
            DocumentStatusHistoryWrite.System(
                legalDate.Date,
                legalDate.HasLegalDate
                    ? DocumentStatusHistoryConfidenceCatalog.Exact
                    : DocumentStatusHistoryConfidenceCatalog.Approximate,
                reason: "حالة الملف عند الإنشاء"),
            clampToEntry: true, ct);
    }

    private static DocumentStatusSnapshot ActiveBase(DocumentStatusSnapshot current) => current with
    {
        IsDraft = false,
        ExecStatus = ExecutionStatusCatalog.None,
        ExecSubStatus = null,
        ExecutedStatus = ExecutedStatusCatalog.None,
    };

    /// <summary>التاريخ القانوني لانتقال الحالة الحالية عند الإنشاء + هل هو مؤكد؟</summary>
    private static (DateTime? Date, bool HasLegalDate) ResolveInitialStatusDate(
        Document document, DocumentStatusSnapshot snapshot)
    {
        if (GeneralEntitySideCatalog.IsExecutedLike(snapshot.Side))
        {
            if (ExecutedStatusCatalog.IsStruckOff(snapshot.ExecutedStatus))
                return (document.StruckOffDate, document.StruckOffDate is not null);
            if (snapshot.ExecutedStatus == ExecutedStatusCatalog.Executed)
            {
                var date = snapshot.Side == GeneralEntitySideCatalog.Deposit
                    ? document.ExecutedDepositDate
                    : document.ExecutedExecutionDate;
                return (date, date is not null);
            }
            return (null, false);
        }

        var status = snapshot.ExecStatus;
        if (status == ExecutionStatusCatalog.ExecutedBySettlement)
        {
            var parsed = TryParse(document.BaraetDate);
            return (parsed, parsed is not null);
        }
        if (status == ExecutionStatusCatalog.ExecutedForcibly)
        {
            var transfer = snapshot.ExecSubStatus == ExecutionStatusCatalog.SubFullyExecuted
                ? document.ForcibleTransferDate
                : null;
            var parsed = transfer ?? TryParse(document.ForcedExecutionDate);
            return (parsed, parsed is not null);
        }
        if (status == ExecutionStatusCatalog.Deferred)
        {
            var parsed = TryParse(document.TarithDate);
            return (parsed, parsed is not null);
        }
        if (status == ExecutionStatusCatalog.ReferredToStart)
        {
            var parsed = document.StartReferralDate ?? document.NoFundsDemandDate;
            return (parsed, parsed is not null);
        }
        if (status == ExecutionStatusCatalog.StateStruckOff
            || snapshot.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
            return (document.StruckOffDate, document.StruckOffDate is not null);
        if (status == ExecutionStatusCatalog.PrecautionaryExecuted)
            return (document.PrecautionaryExecutionDate, document.PrecautionaryExecutionDate is not null);
        if (status == ExecutionStatusCatalog.DelegationExecuted)
        {
            var parsed = document.SourceDelegation?.ReturnDate;
            return (parsed, parsed is not null);
        }
        if (status == ExecutionStatusCatalog.Recovered)
            return (null, false);

        return (null, false);
    }

    private async Task<DocumentStatusHistory> InsertAsync(
        Document document,
        DocumentStatusSnapshot before,
        DocumentStatusSnapshot after,
        DocumentStatusHistoryWrite write,
        bool clampToEntry,
        CancellationToken ct)
    {
        var effective = DocumentTemporal.EffectiveLocalDate(write.EffectiveDate, _clock, _timeZone);
        var confidence = write.Confidence;
        var entry = DocumentStatsEntryDate.Resolve(document, _timeZone);

        if (write.EffectiveDate is null)
            confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;

        // تاريخ قانوني سابق لتاريخ الدخول = شذوذ: يُقصّ إلى الدخول ويُوسم تقديريًا (ملحق أ.1).
        if (clampToEntry && effective < entry)
        {
            effective = entry;
            confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        var entity = new DocumentStatusHistory
        {
            DocumentId = document.Id,
            EffectiveDate = effective,
            RecordedAt = now,
            FromBucket = before.HasStatusChange(after)
                ? DocumentStatsBucketCatalog.Key(before.Classify().Bucket)
                : null,
            ToBucket = DocumentStatsBucketCatalog.Key(after.Classify().Bucket),
            FromExecStatus = before.ExecStatus,
            ToExecStatus = after.ExecStatus,
            FromExecSubStatus = before.ExecSubStatus,
            ToExecSubStatus = after.ExecSubStatus,
            FromExecutedStatus = before.ExecutedStatus,
            ToExecutedStatus = after.ExecutedStatus,
            Side = after.Side,
            SourceDelegationId = after.SourceDelegationId,
            Source = write.Source,
            Confidence = confidence,
            OccurrenceId = write.OccurrenceId,
            SupersedesId = write.SupersedesId,
            Reason = write.Reason,
            Details = write.Details ?? DocumentStatusHistoryDetails.Build(document, after),
            CreatedAt = now,
            UpdatedAt = now,
        };

        await _history.AddAsync(entity, ct);
        return entity;
    }

    /// <summary>يحلّل تاريخًا نصيًا حرًا؛ النص غير الصالح يُعامل كغياب تاريخ (approximate).</summary>
    private static DateTime? TryParse(string? raw) => DocumentTemporal.TryParseFreeDate(raw);
}

/// <summary>
/// لقطة مبالغ الحدث المبسطة (خطة §2.8): تُحفظ عند الانتقال لتبقى مبالغ الفترة كما كانت
/// ولا تتبدل بتعديل لاحق. مفاتيح ثابتة (تجمع بعملاتها) فقط عند وجود قيمة غير صفرية.
/// </summary>
internal static class DocumentStatusHistoryDetails
{
    internal static string? Build(Document document, DocumentStatusSnapshot after)
    {
        // مبالغ المناب مستبعدة من كل المجاميع (خطة §2.8) — لا لقطة مبالغ له.
        if (after.SourceDelegationId is not null)
            return null;

        var values = new Dictionary<string, string>();

        if (after.Classify().Bucket == DocumentStatsBucket.Executed)
        {
            Add(values, "collectedAmount", document.CollectedAmount, document.CollectedCurrency);
            Add(values, "collectedAmount2", document.CollectedAmount2, document.CollectedCurrency2);
            Add(values, "collectedAmount3", document.CollectedAmount3, document.CollectedCurrency3);
            Add(values, "executedPaidAmount", document.ExecutedPaidAmount, document.ExecutedPaidCurrency);
            Add(values, "executedPaidAmount2", document.ExecutedPaidAmount2, document.ExecutedPaidCurrency2);
            Add(values, "executedPaidAmount3", document.ExecutedPaidAmount3, document.ExecutedPaidCurrency3);
        }
        else
        {
            // مبالغ الدين الحالية (طالبة/ترميم/متدخلة/منفذ عليها/إيداع).
            Add(values, "amount", document.AmountNumeric, document.Currency);
            Add(values, "amount2", document.Amount2Numeric, document.Currency2);
            Add(values, "amount3", document.Amount3Numeric, document.Currency3);
            Add(values, "inclusionAmount", document.InclusionAmountNumeric, document.InclusionCurrency);
            Add(values, "inclusionAmount2", document.InclusionAmount2Numeric, document.InclusionCurrency2);
            Add(values, "inclusionAmount3", document.InclusionAmount3Numeric, document.InclusionCurrency3);
            Add(values, "executedRequiredAmount", document.ExecutedRequiredAmount, document.ExecutedRequiredCurrency);
            Add(values, "executedRequiredAmount2", document.ExecutedRequiredAmount2, document.ExecutedRequiredCurrency2);
            Add(values, "executedRequiredAmount3", document.ExecutedRequiredAmount3, document.ExecutedRequiredCurrency3);
        }

        // مفاتيح تصنيف الاحتياطي للقطات نهاية الفترة — للاحتياطي فقط حتى لا تتغير لقطات/اختبارات
        // الملفات القائمة (العادي/المصرفي) ولا شكل Details لغيرها.
        var selector = ContractTypeCatalog.Normalize(document.ContractTypeSelector);
        if (ContractTypeCatalog.IsPrecautionary(selector))
        {
            values["contractTypeSelector"] = selector!;
            var precautionaryType = PrecautionaryTypeCatalog.Normalize(document.PrecautionaryType);
            if (precautionaryType is not null)
                values["precautionaryType"] = precautionaryType;
            if (document.PrecautionaryExecutionDate is { } executionDate)
                values["precautionaryExecutionDate"] =
                    executionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return values.Count == 0 ? null : JsonSerializer.Serialize(values);
    }

    private static void Add(Dictionary<string, string> values, string key, decimal? amount, string? currency)
    {
        if (amount is null || amount.Value == 0)
            return;
        values[key] = amount.Value.ToString("0.##", CultureInfo.InvariantCulture);
        values[$"{key}Currency"] = string.IsNullOrWhiteSpace(currency)
            ? "ليرة سورية"
            : currency!.Trim();
    }
}
