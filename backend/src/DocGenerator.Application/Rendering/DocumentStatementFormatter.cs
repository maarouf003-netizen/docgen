using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Rendering;

/// <summary>
/// صياغة العبارات القانونية المركّبة للسند التنفيذي (نصوص خالصة قابلة للاختبار بلا قاعدة بيانات).
/// </summary>
public static class DocumentStatementFormatter
{
    /// <summary>
    /// نص السند التنفيذي: مصرفي (نوع العقد/رقمه/تاريخه) أو عادي/احتياطي (قرار المحكمة/رقمه/تاريخه).
    /// تُحذف الأجزاء الفارغة بلا فراغات مزدوجة، ولا يُذكر رقم أساس الدعوى في الاستدعاء.
    /// </summary>
    public static string BuildSanadStatement(Document doc)
    {
        var selector = ContractTypeCatalog.Normalize(doc.ContractTypeSelector);
        var isOrdinaryLike = ContractTypeCatalog.IsOrdinaryLike(selector);

        var contractType = (doc.ContractType ?? string.Empty).Trim();
        if (isOrdinaryLike && contractType.Length > 0 && !contractType.StartsWith("قرار ", StringComparison.Ordinal))
            contractType = $"قرار {contractType}";

        var parts = new List<string>();
        if (contractType.Length > 0)
            parts.Add(contractType);

        var number = (doc.ContractNumber ?? string.Empty).Trim();
        if (number.Length > 0)
            parts.Add($"رقم {number}");

        var date = (doc.ContractDate ?? string.Empty).Trim();
        if (date.Length > 0)
            parts.Add($"تاريخ {date}");

        return string.Join(' ', parts);
    }
}
