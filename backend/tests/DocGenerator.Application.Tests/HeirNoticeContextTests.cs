using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;

namespace DocGenerator.Application.Tests;

/// <summary>
/// صياغة صفة الوريث في سياق الإخطارات (003) من الحقل المخزَّن <c>HeirCapacity</c>:
/// حالتان فقط («إضافة لتركة» / «أصالة وإضافة»)، وأي قيمة قديمة/أخرى تُطبَّع إلى «إضافة لتركة».
/// </summary>
[Trait("Category", "Unit")]
public sealed class HeirNoticeContextTests
{
    private static Dictionary<string, object> BuildHeirNotice(string? capacity, string address = "المزة")
    {
        var document = new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            Heirs = new List<Heir>
            {
                new()
                {
                    Id = 7,
                    GuarantorNumber = null,
                    HeirName = "محمود",
                    HeirFather = "سامي",
                    HeirFamily = "الحلبي",
                    HeirCapacity = capacity,
                    AddressType = "عنوان",
                    HeirAddress = address,
                },
            },
        };

        var builder = new DocumentContextBuilder(TestClock.Provider, TestClock.TimeZone);
        return builder.BuildContext(document, "003", heirId: 7);
    }

    [Fact]
    public void HeirNotice_EstateOnly_RendersEstatePhrase()
    {
        var context = BuildHeirNotice("إضافة لتركة");

        Assert.Equal(
            "محمود سامي الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)\nعنوانه المزة",
            context["execution_debtor_and_its_adress"]);
    }

    [Fact]
    public void HeirNotice_OriginalAndEstate_RendersOriginalAndEstatePhrase()
    {
        var context = BuildHeirNotice("أصالة وإضافة");

        Assert.Equal(
            "محمود سامي الحلبي أصالة عن نفسه وإضافة لتركة المتوفى (أحمد خالد الخطيب)\nعنوانه المزة",
            context["execution_debtor_and_its_adress"]);
    }

    [Theory]
    [InlineData("أصالة")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("قيمة قديمة")]
    public void HeirNotice_LegacyOrUnknownCapacity_NormalizesToEstateOnly(string? capacity)
    {
        var context = BuildHeirNotice(capacity, address: "");

        Assert.Equal(
            "محمود سامي الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)",
            context["execution_debtor_and_its_adress"]);
    }
}
