using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Options;
using DocGenerator.Application.Services;
using Microsoft.Extensions.Options;

namespace DocGenerator.Application.Tests;

[Trait("Category", "Unit")]
public class WordTemplateRendererTests : IDisposable
{
    private readonly string _templateDir;

    public WordTemplateRendererTests()
    {
        _templateDir = Path.Combine(Path.GetTempPath(), $"docgen_tpl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_templateDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_templateDir, recursive: true); } catch { /* ignore */ }
    }

    private static byte[] CreateDocx(params string[][] paragraphs)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document();
            var body = new Body();
            foreach (var runs in paragraphs)
            {
                var paragraph = new Paragraph();
                foreach (var text in runs)
                    paragraph.Append(new Run(new Text(text)));
                body.Append(paragraph);
            }
            main.Document.Append(body);
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static byte[] CreateDocxWithTextBox(string[] textBoxRuns, string paragraphText)
    {
        var runsXml = string.Concat(textBoxRuns.Select(r => $"<w:r><w:t>{r}</w:t></w:r>"));
        var documentXml = (
            @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>" +
            @"<w:document xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"" " +
            @"xmlns:wps=""http://schemas.microsoft.com/office/word/2010/wordprocessingShape"" " +
            @"xmlns:mc=""http://schemas.openxmlformats.org/markup-compatibility/2006"">" +
            @"<w:body><w:p><w:r><mc:AlternateContent><mc:Choice Requires=""wps""><w:drawing>" +
            @"<wps:wsp><wps:cNvSpPr txBox=""1""/><wps:txbx><w:txbxContent><w:p>" +
            @"__RUNS__" +
            @"</w:p></w:txbxContent></wps:txbx></wps:wsp></w:drawing></mc:Choice></mc:AlternateContent></w:r></w:p>" +
            @"<w:p><w:r><w:t>__PARA__</w:t></w:r></w:p><w:sectPr/></w:body></w:document>")
            .Replace("__RUNS__", runsXml)
            .Replace("__PARA__", paragraphText);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open()))
                w.Write(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types""><Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/><Default Extension=""xml"" ContentType=""application/xml""/><Override PartName=""/word/document.xml"" ContentType=""application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml""/></Types>");
            using (var w = new StreamWriter(zip.CreateEntry("_rels/.rels").Open()))
                w.Write(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships""><Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""word/document.xml""/></Relationships>");
            using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                w.Write(documentXml);
        }
        return ms.ToArray();
    }

    private WordTemplateRenderer CreateRenderer(string fileName)
    {
        var options = new WordTemplatesOptions { Path = _templateDir };
        options.Templates[Path.GetFileNameWithoutExtension(fileName)] = fileName;
        return new WordTemplateRenderer(Options.Create(options));
    }

    private void WriteTemplate(string fileName, params string[][] paragraphs)
        => File.WriteAllBytes(Path.Combine(_templateDir, fileName), CreateDocx(paragraphs));

