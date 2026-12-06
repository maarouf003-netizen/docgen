using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// حارس صفة «الجهة العامة طالبة ترميم» (restoration): نسخة طبق الأصل من «طالبة تنفيذ» في
/// الحقول والحالات والمنطق — نفس تحققات المقترض/تاريخ القيد/المبالغ، وآلة حالة كاملة بلا
/// قيود التدخل، والإنابة مسموحة، وقائمة الجهات الطالبة وحقلا ورود الملف محفوظان.
/// </summary>
public sealed class DocumentRestorationValidationTests
{
    private static DocumentUpsertRequest Base() => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Restoration,
        FileNumber = "12",
        FileYear = "2026",
        FileRegistrationDate = "1/8/2026",
        BorrowerName = "مقترض",
        BorrowerFather = "أب",
        BorrowerFamily = "عائلة",
        ContractTypeSelector = "مصرفي",
        ApplicantPublicEntities = new()
        {
            new ApplicantPublicEntityDto(null, "وزارة المالية", "دمشق", "دمشق", 7),
        },
        FileArrivalNumber = "55",
        FileArrivalDate = "2/8/2026",
        AmountNumeric = 1000,
    };

    /// <summary>التحقق بترتيب `CreateDocumentCommand` نفسه — لا تبقى خطوة غير مغطاة.</summary>
    private static void ValidatePipeline(DocumentUpsertRequest request)
    {
        DocumentValidator.NormalizeCollections(request);
        DocumentValidator.ValidateSide(request);
        DocumentValidator.ValidatePartiesPresent(request);
        DocumentValidator.ValidateExecutedRequest(request);
        DocumentValidator.ValidateIntervenerRequest(request);
        DocumentValidator.ValidateGuarantorCount(request);
        DocumentValidator.ValidateRegistrationDate(request);
        DocumentValidator.ValidateRepresentativeHeirExclusivity(request);
        DocumentValidator.ValidateAnnexes(request);
    }

    [Fact]
    public void Catalog_Defines_Restoration_Last_In_OrderedSides()
    {
        Assert.Equal(GeneralEntitySideCatalog.Restoration, GeneralEntitySideCatalog.OrderedSides[^1]);
        Assert.Contains(GeneralEntitySideCatalog.Restoration, GeneralEntitySideCatalog.ValidSides);
        Assert.True(GeneralEntitySideCatalog.IsRestoration(GeneralEntitySideCatalog.Restoration));
        Assert.False(GeneralEntitySideCatalog.IsRestoration(GeneralEntitySideCatalog.Applicant));
        Assert.Equal("الجهة العامة طالبة ترميم", GeneralEntitySideCatalog.ToLabel(GeneralEntitySideCatalog.Restoration));
    }

    [Fact]
    public void IsApplicantLike_Includes_Restoration_Not_Executed()
    {
        Assert.True(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Restoration));
        Assert.False(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Executed));
        Assert.False(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Deposit));
        // «طالبة ترميم» ليست من عائلة «منفذ عليها» ولا «متدخلة».
        Assert.False(GeneralEntitySideCatalog.IsExecutedLike(GeneralEntitySideCatalog.Restoration));
        Assert.False(GeneralEntitySideCatalog.IsIntervener(GeneralEntitySideCatalog.Restoration));
    }

    [Fact]
    public void Complete_Request_Passes()
    {
        ValidatePipeline(Base());
    }

    [Fact]
    public void Missing_Borrower_Throws()
    {
        var request = Base();
        request.BorrowerName = "";
        var ex = Assert.Throws<ArgumentException>(() => ValidatePipeline(request));
        Assert.Contains("المقترض", ex.Message);
    }

    [Fact]
    public void Registered_File_Requires_RegistrationDate()
    {
        var request = Base();
        request.FileRegistrationDate = "";
        var ex = Assert.Throws<ArgumentException>(() => ValidatePipeline(request));
        Assert.Contains("تاريخ قيد الملف", ex.Message);
    }

    [Fact]
    public void Draft_File_Does_Not_Require_RegistrationDate()
    {
        var request = Base();
        request.FileNumber = "";
        request.FileYear = "";
        request.FileRegistrationDate = "";
        ValidatePipeline(request);
    }

    [Fact]
    public void Banking_Contract_Is_Allowed_Like_Applicant()
    {
        var request = Base();
        request.ContractTypeSelector = "مصرفي";
        ValidatePipeline(request);
    }

    [Fact]
    public void Mapper_Preserves_ApplicantEntities_And_FileArrival()
    {
        var request = Base();
        var doc = new Document();
        DocumentUpsertMapper.ApplyRequest(doc, request);

        var entity = Assert.Single(doc.ApplicantPublicEntities);
        Assert.Equal("وزارة المالية", entity.Name);
        Assert.Equal(7, entity.RegistryId);
        Assert.Equal("55", doc.FileArrivalNumber);
        Assert.Equal("2/8/2026", doc.FileArrivalDate);
        Assert.Equal(GeneralEntitySideCatalog.Restoration, doc.GeneralEntitySide);
    }

    [Fact]
    public void Mapper_Clears_ApplicantEntities_For_Intervener()
    {
        var request = Base();
        request.GeneralEntitySide = GeneralEntitySideCatalog.Intervener;
        var doc = new Document();
        DocumentUpsertMapper.ApplyRequest(doc, request);

        Assert.Empty(doc.ApplicantPublicEntities);
        Assert.Null(doc.FileArrivalNumber);
        Assert.Null(doc.FileArrivalDate);
    }

    [Fact]
    public void Mapper_Clears_ApplicantEntities_For_Executed()
    {
        var request = Base();
        request.GeneralEntitySide = GeneralEntitySideCatalog.Executed;
        request.BorrowerName = "";
        var doc = new Document();
        DocumentUpsertMapper.ApplyRequest(doc, request);

        Assert.Empty(doc.ApplicantPublicEntities);
        Assert.Null(doc.FileArrivalNumber);
        Assert.Null(doc.FileArrivalDate);
    }

    [Fact]
    public void Delegation_Whitelist_Allows_Restoration_And_Rejects_Executed()
    {
        // متداول مقيد: تمر الإنابة على ملف الترميم كملف «طالبة تنفيذ» حرفيًا.
        var source = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Restoration, IsDraft = false };
        DocumentDelegationService.ValidateSourceForDelegation(source);

        var executed = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Executed, IsDraft = false };
        var ex = Assert.Throws<ArgumentException>(() =>
            DocumentDelegationService.ValidateSourceForDelegation(executed));
        Assert.Contains("طالبة التنفيذ", ex.Message);
        Assert.Contains("طالبة ترميم", ex.Message);
    }

    [Fact]
    public void StatusMachine_Selection_Is_Full_For_Restoration_And_Restricted_For_Intervener()
    {
        // نقطة الاختيار الفعلية التي يستخدمها مسار تغيير الحالة.
        var restoration = ExecutionStatusCatalog.AllowedStatusChangesForSide(
            GeneralEntitySideCatalog.Restoration, ExecutionStatusCatalog.StateCirculating);
        Assert.Contains(ExecutionStatusCatalog.Deferred, restoration);
        Assert.Contains(ExecutionStatusCatalog.ExecutedBySettlement, restoration);
        Assert.Contains(ExecutionStatusCatalog.ExecutedForcibly, restoration);
        Assert.Contains(ExecutionStatusCatalog.StateStruckOff, restoration);
        Assert.Contains(ExecutionStatusCatalog.ReferredToStart, restoration);

        // المقارنة الحاكمة: التدخل آلة مُقيّدة — تُثبت أن الاختيار يفرّق فعلًا.
        var intervener = ExecutionStatusCatalog.AllowedStatusChangesForSide(
            GeneralEntitySideCatalog.Intervener, ExecutionStatusCatalog.StateCirculating);
        Assert.DoesNotContain(ExecutionStatusCatalog.Deferred, intervener);
        Assert.DoesNotContain(ExecutionStatusCatalog.ReferredToStart, intervener);
    }
}
