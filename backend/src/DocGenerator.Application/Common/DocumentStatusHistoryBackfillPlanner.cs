using System.Globalization;
using System.Text.Json;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>تغيير حالة مستخرج من سجل التدقيق (DocumentFieldChange) لملف واحد.</summary>
public sealed record StatusAuditChange(
    int AuditLogId,
    DateTime TimestampUtc,
    bool HasExecStatus,
    string? ExecStatus,
    bool HasExecSubStatus,
    string? ExecSubStatus,
    bool HasExecutedStatus,
    string? ExecutedStatus);

/// <summary>صف تاريخ حالة مخطط له من أداة التعبئة الرجعية (قبل الحفظ).</summary>
public sealed record PlannedStatusHistoryRow(
    DateOnly EffectiveDate,
    DocumentStatusSnapshot Before,
    DocumentStatusSnapshot After,
    string Confidence,
    string Reason,
    int? OccurrenceId,
    bool IsInitial = false)
{
    public string? FromBucket => IsInitial
        ? null
        : DocumentStatsBucketCatalog.Key(Before.Classify().Bucket);
    public string ToBucket => DocumentStatsBucketCatalog.Key(After.Classify().Bucket);
}

/// <summary>
/// مخطط الخط الزمني للتعبئة الرجعية (خطة §3.5): يحوّل ملفًا قديمًا + وقوعاته + تغييرات
/// التدقيق إلى صفوف <c>DocumentStatusHistory</c> بترتيب زمني، بأفضل جهد، مع تمييز
/// الدقة (<c>exact</c> تاريخ قانوني / <c>approximate</c> احتياطي)، ويضمن أن آخر صف
/// يطابق حالة الملف الحالية. لا يتصل بقاعدة البيانات (يُختبر وحدةً).
/// </summary>
public static class DocumentStatusHistoryBackfillPlanner
{
    private const string ReasonPrefix = "backfill: ";
    private const string UnknownSubStatus = "غير معروف";

