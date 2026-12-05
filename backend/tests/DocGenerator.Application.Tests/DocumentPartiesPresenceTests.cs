using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// حارس وجود الأطراف (ف2): عائلة «منفذ عليها/عرض وايداع» تتطلب ≥1 طالب تنفيذ/عرض و≥1
/// منفذ عليه صريحين؛ و«طالبة تنفيذ» تتطلب منفذًا عليه (المقترض) والدولة طالبة ضمنًا.
/// </summary>
public sealed class DocumentPartiesPresenceTests
{
    private static DocumentUpsertRequest Executed() => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Executed,
    };

    private static ExecutionApplicantDto Applicant() =>
        new(null, "طالب", null, null, null, "أصالة", null, null, null, null, null, null, null, null);

    private static ExecutedPublicEntityDto ExecutedEntity() =>
        new(null, "المصرف العقاري", "فرع المزة");

    [Fact]
    public void ExecutedLike_WithoutApplicant_Throws()
    {
        var request = Executed();
        request.ExecutedPublicEntities = new() { ExecutedEntity() };

        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidatePartiesPresent(request));
        Assert.Contains("طالب تنفيذ", ex.Message);
    }

    [Fact]
    public void ExecutedLike_WithoutExecuted_Throws()
    {
        var request = Executed();
        request.ExecutionApplicants = new() { Applicant() };

        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidatePartiesPresent(request));
        Assert.Contains("منفذ عليه", ex.Message);
    }

    [Fact]
    public void ExecutedLike_WithBoth_Passes()
    {
        var request = Executed();
        request.ExecutionApplicants = new() { Applicant() };
        request.ExecutedNaturalPersons = new()
        {
            new ExecutedNaturalPersonDto(null, "سامر", null, null, "عنوان", null, "أصالة", null, null, null, null, null, null, null, null, null),
        };

        DocumentValidator.ValidatePartiesPresent(request);
    }

    [Fact]
    public void ApplicantSide_WithoutBorrower_Throws()
    {
        var request = new DocumentUpsertRequest { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };

        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidatePartiesPresent(request));
        Assert.Equal("اسم المقترض مطلوب", ex.Message);
    }

    [Fact]
    public void ApplicantSide_WithBorrower_Passes()
    {
        var request = new DocumentUpsertRequest
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            BorrowerName = "أحمد",
        };

        DocumentValidator.ValidatePartiesPresent(request);
    }
}
