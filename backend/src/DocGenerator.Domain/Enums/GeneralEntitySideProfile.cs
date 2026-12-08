namespace DocGenerator.Domain.Enums;

/// <summary>
/// خريطة قدرات صفة الملف الثابتة — مصدر واحد للقرارات <b>غير الاستعلامية</b> (التحقق/المطبع/
/// الإنابة/التوليد). لا تدخل استعلامات EF ولا مراسي الإحصاء في SQL (تبقى تلك صريحة للترجمة).
/// الصفة تُثبَّت عند إنشاء الملف ولا تتغير، والخريطة صافية بلا حالة.
/// كل علم هنا له مستهلك فعلي واحد على الأقل؛ أُسقطت الأعلام التوقعية بلا مستهلك (مثل
/// «المسودة») عمدًا لأن قرار المسودة في النظام مبني على رقم/سنة الملف لا على الصفة.
/// </summary>
public sealed record GeneralEntitySideProfile(
    string Side,
    bool IsExecutedLike,
    bool IsIntervener,
    bool HasFileArrival,
    bool HasApplicantEntities,
    bool HasRestoredFile,
    bool HasBorrowerParties,
    bool AllowsInterventions,
    bool AllowsDelegation,
    bool RequiresRegistrationDate,
    bool GenerationAllowed);

/// <summary>
/// مصدر الخريطة الوحيد: جدول صريح لكل صفة في <see cref="GeneralEntitySideCatalog.OrderedSides"/>.
/// أي صفة سادسة تُضاف للترتيب بلا صف هنا تُفشل اختبار المصفوفة (حارس اكتمال).
/// </summary>
public static class GeneralEntitySideProfiles
{
    /// <summary>
    /// جدول الصفات الخمس — عمود لكل علم: IsExecutedLike, IsIntervener, HasFileArrival,
    /// HasApplicantEntities, HasRestoredFile, HasBorrowerParties, AllowsInterventions,
    /// AllowsDelegation, RequiresRegistrationDate, GenerationAllowed.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, GeneralEntitySideProfile> BySide =
        new Dictionary<string, GeneralEntitySideProfile>(StringComparer.Ordinal)
        {
            [GeneralEntitySideCatalog.Applicant] = new(
                GeneralEntitySideCatalog.Applicant,
                IsExecutedLike: false, IsIntervener: false,
                HasFileArrival: true, HasApplicantEntities: true, HasRestoredFile: false,
                HasBorrowerParties: true, AllowsInterventions: true, AllowsDelegation: true,
                RequiresRegistrationDate: true, GenerationAllowed: true),
            [GeneralEntitySideCatalog.Executed] = new(
                GeneralEntitySideCatalog.Executed,
                IsExecutedLike: true, IsIntervener: false,
                HasFileArrival: false, HasApplicantEntities: false, HasRestoredFile: false,
                HasBorrowerParties: false, AllowsInterventions: true, AllowsDelegation: false,
                RequiresRegistrationDate: false, GenerationAllowed: false),
            [GeneralEntitySideCatalog.Deposit] = new(
                GeneralEntitySideCatalog.Deposit,
                IsExecutedLike: true, IsIntervener: false,
                HasFileArrival: false, HasApplicantEntities: false, HasRestoredFile: false,
                HasBorrowerParties: false, AllowsInterventions: false, AllowsDelegation: false,
                RequiresRegistrationDate: false, GenerationAllowed: false),
            [GeneralEntitySideCatalog.Intervener] = new(
                GeneralEntitySideCatalog.Intervener,
                IsExecutedLike: false, IsIntervener: true,
                HasFileArrival: false, HasApplicantEntities: false, HasRestoredFile: false,
                HasBorrowerParties: false, AllowsInterventions: true, AllowsDelegation: false,
                RequiresRegistrationDate: false, GenerationAllowed: false),
            [GeneralEntitySideCatalog.Restoration] = new(
                GeneralEntitySideCatalog.Restoration,
                IsExecutedLike: false, IsIntervener: false,
                HasFileArrival: true, HasApplicantEntities: true, HasRestoredFile: true,
                HasBorrowerParties: true, AllowsInterventions: true, AllowsDelegation: true,
                RequiresRegistrationDate: true, GenerationAllowed: false),
        };

    /// <summary>
    /// خريطة الصفة. الفارغ/الأبيض يُفسَّر «طالبة تنفيذ» (توافق مسار التحقق الذي يطبّع الفارغ
    /// إلى `applicant`)؛ والصفة غير المعروفة تُرفض صراحةً (لا سقوط صامت) لتمسك خطأ التسمية.
    /// </summary>
    public static GeneralEntitySideProfile Of(string? side)
    {
        var key = string.IsNullOrWhiteSpace(side) ? GeneralEntitySideCatalog.Applicant : side.Trim();
        if (BySide.TryGetValue(key, out var profile))
            return profile;
        throw new ArgumentException($"صفة الجهة العامة غير معروفة: {side}");
    }

    /// <summary>هل الخريطة تغطي كل صفة في `OrderedSides`؟ حارس اكتمال تستدعيه اختبارات المصفوفة.</summary>
    public static bool CoversAllSides()
        => GeneralEntitySideCatalog.OrderedSides.All(s => BySide.ContainsKey(s));
}
