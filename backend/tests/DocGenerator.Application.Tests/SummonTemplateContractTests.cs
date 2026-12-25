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
/// اختبار عقد قالب الاستدعاء التنفيذي التشغيلي (001): يتحقق من مفاتيح القالب،
/// ويصيّره بسياق حقيقي لكل فرع (عادي/احتياطي) بلا قاعدة بيانات.
/// </summary>
[Trait("Category", "Unit")]
public class SummonTemplateContractTests
{
    private const string TemplateFileName = "summon.docx";
    private static readonly Regex TokenRegex = new(
        @"\{\s*\{\s*(r\s+)?([A-Za-z0-9_]+)((?:\s+[A-Za-z0-9_]+)*)\s*\}\s*\}",
        RegexOptions.Compiled);
    private static readonly Regex DirectiveRegex = new(
        @"^\{%\s*(?:if\s+([A-Za-z0-9_]+)|(else)|(endif))\s*%\}$",
        RegexOptions.Compiled);

    private static string TemplatePath =>
        Path.Combine(AppContext.BaseDirectory, "WordTemplates", TemplateFileName);

    private static WordTemplateRenderer CreateRenderer() =>
        new(Options.Create(new WordTemplatesOptions
        {
            Path = Path.Combine(AppContext.BaseDirectory, "WordTemplates"),
        }));

    /// <summary>
    /// يبني السياق عبر <see cref="DocumentContextBuilder"/> الحقيقي (لا سياق يدوي) ليتحقق
    /// اختبار العقد من ربط المفاتيح في الباني والقالب معًا.
    /// </summary>
    private static Dictionary<string, object> BuildContext(
        string contractTypeSelector,
        Action<Document>? configure = null)
    {
        var document = new Document
        {
            Court = "دائرة تنفيذ دمشق",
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
        return builder.BuildContext(document, "001");
    }

    private static async Task<(string Xml, string Text, string DocumentXml)> RenderAsync(
        string contractTypeSelector,
        Action<Document>? configure = null)
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(contractTypeSelector, configure), "001");
        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var parts = new StringBuilder();
        var documentXml = string.Empty;
        foreach (var entry in zip.Entries)
        {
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
        return (xml, text, documentXml);
    }

