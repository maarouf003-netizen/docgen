using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocGenerator.Application.Common.Options;
using DocGenerator.Application.Services;
using Microsoft.Extensions.Options;

namespace DocGenerator.Application.Tests;

/// <summary>
/// فحص دخاني لكل قوالب Word التشغيلية: يستخرج المفاتيح والأوامر من نص القالب نفسه
/// ويصيّره بسياق مصطنع متوافق، للتأكد من سلامة الصياغة وعدم كسر أي قالب قائم بالصرامة الجديدة.
/// </summary>
[Trait("Category", "Unit")]
public class OperationalTemplatesSmokeTests
{
    private static readonly Regex TokenRegex = new(
        @"\{\s*\{\s*(r\s+)?([A-Za-z0-9_]+)((?:\s+[A-Za-z0-9_]+)*)\s*\}\s*\}",
        RegexOptions.Compiled);
    private static readonly Regex IfRegex = new(
        @"^\{%\s*if\s+([A-Za-z0-9_]+)\s*%\}$",
        RegexOptions.Compiled);
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    [Fact]
    public async Task AllOperationalTemplates_RenderWithDiscoveredContext_WithoutSyntaxErrors()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "WordTemplates");
        var options = new WordTemplatesOptions { Path = dir };
        var renderer = new WordTemplateRenderer(Options.Create(options));
        Assert.NotEmpty(options.Templates);

        foreach (var (code, fileName) in options.Templates)
        {
            var path = Path.Combine(dir, fileName);
            Assert.True(File.Exists(path), $"القالب مفقود من الإخراج: {fileName}");

            var context = DiscoverContext(path);
            var bytes = await renderer.RenderAsync(context, code);

            using var ms = new MemoryStream(bytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("word/document.xml"));
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith("word/", StringComparison.Ordinal) ||
                    !entry.FullName.EndsWith(".xml", StringComparison.Ordinal) ||
                    !(entry.FullName == "word/document.xml" ||
                      entry.FullName.StartsWith("word/header", StringComparison.Ordinal) ||
                      entry.FullName.StartsWith("word/footer", StringComparison.Ordinal) ||
                      entry.FullName.StartsWith("word/footnotes", StringComparison.Ordinal) ||
                      entry.FullName.StartsWith("word/endnotes", StringComparison.Ordinal)))
                    continue;
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                var xml = reader.ReadToEnd();
                Assert.DoesNotContain("{{", xml);
                Assert.DoesNotContain("}}", xml);
                Assert.DoesNotContain("{%", xml);
                Assert.DoesNotContain("%}", xml);
            }
        }
    }

    private static Dictionary<string, object> DiscoverContext(string docxPath)
    {
        var context = new Dictionary<string, object>(StringComparer.Ordinal);
        using var zip = ZipFile.OpenRead(docxPath);
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.StartsWith("word/", StringComparison.Ordinal) ||
                !entry.FullName.EndsWith(".xml", StringComparison.Ordinal) ||
                !(entry.FullName == "word/document.xml" ||
                  entry.FullName.StartsWith("word/header", StringComparison.Ordinal) ||
                  entry.FullName.StartsWith("word/footer", StringComparison.Ordinal) ||
                  entry.FullName.StartsWith("word/footnotes", StringComparison.Ordinal) ||
                  entry.FullName.StartsWith("word/endnotes", StringComparison.Ordinal)))
                continue;

            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            var doc = XDocument.Parse(reader.ReadToEnd(), LoadOptions.PreserveWhitespace);
            foreach (var paragraph in doc.Descendants(W + "p"))
            {
                var text = string.Concat(paragraph.Descendants(W + "t").Select(t => t.Value));
                foreach (Match m in TokenRegex.Matches(text))
                    context[m.Groups[2].Value] = string.Empty;
                var trimmed = text.Trim();
                var ifMatch = IfRegex.Match(trimmed);
                if (ifMatch.Success)
                    context[ifMatch.Groups[1].Value] = false;
            }
        }
        return context;
    }
}
