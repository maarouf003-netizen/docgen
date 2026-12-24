using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// تسمية قراءة لأصل (عقار/مركبة/متجر/متجر غير مسجل/منقولات أخرى) — مصدر الحقيقة الوحيد
/// لوصف الأصل في النصوص والإنابات. للعقار تُبنى هويته من رقم المحضر ثم رقم العقار ثم المنطقة
/// العقارية بترتيب «الأساس»: رقم المحضر (إن وُجد) يفرّد العقارَ الواحد متعدّد المحاضر، ورقم
/// العقار يتشابه بين مناطق عقارية فتلزم المنطقة. تبقى الأنواع الأخرى (مركبة/متجر/كفالة/غير
/// مسجل/منقولات أخرى) كما هي.
/// </summary>
public static class AssetDisplay
{
    public static string Label(Asset a)
    {
        var kind = a.AssetKind;
        if (kind == AssetKindCatalog.RealEstate)
        {
            // الهوية بترتيب «الأساس»: المحضر ← رقم العقار ← المنطقة العقارية، بلا أجزاء فارغة.
            var parts = new List<string>(3);
            var caseNumber = (a.CaseNumber ?? string.Empty).Trim();
            var propertyNumber = (a.PropertyNumber ?? string.Empty).Trim();
            var district = (a.PropertyDistrict ?? string.Empty).Trim();
            if (caseNumber.Length > 0)
                parts.Add($"المحضر {caseNumber}");
            if (propertyNumber.Length > 0)
                parts.Add($"العقار {propertyNumber}");
            if (district.Length > 0)
                parts.Add($"المنطقة العقارية {district}");
            if (parts.Count > 0)
                return string.Join(" من ", parts);

            // لا هوية متاحة: يبقى مسار الوصف الحر ثم المعرف (أصول وصفية/قديمة) بلا تغيير.
            var property = (a.Property ?? string.Empty).Trim();
            if (property.Length > 0)
                return property;
            return $"عقار {a.Id}";
        }
        if (kind == AssetKindCatalog.Vehicle)
        {
            var type = (a.VehicleType ?? string.Empty).Trim();
            var plate = (a.PlateNumber ?? string.Empty).Trim();
            if (type.Length > 0 && plate.Length > 0) return $"مركبة {type} — لوحة {plate}";
            if (plate.Length > 0) return $"مركبة لوحة {plate}";
            return type.Length > 0 ? $"مركبة {type}" : $"مركبة {a.Id}";
        }
        if (kind == AssetKindCatalog.Shop)
        {
            var reg = (a.RegisterNumber ?? string.Empty).Trim();
            if (reg.Length > 0) return $"متجر سجل رقم {reg}";
            return string.IsNullOrWhiteSpace(a.ShopDescription) ? $"متجر {a.Id}" : a.ShopDescription.Trim();
        }
        if (kind == AssetKindCatalog.UnregisteredShop)
        {
            var license = (a.LicenseNumber ?? string.Empty).Trim();
            if (license.Length > 0) return $"متجر غير مسجل ترخيص رقم {license}";
            return $"متجر غير مسجل {a.Id}";
        }
        if (kind == AssetKindCatalog.OtherMovables)
        {
            var description = (a.MovableDescription ?? string.Empty).Trim();
            return description.Length > 0 ? $"منقولات أخرى — {description}" : $"منقولات أخرى {a.Id}";
        }
        return string.Empty;
    }
}
