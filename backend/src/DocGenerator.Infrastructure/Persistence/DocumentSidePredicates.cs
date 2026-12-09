using DocGenerator.Domain.Enums;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>
/// مجموعات عائلات الصفة القابلة للترجمة في EF — المصدر الوحيد لقوائم «طالبة تنفيذ».
/// تُستهلك عبر `Collection.Contains(d.GeneralEntitySide)` الذي يُترجم إلى `IN (...)` في SQL
/// (نمط قائم في الـRepository)، فيبقى المصدر واحدًا وقابلًا للتركيب داخل شروط أعقد بلا تكرار
/// القوائم الحرفية. لا تُستخدم دوال C# شرطية (غير قابلة للترجمة) داخل `Where`.
/// عائلة «منفذ عليها» (`Executed || Deposit`) خارج هذا الملف عمدًا (انظر خطة التوحيد): شروطها
/// متشابكة مع `ExecutedStatus` لا عضوية صفة خالصة.
/// </summary>
public static class DocumentSidePredicates
{
    /// <summary>
    /// عائلة «طالبة تنفيذ»: applicant + intervener + restoration — قوائم الملفات النشطة/المنفذة/
    /// المشطوبة/البحث/تذكيرات الشطب. الترتيب مطابق لـ`OrderedSides` (لا يهم للترجمة، يهم للقراءة).
    /// </summary>
    public static readonly string[] ApplicantFamily =
    {
        GeneralEntitySideCatalog.Applicant,
        GeneralEntitySideCatalog.Intervener,
        GeneralEntitySideCatalog.Restoration,
    };

    /// <summary>
    /// «طالب التنفيذ/طالب الترميم» فقط (يستثني التدخل): قائمة «محال الى البداية».
    /// آلة المتدخلة لا تمرّ بـ`ReferredToStart`، فلا تدخل هذه القائمة.
    /// </summary>
    public static readonly string[] ApplicantOrRestoration =
    {
        GeneralEntitySideCatalog.Applicant,
        GeneralEntitySideCatalog.Restoration,
    };
}
