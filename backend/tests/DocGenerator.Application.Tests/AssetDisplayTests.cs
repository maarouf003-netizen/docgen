using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// تثبيت هوية تسمية العقار: رقم المحضر ثم رقم العقار ثم المنطقة العقارية بترتيب «الأساس»
/// (مرآة حرفية لـ assetDisplayName الأمامية). المنطقة العقارية هوية للعقار إذ يتشابه رقمه
/// بين مناطق عقارية عدة، ورقم المحضر يفرّد العقارَ الواحد متعدّد المحاضر.
/// </summary>
[Trait("Category", "Unit")]
public class AssetDisplayTests
{
    private static Asset Estate(
        string? caseNumber = null,
        string? propertyNumber = null,
        string? district = null,
        string? property = null,
        int id = 5) => new()
        {
            Id = id,
            AssetKind = AssetKindCatalog.RealEstate,
            CaseNumber = caseNumber,
            PropertyNumber = propertyNumber,
            PropertyDistrict = district,
            Property = property,
        };

    [Fact]
    public void Label_RealEstate_CaseThenNumberThenDistrict()
    {
        Assert.Equal(
            "المحضر 45/2026 من العقار 77 من المنطقة العقارية المزة",
            AssetDisplay.Label(Estate("45/2026", "77", "المزة")));
    }

    [Fact]
    public void Label_RealEstate_WithoutCase_UsesNumberThenDistrict()
    {
        Assert.Equal(
            "العقار 77 من المنطقة العقارية المزة",
            AssetDisplay.Label(Estate(propertyNumber: "77", district: "المزة")));
    }

    [Fact]
    public void Label_RealEstate_CaseAndNumberWithoutDistrict()
    {
        Assert.Equal(
            "المحضر 45/2026 من العقار 77",
            AssetDisplay.Label(Estate("45/2026", "77")));
    }

    [Fact]
    public void Label_RealEstate_CaseOnly()
    {
        Assert.Equal("المحضر 45/2026", AssetDisplay.Label(Estate(caseNumber: "45/2026")));
    }

    [Fact]
    public void Label_RealEstate_NumberOnly()
    {
        Assert.Equal("العقار 77", AssetDisplay.Label(Estate(propertyNumber: "77")));
    }

    [Fact]
    public void Label_RealEstate_DistrictOnly()
    {
        Assert.Equal("المنطقة العقارية المزة", AssetDisplay.Label(Estate(district: "المزة")));
    }

    [Fact]
    public void Label_RealEstate_TrimsEachPart()
    {
        Assert.Equal(
            "المحضر 45/2026 من العقار 77 من المنطقة العقارية المزة",
            AssetDisplay.Label(Estate(" 45/2026 ", "  77  ", " المزة ")));
    }

    [Fact]
    public void Label_RealEstate_WhitespaceOnlyPartsAreIgnored()
    {
        // رقم المحضر ورقم العقار مسافات فقط — يُتجاهلان ويبقى القسم غير الفارغ وحده.
        Assert.Equal(
            "المنطقة العقارية المزة",
            AssetDisplay.Label(Estate("   ", "   ", "المزة")));
    }

    [Fact]
    public void Label_RealEstate_NoIdentity_FallsBackToProperty()
    {
        Assert.Equal("بيت المزة", AssetDisplay.Label(Estate(property: "  بيت المزة ")));
    }

    [Fact]
    public void Label_RealEstate_IdentityWinsOverProperty()
    {
        // الوصف الحر لا يظهر عند وجود أي حقل هوية (الرقم/المنطقة/المحضر).
        Assert.Equal(
            "العقار 77",
            AssetDisplay.Label(Estate(propertyNumber: "77", property: "بيت المزة")));
    }

    [Fact]
    public void Label_RealEstate_AllIdentityEmpty_FallsBackToId()
    {
        Assert.Equal("عقار 5", AssetDisplay.Label(Estate(id: 5)));
    }

    [Fact]
    public void Label_Vehicle_TrimsParts()
    {
        Assert.Equal("مركبة سيارة — لوحة 123", AssetDisplay.Label(new Asset
        {
            Id = 5,
            AssetKind = AssetKindCatalog.Vehicle,
            VehicleType = " سيارة ",
            PlateNumber = " 123 ",
        }));
    }

    [Fact]
    public void Label_Shop_TrimsRegister()
    {
        Assert.Equal("متجر سجل رقم 888", AssetDisplay.Label(new Asset
        {
            Id = 5,
            AssetKind = AssetKindCatalog.Shop,
            RegisterNumber = " 888 ",
        }));
    }
}
