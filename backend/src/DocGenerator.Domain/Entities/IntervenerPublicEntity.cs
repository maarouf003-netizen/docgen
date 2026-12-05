namespace DocGenerator.Domain.Entities;

/// <summary>
/// الجهة العامة طالبة التدخل في وضع «الجهة العامة متدخلة» (صف واحد لكل ملف):
/// اسم الجهة وفرعها ومحافظتها مربوطة بالسجل المرجعي المركزي. تُحل بيانات الاسم
/// والفرع والمحافظة من السجل (لا من نص العميل) كي يبقى الربط صحيحًا.
/// </summary>
public class IntervenerPublicEntity
{
    public int Id { get; set; }
    public int DocumentId { get; set; }

    public string? Name { get; set; }
    public string? Branch { get; set; }

    /// <summary>المحافظة التي تتبع لها الجهة (مثل: دمشق/اللاذقية) — من السجل المرجعي.</summary>
    public string? Governorate { get; set; }

    /// <summary>معرّف قيد هذه الجهة في السجل المرجعي المركزي — إلزامي لهذه الصفة، ويُفكّ بحذف القيد.</summary>
    public int? RegistryId { get; set; }

    /// <summary>القيد المرجعي المرتبط.</summary>
    public PublicEntity? Registry { get; set; }

    public Document Document { get; set; } = null!;
}
