using DocGenerator.Application.Rendering;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

[Trait("Category", "Unit")]
public class DocumentPartyFormatterTests
{
    private static PublicEntity Registry(string? citationFormula) => new()
    {
        CitationFormula = citationFormula ?? CitationFormulaCatalog.AddToJob,
    };

    // ── الجهة الطالبة ──────────────────────────────────────────────────────

    [Fact]
    public void Applicant_AddToJob_FormatsStructuredLine()
    {
        var entities = new[]
        {
            new ApplicantPublicEntity
            {
                Id = 1,
                Name = "المدير العام للمصرف التجاري السوري",
                Branch = "فرع المزة",
                Governorate = "دمشق",
                RegistryId = 10,
                Registry = Registry(CitationFormulaCatalog.AddToJob),
            },
        };

        var text = DocumentPartyFormatter.FormatApplicantParties(entities);

        Assert.Equal(
            "المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            text);
        Assert.DoesNotContain("فرع المزة", text);
        Assert.DoesNotContain("دمشق", text);
    }

    [Fact]
    public void Applicant_AddToPosition_UsesPositionLabel()
    {
        var entities = new[]
        {
            new ApplicantPublicEntity
            {
                Id = 1,
                Name = "وزير الصناعة",
                RegistryId = 10,
                Registry = Registry(CitationFormulaCatalog.AddToPosition),
            },
        };

        Assert.Equal(
            "وزير الصناعة إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            DocumentPartyFormatter.FormatApplicantParties(entities));
    }

    [Fact]
    public void Applicant_MultipleEntities_OneLineEachInIdOrder()
    {
        var entities = new[]
        {
            new ApplicantPublicEntity
            {
                Id = 2,
                Name = "وزير الزراعة والإصلاح الزراعي",
                Registry = Registry(CitationFormulaCatalog.AddToPosition),
            },
            new ApplicantPublicEntity
            {
                Id = 1,
                Name = "المدير العام لكهرباء محافظة اللاذقية",
                Registry = Registry(CitationFormulaCatalog.AddToJob),
            },
            new ApplicantPublicEntity { Id = 3, Name = "  " },
        };

        var text = DocumentPartyFormatter.FormatApplicantParties(entities);

        Assert.Equal(
            "المدير العام لكهرباء محافظة اللاذقية إضافة لوظيفته، تمثله إدارة قضايا الدولة\n" +
            "وزير الزراعة والإصلاح الزراعي إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            text);
    }

    [Fact]
    public void Applicant_MissingRegistry_DefaultsToAddToJob()
    {
        var entities = new[]
        {
            new ApplicantPublicEntity { Id = 1, Name = "جهة قديمة", RegistryId = null, Registry = null },
        };

        Assert.Equal(
            "جهة قديمة إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            DocumentPartyFormatter.FormatApplicantParties(entities));
    }

    [Fact]
    public void Applicant_UnknownCitationValue_DefaultsToAddToJob()
    {
        var entities = new[]
        {
            new ApplicantPublicEntity { Id = 1, Name = "جهة", Registry = Registry("unknown") },
        };

        Assert.Equal(
            "جهة إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            DocumentPartyFormatter.FormatApplicantParties(entities));
    }

    [Fact]
    public void Applicant_LegacyFallback_AppendsDefaultFormula()
    {
        var text = DocumentPartyFormatter.FormatApplicantParties(
            Array.Empty<ApplicantPublicEntity>(), "المدير العام");

        Assert.Equal(
            "المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            text);
    }

    [Fact]
    public void Applicant_LegacyFallbackAlreadyHasDelegation_NotDuplicated()
    {
        const string legacy = "المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة";
        Assert.Equal(
            legacy,
            DocumentPartyFormatter.FormatApplicantParties(Array.Empty<ApplicantPublicEntity>(), legacy));
    }

    [Fact]
    public void Applicant_Empty_ReturnsEmpty()
    {
        Assert.Equal(
            string.Empty,
            DocumentPartyFormatter.FormatApplicantParties(Array.Empty<ApplicantPublicEntity>(), null));
    }

    // ── المنفذ عليهم ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("موطن مختار", "المزة", "متخذا موطنا مختاراً المزة")]
    [InlineData("عنوان", "المزة", "عنوانه المزة")]
    [InlineData("يمثله", "المحامي سامر", "وكيله القانوني المحامي سامر")]
    public void Debtor_NaturalWithAddress_UsesTypePhrase(string type, string address, string expected)
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = type,
            BorrowerAddress = address,
        };

        var lines = DocumentPartyFormatter.BuildDebtorLines(doc, null, null);

        var line = Assert.Single(lines);
        Assert.Equal("أحمد خالد الخطيب", line.Name);
        Assert.Equal(expected, line.Details);
    }

    [Fact]
    public void Debtor_EmptyAddress_OmitsPhrase()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "   ",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));
        Assert.Equal("أحمد خالد الخطيب", line.Name);
        Assert.Equal(string.Empty, line.Details);
    }

    [Theory]
    [InlineData("ولي", "يمثله وليه الشرعي سامر علي")]
    [InlineData("وصي", "يمثله وصيه الشرعي سامر علي")]
    [InlineData("قيم", "يمثله القيم عليه سامر علي")]
    [InlineData("", "يمثله سامر علي")]
    public void Debtor_Representative_UsesCapacityPhraseAndIgnoresOwnAddress(
        string capacity,
        string expected)
    {
        var doc = new Document
        {
            BorrowerName = "ياسر",
            BorrowerFather = "محمد",
            BorrowerFamily = "مصطفى",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "عنوان الطرف نفسه",
            BorrowerRepresentativeName = "سامر",
            BorrowerRepresentativeFather = "علي",
            BorrowerRepresentativeFamily = string.Empty,
            BorrowerRepresentativeCapacity = capacity,
            BorrowerRepresentativeAddressType = "موطن مختار",
            BorrowerRepresentativeAddress = "المزة",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("ياسر محمد مصطفى", line.Name);
        Assert.Equal($"{expected}، موطنه المختار المزة", line.Details);
        Assert.DoesNotContain("عنوان الطرف نفسه", line.Details);
    }

    [Theory]
    [InlineData("موطن مختار", "موطنه المختار المزة")]
    [InlineData("عنوان", "عنوانه المزة")]
    [InlineData("وكيل قانوني", "وكيله القانوني المحامي سامر")]
    public void Debtor_RepresentativeAddressType_MapsPhrase(string type, string expected)
    {
        var doc = new Document
        {
            BorrowerName = "ياسر",
            BorrowerRepresentativeName = "سامر",
            BorrowerRepresentativeFamily = "علي",
            BorrowerRepresentativeCapacity = "ولي",
            BorrowerRepresentativeAddressType = type,
            BorrowerRepresentativeAddress = type == "وكيل قانوني" ? "المحامي سامر" : "المزة",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal($"يمثله وليه الشرعي سامر علي، {expected}", line.Details);
    }

    [Fact]
    public void Debtor_LegalEntity_UsesRepresentedByAndAddress()
    {
        var doc = new Document
        {
            BorrowerName = "شركة الفرات",
            BorrowerNature = PartyNatureCatalog.Legal,
            BorrowerRepresentedBy = "المدير العام",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "دمشق",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("شركة الفرات", line.Name);
        Assert.Equal("يمثله المدير العام، متخذا موطنا مختاراً دمشق", line.Details);
    }

    [Fact]
    public void Debtor_Guarantors_OrderedByGuarantorNumber()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
        };
        var guarantors = new[]
        {
            new Guarantor
            {
                GuarantorNumber = 2,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
                AddressType = "موطن مختار",
                GuarantorAddress = "حلب",
            },
            new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "زيد",
                GuarantorFather = "عمر",
                GuarantorFamily = "الحموي",
                AddressType = "عنوان",
                GuarantorAddress = "حماة",
            },
        };

        var lines = DocumentPartyFormatter.BuildDebtorLines(doc, guarantors, null);

        Assert.Equal(3, lines.Count);
        Assert.Equal("أحمد خالد الخطيب", lines[0].Name);
        Assert.Equal("زيد عمر الحموي", lines[1].Name);
        Assert.Equal("سمير حسن علي", lines[2].Name);
    }

    [Fact]
    public void Debtor_BorrowerHeirs_ReplaceDeceasedWithIndividualLines()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
        };
        var heirs = new[]
        {
            new Heir
            {
                Id = 2,
                GuarantorNumber = null,
                HeirName = "محمد",
                HeirFather = "علي",
                HeirFamily = "مصطفى",
                HeirCapacity = "أصالة وإضافة",
                RepresentativeName = "سمير",
                RepresentativeFather = "يحيى",
                RepresentativeFamily = "الخالد",
                RepresentativeCapacity = "قيم",
                RepresentativeAddressType = "وكيل قانوني",
                RepresentativeAddress = "المحامي سامر",
            },
            new Heir
            {
                Id = 1,
                GuarantorNumber = null,
                HeirName = "علي",
                HeirFather = "محمد",
                HeirFamily = "أحمد",
                HeirCapacity = "إضافة لتركة",
                AddressType = "عنوان",
                HeirAddress = "المزة",
            },
        };

