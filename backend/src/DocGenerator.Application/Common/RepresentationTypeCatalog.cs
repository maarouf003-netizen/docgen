namespace DocGenerator.Application.Common;

/// <summary>
/// صفات تمثيل الوريث/المورث المعتمدة — مصدر واحد بدل تكرار النص في أربعة ملفات
/// (`W11-F4`): «أصالة» شخص حيّ، «إضافة لتركة» متوفى حلّ ورثته محله، و«أصالة وإضافة»
/// حيّ يمثّل نفسه وأُضيف إلى تركة. أي قيمة أخرى تُطبَّع إلى «أصالة».
/// </summary>
public static class RepresentationTypeCatalog
{
    public const string Original = "أصالة";
    public const string EstateOnly = "إضافة لتركة";
    public const string OriginalAndEstate = "أصالة وإضافة";

    /// <summary>هل الصفة تمثّل تركة (متوفى أو حيّ مضاف)؟</summary>
    public static bool IsEstate(string? value)
        => value is EstateOnly or OriginalAndEstate;

    /// <summary>تطبيع صفة غير معروفة/فارغة إلى «أصالة» (مطابق لسلوك النموذج والخلفية).</summary>
    public static string Normalize(string? value)
        => value is EstateOnly or OriginalAndEstate ? value : Original;
}
