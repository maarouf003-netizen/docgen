using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// W8b-F3 (متابعة #473): نسخ ملف الإنابة يطبّع «نوع السند»، فلا تتسرّب قيمة قديمة غير مطبَّعة
/// (فراغ Unicode) إلى المستند المناب. اختبار مباشر لدالة النسخ الداخلية (InternalsVisibleTo).
/// </summary>
[Trait("Category", "Unit")]
public sealed class DocumentDelegationBondNormalizationTests
{
    [Fact]
    public void CopySourcePartiesAndBond_NormalizesUnicodeWhitespaceInContractTypeSelector()
    {
        var source = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "عادي\u00A0",
        };
        var target = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };

        DocumentDelegationService.CopySourcePartiesAndBond(source, target);

        Assert.Equal(ContractTypeCatalog.Ordinary, target.ContractTypeSelector);
    }

    [Fact]
    public void CopySourcePartiesAndBond_NormalizesBomInContractTypeSelector()
    {
        var source = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "\uFEFFعادي",
        };
        var target = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };

        DocumentDelegationService.CopySourcePartiesAndBond(source, target);

        Assert.Equal(ContractTypeCatalog.Ordinary, target.ContractTypeSelector);
    }

    [Fact]
    public void MirrorBondInto_NormalizesBomInContractTypeSelector()
    {
        // W8b-F3-R2: قيمة منيبة قديمة تحمل BOM لا تُنسخ خامًّا إلى المناب
        // (‏`DocumentText.Trimmed` وحده لا يزيل `U+FEFF`)، فلا ينقلب تصنيف المناب في الإحصاءات.
        var source = new Document { ContractTypeSelector = "\uFEFFعادي" };
        var target = new Document { ContractTypeSelector = ContractTypeCatalog.Ordinary };

        DocumentDelegationService.MirrorBondInto(source, target, new List<string>());

        Assert.Equal(ContractTypeCatalog.Ordinary, target.ContractTypeSelector);
    }

    [Fact]
    public void CopySourcePartiesAndBond_PreservesNullContractTypeSelector()
    {
        var source = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = null,
        };
        var target = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "مصرفي",
        };

        DocumentDelegationService.CopySourcePartiesAndBond(source, target);

        Assert.Null(target.ContractTypeSelector);
    }
}
