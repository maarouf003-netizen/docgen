using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocGenerator.Application.Common.Options;
using DocGenerator.Application.Rendering;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Microsoft.Extensions.Options;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبار عقد قالب المحضر التنفيذي التشغيلي (002): يتحقق من مفاتيح القالب،
/// ويصيّره بسياق حقيقي لكل فرع (مصرفي/عادي/احتياطي) بلا قاعدة بيانات.
/// </summary>
[Trait("Category", "Unit")]
public class RecordTemplateContractTests
{
    private const string TemplateFileName = "record.docx";
    private static readonly Regex TokenRegex = new(
        @"\{\s*\{\s*(r\s+)?([A-Za-z0-9_]+)((?:\s+[A-Za-z0-9_]+)*)\s*\}\s*\}",
        RegexOptions.Compiled);
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace WP = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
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
        Action<Document>? configure = null)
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
        };
        configure?.Invoke(document);
        document.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Id = 1,
            Name = "المدير العام للمصرف التجاري السوري",
            Branch = "فرع المزة",
            Governorate = "دمشق",
            Registry = new PublicEntity { CitationFormula = CitationFormulaCatalog.AddToJob },
        });
        var builder = new DocumentContextBuilder(TestClock.Provider, TestClock.TimeZone);
        return builder.BuildContext(document, "002");
    }

    private sealed record RenderResult(
        string Xml,
        string Text,
        string DocumentXml,
        IReadOnlyList<string> Entries);

    private static async Task<RenderResult> RenderAsync(
        string contractTypeSelector,
        Action<Document>? configure = null)
    {
        var bytes = await CreateRenderer().RenderAsync(
            BuildContext(contractTypeSelector, configure), "002");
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

    [Fact]
    public void RecordTemplate_ContractKeys_AreExactlyTheSupportedSet()
    {
        using var zip = ZipFile.OpenRead(TemplatePath);
        var entry = zip.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        XDocument document;
        using (var reader = new StreamReader(entry!.Open(), Encoding.UTF8))
            document = XDocument.Parse(reader.ReadToEnd(), LoadOptions.PreserveWhitespace);

        var paragraphs = document.Descendants(W + "p")
            .Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value)))
            .ToList();

        var keys = new HashSet<string>(StringComparer.Ordinal);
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

        Assert.Equal(
            new[]
            {
                DocumentTemplateKeys.ApplicantParties,
                DocumentTemplateKeys.Contain,
                DocumentTemplateKeys.Court,
                DocumentTemplateKeys.ExecutionDebtorsRich,
                DocumentTemplateKeys.SanadStatement,
            },
            keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void RecordTemplate_RetainsReferenceImageAndAnchoredTextBoxWithParagraphRelativePosition()
    {
        using var zip = ZipFile.OpenRead(TemplatePath);
        Assert.NotNull(zip.GetEntry("word/media/image1.png"));
        var documentXml = ReadEntry(zip, "word/document.xml");
        var relsXml = ReadEntry(zip, "word/_rels/document.xml.rels");
        var root = XDocument.Parse(documentXml, LoadOptions.PreserveWhitespace).Root!;
        var rels = XDocument.Parse(relsXml).Root!;

        var body = root.Element(W + "body");
        Assert.NotNull(body);
        var paragraphs = body!.Elements(W + "p").ToList();
        var richIndex = paragraphs.FindIndex(p =>
            string.Concat(p.Descendants(W + "t").Select(t => t.Value))
                .Contains($"{{{{r {DocumentTemplateKeys.ExecutionDebtorsRich}}}}}", StringComparison.Ordinal));
        Assert.True(richIndex >= 0, "فقرة المنفذ عليهم الغنية مفقودة");
        var drawingParagraph = paragraphs
            .Skip(richIndex + 1)
            .FirstOrDefault(p => p.Descendants(W + "drawing").Any());
        Assert.NotNull(drawingParagraph);

        var inline = Assert.Single(drawingParagraph!.Descendants(WP + "inline"));
        var blip = inline.Descendants(A + "blip").Single();
        var embed = blip.Attribute(R + "embed")?.Value;
        Assert.False(string.IsNullOrEmpty(embed));
        var imageRel = rels.Elements(Rel + "Relationship")
            .Single(r => r.Attribute("Id")?.Value == embed);
        Assert.Equal("media/image1.png", imageRel.Attribute("Target")?.Value);

        var anchor = Assert.Single(drawingParagraph.Descendants(WP + "anchor"));
        var positionV = Assert.Single(anchor.Elements(WP + "positionV"));
        Assert.Equal("paragraph", positionV.Attribute("relativeFrom")?.Value);

        var textBoxTexts = drawingParagraph.Descendants(W + "txbxContent")
            .Select(t => string.Concat(t.Descendants(W + "t").Select(x => x.Value)))
            .ToList();
        Assert.NotEmpty(textBoxTexts);
        Assert.All(textBoxTexts, t =>
        {
            Assert.Contains($"{{{{{DocumentTemplateKeys.SanadStatement}}}}}", t);
            Assert.Contains($"{{{{{DocumentTemplateKeys.Contain}}}}}", t);
        });
    }

    [Fact]
    public async Task RecordTemplate_Banking_RendersStructuredKeysAndReferenceBody()
    {
        var result = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.ApplicantPublicEntities.Add(new ApplicantPublicEntity
            {
                Id = 2,
                Name = "وزير الزراعة والإصلاح الزراعي",
                Registry = new PublicEntity { CitationFormula = CitationFormulaCatalog.AddToPosition },
            });
        });

        Assert.DoesNotContain("{{", result.Text);
        Assert.DoesNotContain("}}", result.Text);
        Assert.DoesNotContain("{%", result.Text);
        Assert.DoesNotContain("%}", result.Text);
        Assert.DoesNotContain("المحامي أحمد", result.Text);

        Assert.Contains("محضر تنفيذي", result.Text);
        Assert.Contains("دائرة تنفيذ: دمشق", result.Text);
        Assert.Contains("المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة", result.Text);
        Assert.Contains("وزير الزراعة والإصلاح الزراعي إضافة لمنصبه، تمثله إدارة قضايا الدولة", result.Text);
        Assert.Contains("أحمد خالد الخطيب متخذا موطنا مختاراً المزة", result.Text);
        Assert.Contains("تعهد رقم 12/2024 تاريخ 1/8/2026", result.Text);
        Assert.Contains(
            "المتضمن التزام الجهة المنفذ عليها بدفع مبلغ خمسمئة ألف ليرة سورية مع توابعه القانونية",
            result.Text);
        Assert.Contains(
            "بتاريخه تقدم طالب التنفيذ المدرج اسمه اعلاه باستدعاء يطلب به تنفيذ: السند الموصوف اعلاه وقد استوفت الرسوم المتوجبة على الوجه المبين ادناه",
            result.Text);
        Assert.Contains("بيان مقدار الرسوم المدفوعة تباعا منذ ابتداء المعاملة", result.Text);
        Assert.Contains("word/media/image1.png", result.Entries);

        // كل جهة طالبة على سطر مستقل داخل فقرة «طالب التنفيذ».
        var document = XDocument.Parse(result.DocumentXml, LoadOptions.PreserveWhitespace);
        var applicantParagraph = document.Descendants(W + "p")
            .Select(ParagraphTextWithBreaks)
            .Single(t => t.Contains("طالب التنفيذ:", StringComparison.Ordinal));
        Assert.Contains(
            "المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة\n" +
            "وزير الزراعة والإصلاح الزراعي إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            applicantParagraph);
    }

    [Fact]
    public async Task RecordTemplate_Ordinary_RendersDecisionSanadAndKeepsAddresses()
    {
        var result = await RenderAsync(ContractTypeCatalog.Ordinary);

        Assert.Contains("قرار محكمة البداية المدنية رقم 12/2024 تاريخ 1/8/2026", result.Text);
        Assert.Contains("أحمد خالد الخطيب متخذا موطنا مختاراً المزة", result.Text);
        Assert.Contains(
            "المتضمن بتنفيذ السند و دفع مبلغ مئة ألف ليرة مع فوائده القانونية",
            result.Text);
    }

    [Fact]
    public async Task RecordTemplate_Precautionary_OmitsAddressesAndLegalAgentsButKeepsNamesAndPhrases()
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
            doc.Guarantors.Add(new Guarantor
            {
                GuarantorNumber = 1,
                GuarantorName = "سمير",
                GuarantorFather = "حسن",
                GuarantorFamily = "علي",
                AddressType = "موطن مختار",
                GuarantorAddress = "حلب",
            });
            doc.Guarantors.Add(new Guarantor
            {
                GuarantorNumber = 2,
                GuarantorName = "زيد",
                GuarantorFather = "عمر",
                GuarantorFamily = "الحموي",
                AddressType = "عنوان",
                GuarantorAddress = "حماة",
            });
            doc.Heirs.Add(new Heir
            {
                GuarantorNumber = 1,
                HeirName = "فارس",
                HeirFather = "سمير",
                HeirFamily = "علي",
                HeirCapacity = "أصالة وإضافة",
                AddressType = "عنوان",
                HeirAddress = "حمص",
                RepresentativeName = "نزار",
                RepresentativeCapacity = "وصي",
                RepresentativeAddressType = "وكيل قانوني",
                RepresentativeAddress = "المحامي نزار",
            });
        });

        Assert.DoesNotContain("{{", result.Text);
        Assert.DoesNotContain("}}", result.Text);

        Assert.Contains("قرار محكمة البداية المدنية المصرفية رقم 12/2024 تاريخ 1/8/2026", result.Text);
        Assert.DoesNotContain("777", result.Text);
        Assert.DoesNotContain("أساس", result.Text);
        Assert.Contains(
            "المتضمن بتنفيذ السند و دفع مبلغ مئة ألف ليرة مع فوائده القانونية",
            result.Text);

        Assert.Contains("أحمد خالد الخطيب", result.Text);
        Assert.Contains("يمثله وليه الشرعي سامر", result.Text);
        Assert.Contains("سمير حسن علي", result.Text);
        Assert.Contains("فارس سمير علي", result.Text);
        Assert.Contains("زيد عمر الحموي", result.Text);
        Assert.Contains(
            "أصالة عن نفسه وإضافة لتركة مورثه سمير حسن علي، يمثله وصيه الشرعي نزار",
            result.Text);

        Assert.DoesNotContain("المزة", result.Text);
        Assert.DoesNotContain("حلب", result.Text);
        Assert.DoesNotContain("حماة", result.Text);
        Assert.DoesNotContain("حمص", result.Text);
        Assert.DoesNotContain("المحامي سامر", result.Text);
        Assert.DoesNotContain("المحامي نزار", result.Text);
        Assert.DoesNotContain("متخذا موطنا مختاراً", result.Text);
        Assert.DoesNotContain("موطنه المختار", result.Text);
        Assert.DoesNotContain("عنوانه", result.Text);
        Assert.DoesNotContain("وكيله القانوني", result.Text);
        Assert.Contains("word/media/image1.png", result.Entries);
    }

    [Theory]
    [InlineData(ContractTypeCatalog.Banking)]
    [InlineData(ContractTypeCatalog.Ordinary)]
    [InlineData(ContractTypeCatalog.Precautionary)]
    public async Task RecordTemplate_AllBranches_OutputPassesOpenXmlValidation(string contractTypeSelector)
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(contractTypeSelector), "002");
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var errors = new OpenXmlValidator().Validate(doc).ToList();
        Assert.True(
            errors.Count == 0,
            string.Join(
                Environment.NewLine,
                errors.Select(e => $"{e.ErrorType}: {e.Part?.Uri} {e.Path?.XPath} — {e.Description}")));
    }

    [Fact]
    public async Task RecordTemplate_OutputIsReadableByOpenXml()
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(ContractTypeCatalog.Banking), "002");
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        Assert.NotNull(doc.MainDocumentPart);
        var bodyText = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("محضر تنفيذي", bodyText);
        Assert.Contains("دائرة تنفيذ: دمشق", bodyText);
        Assert.DoesNotContain("{%", bodyText);
        Assert.DoesNotContain("{{", bodyText);
    }
}
