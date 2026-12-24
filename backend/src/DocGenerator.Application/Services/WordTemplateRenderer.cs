using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Options;
using Microsoft.Extensions.Options;

namespace DocGenerator.Application.Services;

/// <summary>
/// يعرض قالب Word أصلي (docx) عبر تعبئة placeholders بصيغة {{key}} / {{ key }} / {{r key}}،
/// ودعم شروط فقرية بصيغة {% if key %} / {% else %} / {% endif %}.
/// محاكاة لسلوك docxtpl:
///  - معالجة على مستوى الـ runs في مكانها (لا تُهدم الفقرة أبداً)،
///  - تجميع نصوص الـ runs المنقسمة داخل الفقرة قبل المطابقة،
///  - البادئة الصريحة {{r key}} فقط تُدرج قيمة السياق كنصوص XML خام (rich text)؛
///    أي قيمة أخرى تُهرب نصًا حرفيًا (Text) ولا يمكنها حقن عناصر OOXML،
///  - القيمة العادية تُهرب نصها وتتحول الأسطر الجديدة إلى <w:br/>،
///  - فقرات الرسوم (مربعات النصوص/الصور) لا تُمس؛ تُعالج فقراتها الداخلية فرادى،
///  - أي مفتاح سياق مفقود يُرفض باستثناء صريح (فشل صريح بدل فراغ صامت).
/// </summary>
public class WordTemplateRenderer : IDocumentRenderer
{
    private const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static readonly XNamespace W = WordNs;
    private static readonly XNamespace XmlNs = "http://www.w3.org/XML/1998/namespace";
    private static readonly Regex TokenRegex = new(
        @"\{\s*\{\s*(r\s+)?([A-Za-z0-9_]+)((?:\s+[A-Za-z0-9_]+)*)\s*\}\s*\}",
        RegexOptions.Compiled);
    private static readonly Regex KeyRegex = new(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled);
    private static readonly string[] StrayMarkers = { "{{", "}}", "{%", "%}" };

    /// <summary>
    /// المفاتيح الخادمية المسموح لها بالإدراج الخام عبر {{r key}}. قائمة بيضاء صريحة
    /// تمنع تحويل أي مفتاح مستخدم (مثل court/lawyer) إلى مصدر XML حتى لو ابتدأت قيمته بـ &lt;w:.
    /// عند إضافة RichText جديد يُضاف مفتاحه هنا مع اختبار.
    /// </summary>
    private static readonly HashSet<string> AllowedRichTextKeys = new(StringComparer.Ordinal)
    {
        "execution_debtors_rich",
        "execution_debtors_and_its_adresses",
    };

    private readonly WordTemplatesOptions _options;

    public WordTemplateRenderer(IOptions<WordTemplatesOptions> options) => _options = options.Value;

    public async Task<byte[]> RenderAsync(
        Dictionary<string, object> context,
        string templateCode,
        CancellationToken ct = default)
    {
        var templatePath = ResolveTemplatePath(templateCode);

        using var src = File.OpenRead(templatePath);
        using var srcZip = new ZipArchive(src, ZipArchiveMode.Read);
        using var outStream = new MemoryStream();

        using (var outZip = new ZipArchive(outStream, ZipArchiveMode.Create))
        {
            foreach (var entry in srcZip.Entries)
            {
                var newEntry = outZip.CreateEntry(entry.FullName);
                using var srcEntry = entry.Open();
                using var dstEntry = newEntry.Open();

                if (IsRenderedWordPart(entry.FullName))
                {
                    using var reader = new StreamReader(srcEntry, Encoding.UTF8, true);
                    var xml = await reader.ReadToEndAsync(ct);
                    if (xml.Contains('{') || xml.Contains('}') || xml.Contains('%'))
                        xml = ProcessXml(xml, context, entry.FullName);
                    using var writer = new StreamWriter(dstEntry, new UTF8Encoding(false));
                    writer.Write(xml);
                    writer.Flush();
                }
                else
                {
                    await srcEntry.CopyToAsync(dstEntry, 81920, ct);
                }
            }
        }

        return outStream.ToArray();
    }

