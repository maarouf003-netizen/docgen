using System.Xml.Linq;

namespace DocGenerator.Application.Rendering;

/// <summary>
/// يبني مقاطع RichText صالحة لـ OOXML عبر <see cref="XElement"/> (تهريب تلقائي للمحارف)
/// بدل لصق نصوص XML يدويًا. الناتج سلسلة عناصر w: داخل الفقرة تُدرج عبر {{r key}}.
/// </summary>
public static class RichTextDocumentBuilder
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// يُسلسل سطور الأطراف: اسم عريض + بقية العبارة عادية، ويفصل بين السطور بـ w:br.
    /// يُتجاهل السطر الذي اسمه فارغ.
    /// </summary>
    public static string BuildLines(IEnumerable<PartyLine> lines)
    {
        var root = new XElement("root", new XAttribute(XNamespace.Xmlns + "w", W.NamespaceName));
        var first = true;
        foreach (var line in lines)
        {
            var name = (line.Name ?? string.Empty).Trim();
            if (name.Length == 0)
                continue;

            if (!first)
                root.Add(BreakRun());
            first = false;

            root.Add(TextRun(name, bold: true));
            var details = (line.Details ?? string.Empty).Trim();
            if (details.Length > 0)
                root.Add(TextRun($" {details}", bold: false));
        }

        // نُسلسل الشجرة كاملة (ليُثبَّت اختصار w في العناصر) ثم نُعيد أبناء root فقط.
        var xml = root.ToString(SaveOptions.DisableFormatting);
        var start = xml.IndexOf('>') + 1;
        var end = xml.LastIndexOf("</root>", StringComparison.Ordinal);
        return start > 0 && end >= start ? xml[start..end] : string.Empty;
    }

    private static XElement TextRun(string text, bool bold)
    {
        var rPr = new XElement(W + "rPr");
        if (bold)
            rPr.Add(new XElement(W + "b"));
        rPr.Add(new XElement(W + "rtl"));
        return new XElement(
            W + "r",
            rPr,
            new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text));
    }

    private static XElement BreakRun() =>
        new(W + "r", new XElement(W + "rPr", new XElement(W + "rtl")), new XElement(W + "br"));
}