    [Fact]
    public void SummonTemplate_ContractKeys_AreExactlyTheSupportedSet()
    {
        using var zip = ZipFile.OpenRead(TemplatePath);
        var entry = zip.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XDocument document;
        using (var reader = new StreamReader(entry!.Open(), Encoding.UTF8))
            document = XDocument.Parse(reader.ReadToEnd(), LoadOptions.PreserveWhitespace);

        // اجمع نص كل فقرة عبر محلل XML فعلي (لا regex يتعثر بالفقرات المتداخلة/مربعات النص).
        var paragraphs = document.Descendants(w + "p")
            .Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value)))
            .ToList();

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var conditions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in paragraphs)
        {
            var trimmed = p.Trim();
            if (trimmed.StartsWith("{%", StringComparison.Ordinal))
            {
                var dm = DirectiveRegex.Match(trimmed);
                Assert.True(dm.Success, $"أمر شرط غير صالح في القالب: {trimmed}");
                if (dm.Groups[1].Success)
                    conditions.Add(dm.Groups[1].Value);
                continue;
            }
            foreach (Match tm in TokenRegex.Matches(p))
                keys.Add(tm.Groups[2].Value);
            var leftover = TokenRegex.Replace(p, string.Empty);
            Assert.DoesNotContain("{{", leftover);
            Assert.DoesNotContain("}}", leftover);
            Assert.DoesNotContain("{ %", leftover);
        }

        Assert.Equal(
            new[]
            {
                DocumentTemplateKeys.ApplicantParties,
                DocumentTemplateKeys.Contain,
                DocumentTemplateKeys.Court,
                DocumentTemplateKeys.ExecutionDebtorsRich,
                DocumentTemplateKeys.Lawyer,
                DocumentTemplateKeys.SanadStatement,
            },
            keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal(new[] { DocumentTemplateKeys.IsPrecautionary }, conditions.ToArray());
    }

    [Fact]
    public async Task SummonTemplate_Banking_RendersOnlyRegularBranchAndAllContent()
    {
        var (_, text, documentXml) = await RenderAsync(ContractTypeCatalog.Banking);

        Assert.DoesNotContain("{{", text);
        Assert.DoesNotContain("}}", text);
        Assert.DoesNotContain("{%", text);
        Assert.DoesNotContain("%}", text);
        Assert.DoesNotContain("مثال المدير العام", text);
        Assert.DoesNotContain("في حال", text);
        Assert.DoesNotContain("استدعاء تنفيذ ي", text);

        Assert.Contains("دائرة تنفيذ دمشق", text);
        Assert.Contains("استدعاء تنفيذي", text);
        Assert.Contains(
            "المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            text);
        Assert.DoesNotContain("فرع المزة", text);
        Assert.Contains("أحمد خالد الخطيب متخذا موطنا مختاراً المزة", text);
        Assert.Contains("تعهد رقم 12/2024 تاريخ 1/8/2026", text);
        Assert.Contains("التزام الجهة المنفذ عليها بدفع مبلغ خمسمئة ألف ليرة سورية", text);
        Assert.Contains("المادة 275", text);
        Assert.Contains("بإلقاء الحجز التنفيذي", text);
        Assert.DoesNotContain("للمادة 320", text);
        Assert.DoesNotContain("بإلقاء الحجز الاحتياطي", text);
        Assert.Contains("المحامي أحمد", text); // placeholder داخل مربع النص العائم
        Assert.Contains("التاريخ: ...........................................", text);

        // اسم المنفذ عليه عريض تحديدًا (وليس مجرد وجود w:b في القالب لأجزاء أخرى).
        var debtorRun = System.Xml.Linq.XDocument.Parse(documentXml)
            .Descendants(System.Xml.Linq.XName.Get("r", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"))
            .First(r =>
                string.Concat(r.Descendants(System.Xml.Linq.XName.Get("t", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"))
                    .Select(t => t.Value)).Contains("أحمد خالد الخطيب", StringComparison.Ordinal));
        var debtorRunProps = debtorRun.Element(
            System.Xml.Linq.XName.Get("rPr", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"));
        Assert.NotNull(debtorRunProps);
        Assert.NotNull(debtorRunProps!.Element(
            System.Xml.Linq.XName.Get("b", "http://schemas.openxmlformats.org/wordprocessingml/2006/main")));
    }

    [Fact]
    public async Task SummonTemplate_Precautionary_RendersOnlyPrecautionaryBranch()
    {
        var (_, text, _) = await RenderAsync(ContractTypeCatalog.Precautionary);

        Assert.Contains("للمادة 320 أصول محاكمات", text);
        Assert.Contains("بإلقاء الحجز الاحتياطي", text);
        Assert.DoesNotContain("المادة 275", text);
        Assert.DoesNotContain("بإلقاء الحجز التنفيذي", text);
        Assert.DoesNotContain("القانون 19 لعام 2014", text);
        Assert.Contains("قرار محكمة البداية المدنية المصرفية رقم 12/2024 تاريخ 1/8/2026", text);
    }

    [Fact]
    public async Task SummonTemplate_Ordinary_RendersRegularBranchAndDecisionSanad()
    {
        var (_, text, _) = await RenderAsync(ContractTypeCatalog.Ordinary);

        Assert.Contains("المادة 275", text);
        Assert.Contains("بإلقاء الحجز التنفيذي", text);
        Assert.DoesNotContain("للمادة 320", text);
        Assert.DoesNotContain("بإلقاء الحجز الاحتياطي", text);
        Assert.Contains("قرار محكمة البداية المدنية رقم 12/2024 تاريخ 1/8/2026", text);
        Assert.Contains("المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة", text);
    }

    [Fact]
    public async Task SummonTemplate_HeirCapacity_DrivesWordingForBothStates()
    {
        var (_, text, _) = await RenderAsync(ContractTypeCatalog.Banking, doc =>
        {
            doc.Heirs.Add(new Heir
            {
                HeirName = "محمد",
                HeirFather = "علي",
                HeirFamily = "مصطفى",
                HeirCapacity = "أصالة وإضافة",
            });
            doc.Heirs.Add(new Heir
            {
                HeirName = "علي",
                HeirFather = "محمد",
                HeirFamily = "أحمد",
                HeirCapacity = "أصالة",
                AddressType = "عنوان",
                HeirAddress = "المزة",
            });
        });

        Assert.Contains("محمد علي مصطفى أصالة عن نفسه وإضافة لتركة مورثه أحمد خالد الخطيب", text);
        Assert.Contains("علي محمد أحمد إضافة لتركة مورثه أحمد خالد الخطيب، عنوانه المزة", text);
        Assert.DoesNotContain("أصالة وإضافة لتركة", text);
    }

    [Theory]
    [InlineData(ContractTypeCatalog.Banking)]
    [InlineData(ContractTypeCatalog.Ordinary)]
    [InlineData(ContractTypeCatalog.Precautionary)]
    public async Task SummonTemplate_AllBranches_OutputPassesOpenXmlValidation(string contractTypeSelector)
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(contractTypeSelector), "001");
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
    public async Task SummonTemplate_OutputIsReadableByOpenXml()
    {
        var bytes = await CreateRenderer().RenderAsync(BuildContext(ContractTypeCatalog.Banking), "001");
        using var ms = new MemoryStream(bytes);
        using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, false);
        Assert.NotNull(doc.MainDocumentPart);
        var bodyText = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("دائرة تنفيذ دمشق", bodyText);
        Assert.DoesNotContain("{%", bodyText);
        Assert.DoesNotContain("{{", bodyText);
    }
}
