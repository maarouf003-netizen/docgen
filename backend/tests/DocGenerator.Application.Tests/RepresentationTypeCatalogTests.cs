using DocGenerator.Application.Common;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `W11-F4`: مصدر واحد لصفات التمثيل. الاختبار يثبّت القيم العربية حرفيًا (كشف أي تغيير
/// صامت في الثوابت) وسلوك التطبيع/الاستبدال.
/// </summary>
public sealed class RepresentationTypeCatalogTests
{
    [Fact]
    public void Constants_MatchTheStoredArabicValues()
    {
        Assert.Equal("أصالة", RepresentationTypeCatalog.Original);
        Assert.Equal("إضافة لتركة", RepresentationTypeCatalog.EstateOnly);
        Assert.Equal("أصالة وإضافة", RepresentationTypeCatalog.OriginalAndEstate);
    }

    [Theory]
    [InlineData("إضافة لتركة", true)]
    [InlineData("أصالة وإضافة", true)]
    [InlineData("أصالة", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("قيمة قديمة", false)]
    public void IsEstate_OnlyTheTwoEstateTypes(string? value, bool expected)
        => Assert.Equal(expected, RepresentationTypeCatalog.IsEstate(value));

    [Theory]
    [InlineData("إضافة لتركة", "إضافة لتركة")]
    [InlineData("أصالة وإضافة", "أصالة وإضافة")]
    [InlineData("أصالة", "أصالة")]
    [InlineData("", "أصالة")]
    [InlineData(null, "أصالة")]
    [InlineData("غير معروفة", "أصالة")]
    public void Normalize_UnknownValuesBecomeOriginal(string? value, string expected)
        => Assert.Equal(expected, RepresentationTypeCatalog.Normalize(value));

    [Theory]
    [InlineData("إضافة لتركة", "إضافة لتركة")]
    [InlineData("أصالة وإضافة", "أصالة وإضافة")]
    [InlineData(" أصالة وإضافة ", "أصالة وإضافة")]
    [InlineData("أصالة", "إضافة لتركة")]
    [InlineData("", "إضافة لتركة")]
    [InlineData(null, "إضافة لتركة")]
    [InlineData("غير معروفة", "إضافة لتركة")]
    public void NormalizeHeirCapacity_TwoStatesOnly_UnknownFallsBackToEstateOnly(string? value, string expected)
        => Assert.Equal(expected, RepresentationTypeCatalog.NormalizeHeirCapacity(value));
}
