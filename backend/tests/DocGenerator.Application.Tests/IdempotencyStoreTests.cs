using DocGenerator.Application.Common;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات مخزن عدم التكرار (RF-011) على ساعة مزيفة — تثبت أن R0-3 جعل
/// `IdempotencyStore` يقرأ `TimeProvider` المحقون لا `DateTime.UtcNow`:
/// التقديم المزيف للساعة يُسقط الحجز القديم حتميًا بلا انتظار حقيقي.
/// </summary>
public sealed class IdempotencyStoreTests : PostgresDbTest
{
    private static readonly DateTimeOffset T0 = new(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _clock;
    private readonly IdempotencyStore _store;

    public IdempotencyStoreTests()
    {
        _clock = new FakeTimeProvider(T0);
        _store = new IdempotencyStore(_db, _clock);
    }


    [PostgresFact]
    public async Task BeginAsync_PastExpiry_ThrowsBeforeInsert()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _store.BeginAsync(
            "k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(-1)));

        Assert.Equal(0, await _db.IdempotencyKeys.CountAsync());
    }

    [PostgresFact]
    public async Task BeginAsync_ExpiryEqualToNow_ThrowsBeforeInsert()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _store.BeginAsync(
            "k-boundary", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime));

        Assert.Equal(0, await _db.IdempotencyKeys.CountAsync());
    }

    [PostgresFact]
    public async Task BeginAsync_LocalPastExpiry_ThrowsBeforeInsert()
    {
        // منطقة ثابتة (+3) كي لا يعتمد الاختبار على منطقة جهاز التشغيل: الجدار المحلي
        // T0+2:30 يمثل UTC T0−0:30 (ماضٍ) بينما ticksه مستقبلية؛ بلا تطبيع يمرّ كأنه
        // مستقبلي على خادم UTC («تذكرة شبح»). على CI (UTC) كان الاختبار القديم ينجح
        // حتى مع إسقاط التطبيع، فلا يقتل الطفرة.
        var plus3 = TimeZoneInfo.CreateCustomTimeZone(
            "w10-test+3", TimeSpan.FromHours(3), "w10-test+3", "w10-test+3");
        var store = new IdempotencyStore(_db, _clock, plus3);
        var localWall = DateTime.SpecifyKind(
            _clock.GetUtcNow().UtcDateTime.AddHours(2).AddMinutes(30), DateTimeKind.Local);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.BeginAsync(
            "k-local", "op", 7, "fp", localWall));

        Assert.Equal(0, await _db.IdempotencyKeys.CountAsync());
    }

    [PostgresFact]
    public async Task BeginAsync_UnspecifiedPastExpiry_ThrowsBeforeInsert()
    {
        var unspecifiedPast = DateTime.SpecifyKind(
            _clock.GetUtcNow().UtcDateTime.AddMinutes(-1), DateTimeKind.Unspecified);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _store.BeginAsync(
            "k-unspecified", "op", 7, "fp", unspecifiedPast));

        Assert.Equal(0, await _db.IdempotencyKeys.CountAsync());
    }

    [PostgresFact]
    public async Task BeginAsync_FreshKey_ReturnsTicket()
    {
        var begin = await _store.BeginAsync("k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(5));

        Assert.NotNull(begin.Ticket);
        Assert.False(begin.Busy);
        Assert.Null(begin.ReplayBody);
    }

    [PostgresFact]
    public async Task BeginAsync_SameFingerprintWhilePending_ReturnsBusy()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddMinutes(5);
        var first = await _store.BeginAsync("k1", "op", 7, "fp", expires);

        Assert.NotNull(first.Ticket);

        var second = await _store.BeginAsync("k1", "op", 7, "fp", expires);

        Assert.Null(second.Ticket);
        Assert.True(second.Busy);
        Assert.Null(second.ReplayBody);
    }

    [PostgresFact]
    public async Task BeginAsync_AfterExpiry_ReturnsFreshTicket()
    {
        var first = await _store.BeginAsync("k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(5));

        Assert.NotNull(first.Ticket);

        _clock.Advance(TimeSpan.FromMinutes(10));

        var second = await _store.BeginAsync("k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(5));

        Assert.NotNull(second.Ticket);
        Assert.False(second.Busy);
    }

    [PostgresFact]
    public async Task BeginAsync_CompletedKey_ReplaysBody()
    {
        var first = await _store.BeginAsync("k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(5));

        Assert.NotNull(first.Ticket);
        await _store.CompleteAsync(first.Ticket!, "{\"ok\":true}");

        var replay = await _store.BeginAsync("k1", "op", 7, "fp", _clock.GetUtcNow().UtcDateTime.AddMinutes(5));

        Assert.Null(replay.Ticket);
        Assert.False(replay.Busy);
        Assert.Equal("{\"ok\":true}", replay.ReplayBody);
    }

    [PostgresFact]
    public async Task BeginAsync_CompletedKey_ReplaysStatusContentTypeAndLocation()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddMinutes(5);
        var first = await _store.BeginAsync("k1", "op", 7, "fp", expires);

        Assert.NotNull(first.Ticket);
        await _store.CompleteAsync(
            first.Ticket!, "{\"id\":1}", 201, "application/json; charset=utf-8", "/api/things/1");

        var replay = await _store.BeginAsync("k1", "op", 7, "fp", expires);

        Assert.Equal(201, replay.ReplayStatusCode);
        Assert.Equal("application/json; charset=utf-8", replay.ReplayContentType);
        Assert.Equal("/api/things/1", replay.ReplayLocation);
    }

    [PostgresFact]
    public async Task BeginAsync_DifferentFingerprint_ResetsStoredMetadata()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddMinutes(5);
        var first = await _store.BeginAsync("k1", "op", 7, "fp-1", expires);
        await _store.CompleteAsync(first.Ticket!, "{}", 201, "application/json", "/api/things/1");

        var second = await _store.BeginAsync("k1", "op", 7, "fp-2", expires);

        Assert.NotNull(second.Ticket);
        Assert.Null(second.ReplayBody);
        Assert.Equal(200, second.ReplayStatusCode);
        Assert.Null(second.ReplayContentType);
        Assert.Null(second.ReplayLocation);
    }

    [PostgresFact]
    public async Task BeginAsync_StalePending_SameFingerprint_TakesOverWithNewReservation()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddHours(4);
        var first = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.NotNull(first.Ticket);

        _clock.Advance(IdempotencyGuard.ProcessingLease + TimeSpan.FromMinutes(1));

        var second = await _store.BeginAsync("k1", "op", 7, "fp", expires);

        Assert.NotNull(second.Ticket);
        Assert.False(second.Busy);
        Assert.NotEqual(first.Ticket!.ReservationId, second.Ticket!.ReservationId);
    }

    [PostgresFact]
    public async Task CompleteAsync_OldTicketAfterTakeover_DoesNotOverwriteNewReservation()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddHours(4);
        var first = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.NotNull(first.Ticket);

        _clock.Advance(IdempotencyGuard.ProcessingLease + TimeSpan.FromMinutes(1));
        var takeover = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.NotNull(takeover.Ticket);

        // الطلب القديم يصل متأخرًا: لا يجوز أن يكتب نتيجة الحجز الجديد.
        await _store.CompleteAsync(first.Ticket!, "{\"old\":true}");
        var pending = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.Null(pending.ReplayBody);
        Assert.True(pending.Busy);

        await _store.CompleteAsync(takeover.Ticket!, "{\"new\":true}");
        var replay = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.Equal("{\"new\":true}", replay.ReplayBody);
    }

    [PostgresFact]
    public async Task ReleaseAsync_OldTicketAfterTakeover_DoesNotDeleteNewReservation()
    {
        var expires = _clock.GetUtcNow().UtcDateTime.AddHours(4);
        var first = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.NotNull(first.Ticket);

        _clock.Advance(IdempotencyGuard.ProcessingLease + TimeSpan.FromMinutes(1));
        var takeover = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.NotNull(takeover.Ticket);

        await _store.ReleaseAsync(first.Ticket!);

        var stillHeld = await _store.BeginAsync("k1", "op", 7, "fp", expires);
        Assert.True(stillHeld.Busy);
        Assert.Null(stillHeld.Ticket);
    }
}