    private static string ReadDocumentXml(byte[] docx)
    {
        using var ms = new MemoryStream(docx);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string ReadDocumentText(byte[] docx)
    {
        var xml = ReadDocumentXml(docx);
        return string.Concat(System.Text.RegularExpressions.Regex
            .Matches(xml, "<w:t[^>]*>([^<]*)</w:t>")
            .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)));
    }

    [Fact]
    public async Task Render_ReplacesSingleRunPlaceholder()
    {
        WriteTemplate("a.docx", new[] { "المحكمة: {{court}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["court"] = "دمشق" }, "a");

        var text = ReadDocumentText(result);
        Assert.Contains("المحكمة: دمشق", text);
        Assert.DoesNotContain("{{", text);
        Assert.DoesNotContain("}}", text);
    }

    [Fact]
    public async Task Render_ReplacesPlaceholderSplitAcrossRuns()
    {
        WriteTemplate("a.docx",
            new[] { "{{ borrower_", "name }}", " آخر" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["borrower_name"] = "أحمد الخطيب" }, "a");

        Assert.Contains("أحمد الخطيب آخر", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_RichPrefixPlaceholder_InsertsRawXmlRuns()
    {
        WriteTemplate("a.docx", new[] { "{{r execution_debtors_and_its_adresses}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object>
            {
                ["execution_debtors_and_its_adresses"] =
                    "<w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">الاسم الكامل</w:t></w:r>"
            }, "a");

        var xml = ReadDocumentXml(result);
        Assert.Contains("الاسم الكامل", xml);
        Assert.Contains("<w:b", xml);
        Assert.DoesNotContain("{{", xml);
    }

    [Fact]
    public async Task Render_PlainTokenWithXmlValue_RendersAsLiteralTextNotRawXml()
    {
        // أمان: قيمة تبدأ بـ <w: عبر رمز عادي (بدون البادئة r) لا تُدرج كـ XML خام أبدًا؛
        // تُهرب كنص حرفي فلا يمكن حقن عناصر OOXML من بيانات مستخدم.
        WriteTemplate("a.docx", new[] { "{{execution_debtor_and_its_adress}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object>
            {
                ["execution_debtor_and_its_adress"] =
                    "<w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">خطر</w:t></w:r>"
            }, "a");

        var xml = ReadDocumentXml(result);
        Assert.Contains("&lt;w:r&gt;", xml);
        Assert.DoesNotContain("<w:rPr", xml);
        Assert.DoesNotContain("<w:b/>", xml);
        Assert.DoesNotContain("{{", xml);
    }

    [Fact]
    public async Task Render_RichPrefixWithPlainValue_FallsBackToLiteralText()
    {
        // قيمة عادية عبر البادئة r تُهرب كنص حرفي بدل إدراجها خامًا.
        WriteTemplate("a.docx", new[] { "{{r execution_debtors_and_its_adresses}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["execution_debtors_and_its_adresses"] = "نص عادي" }, "a");

        Assert.Contains("نص عادي", ReadDocumentText(result));
        Assert.DoesNotContain("<w:rPr", ReadDocumentXml(result));
    }

    [Fact]
    public async Task Render_RichPrefixOnNonWhitelistedKey_ThrowsEvenForXmlValue()
    {
        // قائمة بيضاء صريحة: حتى لو كانت القيمة XML صالحًا، مفتاح مستخدم مثل court لا يُدرج خامًا.
        WriteTemplate("a.docx", new[] { "{{r court}}" });
        var renderer = CreateRenderer("a.docx");

        var ex = await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(
                new Dictionary<string, object>
                {
                    ["court"] = "<w:r><w:t>خطر</w:t></w:r>",
                },
                "a"));
        Assert.Contains("court", ex.Message);
    }

    [Fact]
    public async Task Render_RichPrefixWithMalformedXml_ThrowsTemplateSyntaxException()
    {
        WriteTemplate("a.docx", new[] { "{{r execution_debtors_and_its_adresses}}" });
        var renderer = CreateRenderer("a.docx");

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(
                new Dictionary<string, object>
                {
                    ["execution_debtors_and_its_adresses"] = "<w:r><w:t>غير مغلق",
                },
                "a"));
    }

    [Fact]
    public async Task Render_NewlinesBecomeBreaks()
    {
        WriteTemplate("a.docx", new[] { "{{amount_words}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["amount_words"] = "سطر أول\nسطر ثاني" }, "a");

        var xml = ReadDocumentXml(result);
        Assert.Contains("<w:br", xml);
        Assert.Contains("سطر أول", ReadDocumentText(result));
        Assert.Contains("سطر ثاني", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_MissingKey_ThrowsTemplateSyntaxException()
    {
        WriteTemplate("a.docx", new[] { "قبل {{missing_key}} بعد" });
        var renderer = CreateRenderer("a.docx");

        var ex = await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "a"));
        Assert.Contains("missing_key", ex.Message);
    }

    [Fact]
    public async Task Render_MissingOneOfTwoKeys_ThrowsTemplateSyntaxException()
    {
        WriteTemplate("a.docx", new[] { "{{court}} و {{other}}" });
        var renderer = CreateRenderer("a.docx");

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(new Dictionary<string, object> { ["court"] = "حلب" }, "a"));
    }

    [Fact]
    public async Task Render_ContextValueContainingBraces_DoesNotFail()
    {
        // قيمة من بيانات المستخدم قد تحوي {{ أو }} — فحص صياغة القالب على الأصل لا على المخرج.
        WriteTemplate("a.docx", new[] { "الاسم: {{name}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["name"] = "{{اسم غريب}}" }, "a");

        Assert.Contains("{{اسم غريب}}", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_OutputIsValidDocxPackage()
    {
        WriteTemplate("a.docx", new[] { "نص: {{court}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["court"] = "دمشق" }, "a");

        Assert.True(result.Length > 2);
        Assert.Equal((byte)0x50, result[0]); // 'P'
        Assert.Equal((byte)0x4B, result[1]); // 'K'
        using var ms = new MemoryStream(result);
        using var doc = WordprocessingDocument.Open(ms, false);
        Assert.NotNull(doc.MainDocumentPart);
        Assert.Contains("دمشق", doc!.MainDocumentPart!.Document!.Body!.InnerText);
    }

    [Fact]
    public async Task Render_SinglePlaceholder_EmptyValue_RemovesToken()
    {
        WriteTemplate("a.docx", new[] { "{{borrower_mother}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["borrower_mother"] = string.Empty }, "a");

        var text = ReadDocumentText(result);
        Assert.DoesNotContain("{{", text);
        Assert.DoesNotContain("}}", text);
    }

    [Fact]
    public async Task Render_PlaceholderInsideTextBox_PreservesTextBoxAndReplaces()
    {
        File.WriteAllBytes(
            Path.Combine(_templateDir, "tb.docx"),
            CreateDocxWithTextBox(new[] { "{{court}}" }, ""));
        var renderer = CreateRenderer("tb.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["court"] = "دمشق" }, "tb");

        var xml = ReadDocumentXml(result);
        Assert.Contains("دمشق", xml);
        Assert.DoesNotContain("{{", xml);
        Assert.Contains("<w:txbxContent>", xml);
        Assert.Contains("<w:drawing>", xml);
    }

    [Fact]
    public async Task Render_PlaceholderSplitAcrossRunsInsideTextBox_PreservesTextBox()
    {
        File.WriteAllBytes(
            Path.Combine(_templateDir, "tb.docx"),
            CreateDocxWithTextBox(new[] { "{{cour", "t}}" }, ""));
        var renderer = CreateRenderer("tb.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["court"] = "حلب" }, "tb");

        var xml = ReadDocumentXml(result);
        Assert.Contains("حلب", xml);
        Assert.DoesNotContain("{{", xml);
        Assert.Contains("<w:txbxContent>", xml);
        Assert.Contains("<w:drawing>", xml);
    }

    [Fact]
    public async Task Render_SpacedPlaceholder_UsesFirstIdentifierAsKey()
    {
        WriteTemplate("a.docx", new[] { "المتضمن {{contain 1 }}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["contain"] = "دفع مبلغ مئة" }, "a");

        Assert.Equal("المتضمن دفع مبلغ مئة 1", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_SplitOpenBracePlaceholder_Replaces()
    {
        WriteTemplate("a.docx", new[] { "القضية { {file_type}}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["file_type"] = "سند دين" }, "a");

        Assert.Contains("سند دين", ReadDocumentText(result));
        Assert.DoesNotContain("{ {", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_UnknownTemplateCode_ThrowsArgumentException()
    {
        var renderer = CreateRenderer("a.docx");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "zzz"));
    }

    [Fact]
    public async Task Render_MissingTemplateFile_ThrowsFileNotFoundException()
    {
        var renderer = CreateRenderer("missing.docx");
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "missing"));
    }

    [Fact]
    public async Task Render_TemplateNameEscapingDirectory_ThrowsArgumentException()
    {
        // P2-09 (SEC): إعداد يحتوي `..` يجب ألا يقرأ ملفًا خارج مجلد القوالب.
        var options = new WordTemplatesOptions { Path = _templateDir };
        options.Templates["escape"] = Path.Combine("..", "outside.docx");
        var renderer = new WordTemplateRenderer(Options.Create(options));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "escape"));
    }

    [Fact]
    public async Task Render_RootedTemplateName_ThrowsArgumentException()
    {
        var options = new WordTemplatesOptions { Path = _templateDir };
        options.Templates["rooted"] = Path.Combine(Path.GetTempPath(), "outside.docx");
        var renderer = new WordTemplateRenderer(Options.Create(options));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "rooted"));
    }

    private static byte[] CreateDocxFromBodyXml(string bodyXml)
    {
        var documentXml = (
            @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>" +
            @"<w:document xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"">" +
            @"<w:body>" + bodyXml + @"<w:sectPr/></w:body></w:document>");

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open()))
                w.Write(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types""><Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/><Default Extension=""xml"" ContentType=""application/xml""/><Override PartName=""/word/document.xml"" ContentType=""application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml""/></Types>");
            using (var w = new StreamWriter(zip.CreateEntry("_rels/.rels").Open()))
                w.Write(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships""><Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""word/document.xml""/></Relationships>");
            using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                w.Write(documentXml);
        }
        return ms.ToArray();
    }

    [Fact]
    public async Task Render_ConditionalTrue_KeepsThenBranchAndRemovesMarkers()
    {
        WriteTemplate("a.docx",
            new[] { "{% if flag %}" },
            new[] { "الفرع الأول" },
            new[] { "{% else %}" },
            new[] { "الفرع الثاني" },
            new[] { "{% endif %}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["flag"] = true }, "a");

        var text = ReadDocumentText(result);
        Assert.Contains("الفرع الأول", text);
        Assert.DoesNotContain("الفرع الثاني", text);
        Assert.DoesNotContain("{%", text);
        Assert.DoesNotContain("%}", text);
    }

    [Fact]
    public async Task Render_ConditionalFalse_KeepsElseBranch()
    {
        WriteTemplate("a.docx",
            new[] { "{% if flag %}" },
            new[] { "الفرع الأول" },
            new[] { "{% else %}" },
            new[] { "الفرع الثاني" },
            new[] { "{% endif %}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["flag"] = false }, "a");

        var text = ReadDocumentText(result);
        Assert.DoesNotContain("الفرع الأول", text);
        Assert.Contains("الفرع الثاني", text);
    }

    [Fact]
    public async Task Render_ConditionalFalseWithoutElse_RemovesBlock()
    {
        WriteTemplate("a.docx",
            new[] { "قبل" },
            new[] { "{% if flag %}" },
            new[] { "داخل" },
            new[] { "{% endif %}" },
            new[] { "بعد" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["flag"] = false }, "a");

        var text = ReadDocumentText(result);
        Assert.Contains("قبل", text);
        Assert.DoesNotContain("داخل", text);
        Assert.Contains("بعد", text);
    }

    [Fact]
    public async Task Render_ConditionalDirectiveSplitAcrossRuns_Works()
    {
        WriteTemplate("a.docx",
            new[] { "{% if ", "flag", " %}" },
            new[] { "داخل" },
            new[] { "{% end", "if %}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["flag"] = true }, "a");

        Assert.Contains("داخل", ReadDocumentText(result));
        Assert.DoesNotContain("{%", ReadDocumentText(result));
    }

    [Fact]
    public async Task Render_ConditionalNested_EvaluatesAllBranches()
    {
        WriteTemplate("a.docx",
            new[] { "{% if outer %}" },
            new[] { "نص-أ" },
            new[] { "{% if inner %}" },
            new[] { "نص-ب" },
            new[] { "{% else %}" },
            new[] { "نص-ج" },
            new[] { "{% endif %}" },
            new[] { "{% else %}" },
            new[] { "نص-د" },
            new[] { "{% endif %}" });
        var renderer = CreateRenderer("a.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["outer"] = true, ["inner"] = false }, "a");

        var text = ReadDocumentText(result);
        Assert.Contains("نص-أ", text);
        Assert.DoesNotContain("نص-ب", text);
        Assert.Contains("نص-ج", text);
        Assert.DoesNotContain("نص-د", text);
    }

    [Fact]
    public async Task Render_ConditionalInsideTableCell_Works()
    {
        File.WriteAllBytes(
            Path.Combine(_templateDir, "table.docx"),
            CreateDocxFromBodyXml(
                @"<w:tbl><w:tr><w:tc>" +
                @"<w:p><w:r><w:t>{% if flag %}</w:t></w:r></w:p>" +
                @"<w:p><w:r><w:t>داخل الخلية</w:t></w:r></w:p>" +
                @"<w:p><w:r><w:t>{% endif %}</w:t></w:r></w:p>" +
                @"</w:tc></w:tr></w:tbl>" +
                @"<w:p><w:r><w:t>خارج الجدول</w:t></w:r></w:p>"));
        var renderer = CreateRenderer("table.docx");

        var result = await renderer.RenderAsync(
            new Dictionary<string, object> { ["flag"] = false }, "table");

        var text = ReadDocumentText(result);
        Assert.DoesNotContain("داخل الخلية", text);
        Assert.Contains("خارج الجدول", text);
        Assert.DoesNotContain("{%", text);
    }

    [Fact]
    public async Task Render_ConditionalMissingKey_Throws()
    {
        WriteTemplate("a.docx",
            new[] { "{% if missing_flag %}" },
            new[] { "داخل" },
            new[] { "{% endif %}" });
        var renderer = CreateRenderer("a.docx");

        var ex = await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(new Dictionary<string, object>(), "a"));
        Assert.Contains("missing_flag", ex.Message);
    }

    [Fact]
    public async Task Render_ConditionalNonBooleanValue_Throws()
    {
        WriteTemplate("a.docx",
            new[] { "{% if flag %}" },
            new[] { "داخل" },
            new[] { "{% endif %}" });
        var renderer = CreateRenderer("a.docx");

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(new Dictionary<string, object> { ["flag"] = "true" }, "a"));
    }

    [Fact]
    public async Task Render_UnbalancedConditionals_Throw()
    {
        WriteTemplate("unclosed.docx", new[] { "{% if flag %}" }, new[] { "داخل" });
        WriteTemplate("stray-else.docx", new[] { "{% else %}" }, new[] { "نص" });
        WriteTemplate("stray-endif.docx", new[] { "{% endif %}" });
        WriteTemplate("double-else.docx",
            new[] { "{% if flag %}" }, new[] { "{% else %}" }, new[] { "{% else %}" }, new[] { "{% endif %}" });

        var ctx = new Dictionary<string, object> { ["flag"] = true };
        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("unclosed.docx").RenderAsync(ctx, "unclosed"));
        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("stray-else.docx").RenderAsync(ctx, "stray-else"));
        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("stray-endif.docx").RenderAsync(ctx, "stray-endif"));
        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("double-else.docx").RenderAsync(ctx, "double-else"));
    }

    [Fact]
    public async Task Render_MalformedDirective_Throws()
    {
        WriteTemplate("a.docx", new[] { "{% if %}" }, new[] { "نص" }, new[] { "{% endif %}" });
        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("a.docx").RenderAsync(new Dictionary<string, object>(), "a"));
    }

    [Fact]
    public async Task Render_NonParagraphInsideBlock_Throws()
    {
        File.WriteAllBytes(
            Path.Combine(_templateDir, "mixed.docx"),
            CreateDocxFromBodyXml(
                @"<w:p><w:r><w:t>{% if flag %}</w:t></w:r></w:p>" +
                @"<w:tbl><w:tr><w:tc><w:p><w:r><w:t>جدول</w:t></w:r></w:p></w:tc></w:tr></w:tbl>" +
                @"<w:p><w:r><w:t>{% endif %}</w:t></w:r></w:p>"));
        var renderer = CreateRenderer("mixed.docx");

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            renderer.RenderAsync(new Dictionary<string, object> { ["flag"] = true }, "mixed"));
    }

    [Fact]
    public async Task Render_StrayTemplateMarkers_Throw()
    {
        WriteTemplate("stray.docx", new[] { "نص فيه {{ بلا إغلاق" });

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("stray.docx").RenderAsync(new Dictionary<string, object>(), "stray"));
    }

    [Fact]
    public async Task Render_MalformedTokenInsideParagraph_ThrowsEvenWithValidToken()
    {
        WriteTemplate("a.docx", new[] { "{{court}} و }} زائدة" });

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("a.docx").RenderAsync(new Dictionary<string, object> { ["court"] = "حلب" }, "a"));
    }

    [Fact]
    public async Task Render_StrayClosingBracesOnly_ThrowsEvenWithoutAnyOpenBrace()
    {
        // لا يوجد أي `{` ولا `%` في الجزء؛ يجب ألا يُتخطى فحص الرموز المتبقية.
        WriteTemplate("stray2.docx", new[] { "نص فيه }} زائدة فقط" });

        var ex = await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("stray2.docx").RenderAsync(new Dictionary<string, object>(), "stray2"));
        Assert.Contains("}}", ex.Message);
    }

    [Fact]
    public async Task Render_MarkerInsideNestedRun_IsRejectedExplicitly()
    {
        // placeholder داخل w:hyperlink (run غير مباشر) لا يُترك صامتًا ولا يُعالج؛ يُرفض صراحة.
        File.WriteAllBytes(
            Path.Combine(_templateDir, "nested.docx"),
            CreateDocxFromBodyXml(
                @"<w:p><w:hyperlink><w:r><w:t>{{court}}</w:t></w:r></w:hyperlink></w:p>"));

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("nested.docx").RenderAsync(
                new Dictionary<string, object> { ["court"] = "دمشق" }, "nested"));
    }

    [Fact]
    public async Task Render_MarkerSplitAcrossNestedRuns_IsRejectedExplicitly()
    {
        // placeholder منقسم عبر ثلاثة runs داخل w:hyperlink: لا يحتوي أي run على {{ وحدها.
        File.WriteAllBytes(
            Path.Combine(_templateDir, "nested-split.docx"),
            CreateDocxFromBodyXml(
                @"<w:p><w:hyperlink>" +
                @"<w:r><w:t>{</w:t></w:r><w:r><w:t>{court}</w:t></w:r><w:r><w:t>}</w:t></w:r>" +
                @"</w:hyperlink></w:p>"));

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("nested-split.docx").RenderAsync(
                new Dictionary<string, object> { ["court"] = "دمشق" }, "nested-split"));
    }

    [Fact]
    public async Task Render_RichPrefixBesideDrawingRun_ThrowsTemplateSyntaxException()
    {
        // فقرة تحمل رسمًا لا يُعاد بناؤها؛ {{r}} في run نصي مجاور لها يُرفض صراحة بدل إفراغه.
        File.WriteAllBytes(
            Path.Combine(_templateDir, "drawing-rich.docx"),
            CreateDocxFromBodyXml(
                @"<w:p><w:r><w:drawing/></w:r>" +
                @"<w:r><w:t>{{r execution_debtors_rich}}</w:t></w:r></w:p>"));

        await Assert.ThrowsAsync<TemplateSyntaxException>(() =>
            CreateRenderer("drawing-rich.docx").RenderAsync(
                new Dictionary<string, object>
                {
                    ["execution_debtors_rich"] = "<w:r><w:t>نص</w:t></w:r>",
                },
                "drawing-rich"));
    }
}
