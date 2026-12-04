using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>
/// مخزن مفاتيح عدم التكرار (RF-011) فوق `DbContext` المشترك للنطاق نفسه —
/// فيرى الحجوزات الملتزَمة فورًا. الحجز التزام مستقل خارج معاملة العملية.
/// كل التعديلات بعد الإدراج الأولي بلا تتبع (`ExecuteUpdate`/`ExecuteDelete`)
/// فلا تلوّث كيانات العملية المتتبَّعة ولا تُعاد محاولة حفظ فاشلة.
/// </summary>
public class IdempotencyStore : IIdempotencyStore
{
    private readonly DocGeneratorDbContext _db;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _localTimeZone;
    private readonly DbExceptionClassifier _errors = new();

    public IdempotencyStore(DocGeneratorDbContext db, TimeProvider? clock = null, TimeZoneInfo? localTimeZone = null)
    {
        _db = db;
        _clock = clock ?? TimeProvider.System;
        _localTimeZone = localTimeZone ?? TimeZoneInfo.Local;
    }

    public async Task<IdempotencyBegin> BeginAsync(
        string key, string operation, int userId, string fingerprint, DateTime expiresAt,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        // W9-F6: نافذة ماضية كانت تُدرج صفًا منتهيًا فورًا («تذكرة شبح») فينفّذ
        // الطلب بلا حماية. المسار الإنتاجي يمرّر now+72h، والقيمة الماضية خطأ برمجي
        // يجب أن يفشل صراحةً بدل أن يمرّ صامتًا.
        // العقد: expiresAt بتوقيت UTC. تُطبَّع Local إلى UTC، وUnspecified يُعامل UTC
        // (كل المستدعين يمرّرون UtcNow + نافذة) كي لا يمرّ وقت محلي ماضٍ كأنه مستقبلي
        // على خادم بتوقيت غير UTC.
        expiresAt = expiresAt.Kind switch
        {
            DateTimeKind.Local => TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(expiresAt, DateTimeKind.Unspecified), _localTimeZone),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc),
            _ => expiresAt,
        };
        if (expiresAt <= now)
            throw new ArgumentOutOfRangeException(
                nameof(expiresAt), "Idempotency expiry must be in the future.");

        // محاولتان: الأولى قد تصطدم بحجز متزامن (قيد فريد)؛ الثانية تقرأ الفائز
        // وتطبّق عليه سياسة الإعادة/الانشغال/الاستيلاء قبل الاستسلام الآمن.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var existing = await _db.IdempotencyKeys
                .AsNoTracking()
                .FirstOrDefaultAsync(k => k.Key == key && k.Operation == operation && k.UserId == userId, ct);

            if (existing is not null && existing.ExpiresAt > now)
            {
                if (existing.ResponseBody is not null)
                {
                    // مكتمل بنفس البصمة = تكرار يُعاد. ببصمة مختلفة = نية جديدة
                    // تُنفَّذ طازجة (قرار RF-011 القائم) — لكن بصف/تذكرة جديدين
                    // حتى لا يُبطل إتمام الطلب القديم نيّة جديدة.
                    if (string.Equals(existing.Fingerprint, fingerprint, StringComparison.Ordinal))
                        return new IdempotencyBegin(
                            null, existing.ResponseBody, false,
                            existing.StatusCode, existing.ContentType, existing.ResponseLocation);
                }
                else if (string.Equals(existing.Fingerprint, fingerprint, StringComparison.Ordinal)
                    && ExistingLeaseActive(existing, now))
                {
                    // قيد المعالجة بنفس البصمة وما زالت المهلة سارية.
                    return new IdempotencyBegin(null, null, true);
                }
                // بصمة مختلفة (سارية أو راكدة) أو نفس البصمة بعد انتهاء مهلة المعالجة:
                // استيلاء — يُحذف الصف ويُدرَج حجز جديد بهوية مختلفة (W1-F2)، فلا
                // يستطيع إتمام/تحرير الطلب القديم مساس الحجز الجديد.
            }

            if (existing is not null)
            {
                // حذف شرطي بلقطة الصف المقروءة: إن اكتمل الطلب الأصلي أو استُبدل بين
                // القراءة والحذف، لا يُمسّ الصف المكتمل (F-1 من المراجعة 438) — نعيد
                // القراءة في المحاولة التالية ونطبّق سياسة الإعادة/الانشغال الصحيحة.
                var deleted = await _db.IdempotencyKeys
                    .Where(k => k.Id == existing.Id
                        && k.CreatedAt == existing.CreatedAt
                        && k.Fingerprint == existing.Fingerprint
                        && k.ResponseBody == existing.ResponseBody)
                    .ExecuteDeleteAsync(ct);
                if (deleted == 0)
                    continue;
            }

            // لحظة الحجز: الإدراج وحده متتبَّع، وقبل أي كتابة للعملية — فلا شيء آخر معلق.
            var entity = new IdempotencyKey
            {
                Key = key,
                Operation = operation,
                UserId = userId,
                Fingerprint = fingerprint,
                ResponseBody = null,
                CreatedAt = now,
                ExpiresAt = expiresAt,
            };
            _db.IdempotencyKeys.Add(entity);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (_errors.IsUniqueViolation(ex))
            {
                // سباق حجز متزامن: الفائز التزم قبيلنا — نفصل الكيان الفاشل ونعيد
                // القراءة في المحاولة التالية ونطبّق عليها السياسة نفسها.
                foreach (var entry in _db.ChangeTracker.Entries<IdempotencyKey>())
                {
                    if (entry.State == EntityState.Added)
                        entry.State = EntityState.Detached;
                }
                continue;
            }

            await CleanupExpiredAsync(now, ct);
            return new IdempotencyBegin(
                new IdempotencyTicket(key, operation, userId, entity.Id), null, false);
        }

        // فشل الحجز مرتين متتاليتين بسبب سباق: نقرأ الفائز ونعيد ما يجوز فقط.
        var winner = await _db.IdempotencyKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.Key == key && k.Operation == operation && k.UserId == userId, ct);
        if (winner is not null
            && string.Equals(winner.Fingerprint, fingerprint, StringComparison.Ordinal))
        {
            if (winner.ResponseBody is not null)
                return new IdempotencyBegin(
                    null, winner.ResponseBody, false,
                    winner.StatusCode, winner.ContentType, winner.ResponseLocation);
            if (ExistingLeaseActive(winner, now))
                return new IdempotencyBegin(null, null, true);
        }
        // غائب/منتهٍ/بصمة مختلفة بعد سباقين = انشغال آمن بدل تنفيذ مكرر محتمل.
        return new IdempotencyBegin(null, null, true);
    }

    private static bool ExistingLeaseActive(IdempotencyKey existing, DateTime now)
        => existing.CreatedAt > now - IdempotencyGuard.ProcessingLease;

    public async Task CompleteAsync(
        IdempotencyTicket ticket,
        string responseBody,
        int statusCode = 200,
        string? contentType = null,
        string? responseLocation = null,
        CancellationToken ct = default)
    {
        await _db.IdempotencyKeys
            .Where(k => k.Id == ticket.ReservationId
                && k.Key == ticket.Key && k.Operation == ticket.Operation && k.UserId == ticket.UserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(k => k.ResponseBody, responseBody)
                .SetProperty(k => k.StatusCode, statusCode)
                .SetProperty(k => k.ContentType, contentType)
                .SetProperty(k => k.ResponseLocation, responseLocation), ct);
    }

    public async Task ReleaseAsync(IdempotencyTicket ticket, CancellationToken ct = default)
    {
        try
        {
            await _db.IdempotencyKeys
                .Where(k => k.Id == ticket.ReservationId
                    && k.Key == ticket.Key && k.Operation == ticket.Operation && k.UserId == ticket.UserId)
                .ExecuteDeleteAsync(ct);
        }
        catch (Exception)
        {
            // التحرير أفضل جهد: بقاء الحجز «قيد المعالجة» حتى انتهائه آمن
            // (التكرار يُرفَض `409` مؤقتًا بدل تنفيذ مكرر) — فلا يُخفي فشل العملية.
        }
    }

    /// <summary>كنس انتهازي للمنتهية عند كل حجز — بلا مهمة خلفية.</summary>
    private async Task CleanupExpiredAsync(DateTime now, CancellationToken ct)
    {
        try
        {
            await _db.IdempotencyKeys
                .Where(k => k.ExpiresAt <= now)
                .ExecuteDeleteAsync(ct);
        }
        catch (Exception)
        {
            // أفضل جهد — تُعاد المحاولة في الحجز التالي.
        }
    }
}