    public static List<PlannedStatusHistoryRow> Plan(
        Document document,
        IReadOnlyList<DocumentOccurrence> occurrences,
        IReadOnlyList<StatusAuditChange> auditChanges,
        DateTime? delegationReturnDate,
        TimeZoneInfo timeZone,
        DateTime nowUtc)
    {
        var current = DocumentStatusSnapshot.Capture(document);
        var empty = current with
        {
            IsDraft = false,
            ExecStatus = null,
            ExecSubStatus = null,
            ExecutedStatus = null,
        };

        var rows = new List<PlannedStatusHistoryRow>();
        var createdDate = LocalDate(document.CreatedAt, timeZone);
        var entryDate = current.SourceDelegationId is not null
            ? createdDate
            : DocumentStatsEntryDate.Resolve(document, timeZone);
        var hasStatus = HasAnyStatus(current);

        if (document.IsDraft)
        {
            rows.Add(new PlannedStatusHistoryRow(
                createdDate, empty, empty with { IsDraft = true },
                DocumentStatusHistoryConfidenceCatalog.Exact,
                ReasonPrefix + "مسودة عند الإنشاء",
                OccurrenceId: null,
                IsInitial: true));

            if (!hasStatus)
                return rows;
        }

        // الصف الأساسي: دخول الملف إلى الإحصاء (مسودة ثم قيد، أو متداول مباشرة).
        var baseFrom = document.IsDraft ? empty with { IsDraft = true } : empty;
        var baseAfter = empty with
        {
            IsDraft = false,
            ExecStatus = ExecutionStatusCatalog.None,
            ExecutedStatus = ExecutedStatusCatalog.None,
        };
        rows.Add(new PlannedStatusHistoryRow(
            entryDate, baseFrom, baseAfter,
            DocumentStatusHistoryConfidenceCatalog.Exact,
            ReasonPrefix + "دخول الملف إلى الإحصاء",
            OccurrenceId: null,
            IsInitial: rows.Count == 0));

        var events = new List<PlannedEvent>();
        var occurrenceTargets = new Dictionary<string, List<OccurrenceDedupeTarget>>(StringComparer.Ordinal);

        foreach (var occurrence in occurrences)
        {
            if (!TryMapOccurrence(occurrence, document, timeZone, nowUtc, out var planned))
                continue;

            events.Add(planned);
            if (planned.TargetKey is not null)
            {
                if (!occurrenceTargets.TryGetValue(planned.TargetKey, out var targets))
                {
                    targets = new List<OccurrenceDedupeTarget>();
                    occurrenceTargets[planned.TargetKey] = targets;
                }
                var eventDate = occurrence.EventDate is { } occurrenceEvent
                    ? LocalDate(occurrenceEvent, timeZone)
                    : (DateOnly?)null;
                targets.Add(new OccurrenceDedupeTarget(planned.Date, eventDate));
            }
        }

        foreach (var change in auditChanges)
        {
            var targetKey = ResolveAuditTargetKey(change);
            var changeDate = LocalDate(change.TimestampUtc, timeZone);
            if (targetKey is not null
                && occurrenceTargets.TryGetValue(targetKey, out var occurrenceTargetsForChange))
            {
                // لا نُسقط تغيير تدقيق إلا إذا طابق وقعةً بنفس الهدف وفي نافذة يوم واحد:
                // نقارن تاريخ التدقيق بـ EventDate للوقعة (وهو يوم تسجيلها/حدوثها غالبًا)،
                // ونقبل أيضًا مطابقة التاريخ القانوني المستخرج ضمن النافذة ذاتها.
                var matchIndex = occurrenceTargetsForChange.FindIndex(t =>
                    Math.Abs(t.PlannedDate.DayNumber - changeDate.DayNumber) <= 1
                    || (t.EventDate is { } occurrenceEventDate
                        && Math.Abs(occurrenceEventDate.DayNumber - changeDate.DayNumber) <= 1));
                if (matchIndex >= 0)
                {
                    occurrenceTargetsForChange.RemoveAt(matchIndex);
                    continue;
                }
            }

            var date = changeDate;
            events.Add(new PlannedEvent(
                date,
                change.TimestampUtc,
                change.AuditLogId,
                IsExact: false,
                ReasonPrefix + "تغيير حالة من سجل التدقيق",
                OccurrenceId: null,
                TargetKey: targetKey,
                Apply: before =>
                {
                    var after = before;
                    if (change.HasExecStatus)
                        after = after with
                        {
                            ExecStatus = change.ExecStatus ?? ExecutionStatusCatalog.None,
                            IsDraft = false,
                        };
                    if (change.HasExecSubStatus)
                        after = after with { ExecSubStatus = change.ExecSubStatus };
                    if (change.HasExecutedStatus)
                        after = after with
                        {
                            ExecutedStatus = change.ExecutedStatus ?? ExecutedStatusCatalog.None,
                            IsDraft = false,
                        };
                    return after;
                }));
        }

        events.Sort(static (left, right) =>
        {
            var byDate = left.Date.CompareTo(right.Date);
            if (byDate != 0) return byDate;
            var bySort = left.SortUtc.CompareTo(right.SortUtc);
            if (bySort != 0) return bySort;
            return left.SortId.CompareTo(right.SortId);
        });

        var previous = baseAfter;
        var lastDate = entryDate;
        foreach (var evt in events)
        {
            var after = evt.Apply(previous);
            if (!StatusesDiffer(previous, after))
                continue;

            var effective = evt.Date;
            var confidence = evt.Exact
                ? DocumentStatusHistoryConfidenceCatalog.Exact
                : DocumentStatusHistoryConfidenceCatalog.Approximate;

            if (effective < entryDate)
            {
                effective = entryDate;
                confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;
            }
            if (effective < lastDate)
            {
                effective = lastDate;
                confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;
            }

            rows.Add(new PlannedStatusHistoryRow(
                effective, previous, after, confidence, ReasonPrefix + evt.Reason, evt.OccurrenceId));
            previous = after;
            lastDate = effective;
        }

        // ضمان مطابقة آخر صف للحالة الحالية (حالة/صفة بلا وقعة ولا تدقيق).
        if (StatusesDiffer(previous, current) || !string.Equals(previous.Side, current.Side, StringComparison.Ordinal))
        {
            var legalDate = ResolveCurrentLegalDate(document, current, delegationReturnDate, timeZone);
            var effective = legalDate is not null
                ? (legalDate.Value.Kind == DateTimeKind.Utc
                    ? LocalDate(legalDate.Value, timeZone)
                    : DateOnly.FromDateTime(legalDate.Value))
                : lastDate;
            var confidence = legalDate is not null
                ? DocumentStatusHistoryConfidenceCatalog.Exact
                : DocumentStatusHistoryConfidenceCatalog.Approximate;

            if (effective < entryDate)
            {
                effective = entryDate;
                confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;
            }
            if (effective < lastDate)
            {
                effective = lastDate;
                confidence = DocumentStatusHistoryConfidenceCatalog.Approximate;
            }

            rows.Add(new PlannedStatusHistoryRow(
                effective, previous, current, confidence,
                ReasonPrefix + "مطابقة الحالة الحالية", OccurrenceId: null));
        }

        return rows;
    }

