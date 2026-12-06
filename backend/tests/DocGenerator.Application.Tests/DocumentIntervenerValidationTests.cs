using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// حارس صفة «الجهة العامة متدخلة»: ملف مستقل مقيد برقم وسنة، تاريخ تدخل، جهة عامة واحدة
/// مربوطة بالسجل، وطرف أصلي لكل دور (طالب/منفذ عليه). وتُقصى الحالات غير المسموحة
/// (تريث/محال الى البداية/إنابة/استرداد) في آلة الحالة المقيدة.
/// </summary>
public sealed class DocumentIntervenerValidationTests
{
    private static DocumentUpsertRequest Base() => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Intervener,
        FileNumber = "12",
        FileYear = "2026",
        InterventionDate = "1/8/2026",
        IntervenerPublicEntities = new()
        {
            new IntervenerPublicEntityDto(null, "وزارة المالية", "دمشق", "دمشق", 7),
        },
        IntervenerParties = new()
        {
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Applicant,
                Nature: PartyNatureCatalog.Natural, Name: "طالب"),
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Executed,
                Nature: PartyNatureCatalog.PublicEntity, Name: "جهة منفذ عليها", RegistryId: 9),
        },
    };

    [Fact]
    public void Complete_Request_Passes()
    {
        DocumentValidator.ValidateIntervenerRequest(Base());
    }

    [Fact]
    public void Missing_FileIdentity_Throws()
    {
        var request = Base();
        request.FileNumber = "";
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("رقم وسنة الملف", ex.Message);
    }

    [Fact]
    public void Missing_InterventionDate_Throws()
    {
        var request = Base();
        request.InterventionDate = "";
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("تاريخ التدخل", ex.Message);
    }

    [Fact]
    public void Missing_InitiatorEntity_Throws()
    {
        var request = Base();
        request.IntervenerPublicEntities = new();
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("الجهة العامة المتدخلة", ex.Message);
    }

    [Fact]
    public void Initiator_Without_Registry_Throws()
    {
        var request = Base();
        request.IntervenerPublicEntities = new() { new IntervenerPublicEntityDto(null, "جهة", "فرع") };
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("السجل المرجعي", ex.Message);
    }

    [Fact]
    public void Multiple_Initiators_Throws()
    {
        var request = Base();
        request.IntervenerPublicEntities = new()
        {
            new IntervenerPublicEntityDto(null, "أ", "فرع", "دمشق", 1),
            new IntervenerPublicEntityDto(null, "ب", "فرع", "دمشق", 2),
        };
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("واحدة فقط", ex.Message);
    }

    [Fact]
    public void Missing_ApplicantParty_Throws()
    {
        var request = Base();
        request.IntervenerParties = request.IntervenerParties
            .Where(p => p.Role == IntervenerPartyRoleCatalog.Executed).ToList();
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("طالب تنفيذ", ex.Message);
    }

    [Fact]
    public void Missing_ExecutedParty_Throws()
    {
        var request = Base();
        request.IntervenerParties = request.IntervenerParties
            .Where(p => p.Role != IntervenerPartyRoleCatalog.Executed).ToList();
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("منفذ عليه", ex.Message);
    }

    [Fact]
    public void Borrower_Fields_Are_Rejected()
    {
        var request = Base();
        request.BorrowerName = "مقترض";
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("لا يتضمن", ex.Message);
    }

    [Fact]
    public void Padded_Public_Nature_Without_Registry_Throws()
    {
        var request = Base();
        request.IntervenerParties = new()
        {
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Applicant,
                Nature: " public ", Name: "جهة عامة"),
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Executed,
                Nature: PartyNatureCatalog.Natural, Name: "منفذ عليه"),
        };
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("السجل المرجعي", ex.Message);
    }

    [Fact]
    public void Public_Party_Without_Registry_Throws()
    {
        var request = Base();
        request.IntervenerParties = new()
        {
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Applicant,
                Nature: PartyNatureCatalog.PublicEntity, Name: "جهة عامة", RegistryId: null),
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Executed,
                Nature: PartyNatureCatalog.Natural, Name: "منفذ عليه"),
        };
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateIntervenerRequest(request));
        Assert.Contains("السجل المرجعي", ex.Message);
    }

    [Fact]
    public void NonIntervener_Request_Is_Ignored()
    {
        var request = new DocumentUpsertRequest { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };
        DocumentValidator.ValidateIntervenerRequest(request);
    }

    [Fact]
    public void ValidateSide_Accepts_Intervener()
    {
        var request = new DocumentUpsertRequest { GeneralEntitySide = GeneralEntitySideCatalog.Intervener };
        DocumentValidator.ValidateSide(request);
        Assert.Equal(GeneralEntitySideCatalog.Intervener, request.GeneralEntitySide);
    }

    [Fact]
    public void Intervener_StatusMachine_Excludes_Deferred_And_Referred()
    {
        var circulating = ExecutionStatusCatalog.AllowedStatusChangesForIntervener(
            ExecutionStatusCatalog.StateCirculating);

        Assert.Contains(ExecutionStatusCatalog.ExecutedBySettlement, circulating);
        Assert.Contains(ExecutionStatusCatalog.ExecutedForcibly, circulating);
        Assert.Contains(ExecutionStatusCatalog.StateStruckOff, circulating);
        Assert.DoesNotContain(ExecutionStatusCatalog.Deferred, circulating);
        Assert.DoesNotContain(ExecutionStatusCatalog.ReferredToStart, circulating);
        Assert.DoesNotContain(ExecutionStatusCatalog.DelegationExecuted, circulating);

        Assert.Empty(ExecutionStatusCatalog.AllowedStatusChangesForIntervener(
            ExecutionStatusCatalog.ExecutedForcibly));
        Assert.Empty(ExecutionStatusCatalog.AllowedStatusChangesForIntervener(
            ExecutionStatusCatalog.ExecutedBySettlement));
    }

    [Fact]
    public void Mapper_Keeps_Extended_Address_And_Representative_Values()
    {
        var request = Base();
        request.IntervenerParties = new()
        {
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Applicant,
                Nature: PartyNatureCatalog.Natural, Name: "طالب",
                AddressType: "موطن مختار",
                RepresentativeName: "ممثل",
                RepresentativeCapacity: "وصي",
                RepresentativeAddressType: "وكيل قانوني"),
            new IntervenerPartyDto(null, Role: IntervenerPartyRoleCatalog.Executed,
                Nature: PartyNatureCatalog.Natural, Name: "منفذ عليه"),
        };

        var doc = new Document();
        DocumentUpsertMapper.ApplyRequest(doc, request);

        var applicant = Assert.Single(
            doc.IntervenerParties, p => p.Role == IntervenerPartyRoleCatalog.Applicant);
        Assert.Equal("موطن مختار", applicant.AddressType);
        Assert.Equal("وصي", applicant.RepresentativeCapacity);
        Assert.Equal("وكيل قانوني", applicant.RepresentativeAddressType);
    }

    [Fact]
    public void IsApplicantLike_Includes_Intervener_Not_Executed()
    {
        Assert.True(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Applicant));
        Assert.True(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Intervener));
        Assert.False(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Executed));
        Assert.False(GeneralEntitySideCatalog.IsApplicantLike(GeneralEntitySideCatalog.Deposit));
    }
}
