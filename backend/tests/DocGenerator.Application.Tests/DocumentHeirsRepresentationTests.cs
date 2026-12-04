using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `W11-F2`: الورثة دليل وفاة. صفٌّ يصل عبر `API`/استيراد بصفة «أصالة» مع ورثة صفٌّ متناقض
/// (شخص حيّ + ورثة مورث) وكان يُخزَّن ثم يعيد «المتوفى + ورثته»؛ يُرفض الآن صراحةً بدل
/// تحويل الصفة صامتًا خلف ظهر المستخدم.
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

    private static DocumentUpsertRequest Build(
        ExecutionApplicantDto? applicant,
        ExecutedNaturalPersonDto? person)
    {
        var request = new DocumentUpsertRequest
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Executed,
            ExecutionApplicants = new List<ExecutionApplicantDto>(),
            ExecutedNaturalPersons = new List<ExecutedNaturalPersonDto>(),
        };
        if (applicant is not null)
            request.ExecutionApplicants.Add(applicant);
        if (person is not null)
            request.ExecutedNaturalPersons.Add(person);
        return request;
    }

    private static Document Apply(DocumentUpsertRequest request)
    {
        var doc = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Executed };
        DocumentUpsertMapper.ApplyRequest(doc, request);
        return doc;
    }

    [Fact]
    public void ApplyRequest_ApplicantOriginalWithHeirs_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Apply(Build(Applicant("أصالة", withHeirs: true), Person("أصالة", withHeirs: false))));

        Assert.Contains("طالب التنفيذ", ex.Message);
        Assert.Contains("إضافة لتركة", ex.Message);
    }

    [Fact]
    public void ApplyRequest_ExecutedPersonOriginalWithHeirs_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Apply(Build(Applicant("أصالة", withHeirs: false), Person("أصالة", withHeirs: true))));

        Assert.Contains("المنفذ عليه", ex.Message);
        Assert.Contains("إضافة لتركة", ex.Message);
    }

    [Fact]
    public void ApplyRequest_OriginalWithoutHeirs_StaysOriginal()
    {
        var doc = Apply(Build(Applicant("أصالة", withHeirs: false), Person("أصالة", withHeirs: false)));

        Assert.Equal("أصالة", Assert.Single(doc.ExecutionApplicants).RepresentationType);
        Assert.Empty(Assert.Single(doc.ExecutionApplicants).Heirs);
        Assert.Equal("أصالة", Assert.Single(doc.ExecutedNaturalPersons).RepresentationType);
        Assert.Empty(Assert.Single(doc.ExecutedNaturalPersons).Heirs);
    }

    [Fact]
    public void ApplyRequest_OriginalAndEstateWithHeirs_StaysOriginalAndEstate()
    {
        var doc = Apply(Build(
            Applicant("أصالة وإضافة", withHeirs: true),
            Person("أصالة وإضافة", withHeirs: true)));

        Assert.Equal("أصالة وإضافة", Assert.Single(doc.ExecutionApplicants).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutionApplicants).Heirs);
        Assert.Equal("أصالة وإضافة", Assert.Single(doc.ExecutedNaturalPersons).RepresentationType);
        Assert.Single(Assert.Single(doc.ExecutedNaturalPersons).Heirs);
    }
}
