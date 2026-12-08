using DocGenerator.Application.Services;
using DocGenerator.Application.Tests.TestHelpers;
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

    [Fact]
    public void CopySourcePartiesAndBond_StoresEmptySelectorAsNull()
    {
        // توحيد التخزين: إنشاء المناب ومزامنته يخزّنان الفارغ `null` لا "".
        var source = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "   ",
        };
        var target = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };

        DocumentDelegationService.CopySourcePartiesAndBond(source, target);

        Assert.Null(target.ContractTypeSelector);
    }

    [Fact]
    public void ValidateTargetEdit_TreatsBomSelectorAsEquivalentToNormalizedValue()
    {
        // W8b-F3-R3: مخزَّن قديم `"\uFEFFعادي"` مع طلب مطبَّع `"عادي"` ليس فرقًا مقفولًا.
        var doc = new Document
        {
            SourceDelegationId = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "\uFEFFعادي",
        };
        var request = MirrorRequests.MirrorRequest(doc);
        request.ContractTypeSelector = ContractTypeCatalog.Ordinary;

        NewPureService().ValidateTargetEdit(doc, request); // لا يرمي.
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateTargetEdit_TreatsBlankSelectorAsBanking(string? storedSelector)
    {
        // صف قديم مخزَّن فارغًا مقابل طلب «مصرفي» (ما يعيده `toUpsert`) ليس تعديلًا مقفولًا.
        var doc = new Document
        {
            SourceDelegationId = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = storedSelector,
        };
        var request = MirrorRequests.MirrorRequest(doc);
        request.ContractTypeSelector = ContractTypeCatalog.Banking;

        NewPureService().ValidateTargetEdit(doc, request); // لا يرمي.
    }

    [Fact]
    public void ValidateTargetEdit_StillLocksRealSelectorChange()
    {
        // بوابة تحكم سلبية: تغيير تصنيف حقيقي (عادي ← مصرفي) يبقى مرفوضًا.
        var doc = new Document
        {
            SourceDelegationId = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = ContractTypeCatalog.Ordinary,
        };
        var request = MirrorRequests.MirrorRequest(doc);
        request.ContractTypeSelector = ContractTypeCatalog.Banking;

        var ex = Assert.Throws<ArgumentException>(() => NewPureService().ValidateTargetEdit(doc, request));
        Assert.Contains("نوع العقد (المفصل)", ex.Message);
    }

    /// <summary>
    /// `ValidateTargetEdit` نقيّ (لا يلمس القاعدة/التبعيات)، فيُنشأ بخدمة بلا تبعيات —
    /// الاختبار يعمل محليًا بدل `PostgresFact` (W8b-F3-R3).
    /// </summary>
    private static DocumentDelegationService NewPureService() =>
        new(null!, null!, null!, null!, null!, null!, TestClock.Provider, TestClock.TimeZone);
}