        var lines = DocumentPartyFormatter.BuildDebtorLines(doc, null, heirs);

        Assert.Equal(2, lines.Count);
        Assert.Equal("علي محمد أحمد", lines[0].Name);
        Assert.Equal("إضافة لتركة مورثه أحمد خالد الخطيب، عنوانه المزة", lines[0].Details);
        Assert.Equal("محمد علي مصطفى", lines[1].Name);
        Assert.Equal(
            "أصالة عن نفسه وإضافة لتركة مورثه أحمد خالد الخطيب، يمثله القيم عليه سمير يحيى الخالد، وكيله القانوني المحامي سامر",
            lines[1].Details);
    }

    [Fact]
    public void Debtor_BorrowerHeirsWithNoValidNames_FallsBackToDeceasedLine()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "المزة",
        };
        var heirs = new[] { new Heir { Id = 1, GuarantorNumber = null, HeirName = "  " } };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, heirs));
        Assert.Equal("أحمد خالد الخطيب", line.Name);
        Assert.Equal("عنوانه المزة", line.Details);
    }

    [Fact]
    public void Debtor_GuarantorHeirs_ReplacedAtGuarantorPosition()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
        };
        var guarantors = new[]
        {
            new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
            },
        };
        var heirs = new[]
        {
            new Heir
            {
                Id = 1,
                GuarantorNumber = 1,
                HeirName = "فارس",
                HeirFather = "سمير",
                HeirFamily = "علي",
                HeirCapacity = "أصالة",
                AddressType = "موطن مختار",
                HeirAddress = "حلب",
            },
        };

        var lines = DocumentPartyFormatter.BuildDebtorLines(doc, guarantors, heirs);

        Assert.Equal(2, lines.Count);
        Assert.Equal("فارس سمير علي", lines[1].Name);
        Assert.Equal("إضافة لتركة مورثه سمير حسن علي، متخذا موطنا مختاراً حلب", lines[1].Details);
    }

    [Theory]
    [InlineData("إضافة لتركة", "إضافة لتركة مورثه أحمد خالد الخطيب")]
    [InlineData("أصالة وإضافة", "أصالة عن نفسه وإضافة لتركة مورثه أحمد خالد الخطيب")]
    [InlineData("أصالة", "إضافة لتركة مورثه أحمد خالد الخطيب")]
    [InlineData("", "إضافة لتركة مورثه أحمد خالد الخطيب")]
    [InlineData(null, "إضافة لتركة مورثه أحمد خالد الخطيب")]
    [InlineData("غير معروفة", "إضافة لتركة مورثه أحمد خالد الخطيب")]
    public void HeirCapacityPhrase_TwoStatesOnly_LegacyNormalizesToEstateOnly(
        string? capacity,
        string expected)
    {
        Assert.Equal(expected, DocumentPartyFormatter.FormatHeirCapacityPhrase(capacity, "أحمد خالد الخطيب"));
    }

    [Fact]
    public void Debtor_BlankNamesAreSkipped()
    {
        var doc = new Document
        {
            BorrowerName = " ",
            BorrowerAddress = "المزة",
        };
        var guarantors = new[]
        {
            new Guarantor { GuarantorNumber = 1, GuarantorName = "  " },
            new Guarantor { GuarantorNumber = 2, GuarantorName = "زيد", GuarantorFather = "عمر" },
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, guarantors, null));
        Assert.Equal("زيد عمر", line.Name);
    }

    // ── السند الاحتياطي: استبعاد العنوان/الموطن/الوكيل القانوني ────────────

    [Theory]
    [InlineData(ContractTypeCatalog.Precautionary)]
    [InlineData(" احتياطي\u00A0")]
    public void Debtor_Precautionary_NaturalPerson_OmitsAddressButKeepsName(string selector)
    {
        var doc = new Document
        {
            ContractTypeSelector = selector,
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "المزة",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("أحمد خالد الخطيب", line.Name);
        Assert.Equal(string.Empty, line.Details);
    }

    [Theory]
    [InlineData("ولي", "موطن مختار", "المزة", "يمثله وليه الشرعي سامر علي")]
    [InlineData("وصي", "عنوان", "المزة", "يمثله وصيه الشرعي سامر علي")]
    [InlineData("قيم", "وكيل قانوني", "المحامي سامر", "يمثله القيم عليه سامر علي")]
    public void Debtor_Precautionary_Representative_KeepsPhraseOmitsAddress(
        string capacity,
        string repAddressType,
        string repAddress,
        string expected)
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            BorrowerName = "ياسر",
            BorrowerFather = "محمد",
            BorrowerFamily = "مصطفى",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "عنوان الطرف نفسه",
            BorrowerRepresentativeName = "سامر",
            BorrowerRepresentativeFather = "علي",
            BorrowerRepresentativeFamily = string.Empty,
            BorrowerRepresentativeCapacity = capacity,
            BorrowerRepresentativeAddressType = repAddressType,
            BorrowerRepresentativeAddress = repAddress,
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("ياسر محمد مصطفى", line.Name);
        Assert.Equal(expected, line.Details);
        Assert.DoesNotContain("المزة", line.Details);
        Assert.DoesNotContain("المحامي سامر", line.Details);
        Assert.DoesNotContain("عنوان الطرف نفسه", line.Details);
    }

    [Fact]
    public void Debtor_Precautionary_LegalEntity_KeepsRepresentedByOmitsAddress()
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            BorrowerName = "شركة الفرات",
            BorrowerNature = PartyNatureCatalog.Legal,
            BorrowerRepresentedBy = "المدير العام",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "دمشق",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("شركة الفرات", line.Name);
        Assert.Equal("يمثله المدير العام", line.Details);
        Assert.DoesNotContain("دمشق", line.Details);
    }

    [Fact]
    public void Debtor_Precautionary_GuarantorAndHeirs_OmitAddressesButKeepNamesAndPhrases()
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "المزة",
        };
        var guarantors = new[]
        {
            new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
                AddressType = "موطن مختار",
                GuarantorAddress = "حلب",
                RepresentativeName = "سامر",
                RepresentativeCapacity = "وصي",
                RepresentativeAddressType = "وكيل قانوني",
                RepresentativeAddress = "المحامي سامر",
            },
        };
        var heirs = new[]
        {
            new Heir
            {
                Id = 1,
                GuarantorNumber = null,
                HeirName = "محمد",
                HeirFather = "علي",
                HeirFamily = "مصطفى",
                HeirCapacity = "أصالة وإضافة",
                AddressType = "عنوان",
                HeirAddress = "حمص",
                RepresentativeName = "سمير",
                RepresentativeFather = "يحيى",
                RepresentativeFamily = "الخالد",
                RepresentativeCapacity = "قيم",
                RepresentativeAddressType = "وكيل قانوني",
                RepresentativeAddress = "المحامي نزار",
            },
            new Heir
            {
                Id = 2,
                GuarantorNumber = 1,
                HeirName = "فارس",
                HeirFather = "سمير",
                HeirFamily = "علي",
                HeirCapacity = "إضافة لتركة",
                AddressType = "موطن مختار",
                HeirAddress = "حماة",
            },
        };

        var lines = DocumentPartyFormatter.BuildDebtorLines(doc, guarantors, heirs);

        Assert.Equal(2, lines.Count);

        Assert.Equal("محمد علي مصطفى", lines[0].Name);
        Assert.Equal(
            "أصالة عن نفسه وإضافة لتركة مورثه أحمد خالد الخطيب، يمثله القيم عليه سمير يحيى الخالد",
            lines[0].Details);

        Assert.Equal("فارس سمير علي", lines[1].Name);
        Assert.Equal("إضافة لتركة مورثه سمير حسن علي", lines[1].Details);

        // الكفيل نفسه مستبدل بوارثه، ومع ذلك يبقى الدليل اختبار الكفيل في حالة عدم وجود ورثة:
        var guarantorOnly = DocumentPartyFormatter.BuildDebtorLines(
            doc,
            new[] { guarantors[0] },
            Array.Empty<Heir>());
        Assert.Equal(2, guarantorOnly.Count);
        Assert.Equal(
            "يمثله وصيه الشرعي سامر",
            guarantorOnly[1].Details);

        var allDetails = string.Join("\n", lines.Select(l => l.Details));
        Assert.DoesNotContain("المزة", allDetails);
        Assert.DoesNotContain("حلب", allDetails);
        Assert.DoesNotContain("حمص", allDetails);
        Assert.DoesNotContain("حماة", allDetails);
        Assert.DoesNotContain("وكيله القانوني", allDetails);
        Assert.DoesNotContain("موطنه المختار", allDetails);
        Assert.DoesNotContain("عنوانه", allDetails);
    }

    [Theory]
    [InlineData(ContractTypeCatalog.Banking)]
    [InlineData(ContractTypeCatalog.Ordinary)]
    public void Debtor_NonPrecautionary_KeepsAddressPhrase(string selector)
    {
        var doc = new Document
        {
            ContractTypeSelector = selector,
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "المزة",
        };

        var line = Assert.Single(DocumentPartyFormatter.BuildDebtorLines(doc, null, null));

        Assert.Equal("أحمد خالد الخطيب", line.Name);
        Assert.Equal("متخذا موطنا مختاراً المزة", line.Details);
    }

    // ── RichText ───────────────────────────────────────────────────────────

    [Fact]
    public void RichText_BuildsBoldNamesAndBreaksAndEscapes()
    {
        var xml = RichTextDocumentBuilder.BuildLines(new[]
        {
            new PartyLine("أحمد <خالد> & \"الخطيب\"", "عنوانه المزة"),
            new PartyLine("سمير حسن علي", "متخذا موطنا مختاراً حلب"),
            new PartyLine("   ", "يُتجاهل"),
        });

        Assert.StartsWith("<w:r>", xml);
        Assert.Contains("<w:b", xml);
        Assert.Contains("<w:br", xml);
        Assert.Contains("أحمد &lt;خالد&gt; &amp; \"الخطيب\"", xml);
        Assert.DoesNotContain("<خالد>", xml);
        Assert.DoesNotContain("يُتجاهل", xml);
        // وسم صالح قابل للتحليل ضمن الجذر الذي يستخدمه المحرّك.
        var parsed = System.Xml.Linq.XElement.Parse(
            $"<root xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">{xml}</root>");
        Assert.Equal(2, parsed.Elements().Count(e => e.Name.LocalName == "r" && e.Element(e.Name.Namespace + "rPr")?.Element(e.Name.Namespace + "b") is not null));
    }

    // ── السند التنفيذي ─────────────────────────────────────────────────────

    [Fact]
    public void Sanad_Banking_UsesContractWords()
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Banking,
            ContractType = "تعهد",
            ContractNumber = "12/2024",
            ContractDate = "1/8/2026",
        };

        Assert.Equal("تعهد رقم 12/2024 تاريخ 1/8/2026", DocumentStatementFormatter.BuildSanadStatement(doc));
    }

    [Theory]
    [InlineData("عادي")]
    [InlineData("احتياطي")]
    public void Sanad_OrdinaryLike_PrefixesDecisionAndIgnoresLawsuitBaseNumber(string selector)
    {
        var doc = new Document
        {
            ContractTypeSelector = selector,
            ContractType = "محكمة البداية المدنية المصرفية",
            ContractNumber = "قرار 55",
            ContractDate = "3/3/2026",
            LawsuitBaseNumber = "999",
        };

        var text = DocumentStatementFormatter.BuildSanadStatement(doc);

        Assert.Equal("قرار محكمة البداية المدنية المصرفية رقم قرار 55 تاريخ 3/3/2026", text);
        Assert.DoesNotContain("999", text);
        Assert.DoesNotContain("أساس", text);
    }

    [Fact]
    public void Sanad_AlreadyPrefixedWithDecision_NotDoubled()
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Ordinary,
            ContractType = "قرار محكمة الاستئناف",
            ContractNumber = "7",
        };

        Assert.Equal("قرار محكمة الاستئناف رقم 7", DocumentStatementFormatter.BuildSanadStatement(doc));
    }

    [Fact]
    public void Sanad_MissingParts_OmitsClausesWithoutDoubleSpaces()
    {
        var doc = new Document
        {
            ContractTypeSelector = ContractTypeCatalog.Banking,
            ContractType = "تعهد",
            ContractNumber = "   ",
            ContractDate = string.Empty,
        };

        Assert.Equal("تعهد", DocumentStatementFormatter.BuildSanadStatement(doc));
    }

    [Fact]
    public void Sanad_AllEmpty_ReturnsEmpty()
    {
        var doc = new Document { ContractTypeSelector = ContractTypeCatalog.Banking };
        Assert.Equal(string.Empty, DocumentStatementFormatter.BuildSanadStatement(doc));
    }

    [Theory]
    [InlineData(CitationFormulaCatalog.AddToJob, "إضافة لوظيفته")]
    [InlineData(CitationFormulaCatalog.AddToPosition, "إضافة لمنصبه")]
    [InlineData(null, "إضافة لوظيفته")]
    [InlineData("unknown", "إضافة لوظيفته")]
    public void CitationFormulaDisplayLabel_MapsValues(string? value, string expected)
    {
        Assert.Equal(expected, CitationFormulaCatalog.DisplayLabel(value));
    }

    // ── الأسماء الثلاثية لقرار حجز المنظومة 004 ─────────────────────────────

    [Fact]
    public void DebtorNames_BorrowerThenGuarantorsByNumber_NoAddressesOrPhrases()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "المزة",
        };
        var guarantors = new[]
        {
            new Guarantor
            {
                GuarantorNumber = 3,
                GuarantorName = "كريم",
                GuarantorFather = "ناصر",
                GuarantorFamily = "سالم",
                AddressType = "عنوان",
                GuarantorAddress = "حمص",
            },
            new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
                AddressType = "موطن مختار",
                GuarantorAddress = "حلب",
            },
        };

        var names = DocumentPartyFormatter.FormatDebtorNames(doc, guarantors, null);

        Assert.Equal("أحمد خالد الخطيب، سمير حسن علي، كريم ناصر سالم", names);
        Assert.DoesNotContain("المزة", names);
        Assert.DoesNotContain("حلب", names);
        Assert.DoesNotContain("حمص", names);
    }

    [Fact]
    public void DebtorNames_ValidHeirsReplaceDeceasedAndBlankHeirIgnored()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
        };
        var heirs = new[]
        {
            new Heir
            {
                Id = 2,
                GuarantorNumber = null,
                HeirName = "  ",
            },
            new Heir
            {
                Id = 1,
                GuarantorNumber = null,
                HeirName = "فارس",
                HeirFather = "سمير",
                HeirFamily = "علي",
                HeirCapacity = "أصالة وإضافة",
                AddressType = "عنوان",
                HeirAddress = "حمص",
            },
        };

        var names = DocumentPartyFormatter.FormatDebtorNames(doc, null, heirs);

        Assert.Equal("فارس سمير علي", names);
        Assert.DoesNotContain("أحمد", names);
        Assert.DoesNotContain("حمص", names);
    }

    [Fact]
    public void DebtorNames_Empty_ReturnsEmpty()
    {
        var doc = new Document { BorrowerName = " ", BorrowerFather = " " };
        Assert.Equal(string.Empty, DocumentPartyFormatter.FormatDebtorNames(doc, null, null));
    }

    [Fact]
    public void DebtorNames_GuarantorHeirReplacesGuarantorAtSamePosition()
    {
        var doc = new Document
        {
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
        };
        var guarantors = new[]
        {
            new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
                AddressType = "موطن مختار",
                GuarantorAddress = "حلب",
            },
            new Guarantor
            {
                GuarantorNumber = 2,
                GuarantorName = "كريم",
                GuarantorFather = "ناصر",
                GuarantorFamily = "سالم",
                AddressType = "موطن مختار",
                GuarantorAddress = "حمص",
            },
        };
        var heirs = new[]
        {
            new Heir
            {
                Id = 1,
                GuarantorNumber = 1,
                HeirName = "فارس",
                HeirFather = "سمير",
                HeirFamily = "علي",
                HeirCapacity = "أصالة وإضافة",
                AddressType = "عنوان",
                HeirAddress = "دمشق",
            },
        };

        var names = DocumentPartyFormatter.FormatDebtorNames(doc, guarantors, heirs);

        Assert.Equal("أحمد خالد الخطيب، فارس سمير علي، كريم ناصر سالم", names);
        Assert.DoesNotContain("حلب", names);
        Assert.DoesNotContain("دمشق", names);
    }
}
