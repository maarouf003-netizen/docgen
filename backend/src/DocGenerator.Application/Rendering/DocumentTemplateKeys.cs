namespace DocGenerator.Application.Rendering;

/// <summary>
/// مفاتيح السياق المشتركة بين باني السياق واختبارات عقد القوالب — مصدر واحد
/// يمنع تكرار النصوص الحرفية وأخطاء الإملاء الصامتة.
/// </summary>
public static class DocumentTemplateKeys
{
    public const string Court = "court";
    public const string Lawyer = "lawyer";
    public const string ApplicantParties = "applicant_parties";
    public const string ExecutionDebtorsRich = "execution_debtors_rich";
    public const string SanadStatement = "sanad_statement";
    public const string Contain = "contain";
    public const string IsPrecautionary = "is_precautionary";
}
