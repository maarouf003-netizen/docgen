using DocGenerator.Application.Common;
using System.Text.Json;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.DTOs;

public record GuarantorDto(
    int? Id,
    int GuarantorNumber,
    string? Name,
    string? Father,
    string? Family,
    string? Mother,
    string? Birth,
    string? Register,
    string? NationalId,
    string? Address,
    string? AddressType,
    string? RepresentativeName,
    string? RepresentativeFather,
    string? RepresentativeFamily,
    string? RepresentativeCapacity,
    string? RepresentativeAddressType,
    string? RepresentativeAddress,
    List<HeirDto>? Heirs = null,
    string? Nature = PartyNatureCatalog.Natural,
    string? RegistrationNumber = null,
    string? RepresentedBy = null);

/// <summary>
/// وريث لمنفذ عليه متوفى. القيمة الفارغة في الحقلين (AddressType أو Address) تُلغى
/// السابقة «عنوانه/يمثله» في المستندات فيُذكر الاسم الثلاثي للوريث فقط.
/// </summary>
public record HeirDto(
    int? Id,
    string? Name,
    string? Father,
    string? Family,
    string? Capacity,
    string? AddressType,
    string? Address,
    string? RepresentativeName = null,
    string? RepresentativeFather = null,
    string? RepresentativeFamily = null,
    string? RepresentativeCapacity = null,
    string? RepresentativeAddressType = null,
    string? RepresentativeAddress = null);

/// <summary>
/// مال مرهون ضمن قائمة الأموال المرهونة (منقول أو غير منقول). الملاك قائمة أسماء (واحد أو أكثر)
/// بترتيب الاختيار، وتُستخدم في النصوص والتوليد مجمعةً، ويُوجَّه توليد 005/006 لكل وريثٍ من الورثة.
/// الحقول غير المعنية بنوع الأصل تبقى فارغة.
/// </summary>
public record AssetDto(
    int? Id,
    string? AssetKind,
    List<string>? Owners,
    string? ShareType,
    // العقار
    string? Property,
    string? PropertyNumber,
    string? PropertyDistrict,
    string? LandRegistry,
    // المركبة
    string? VehicleType,
    string? VehicleClass,
    string? PlateNumber,
    string? VehicleGovernorate,
    // المتجر المسجل
    string? RegisterNumber,
    /// <summary>تاريخ تسجيل المتجر (نص حر يُفسَّر بصيغ «1/8/2026» فيُخزَّن زمنيًا: مثل بقية تواريخ الملفات).</summary>
    string? RegistrationDate,
    string? ShopGovernorate,
    string? ShopDescription,
    string? ShopLocation,
    // كفالة الرواتب
    string? PublicEntity,
    // المتجر غير المسجل
    string? LicenseNumber,
    /// <summary>تاريخ الترخيص (نص حر يُفسَّر بصيغ «1/8/2026» فيُخزَّن زمنيًا: مثل بقية تواريخ الملفات).</summary>
    string? LicenseDate,
    string? LicenseIssuer,
    // الملاحظات
    string? Notes,
    /// <summary>تاريخ القاء الحجز على الأصل (نص حر يُفسَّر زمنيًا ويُستبدل في قوالب الوورد).</summary>
    string? SeizureDate,
    /// <summary>رقم المحضر (العقار فقط) — نص حر يحفظ صيغ مثل «123/2026».</summary>
    string? CaseNumber = null,
    /// <summary>نوع الحق (العقار/المركبة): «تمام الملكية» أو «حق رقبة» أو «حق انتفاع» — يُطبَّع في الخدمة.</summary>
    string? RightType = null,
    /// <summary>وصف المنقولات (نوع «منقولات أخرى» فقط) — نص حر.</summary>
    string? MovableDescription = null);

public record ExecutionActionDto(
    int Id,
    string Type,
    string Text,
    string? ActionDate,
    string? ReminderDuration,
    string? ReminderColor,
    string? CreatedByName,
    DateTime CreatedAt,
    long Version = 0) : IExportAction;

/// <summary>
/// طالب التنفيذ في وضع «منفذ عليه». الطرف حيٌّ دائمًا؛ وصفته (`RepresentationType`)
/// تصف مظهره (أصالة/إضافة لتركة/أصالة وإضافة)، و`Deceased*` اسم مورثه المتوفى إن كان يمثّل
/// تركة. الاسم الاعتباري حر بلا ربط سجلي (قرار المالك) — لا يوجد حقل `RegistryId`.
/// </summary>
public record ExecutionApplicantDto(
    int? Id,
    string? Name,
    string? Father,
    string? Family,
    string? LegalRepresentative,
    string? RepresentationType,
    string? DeceasedName,
    string? DeceasedFather,
    string? DeceasedFamily,
    string? RepresentativeName,
    string? RepresentativeFather,
    string? RepresentativeFamily,
    string? RepresentativeCapacity,
    string? RepresentativeLegalRepresentative,
    string? Nature = PartyNatureCatalog.Natural,
    string? RegistrationNumber = null,
    string? RepresentedBy = null,
    string? AddressType = null,
    string? Address = null) : IExportApplicant;

