using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocGenerator.Application.Common.Options;
using DocGenerator.Application.Rendering;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبار عقد قالب قرار حجز المنظومة (004): يتحقق من المفاتيح الثمانية وبنية المرجع
/// (ترويسة/فوتر/صورة/جدول/خصائص القسم)، ويصيّره بسياق حقيقي لكل فرع بلا قاعدة بيانات.
/// </summary>
[Trait("Category", "Unit")]
public class SeizureTemplateContractTests
{
    private const string TemplateFileName = "Seizure.docx";
    private static readonly Regex TokenRegex = new(
        @"\{\s*\{\s*(r\s+)?([A-Za-z0-9_]+)((?:\s+[A-Za-z0-9_]+)*)\s*\}\s*\}",
        RegexOptions.Compiled);
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static string TemplatePath =>
        Path.Combine(AppContext.BaseDirectory, "WordTemplates", TemplateFileName);

    private static WordTemplateRenderer CreateRenderer() =>
        new(Options.Create(new WordTemplatesOptions
        {
            Path = Path.Combine(AppContext.BaseDirectory, "WordTemplates"),
        }));

    private static Dictionary<string, object> BuildContext(
        string contractTypeSelector,
        Action<Document>? configure = null,
        bool addStructuredApplicant = true,
        TimeProvider? clock = null)
    {
        var document = new Document
        {
            Court = "دمشق",
            Lawyer = "المحامي أحمد",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "موطن مختار",
            BorrowerAddress = "المزة",
            FileNumber = "520",
            FileType = "أساس",
            FileYear = "2026",
            SeizureDate = "15/03/2025",
            ContractTypeSelector = contractTypeSelector,
            ContractType = contractTypeSelector switch
            {
                ContractTypeCatalog.Precautionary => "محكمة البداية المدنية المصرفية",
                ContractTypeCatalog.Ordinary => "محكمة البداية المدنية",
                _ => "تعهد",
            },
            ContractNumber = "12/2024",
            ContractDate = "1/8/2026",
            AmountWords = "خمسمئة ألف ليرة سورية",
            InclusionText = "بتنفيذ السند",
            InclusionAmountWords = "مئة ألف ليرة",
            Guarantors =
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
            },
        };
        configure?.Invoke(document);
        if (addStructuredApplicant)
        {
            document.ApplicantPublicEntities.Add(new ApplicantPublicEntity
            {
                Id = 1,
                Name = "المدير العام للمصرف التجاري السوري",
                Branch = "فرع المزة",
                Governorate = "دمشق",
                Registry = new PublicEntity { CitationFormula = CitationFormulaCatalog.AddToJob },
            });
        }
        var builder = new DocumentContextBuilder(clock ?? TestClock.Provider, TestClock.TimeZone);
        return builder.BuildContext(document, "004");
    }

    private sealed record RenderResult(
        string Xml,
        string Text,
        string DocumentXml,
        IReadOnlyList<string> Entries);

    private static async Task<RenderResult> RenderAsync(
        string contractTypeSelector,
        Action<Document>? configure = null,
        bool addStructuredApplicant = true,
        TimeProvider? clock = null)
    {
        var bytes = await CreateRenderer().RenderAsync(
            BuildContext(contractTypeSelector, configure, addStructuredApplicant, clock), "004");
        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var parts = new StringBuilder();
        var documentXml = string.Empty;
        var entries = new List<string>();
        foreach (var entry in zip.Entries)
        {
            entries.Add(entry.FullName);
            if (!entry.FullName.StartsWith("word/", StringComparison.Ordinal) ||
                !entry.FullName.EndsWith(".xml", StringComparison.Ordinal) ||
                !(entry.FullName == "word/document.xml" ||
                  entry.FullName.StartsWith("word/header", StringComparison.Ordinal) ||
                  entry.FullName.StartsWith("word/footer", StringComparison.Ordinal)))
                continue;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            var partXml = await reader.ReadToEndAsync();
            if (entry.FullName == "word/document.xml")
                documentXml = partXml;
            parts.Append(partXml);
        }
        var xml = parts.ToString();
        var text = string.Concat(Regex.Matches(xml, "<w:t(?: [^>]*)?>([^<]*)</w:t>")
            .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)));
        return new RenderResult(xml, text, documentXml, entries);
    }

    private static string ReadEntry(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string ParagraphTextWithBreaks(XElement paragraph)
    {
        var builder = new StringBuilder();
        foreach (var node in paragraph.Descendants().Where(e => e.Name == W + "t" || e.Name == W + "br"))
        {
            if (node.Name == W + "br")
                builder.Append('\n');
            else
                builder.Append(node.Value);
        }
        return builder.ToString();
    }

    private static void AssertNoTemplateMarkers(string text)
    {
        Assert.DoesNotContain("{{", text);
        Assert.DoesNotContain("}}", text);
        Assert.DoesNotContain("{%", text);
        Assert.DoesNotContain("%}", text);
    }

    [Fact]
    public void SeizureTemplate_ContractKeys_AreExactlyTheSupportedSet()
    {
        using var zip = ZipFile.OpenRead(TemplatePath);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in new[]
        {
            "word/document.xml",
            "word/header1.xml",
            "word/footer1.xml",
        })
        {
            var xml = ReadEntry(zip, part);
            var document = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            var paragraphs = document.Descendants(W + "p")
                .Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value)))
                .ToList();

            foreach (var p in paragraphs)
            {
                Assert.DoesNotContain("{%", p);
                Assert.DoesNotContain("%}", p);
                foreach (Match tm in TokenRegex.Matches(p))
                    keys.Add(tm.Groups[2].Value);
                var leftover = TokenRegex.Replace(p, string.Empty);
                Assert.DoesNotContain("{{", leftover);
                Assert.DoesNotContain("}}", leftover);
            }
        }

        Assert.Equal(
            new[]
            {
                DocumentTemplateKeys.ApplicantParties,
                DocumentTemplateKeys.Court,
                DocumentTemplateKeys.CurrentYear,
                DocumentTemplateKeys.ExecutionDebtorsNames,
                DocumentTemplateKeys.FileNumber,
                DocumentTemplateKeys.FileType,
                DocumentTemplateKeys.SeizureAmountWords,
                DocumentTemplateKeys.SeizureDate,
            },
            keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void SeizureTemplate_PreservesReferenceHeaderFooterMediaTableAndSectionProperties()
    {
        using var zip = ZipFile.OpenRead(TemplatePath);
        Assert.NotNull(zip.GetEntry("word/media/image1.png"));
        Assert.NotNull(zip.GetEntry("word/footer1.xml"));
        Assert.NotNull(zip.GetEntry("word/_rels/header1.xml.rels"));

        var header = XDocument.Parse(ReadEntry(zip, "word/header1.xml"), LoadOptions.PreserveWhitespace);
        Assert.Equal(2, header.Descendants(W + "t").Count(t => t.Value == "{{court}}"));
        var headerRels = XDocument.Parse(ReadEntry(zip, "word/_rels/header1.xml.rels"));
        var imageRel = Assert.Single(headerRels.Descendants(Rel + "Relationship"));
        Assert.Equal(
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image",
            imageRel.Attribute("Type")?.Value);
        Assert.Equal("media/image1.png", imageRel.Attribute("Target")?.Value);
        var embed = Assert.Single(header.Descendants(A + "blip")).Attribute(R + "embed")?.Value;
        Assert.Equal(imageRel.Attribute("Id")?.Value, embed);

        var footer = XDocument.Parse(ReadEntry(zip, "word/footer1.xml"), LoadOptions.PreserveWhitespace);
        Assert.NotEmpty(footer.Descendants(W + "sdt"));

        var document = XDocument.Parse(ReadEntry(zip, "word/document.xml"), LoadOptions.PreserveWhitespace);
        var body = document.Root!.Element(W + "body");
        Assert.NotNull(body);
        var table = Assert.Single(body!.Elements(W + "tbl"));
        var rows = table.Elements(W + "tr").ToList();
        Assert.Equal(2, rows.Count);
        var firstRowCells = rows[0].Elements(W + "tc")
            .Select(tc => string.Concat(tc.Descendants(W + "t").Select(t => t.Value)))
            .ToList();
        Assert.Equal(2, firstRowCells.Count);
        Assert.Contains("مأمور التنفيذ", firstRowCells[0]);
        Assert.Contains("مدير التنفيذ المدني بـ {{court}}", firstRowCells[0]);
        Assert.Contains("رئيس التنفيذ المدني في {{court}}", firstRowCells[1]);
        Assert.All(
            rows[1].Elements(W + "tc"),
            tc => Assert.Equal(
                string.Empty,
                string.Concat(tc.Descendants(W + "t").Select(t => t.Value)).Trim()));

        var sectPr = Assert.Single(body.Elements(W + "sectPr"));
        Assert.NotNull(sectPr.Element(W + "headerReference"));
        Assert.NotNull(sectPr.Element(W + "footerReference"));
    }

    [Fact]
    public async Task SeizureTemplate_Banking_RendersStructuredKeysAndReferenceBody()
    {
        var result = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.Applicant = "نص قديم لحافظة مختلفة";
            doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity
            {
                Id = 2,
                Name = "وزير الزراعة والإصلاح الزراعي",
                Registry = new PublicEntity { CitationFormula = CitationFormulaCatalog.AddToPosition },
            });
        });

        AssertNoTemplateMarkers(result.Text);
        Assert.DoesNotContain("نص قديم", result.Text);
        Assert.DoesNotContain("المحامي أحمد", result.Text);
        Assert.DoesNotContain("وقدره مئة ألف ليرة", result.Text);

        Assert.Contains("إلى منظومة الحجز الاحتياطي لدى وزارة العدل", result.Text);
        Assert.Contains("ع/ط السيد المحامي العام في دمشق", result.Text);
        Assert.Contains("دائرة التنفيذ المدني بـ. دمشق", result.Text);
        Assert.Contains("بالملف التنفيذي رقم 520 ونوعه أساس لعام 2026", result.Text);
        Assert.Contains(
            "في مواجهة الجهة المنفذ ضدها: أحمد خالد الخطيب، سمير حسن علي",
            result.Text);
        Assert.Contains(
            "قررت رئاسة التنفيذ المدني في 15/03/2025 تسطير هذا الكتاب اليكم للعمل على القاء الحجز " +
            "التنفيذي على الأموال المنقولة وغير المنقولة العائدة للمنفذ عليهم ضمانة للمبلغ " +
            "المطالب به وقدره خمسمئة ألف ليرة سورية مع توابعه القانونية",
            result.Text);
        Assert.Contains(
            "يرجى الاطلاع والعمل على تنفيذ قرار رئاسة التنفيذ المدني ب دمشق أصولاً",
            result.Text);
        Assert.Contains("وإعلامنا بالتنفيذ بكتاب رسمي", result.Text);
        Assert.Contains("مدير التنفيذ المدني بـ دمشق", result.Text);
        Assert.Contains("رئيس التنفيذ المدني في دمشق", result.Text);
        Assert.Contains("رئيس النيابة العامة في دمشق", result.Text);

        var document = XDocument.Parse(result.DocumentXml, LoadOptions.PreserveWhitespace);
        var applicantParagraph = document.Descendants(W + "p")
            .Select(ParagraphTextWithBreaks)
            .Single(t => t.Contains("طالبة التنفيذ:", StringComparison.Ordinal));
        Assert.Contains(
            "الجهة طالبة التنفيذ: المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة\n" +
            "وزير الزراعة والإصلاح الزراعي إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            applicantParagraph);
        Assert.Contains("word/media/image1.png", result.Entries);
    }

    [Fact]
    public async Task SeizureTemplate_Year_UsesGenerationYearNotFileYear()
    {
        // سنة «لعام …» هي سنة توليد المستند من ساعة الخادم ومنطقته (2026-12-31 22:30 UTC
        // = 2027-01-01 01:30 في دمشق)، وليست سنة قيد الملف (2026).
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));

        var result = await RenderAsync(
            ContractTypeCatalog.Banking,
            doc => doc.FileYear = "2026",
            clock: clock);

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains("بالملف التنفيذي رقم 520 ونوعه أساس لعام 2027", result.Text);
        Assert.DoesNotContain("لعام 2026", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_Ordinary_UsesInclusionAmountWordsAndKeepsReferenceBody()
    {
        var result = await RenderAsync(ContractTypeCatalog.Ordinary);

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains("قررت رئاسة التنفيذ المدني في 15/03/2025", result.Text);
        Assert.Contains("وقدره مئة ألف ليرة مع توابعه القانونية", result.Text);
        Assert.DoesNotContain("وقدره خمسمئة ألف", result.Text);
        Assert.Contains("أحمد خالد الخطيب، سمير حسن علي", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_Precautionary_UsesInclusionAmountWordsAndNamesOnly()
    {
        var result = await RenderAsync(ContractTypeCatalog.Precautionary, doc =>
        {
            doc.LawsuitBaseNumber = "777";
            doc.BorrowerAddressType = "عنوان";
            doc.BorrowerAddress = "المزة";
            doc.BorrowerRepresentativeName = "سامر";
            doc.BorrowerRepresentativeCapacity = "ولي";
            doc.BorrowerRepresentativeAddressType = "وكيل قانوني";
            doc.BorrowerRepresentativeAddress = "المحامي سامر";
        });

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains("وقدره مئة ألف ليرة مع توابعه القانونية", result.Text);
        Assert.DoesNotContain("وقدره خمسمئة ألف", result.Text);
        Assert.Contains("أحمد خالد الخطيب، سمير حسن علي", result.Text);
        Assert.DoesNotContain("777", result.Text);
        Assert.DoesNotContain("المزة", result.Text);
        Assert.DoesNotContain("المحامي سامر", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_HeirsInPlace_ReplaceDeceasedInDebtorNames()
    {
        var result = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.Heirs.Add(new Heir
            {
                GuarantorNumber = null,
                HeirName = "فارس",
                HeirFather = "خالد",
                HeirFamily = "الخطيب",
                HeirCapacity = "أصالة وإضافة",
                AddressType = "عنوان",
                HeirAddress = "حمص",
            });
        });

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains(
            "في مواجهة الجهة المنفذ ضدها: فارس خالد الخطيب، سمير حسن علي",
            result.Text);
        Assert.DoesNotContain("أحمد", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_FallsBackToLegacyApplicant_WhenNoStructuredEntities()
    {
        var result = await RenderAsync(
            ContractTypeCatalog.Banking,
            doc => doc.Applicant = "المدير العام",
            addStructuredApplicant: false);

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains(
            "والمتكون بين الجهة طالبة التنفيذ: المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_BlankDateAndAmount_RenderBlankWithoutMarkers()
    {
        var result = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.SeizureDate = "   ";
            doc.AmountWords = null;
            doc.InclusionAmountWords = null;
        });

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains("قررت رئاسة التنفيذ المدني في  تسطير", result.Text);
        Assert.Contains("وقدره  مع توابعه القانونية", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_AmountWords_TrimmedAroundAmount()
    {
        var result = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.AmountWords = "   خمسمئة ألف ليرة سورية  ";
        });

        AssertNoTemplateMarkers(result.Text);
        Assert.Contains("وقدره خمسمئة ألف ليرة سورية مع توابعه القانونية", result.Text);
    }

    [Fact]
    public async Task SeizureTemplate_NoApplicantNoDebtors_RendersBlankWithoutErrors()
    {
        var result = await RenderAsync(
            ContractTypeCatalog.Banking,
            doc =>
            {
                doc.Applicant = null;
                doc.BorrowerName = " ";
                doc.BorrowerFather = " ";
                doc.BorrowerFamily = " ";
                doc.Guarantors.Clear();
            },
            addStructuredApplicant: false);

        AssertNoTemplateMarkers(result.Text);
        var document = XDocument.Parse(result.DocumentXml, LoadOptions.PreserveWhitespace);
        var paragraphs = document.Descendants(W + "p").Select(ParagraphTextWithBreaks).ToList();
        Assert.Equal(
            "والمتكون بين الجهة طالبة التنفيذ: ",
            paragraphs.Single(t => t.Contains("طالبة التنفيذ:", StringComparison.Ordinal)));
        Assert.Equal(
            "في مواجهة الجهة المنفذ ضدها: ",
            paragraphs.Single(t => t.Contains("المنفذ ضدها:", StringComparison.Ordinal)));
        Assert.Contains("وقدره خمسمئة ألف ليرة سورية مع توابعه القانونية", result.Text);
    }

    [Theory]
    [InlineData(ContractTypeCatalog.Banking)]
    [InlineData(ContractTypeCatalog.Ordinary)]
    [InlineData(ContractTypeCatalog.Precautionary)]
    public async Task SeizureTemplate_AllBranches_OutputPassesOpenXmlValidation(string contractTypeSelector)
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(contractTypeSelector), "004");
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        // المرجع يحمل سمات tblLook الحديثة (Office 2010+) ضمن ترويسة/جدول Word 2016.
        var errors = new OpenXmlValidator(FileFormatVersions.Office2010).Validate(doc).ToList();
        Assert.True(
            errors.Count == 0,
            string.Join(
                Environment.NewLine,
                errors.Select(e => $"{e.ErrorType}: {e.Part?.Uri} {e.Path?.XPath} — {e.Description}")));
    }

    [Fact]
    public async Task SeizureTemplate_OutputIsReadableByOpenXml()
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(ContractTypeCatalog.Banking), "004");
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        Assert.NotNull(doc.MainDocumentPart);
        var bodyText = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("إلى منظومة الحجز الاحتياطي لدى وزارة العدل", bodyText);
        Assert.DoesNotContain("{%", bodyText);
        Assert.DoesNotContain("{{", bodyText);
        var headerText = string.Concat(
            doc.MainDocumentPart.HeaderParts.Select(h => h.Header?.InnerText ?? string.Empty));
        Assert.Contains("دمشق", headerText);
    }
}