    private static string? ResolveAuditTargetKey(StatusAuditChange change)
    {
        if (change.HasExecutedStatus && change.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
            return "X:" + ExecutedStatusCatalog.StruckOff;
        if (change.HasExecStatus)
            return "E:" + (change.ExecStatus ?? ExecutionStatusCatalog.None);
        if (change.HasExecutedStatus)
            return "X:" + (change.ExecutedStatus ?? ExecutedStatusCatalog.None);
        return null;
    }

    private sealed record OccurrenceDedupeTarget(DateOnly PlannedDate, DateOnly? EventDate);

    private static bool HasAnyStatus(DocumentStatusSnapshot snapshot) =>
        !string.IsNullOrWhiteSpace(snapshot.ExecStatus)
        || !string.IsNullOrWhiteSpace(snapshot.ExecutedStatus);

    private static bool StatusesDiffer(DocumentStatusSnapshot left, DocumentStatusSnapshot right) =>
        !string.Equals(left.ExecStatus ?? string.Empty, right.ExecStatus ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(left.ExecSubStatus ?? string.Empty, right.ExecSubStatus ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(left.ExecutedStatus ?? string.Empty, right.ExecutedStatus ?? string.Empty, StringComparison.Ordinal);

    private static DateOnly LocalDate(DateTime utc, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(DocumentTemporal.ToLocalDate(utc, timeZone));

    private static bool TryMapOccurrence(
        DocumentOccurrence occurrence,
        Document document,
        TimeZoneInfo timeZone,
        DateTime nowUtc,
        out PlannedEvent planned)
    {
        planned = null!;
        var details = ParseDetails(occurrence.Details);
        var executedLike = GeneralEntitySideCatalog.IsExecutedLike(document.GeneralEntitySide);

        switch (occurrence.OccurrenceType)
        {
            case OccurrenceTypeCatalog.Settled:
                {
                    var date = FirstDate(
                        DetailDate(details, "baraetDate"),
                        second: (null, false),
                        occurrence.EventDate,
                        exactFallback: false);
                    planned = Event(occurrence, date, timeZone, nowUtc, "منفذ بالتسوية",
                        "E:" + ExecutionStatusCatalog.ExecutedBySettlement,
                        before => before with
                        {
                            ExecStatus = ExecutionStatusCatalog.ExecutedBySettlement,
                            ExecSubStatus = null,
                            IsDraft = false,
                        });
                    return true;
                }
            case OccurrenceTypeCatalog.Forcible:
                {
                    var sub = details is not null && details.TryGetValue("execSubStatus", out var subValue)
                        ? subValue
                        : null;
                    if (string.IsNullOrWhiteSpace(sub))
                    {
                        if (document.ExecStatus == ExecutionStatusCatalog.ExecutedForcibly
                            && document.ExecSubStatus is ExecutionStatusCatalog.SubPartiallyExecuted
                                or ExecutionStatusCatalog.SubFullyExecuted)
                        {
                            sub = document.ExecSubStatus;
                        }
                        else
                        {
                            // لا افتراض صامت بأنه «منفذ كاملا»: النوع الفرعي غير المعروف يُصنَّف Unknown.
                            sub = UnknownSubStatus;
                        }
                    }
                    var date = FirstDate(
                        DetailDate(details, "forcedTransferDate"),
                        DetailDate(details, "forcedExecutionDate"),
                        occurrence.EventDate,
                        exactFallback: false);
                    var unknownSub = sub == UnknownSubStatus;
                    planned = Event(occurrence, date, timeZone, nowUtc,
                        unknownSub
                            ? "منفذ جبريا (النوع الفرعي غير معروف)"
                            : sub == ExecutionStatusCatalog.SubFullyExecuted
                                ? "منفذ جبريا (منفذ كاملا)"
                                : "منفذ جبريا",
                        "E:" + ExecutionStatusCatalog.ExecutedForcibly,
                        before => before with
                        {
                            ExecStatus = ExecutionStatusCatalog.ExecutedForcibly,
                            ExecSubStatus = sub,
                            IsDraft = false,
                        });
                    return true;
                }
            case OccurrenceTypeCatalog.Deferred:
                {
                    var date = FirstDate(
                        DetailDate(details, "tarithDate"),
                        second: (null, false),
                        occurrence.EventDate,
                        exactFallback: false);
                    planned = Event(occurrence, date, timeZone, nowUtc, "تريث",
                        "E:" + ExecutionStatusCatalog.Deferred,
                        before => before with
                        {
                            ExecStatus = ExecutionStatusCatalog.Deferred,
                            ExecSubStatus = null,
                            IsDraft = false,
                        });
                    return true;
                }
            case OccurrenceTypeCatalog.ReferredToStart:
                {
                    var date = FirstDate(
                        DetailDate(details, "startReferralDate"),
                        DetailDate(details, "noFundsDemandDate"),
                        occurrence.EventDate,
                        exactFallback: false);
                    planned = Event(occurrence, date, timeZone, nowUtc, "محال الى البداية",
                        "E:" + ExecutionStatusCatalog.ReferredToStart,
                        before => before with
                        {
                            ExecStatus = ExecutionStatusCatalog.ReferredToStart,
                            ExecSubStatus = null,
                            IsDraft = false,
                        });
                    return true;
                }
            case OccurrenceTypeCatalog.StruckOff:
                {
                    var date = FirstDate(
                        DetailDate(details, "struckOffDate"),
                        second: (null, false),
                        occurrence.EventDate,
                        exactFallback: occurrence.EventDate is not null);
                    if (executedLike)
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "شطب",
                            "X:" + ExecutedStatusCatalog.StruckOff,
                            before => before with
                            {
                                ExecutedStatus = ExecutedStatusCatalog.StruckOff,
                                IsDraft = false,
                            });
                    }
                    else
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "شطب",
                            "E:" + ExecutionStatusCatalog.StateStruckOff,
                            before => before with
                            {
                                ExecStatus = ExecutionStatusCatalog.StateStruckOff,
                                ExecSubStatus = null,
                                IsDraft = false,
                            });
                    }
                    return true;
                }
            case OccurrenceTypeCatalog.Renewal:
                {
                    var date = FirstDate(
                        DetailDate(details, "renewalDate"),
                        second: (null, false),
                        occurrence.EventDate,
                        exactFallback: occurrence.EventDate is not null);
                    if (executedLike)
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "تجديد",
                            "X:" + ExecutedStatusCatalog.None,
                            before => before with { ExecutedStatus = ExecutedStatusCatalog.None });
                    }
                    else
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "تجديد",
                            "E:" + ExecutionStatusCatalog.None,
                            before => before with
                            {
                                ExecStatus = ExecutionStatusCatalog.None,
                                ExecSubStatus = null,
                                IsDraft = false,
                            });
                    }
                    return true;
                }
            case OccurrenceTypeCatalog.Revert:
                {
                    var date = FirstDate(
                        DetailDate(details, "sayerDate"),
                        DetailDate(details, "renewalDate"),
                        occurrence.EventDate,
                        exactFallback: false);
                    if (executedLike)
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "تراجع",
                            "X:" + ExecutedStatusCatalog.None,
                            before => before with { ExecutedStatus = ExecutedStatusCatalog.None });
                    }
                    else
                    {
                        planned = Event(occurrence, date, timeZone, nowUtc, "تراجع",
                            "E:" + ExecutionStatusCatalog.None,
                            before => before with
                            {
                                ExecStatus = ExecutionStatusCatalog.None,
                                ExecSubStatus = null,
                                IsDraft = false,
                            });
                    }
                    return true;
                }
            case OccurrenceTypeCatalog.Recovered:
                {
                    var date = FirstDate(
                        DetailDate(details, "forcibleTransferDate"),
                        DetailDate(details, "baraetDate"),
                        occurrence.EventDate,
                        exactFallback: false);
                    planned = Event(occurrence, date, timeZone, nowUtc, "استرداد",
                        "E:" + ExecutionStatusCatalog.Recovered,
                        before => before with
                        {
                            ExecStatus = ExecutionStatusCatalog.Recovered,
                            ExecSubStatus = null,
                            IsDraft = false,
                        });
                    return true;
                }
            default:
                return false;
        }
    }

    private static PlannedEvent Event(
        DocumentOccurrence occurrence,
        (DateTime? Date, bool Exact) date,
        TimeZoneInfo timeZone,
        DateTime nowUtc,
        string reason,
        string targetKey,
        Func<DocumentStatusSnapshot, DocumentStatusSnapshot> apply)
    {
        var effectiveUtc = date.Date ?? occurrence.EventDate ?? nowUtc;
        return new PlannedEvent(
            LocalDate(effectiveUtc, timeZone),
            effectiveUtc,
            occurrence.Id,
            date.Exact && date.Date is not null,
            reason,
            OccurrenceId: occurrence.Id,
            TargetKey: targetKey,
            Apply: apply);
    }

    private static DateTime? ResolveCurrentLegalDate(
        Document document,
        DocumentStatusSnapshot current,
        DateTime? delegationReturnDate,
        TimeZoneInfo timeZone)
    {
        _ = timeZone;
        if (GeneralEntitySideCatalog.IsExecutedLike(current.Side))
        {
            if (current.ExecutedStatus == ExecutedStatusCatalog.Executed)
                return current.Side == GeneralEntitySideCatalog.Deposit
                    ? document.ExecutedDepositDate
                    : document.ExecutedExecutionDate;
            if (current.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
                return document.StruckOffDate;
            return null;
        }

        var status = current.ExecStatus;
        if (status == ExecutionStatusCatalog.ExecutedBySettlement)
            return DocumentTemporal.TryParseFreeDate(document.BaraetDate);
        if (status == ExecutionStatusCatalog.ExecutedForcibly)
            return document.ForcibleTransferDate
                ?? DocumentTemporal.TryParseFreeDate(document.ForcedExecutionDate);
        if (status == ExecutionStatusCatalog.Deferred)
            return DocumentTemporal.TryParseFreeDate(document.TarithDate);
        if (status == ExecutionStatusCatalog.ReferredToStart)
            return document.StartReferralDate ?? document.NoFundsDemandDate;
        if (status == ExecutionStatusCatalog.StateStruckOff
            || current.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
            return document.StruckOffDate;
        if (status == ExecutionStatusCatalog.DelegationExecuted)
            return delegationReturnDate;
        return null;
    }

    private static (DateTime? Date, bool Exact) FirstDate(
        (DateTime? Date, bool Exact) first,
        (DateTime? Date, bool Exact) second,
        DateTime? occurrenceEventDate,
        bool exactFallback)
    {
        if (first.Date is not null) return first;
        if (second.Date is not null) return second;
        return occurrenceEventDate is not null
            ? (occurrenceEventDate, exactFallback)
            : (null, false);
    }

    private static (DateTime? Date, bool Exact) DetailDate(
        Dictionary<string, string>? details, string key)
    {
        if (details is null || !details.TryGetValue(key, out var raw))
            return (null, false);
        var parsed = DocumentTemporal.TryParseFreeDate(raw);
        return (parsed, parsed is not null);
    }

    private static Dictionary<string, string>? ParseDetails(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record PlannedEvent(
        DateOnly Date,
        DateTime SortUtc,
        int SortId,
        bool IsExact,
        string Reason,
        int? OccurrenceId,
        string? TargetKey,
        Func<DocumentStatusSnapshot, DocumentStatusSnapshot> Apply)
    {
        public bool Exact => IsExact;
    }
}
