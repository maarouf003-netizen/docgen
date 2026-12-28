namespace DocGenerator.Application.Rendering;

/// <summary>
/// مفاتيح السياق المشتركة بين باني السياق واختبارات عقد القوالب — مصدر واحد
/// يمنع تكرار النصوص الحرفية وأخطاء الإملاء الصامتة.
/// </summary>
public static class DocumentTemplateKeys
{
    public const string Court = "court";
    public const string Lawyer = "lawyer";
    public const string FileNumber = "file_number";
    public const string FileType = "file_type";
    public const string FileYear = "file_year";
    public const string CurrentYear = "current_year";
    public const string ApplicantParties = "applicant_parties";
    public const string ExecutionDebtorsRich = "execution_debtors_rich";
    public const string SanadStatement = "sanad_statement";
    public const string Contain = "contain";
    public const string IsPrecautionary = "is_precautionary";
    public const string SeizureDate = "seizure_date";
    public const string SeizureAmountWords = "seizure_amount_words";
    public const string ExecutionDebtorsNames = "execution_debtors_names";
}
