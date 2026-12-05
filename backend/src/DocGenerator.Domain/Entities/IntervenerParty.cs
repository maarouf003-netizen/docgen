using DocGenerator.Domain.Enums;

namespace DocGenerator.Domain.Entities;

/// <summary>
/// طرف أصلي في ملف «الجهة العامة متدخلة» (طالب التنفيذ أو المنفذ عليه كما كانا في الملف
/// الأصلي). جدول موحّد بعمود <see cref="Role"/>، وثلاث طبائع:
/// <list type="bullet">
/// <item>شخص طبيعي: هوية كاملة + نوع العنوان + صفة التمثيل («الوارث أولًا»: الطرف حيٌّ
/// دائمًا والمورث المتوفى حقل <see cref="DeceasedName"/>) + ممثل شرعي اختياري.</item>
/// <item>شخص اعتباري: الاسم الاعتباري ورقم التسجيل ومن يمثله والعنوان.</item>
/// <item>جهة عامة: مربوطة بالسجل المرجعي (اسم/فرع/محافظة).</item>
/// </list>
/// </summary>
public class IntervenerParty
{
    public int Id { get; set; }
    public int DocumentId { get; set; }

    /// <summary>دور الطرف: applicant / executed (<see cref="IntervenerPartyRoleCatalog"/>).</summary>
    public string Role { get; set; } = IntervenerPartyRoleCatalog.Applicant;

    /// <summary>طبيعة الطرف: natural / legal / public (<see cref="PartyNatureCatalog"/>).</summary>
    public string PartyNature { get; set; } = PartyNatureCatalog.Natural;

    // ── هوية الشخص الطبيعي ──────────────────────────────────────────────
    /// <summary>للشخص الطبيعي: الاسم الثلاثي. وللشخص الاعتباري: الاسم الاعتباري.</summary>
    public string? Name { get; set; }
    public string? Father { get; set; }
    public string? Family { get; set; }
    public string? Mother { get; set; }
    public string? Birth { get; set; }
    public string? Register { get; set; }
    public string? NationalId { get; set; }

    /// <summary>نوع العنوان: عنوان / موطن مختار / وكيل (تُعرض «وكيله القانوني»).</summary>
    public string? AddressType { get; set; } = "عنوان";
    public string? Address { get; set; }

    // ── «الوارث أولًا»: صفة التمثيل + المورث ────────────────────────────
    /// <summary>صفة التمثيل: أصالة / إضافة لتركة / أصالة وإضافة (<see cref="RepresentationTypeCatalog"/>).</summary>
    public string? RepresentationType { get; set; } = "أصالة";
    public string? DeceasedName { get; set; }
    public string? DeceasedFather { get; set; }
    public string? DeceasedFamily { get; set; }

    // ── الممثل الشرعي (اختياري) ─────────────────────────────────────────
    public string? RepresentativeName { get; set; }
    public string? RepresentativeFather { get; set; }
    public string? RepresentativeFamily { get; set; }
    /// <summary>صفة الممثل الشرعي: ولي / وصي / قيم.</summary>
    public string? RepresentativeCapacity { get; set; }
    public string? RepresentativeAddressType { get; set; }
    public string? RepresentativeAddress { get; set; }

    // ── الشخص الاعتباري / الجهة العامة ──────────────────────────────────
    /// <summary>فرع الجهة (للجهة العامة من السجل المرجعي).</summary>
    public string? EntityBranch { get; set; }
    public string? Governorate { get; set; }
    /// <summary>رقم تسجيل الشخص الاعتباري (اختياري).</summary>
    public string? RegistrationNumber { get; set; }
    /// <summary>من يمثل الشخص الاعتباري (اختياري).</summary>
    public string? RepresentedBy { get; set; }

    /// <summary>معرّف قيد الجهة في السجل المرجعي — للجهة العامة فقط.</summary>
    public int? RegistryId { get; set; }
    public PublicEntity? Registry { get; set; }

    public Document Document { get; set; } = null!;
}
