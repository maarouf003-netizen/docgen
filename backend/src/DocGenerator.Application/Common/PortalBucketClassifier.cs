namespace DocGenerator.Application.Common;

/// <summary>
/// مصنّف سلّات البوابة (عدّادات الإحصاءات + فلتر القائمة عبر الثوابت نفسها).
/// <para>
/// لم يعد يحمل قواعد مستقلة: يفوّض إلى <see cref="DocumentStatsBucketClassifier"/> (مصدر
/// الحقيقة الوحيد) ويُسقِط نتيجته إلى سلاسل فلاتر البوابة. طرف «منفذ عليه/إيداع» تُشتق
/// حالته من <c>ExecutedStatus</c> حصرًا، وإلا ظهر شاره «منفذ» تحت سلّة «متداول».
/// </para>
/// </summary>
public static class PortalBucketClassifier
{
    public static string Classify(
        bool isDraft,
        string? execStatus,
        string? execSubStatus,
        string? generalEntitySide = null,
        string? executedStatus = null)
        => DocumentStatsBucketClassifier.ClassifyPortalDisplay(
            isDraft, execStatus, execSubStatus, generalEntitySide, executedStatus);
}
