using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

[Trait("Category", "Unit")]
public sealed class ContractTypeCatalogTests
{
    [Theory]
    [InlineData("عادي", false)]
    [InlineData(" عادي ", false)]
    [InlineData("عادي\t", false)]
    [InlineData("عادي\n", false)]
    [InlineData("عادي\r", false)]
    [InlineData("عادي\u00A0", false)] // NBSP
    [InlineData("\u2000عادي", false)] // EN QUAD
    [InlineData("عادي\u2028", false)] // LINE SEPARATOR
    [InlineData("عادي\v", false)] // vertical tab
    [InlineData("عادي\f", false)] // form feed
    [InlineData("مصرفي", true)]
    [InlineData("مصرفي\u00A0", true)]
    [InlineData("\uFEFFمصرفي", true)] // BOM قبل القيمة
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("مجهول", true)]
    [InlineData("\uFEFFعادي", false)]
    public void IsBanking_UsesOnlyExplicitOrdinaryAsOrdinary(string? selector, bool expected)
    {
        Assert.Equal(expected, ContractTypeCatalog.IsBanking(selector));
    }

    [Theory]
    [InlineData("عادي", true)]
    [InlineData(" عادي ", true)]
    [InlineData("عادي\u00A0", true)]
    [InlineData("\u2000عادي", true)]
    [InlineData("\u0085عادي", true)] // NEL: يشذّبه Trim() في .NET ولا يشمله \s في JS
    [InlineData("\uFEFFعادي", true)] // BOM: يشذّبه trim() في JS؛ صار التشذيب موحّدًا
    [InlineData("عادي\uFEFF", true)]
    [InlineData("مصرفي", false)]
    [InlineData(null, false)]
    public void IsOrdinary_TrimsUnicodeWhitespace(string? selector, bool expected)
    {
        Assert.Equal(expected, ContractTypeCatalog.IsOrdinary(selector));
    }

    [Theory]
    [InlineData("مصرفي", true)]
    [InlineData(" مصرفي ", true)]
    [InlineData("مصرفي\u00A0", true)]
    [InlineData("\uFEFFمصرفي", true)] // BOM قبل القيمة
    [InlineData("عادي", false)]
    [InlineData(" عادي ", false)]
    [InlineData("\uFEFFعادي", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData("تسليف", false)]
    public void IsExplicitBanking_OnlyExplicitBankingCounts(string? selector, bool expected)
    {
        Assert.Equal(expected, ContractTypeCatalog.IsExplicitBanking(selector));
    }

    [Theory]
    [InlineData("عادي\u00A0", "عادي")] // NBSP
    [InlineData("\u2000عادي", "عادي")] // EN QUAD
    [InlineData("عادي\u2028", "عادي")] // LINE SEPARATOR
    [InlineData("عادي\v", "عادي")] // vertical tab
    [InlineData("عادي\f", "عادي")] // form feed
    [InlineData("\u0085عادي", "عادي")] // NEL
    [InlineData("\uFEFFعادي", "عادي")] // BOM
    [InlineData("عادي\uFEFF", "عادي")]
    [InlineData("\uFEFF", "")]
    [InlineData("\u0085", "")]
    [InlineData(" عادي ", "عادي")]
    [InlineData("مصرفي", "مصرفي")]
    [InlineData("  ", "")]
    [InlineData("", "")]
    public void Normalize_TrimsWhitespace(string? input, string? expected)
    {
        Assert.Equal(expected, ContractTypeCatalog.Normalize(input));
    }

    [Fact]
    public void Normalize_PreservesNull()
    {
        Assert.Null(ContractTypeCatalog.Normalize(null));
    }
}