    private string ResolveTemplatePath(string templateCode)
    {
        if (!_options.Templates.TryGetValue(templateCode, out var fileName))
            throw new ArgumentException($"قالب غير معروف: {templateCode}");

        var basePath = Path.IsPathRooted(_options.Path)
            ? _options.Path
            : Path.Combine(AppContext.BaseDirectory, _options.Path);

        // P2-09 (SEC): اسم القالب يأتي من قاموس مغلق، لكن إعدادًا خاطئًا (أو مسارًا
        // مطلقًا) قد يقرأ ملفًا خارج مجلد القوالب. التحقق بالاحتواء على المسار الكامل
        // قبل أي فتح ملف، لا بالاعتماد على `Path.Combine` وحده.
        if (Path.IsPathRooted(fileName))
            throw new ArgumentException($"مسار قالب مطلق غير مسموح: {templateCode}");

        var fullBase = Path.GetFullPath(basePath);
        var path = Path.GetFullPath(Path.Combine(fullBase, fileName));
        var baseWithSeparator = fullBase.EndsWith(Path.DirectorySeparatorChar)
            ? fullBase
            : fullBase + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!path.StartsWith(baseWithSeparator, comparison))
            throw new ArgumentException($"مسار قالب خارج مجلد القوالب: {templateCode}");

        if (!File.Exists(path))
            throw new FileNotFoundException($"القالب غير موجود: {fileName}", path);

