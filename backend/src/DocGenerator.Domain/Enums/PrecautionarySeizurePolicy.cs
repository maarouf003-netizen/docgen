namespace DocGenerator.Domain.Enums;

/// <summary>
/// سياسة نوع السند «احتياطي» (قرار حجز احتياطي): يُنشأ احتياطيًا فقط، بلا تدخل ولا إنابة،
/// وحالاته المسموحة فقط: تحت رفع/متداول ← «منفذ» (حالة مخزَّنة بقيمة `منفذ`)، والخروج من
/// «منفذ» عبر التراجع فقط.
/// </summary>
public static class PrecautionarySeizurePolicy
{
    public static bool AllowsInterventions(string? contractTypeSelector) =>
        !ContractTypeCatalog.IsPrecautionary(contractTypeSelector);

    public static bool AllowsDelegation(string? contractTypeSelector) =>
        !ContractTypeCatalog.IsPrecautionary(contractTypeSelector);

    /// <summary>
    /// الانتقالات المسموحة عبر «تغيير الحالة» للملف الاحتياطي:
    /// تحت رفع → منفذ، متداول → منفذ، منفذ → لا انتقالات (الخروج عبر التراجع).
    /// </summary>
    public static IReadOnlySet<string> AllowedStatusChanges(string currentState) => currentState switch
    {
        ExecutionStatusCatalog.DraftFilter => new HashSet<string> { ExecutionStatusCatalog.PrecautionaryExecuted },
        ExecutionStatusCatalog.StateCirculating => new HashSet<string> { ExecutionStatusCatalog.PrecautionaryExecuted },
        _ => new HashSet<string>(),
    };

    public static bool IsAllowedStatusChange(string currentState, string target) =>
        AllowedStatusChanges(currentState).Contains(target);

    /// <summary>هل يجوز التراجع من الحالة الحالية للاحتياطي؟ من «منفذ» فقط (تصحيحًا إلى متداول).</summary>
    public static bool AllowsRevert(string currentState) =>
        currentState == ExecutionStatusCatalog.PrecautionaryExecuted;
}
