using DocGenerator.Application.Common;

namespace DocGenerator.Application.Tests;

/// <summary>
/// التاريخ الفعّال لعودة ملف من «محال الى البداية» (خطة §3.3): الحدث الجزئي يقع الآن،
/// ولا يُستخدم تاريخ قرار الإحالة القديم (وإلا انقلب ترتيب as-of وبقي «محال» حاكمًا).
/// </summary>
public class DocumentStatusEffectiveDatesTests
{
    private static readonly DateTime Event = new(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PartialReturn_UsesEventDate_NotOldForcedExecutionDate()
    {
        var result = DocumentStatusEffectiveDates.ForReturnFromReferredToStart(
            returnsToPartiallyExecuted: true,
            renewalDate: new DateTime(2026, 5, 1),
            struckOffDate: new DateTime(2026, 4, 1),
            returnEventUtc: Event);

        Assert.Equal(Event, result);
    }

    [Fact]
    public void FullReturn_PrefersRenewalDate()
    {
        var renewal = new DateTime(2026, 7, 20);
        var result = DocumentStatusEffectiveDates.ForReturnFromReferredToStart(
            returnsToPartiallyExecuted: false, renewal, new DateTime(2026, 4, 1), Event);

        Assert.Equal(renewal, result);
    }

    [Fact]
    public void FullReturn_FallsBackToStruckOffDate_ThenEvent()
    {
        var struck = new DateTime(2026, 7, 10);
        Assert.Equal(struck, DocumentStatusEffectiveDates.ForReturnFromReferredToStart(
            false, null, struck, Event));
        Assert.Equal(Event, DocumentStatusEffectiveDates.ForReturnFromReferredToStart(
            false, null, null, Event));
    }
}