/// <summary>الجهة العامة أو الشخص الاعتباري المنفذ عليه في وضع «منفذ عليه».</summary>
public record ExecutedPublicEntityDto(
    int? Id,
    string? EntityName,
    string? EntityBranch,
    string? Nature = PartyNatureCatalog.PublicEntity,
    string? RegistrationNumber = null,
    string? RepresentedBy = null,
    string? AddressType = null,
    string? Address = null,
    string? Governorate = null,
    /// <summary>معرّف قيد الجهة في السجل المرجعي (اختياري — من نافذة الاختيار).</summary>
    int? RegistryId = null) : IExportPublicEntity;

/// <summary>الجهة العامة طالبة التنفيذ في وضع «الجهة العامة طالبة تنفيذ» (اسم الجهة + فرعها + محافظتها).</summary>
public record ApplicantPublicEntityDto(
    int? Id,
    string? Name,
    string? Branch,
    string? Governorate = null,
    /// <summary>معرّف قيد الجهة في السجل المرجعي (اختياري — من نافذة الاختيار).</summary>
    int? RegistryId = null);

/// <summary>سجل تعاقب محامٍ على الملف: منشئ الملف (create) أو إحالة (transfer).</summary>
public record DocumentAssignmentDto(
    int Id,
    string Kind,
    string? LawyerName,
    string? AssignedByName,
    DateTime? AssignedAt);

/// <summary>
/// الشخص الطبيعي المنفذ عليه في وضع «منفذ عليه». الطرف حيٌّ دائمًا؛ صفته تصف مظهره،
/// و`Deceased*` اسم مورثه المتوفى إن كان يمثّل تركة (لا قائمة ورثة تحته؛ كل وارث صفّ مستقل).
/// </summary>
public record ExecutedNaturalPersonDto(
    int? Id,
    string? Name,
    string? Father,
    string? Family,
    string? AddressType,
    string? AddressOrRepresentative,
    string? RepresentationType,
    string? DeceasedName,
    string? DeceasedFather,
    string? DeceasedFamily,
    string? RepresentativeName,
    string? RepresentativeFather,
    string? RepresentativeFamily,
    string? RepresentativeCapacity,
    string? RepresentativeAddressType,
    string? RepresentativeAddress) : IExportNaturalPerson;

/// <summary>الجهة العامة طالبة التدخل في وضع «الجهة العامة متدخلة» (اسم الجهة + فرعها + محافظتها).</summary>
public record IntervenerPublicEntityDto(
    int? Id,
    string? Name,
    string? Branch,
    string? Governorate = null,
    /// <summary>معرّف قيد الجهة في السجل المرجعي (إلزامي لهذه الصفة — من نافذة الاختيار).</summary>
    int? RegistryId = null);

/// <summary>
/// طرف أصلي في ملف «الجهة العامة متدخلة» (طالب التنفيذ أو المنفذ عليه كما كانا في الملف
/// الأصلي). جدول موحّد يحمل الدور والطبيعة الثلاثية: شخص طبيعي (هوية كاملة + «الوارث أولًا»
/// + ممثل اختياري)، شخص اعتباري، أو جهة عامة مربوطة بالسجل المرجعي.
/// </summary>
public record IntervenerPartyDto(
    int? Id,
    string? Role = IntervenerPartyRoleCatalog.Applicant,
    string? Nature = PartyNatureCatalog.Natural,
    string? Name = null,
    string? Father = null,
    string? Family = null,
    string? Mother = null,
    string? Birth = null,
    string? Register = null,
    string? NationalId = null,
    string? AddressType = null,
    string? Address = null,
    string? RepresentationType = null,
    string? DeceasedName = null,
    string? DeceasedFather = null,
    string? DeceasedFamily = null,
    string? RepresentativeName = null,
    string? RepresentativeFather = null,
    string? RepresentativeFamily = null,
    string? RepresentativeCapacity = null,
    string? RepresentativeAddressType = null,
    string? RepresentativeAddress = null,
    string? EntityBranch = null,
    string? Governorate = null,
    string? RegistrationNumber = null,
    string? RepresentedBy = null,
    int? RegistryId = null);