        return path;
    }

    private static bool IsRenderedWordPart(string fullName)
    {
        if (!fullName.StartsWith("word/", StringComparison.OrdinalIgnoreCase) ||
            !fullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return false;

        var lower = fullName.ToLowerInvariant();
        return lower == "word/document.xml"
            || lower.StartsWith("word/header", StringComparison.Ordinal)
            || lower.StartsWith("word/footer", StringComparison.Ordinal)
            || lower.StartsWith("word/footnotes", StringComparison.Ordinal)
            || lower.StartsWith("word/endnotes", StringComparison.Ordinal);
    }

    private static string ProcessXml(string xml, Dictionary<string, object> context, string partName)
    {
        var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);

        ProcessConditionals(doc, context, partName);

        foreach (var paragraph in doc.Descendants(W + "p").ToList())
            ProcessParagraph(paragraph, context, partName);

        return doc.ToString(SaveOptions.DisableFormatting);
    }

    // ── الشروط الفقرية: {% if key %} / {% else %} / {% endif %} ─────────────

    private enum DirectiveKind { None, If, Else, EndIf }

    private readonly record struct ConditionFrame(bool Condition, bool InElse);

    private static void ProcessConditionals(XDocument doc, Dictionary<string, object> context, string partName)
    {
        // كل عنصر أب يحمل أبناء w:p مباشرين هو نطاق تقييم مستقل (النص، خلية جدول،
        // ترويسة/فوتر، حاشية، مربع نص). الترتيب pre-order يعالج الخارجي قبل الداخلي،
        // وعند حذف فقرة تحوي مربع نص يصبح مربعه منفصلًا عن الشجرة فيُتجاهل لاحقًا.
        foreach (var container in doc.Root!.DescendantsAndSelf().ToList())
        {
            if (container.Document is null)
                continue;

            var siblings = container.Elements().ToList();
            if (!siblings.Any(e => e.Name == W + "p"))
                continue;

            var stack = new List<ConditionFrame>();
            var toRemove = new List<XElement>();

            foreach (var element in siblings)
            {
                if (element.Name != W + "p")
                {
                    if (stack.Count > 0)
                        throw new TemplateSyntaxException(
                            $"صيغة قالب غير صالحة في {partName}: لا يُسمح بعناصر غير الفقرات داخل كتلة الشرط.");
                    continue;
                }

                var directive = ParseDirective(element, partName, out var directiveKey);
                if (directive == DirectiveKind.If)
                {
                    var flag = ResolveCondition(context, directiveKey!, partName);
                    stack.Add(new ConditionFrame(flag, InElse: false));
                    toRemove.Add(element);
                    continue;
                }

                if (directive == DirectiveKind.Else)
                {
                    if (stack.Count == 0 || stack[^1].InElse)
                        throw new TemplateSyntaxException(
                            $"صيغة قالب غير صالحة في {partName}: أمر else غير متوازن أو مكرر.");
                    stack[^1] = stack[^1] with { InElse = true };
                    toRemove.Add(element);
                    continue;
                }

                if (directive == DirectiveKind.EndIf)
                {
                    if (stack.Count == 0)
                        throw new TemplateSyntaxException(
                            $"صيغة قالب غير صالحة في {partName}: أمر endif بلا if مقابل.");
                    stack.RemoveAt(stack.Count - 1);
                    toRemove.Add(element);
                    continue;
                }

                var emitting = stack.All(f => f.InElse ? !f.Condition : f.Condition);
                if (!emitting)
                    toRemove.Add(element);
            }

            if (stack.Count > 0)
                throw new TemplateSyntaxException(
                    $"صيغة قالب غير صالحة في {partName}: كتلة شرط غير مغلقة بأمر endif.");

            foreach (var paragraph in toRemove)
                paragraph.Remove();
        }
    }

    private static DirectiveKind ParseDirective(XElement paragraph, string partName, out string? key)
    {
        key = null;
        var text = string.Concat(paragraph.Elements(W + "r")
            .Select(r => string.Concat(r.Descendants(W + "t").Select(t => t.Value)))).Trim();
        if (!text.StartsWith("{%", StringComparison.Ordinal) || !text.EndsWith("%}", StringComparison.Ordinal))
            return DirectiveKind.None;

        var inner = text[2..^2].Trim();
        var parts = inner.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            throw new TemplateSyntaxException($"صيغة قالب غير صالحة في {partName}: أمر شرط فارغ.");

        var verb = parts[0];
        switch (verb)
        {
            case "if":
                if (parts.Length != 2 || !KeyRegex.IsMatch(parts[1]))
                    throw new TemplateSyntaxException(
                        $"صيغة قالب غير صالحة في {partName}: أمر if يجب أن يتبع بمفتاح واحد صالح.");
                key = parts[1];
                return DirectiveKind.If;
            case "else":
                if (parts.Length != 1)
                    throw new TemplateSyntaxException(
                        $"صيغة قالب غير صالحة في {partName}: أمر else لا يقبل معاملات.");
                return DirectiveKind.Else;
            case "endif":
                if (parts.Length != 1)
                    throw new TemplateSyntaxException(
                        $"صيغة قالب غير صالحة في {partName}: أمر endif لا يقبل معاملات.");
                return DirectiveKind.EndIf;
            default:
                throw new TemplateSyntaxException(
                    $"صيغة قالب غير صالحة في {partName}: أمر شرط غير معروف «{verb}».");
        }
    }

    private static bool ResolveCondition(Dictionary<string, object> context, string key, string partName)
    {
        if (!context.TryGetValue(key, out var value))
            throw new TemplateSyntaxException(
                $"المفتاح «{key}» المستخدم في شرط القالب غير معرّف في السياق ({partName}).");
        if (value is not bool flag)
            throw new TemplateSyntaxException(
                $"قيمة الشرط «{key}» في القالب يجب أن تكون منطقية (bool) ({partName}).");
        return flag;
    }

    // ── استبدال الـ placeholders ────────────────────────────────────────────

    private static void ProcessParagraph(
        XElement paragraph,
        Dictionary<string, object> context,
        string partName)
    {
        EnsureNoUnsupportedNestedMarkers(paragraph, partName);

        var runs = paragraph.Elements(W + "r").ToList();
        if (runs.Count == 0)
            return;

        // الفقرات التي تحمل رسوماً (مربعات نصوص / صور / VML) لا يُعاد بناؤها أبداً وإلا حُذف الشكل كاملاً.
        // تُستبدل التوكينات داخل الـ runs النصية فقط في مكانها، بينما تُترك الـ runs الحاملة للرسوم كما هي.
        if (runs.Any(r => r.Descendants(W + "drawing").Any() || r.Descendants(W + "pict").Any()))
        {
            ReplaceTokensInDrawingParagraphRuns(runs, context, partName);
            return;
        }

        var texts = runs.Select(r => string.Concat(r.Descendants(W + "t").Select(t => t.Value))).ToList();
        var full = string.Concat(texts);
        if (!full.Contains('{') && !full.Contains('}'))
            return;

        var matches = TokenRegex.Matches(full);
        EnsureNoStrayMarkers(full, partName);
        if (matches.Count == 0)
            return;

        var content = BuildParagraphContent(runs, texts, full, matches, context, partName);
        if (content is null)
            return;

        var pPr = paragraph.Elements().FirstOrDefault(e => e.Name == W + "pPr");
        var tail = paragraph.Elements().Where(e => e.Name != W + "pPr" && e.Name != W + "r").ToList();
        paragraph.RemoveNodes();
        if (pPr is not null)
            paragraph.Add(pPr);
        paragraph.Add(content);
        foreach (var element in tail)
            paragraph.Add(element);
    }

    /// <summary>
    /// يرفض وجود أي رمز قالب داخل runs غير مباشرة (hyperlink/sdt/ins…) لأن المحرك
    /// يعالج الـ runs المباشرة فقط، فيمنع تسرّب التعليمة إلى المستند بصمت.
    /// </summary>
    private static void EnsureNoUnsupportedNestedMarkers(XElement paragraph, string partName)
    {
        // نجمع نصوص كل الـ runs غير المباشرة في هذا الفقرة قبل الفحص، لأن placeholder
        // قد ينقسم عبر عدة runs داخل hyperlink/ins/sdt فلا يظهر كاملًا في run واحد.
        var nestedText = string.Concat(paragraph.Descendants(W + "r")
            .Where(run => run.Parent != paragraph && run.Ancestors(W + "p").FirstOrDefault() == paragraph)
            .SelectMany(run => run.Descendants(W + "t"))
            .Select(t => t.Value));
        foreach (var marker in StrayMarkers)
        {
            if (nestedText.Contains(marker, StringComparison.Ordinal))
                throw new TemplateSyntaxException(
                    $"صيغة قالب غير صالحة في {partName}: رمز قالب «{marker}» داخل بنية run غير مدعومة (hyperlink/ins/sdt).");
        }
    }

    private static void ReplaceTokensInDrawingParagraphRuns(
        List<XElement> runs,
        Dictionary<string, object> context,
        string partName)
    {
        foreach (var run in runs)
        {
            if (run.Descendants(W + "drawing").Any() || run.Descendants(W + "pict").Any())
                continue;

            var textNodes = run.Descendants(W + "t").ToList();
            if (textNodes.Count == 0)
                continue;

            var full = string.Concat(textNodes.Select(t => t.Value));
            if (!full.Contains('{') && !full.Contains('}'))
                continue;

            var matches = TokenRegex.Matches(full);
            EnsureNoStrayMarkers(full, partName);
            if (matches.Count == 0)
                continue;

            var newNodes = new List<XElement>();
            var position = 0;
            foreach (Match match in matches)
            {
                if (match.Index > position)
                    newNodes.Add(CreateTextNode(full.Substring(position, match.Index - position)));

                var key = match.Groups[2].Value;
                var rest = match.Groups[3].Value;
                var isRich = match.Groups[1].Success;
                var raw = ResolveValue(context, key, partName);

                // داخل الفقرات الحاملة للرسوم لا يُسمح بـ {{r key}} لأن إعادة بناء العناصر
                // قد تكسر مربع النص؛ الرفض صريح بدل فراغ صامت.
                if (isRich)
                    throw new TemplateSyntaxException(
                        $"صيغة قالب غير صالحة في {partName}: لا يُسمح بالمفتاح الغني «{key}» داخل فقرة رسوم.");

                newNodes.AddRange(CreateTextNodesForValue(raw + rest));
                position = match.Index + match.Length;
            }

            if (position < full.Length)
                newNodes.Add(CreateTextNode(full.Substring(position)));

            foreach (var t in textNodes)
                t.Remove();
            foreach (var node in newNodes)
                run.Add(node);
        }
    }

    private static string ResolveValue(
        Dictionary<string, object> context,
        string key,
        string partName)
    {
        if (!context.TryGetValue(key, out var value))
            throw new TemplateSyntaxException(
                $"المفتاح «{key}» غير معرّف في سياق القالب ({partName}).");
        return value?.ToString() ?? string.Empty;
    }

    /// <summary>
    /// يرفض أي رموز قالب متبقية بعد استبعاد نطاقات الـ tokens الصالحة. يُطبَّق على نص
    /// القالب الأصلي قبل الاستبدال، فلا يتأثر ببيانات المستخدم التي قد تحوي أقواسًا.
    /// </summary>
    private static void EnsureNoStrayMarkers(string text, string partName)
    {
        var stripped = TokenRegex.Replace(text, string.Empty);
        foreach (var marker in StrayMarkers)
        {
            if (stripped.Contains(marker, StringComparison.Ordinal))
                throw new TemplateSyntaxException(
                    $"صيغة قالب غير صالحة في {partName}: رموز قالب غير مكتملة أو تعليمات غير مُعالجة «{marker}».");
        }
    }

    private static XElement CreateTextNode(string text) =>
        new(W + "t", new XAttribute(XmlNs + "space", "preserve"), text);

    private static IEnumerable<XElement> CreateTextNodesForValue(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
                yield return new XElement(W + "br");
            yield return CreateTextNode(lines[i]);
        }
    }

    private static List<XElement>? BuildParagraphContent(
        List<XElement> runs,
        List<string> texts,
        string full,
        MatchCollection matches,
        Dictionary<string, object> context,
        string partName)
    {
        var runEnds = new int[texts.Count];
        var acc = 0;
        for (var i = 0; i < texts.Count; i++)
        {
            acc += texts[i].Length;
            runEnds[i] = acc;
        }

        int RunIndexAt(int offset)
        {
            for (var i = 0; i < runEnds.Length; i++)
                if (runEnds[i] > offset)
                    return i;
            return runEnds.Length - 1;
        }

        var content = new List<XElement>();

        void EmitPlain(int from, int to)
        {
            while (from < to)
            {
                var ri = RunIndexAt(from);
                var segEnd = Math.Min(to, runEnds[ri]);
                var segment = full.Substring(from, segEnd - from);
                if (segment.Length > 0)
                    content.Add(CloneRunWithText(runs[ri], segment));
                from = segEnd;
            }
        }

        void EmitReplacement(Match match)
        {
            var isRich = match.Groups[1].Success;
            var key = match.Groups[2].Value;
            var rest = match.Groups[3].Value;
            var raw = ResolveValue(context, key, partName);

            if (isRich && !AllowedRichTextKeys.Contains(key))
                throw new TemplateSyntaxException(
                    $"المفتاح «{key}» غير مسموح به للاستبدال الغني {{r}} ({partName}).");

            // الإدراج الخام محصور بالبادئة الصريحة {{r key}} وبمفاتيح خادمية من القائمة البيضاء،
            // ومع قيمة XML فعلية فقط؛ أي قيمة أخرى (مهما بدأت بـ <w:) تُهرب كنص حرفي فلا يمكن حقن عناصر OOXML.
            if (isRich && raw.StartsWith("<w:", StringComparison.Ordinal))
            {
                content.AddRange(ParseRawXml(raw, key, partName));
                if (rest.Length > 0)
                    content.Add(CloneRunWithText(runs[RunIndexAt(match.Index)], rest));
                return;
            }

            var text = raw + rest;
            content.Add(CreateValueRun(runs[RunIndexAt(match.Index)], text));
        }

        var position = 0;
        foreach (Match match in matches)
        {
            if (match.Index > position)
                EmitPlain(position, match.Index);
            EmitReplacement(match);
            position = match.Index + match.Length;
        }

        if (position < full.Length)
            EmitPlain(position, full.Length);

        return content;
    }

    private static XElement CreateValueRun(XElement run, string text)
    {
        var clone = new XElement(run);
        foreach (var t in clone.Descendants(W + "t").ToList())
            t.Remove();

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
                clone.Add(new XElement(W + "br"));
            clone.Add(new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), lines[i]));
        }

        return clone;
    }

    private static XElement CloneRunWithText(XElement run, string text)
    {
        var clone = new XElement(run);
        foreach (var t in clone.Descendants(W + "t").ToList())
            t.Remove();
        clone.Add(new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), text));
        return clone;
    }

    private static IEnumerable<XElement> ParseRawXml(string value, string key, string partName)
    {
        var wrapped = $"<root xmlns:w=\"{WordNs}\">{value}</root>";
        try
        {
            return XElement.Parse(wrapped).Elements().ToList();
        }
        catch (System.Xml.XmlException ex)
        {
            throw new TemplateSyntaxException(
                $"قيمة المفتاح الغني «{key}» ليست XML صالحًا ({partName}).", ex);
        }
    }
}
