using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// «الوارث أولًا» (W12): الطرف في «منفذ عليه/عرض وايداع» حيٌّ دائمًا، وصفته تصف مظهره في
/// الملف. «إضافة لتركة»/«أصالة وإضافة» تملأ اسم المورث المتوفى (`Deceased*`)، و«أصالة»
/// تُصفّره — ولا قائمة ورثة تحت الطرف (كل وريث صفّ طرف مستقل بصفته ومورثه).
/// </summary>
public sealed class DocumentHeirsRepresentationTests
{
    private static ExecutionApplicantDto Applicant(string representation, string? nature = null) =>
        new(
            Id: null,
            Name: "ياسر محمد علي",
            Father: "محمد",
            Family: "علي",
            LegalRepresentative: null,
            RepresentationType: representation,
            DeceasedName: "محمد ياسر علي",
            DeceasedFather: "ياسر",
            DeceasedFamily: "علي",
            RepresentativeName: null,
            RepresentativeFather: null,
            RepresentativeFamily: null,
            RepresentativeCapacity: null,
            RepresentativeLegalRepresentative: null,
            Nature: nature ?? PartyNatureCatalog.Natural);

    private static ExecutedNaturalPersonDto Person(string representation) =>
        new(
            Id: null,
            Name: "سامر نبيل الحلبي",
            Father: "نبيل",
            Family: "الحلبي",
            AddressType: "عنوان",
            AddressOrRepresentative: "دمشق",
            RepresentationType: representation,
            DeceasedName: "نبيل سامر الحلبي",
            DeceasedFather: "سامر",
            DeceasedFamily: "الحلبي",
            RepresentativeName: null,
            RepresentativeFather: null,
            RepresentativeFamily: null,
            RepresentativeCapacity: null,
            RepresentativeAddressType: null,
            RepresentativeAddress: null);

    private static DocumentUpsertRequest Build(
        ExecutionApplicantDto applicant,
        ExecutedNaturalPersonDto? person = null)
    {
        var request = new DocumentUpsertRequest
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutionApplicants = new List<ExecutionApplicantDto> { applicant },
            ExecutedNaturalPersons = person is null
                ? new List<ExecutedNaturalPersonDto>()
                : new List<ExecutedNaturalPersonDto> { person },
        };
        return request;
    }

    private static Document Apply(DocumentUpsertRequest request)
    {
        var doc = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Executed };
        DocumentUpsertMapper.ApplyRequest(doc, request);
        return doc;
    }

    [Fact]
    public void ApplyRequest_Original_ClearsDeceased()
    {
        var doc = Apply(Build(Applicant("أصالة"), Person("أصالة")));

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal(RepresentationTypeCatalog.Original, applicant.RepresentationType);
        Assert.Null(applicant.DeceasedName);
        Assert.Null(applicant.DeceasedFather);
        Assert.Null(applicant.DeceasedFamily);

        var person = Assert.Single(doc.ExecutedNaturalPersons);
        Assert.Equal(RepresentationTypeCatalog.Original, person.RepresentationType);
        Assert.Null(person.DeceasedName);
    }

    [Fact]
    public void ApplyRequest_EstateOnly_KeepsDeceased()
    {
        var doc = Apply(Build(Applicant("إضافة لتركة"), Person("إضافة لتركة")));

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal(RepresentationTypeCatalog.EstateOnly, applicant.RepresentationType);
        Assert.Equal("محمد ياسر علي", applicant.DeceasedName);
        Assert.Equal("ياسر", applicant.DeceasedFather);

        var person = Assert.Single(doc.ExecutedNaturalPersons);
        Assert.Equal(RepresentationTypeCatalog.EstateOnly, person.RepresentationType);
        Assert.Equal("نبيل سامر الحلبي", person.DeceasedName);
    }

    [Fact]
    public void ApplyRequest_OriginalAndEstate_KeepsDeceased()
    {
        var doc = Apply(Build(Applicant("أصالة وإضافة"), Person("أصالة وإضافة")));

        var applicant = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal(RepresentationTypeCatalog.OriginalAndEstate, applicant.RepresentationType);
        Assert.Equal("محمد ياسر علي", applicant.DeceasedName);

        var person = Assert.Single(doc.ExecutedNaturalPersons);
        Assert.Equal(RepresentationTypeCatalog.OriginalAndEstate, person.RepresentationType);
        Assert.Equal("نبيل سامر الحلبي", person.DeceasedName);
    }

    [Fact]
    public void ApplyRequest_EstateWithoutName_Throws()
    {
        var applicant = Applicant("إضافة لتركة") with { DeceasedName = null, DeceasedFather = null, DeceasedFamily = null };

        var ex = Assert.Throws<ArgumentException>(() => Apply(Build(applicant)));
        Assert.Contains("اسم المورث المتوفى مطلوب", ex.Message);
    }

    [Fact]
    public void ApplyRequest_LegalEntity_ForcedOriginalNoDeceased()
    {
        var doc = Apply(Build(Applicant("إضافة لتركة", PartyNatureCatalog.Legal)));

        var saved = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal(PartyNatureCatalog.Legal, saved.ApplicantNature);
        Assert.Equal(RepresentationTypeCatalog.Original, saved.RepresentationType);
        Assert.Null(saved.DeceasedName);
    }

    [Fact]
    public void ApplyRequest_UnknownRepresentation_NormalizesToOriginal()
    {
        var doc = Apply(Build(Applicant("صفة غير معروفة")));

        var saved = Assert.Single(doc.ExecutionApplicants);
        Assert.Equal(RepresentationTypeCatalog.Original, saved.RepresentationType);
        Assert.Null(saved.DeceasedName);
    }
}
