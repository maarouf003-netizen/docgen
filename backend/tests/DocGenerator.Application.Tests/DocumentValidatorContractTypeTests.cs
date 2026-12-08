using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;

namespace DocGenerator.Application.Tests;

/// <summary>
/// W8b-F3: تطبيع «نوع السند» عند الكتابة (طبقة العقد) — تشذيب الفراغ (ASCII/Unicode) مع
/// الحفاظ على `null` كما هو، فلا تتباعد دلالة «عادي/مصرفي» بين SQL و C# والواجهة.
/// </summary>
[Trait("Category", "Unit")]
public sealed class DocumentValidatorContractTypeTests
{
    [Theory]
    [InlineData("عادي\u00A0", "عادي")]
    [InlineData(" عادي ", "عادي")]
    [InlineData("مصرفي", "مصرفي")]
    [InlineData("مجهول", "مجهول")]
    public void ValidateContractType_TrimsWhitespaceWithoutChangingMeaning(
        string input, string expected)
    {
        var request = new DocumentUpsertRequest { ContractTypeSelector = input };

        DocumentValidator.ValidateContractType(request);

        Assert.Equal(expected, request.ContractTypeSelector);
    }

    [Fact]
    public void ValidateContractType_PreservesNull()
    {
        var request = new DocumentUpsertRequest { ContractTypeSelector = null };

        DocumentValidator.ValidateContractType(request);

        Assert.Null(request.ContractTypeSelector);
    }
}
