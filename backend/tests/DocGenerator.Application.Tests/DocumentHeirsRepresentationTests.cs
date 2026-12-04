using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `W11-F2`: الورثة دليل وفاة. صفٌّ يصل عبر `API`/استيراد بصفة «أصالة» مع ورثة كان يُخزَّن
/// متناقضًا فيعيد «المتوفى + ورثته» عند بناء الأطراف؛ يُطبَّع الآن إلى «إضافة لتركة».
/// </summary>
public sealed class DocumentHeirsRepresentationTests
{
    private static ExecutedHeirDto Heir(string name = "وريث") =>
        new(null, name, "مورث", "العائلة", "عنوان", "دمشق");

    private static ExecutionApplicantDto Applicant(string representation, bool withHeirs) =>
        new(
            Id: null,
            Name: "طالب",
            Father: "حي",
            Family: "الثاني",
            LegalRepresentative: null,
            RepresentationType: representation,
            DeceasedName: null,
            DeceasedFather: null,
            DeceasedFamily: null,
            RepresentativeName: null,
            RepresentativeFather: null,
            RepresentativeFamily: null,
            RepresentativeCapacity: null,
            RepresentativeLegalRepresentative: null,
            Heirs: withHeirs ? new List<ExecutedHeirDto> { Heir() } : new List<ExecutedHeirDto>());

    private static ExecutedNaturalPersonDto Person(string representation, bool withHeirs) =>
        new(
            Id: null,
            Name: "سامر",
            Father: "نبيل",
            Family: "الحلبي",
            AddressType: "عنوان",
            AddressOrRepresentative: "دمشق",
            RepresentationType: representation,
            DeceasedName: null,
            DeceasedFather: null,
            DeceasedFamily: null,
            RepresentativeName: null,
            RepresentativeFather: null,
            RepresentativeFamily: null,
            RepresentativeCapacity: null,
            RepresentativeAddressType: null,
            RepresentativeAddress: null,
            Heirs: withHeirs ? new List<ExecutedHeirDto> { Heir("وريث سامر") } : new List<ExecutedHeirDto>());

    private static Document Apply(string applicantType, bool applicantHeirs, string personType, bool personHeirs)
    {
        var doc = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Executed };
        var request = new DocumentUpsertRequest
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutionApplicants = new List<ExecutionApplicantDto>
            {
                Applicant(applicantType, applicantHeirs),
            },
            ExecutedNaturalPersons = new List<ExecutedNaturalPersonDto>
            {
                Person(personType, personHeirs),
            },
        };

        DocumentUpsertMapper.ApplyRequest(doc, request);
        return doc;
    }

    [Fact]
    public void ApplyRequest_OriginalWithHeirs_NormalizesToEstateOnly()
    {
        var doc = Apply("أصالة", applicantHeirs: true, "أصالة", personHeirs: true);

        Assert.Equal("إضافة لتركة", Assert.Single(doc.ExecutionApplicants).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutionApplicants).Heirs);
        Assert.Equal("إضافة لتركة", Assert.Single(doc.ExecutedNaturalPersons).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutedNaturalPersons).Heirs);
    }

    [Fact]
    public void ApplyRequest_OriginalWithoutHeirs_StaysOriginal()
    {
        var doc = Apply("أصالة", applicantHeirs: false, "أصالة", personHeirs: false);

        Assert.Equal("أصالة", Assert.Single(doc.ExecutionApplicants).RepresentationType);
        Assert.Empty(Assert.Single(doc.ExecutionApplicants).Heirs);
        Assert.Equal("أصالة", Assert.Single(doc.ExecutedNaturalPersons).RepresentationType);
        Assert.Empty(Assert.Single(doc.ExecutedNaturalPersons).Heirs);
    }

    [Fact]
    public void ApplyRequest_OriginalAndEstateWithHeirs_StaysOriginalAndEstate()
    {
        var doc = Apply("أصالة وإضافة", applicantHeirs: true, "أصالة وإضافة", personHeirs: true);

        Assert.Equal("أصالة وإضافة", Assert.Single(doc.ExecutionApplicants).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutionApplicants).Heirs);
        Assert.Equal("أصالة وإضافة", Assert.Single(doc.ExecutedNaturalPersons).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutedNaturalPersons).Heirs);
    }
}
