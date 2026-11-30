using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.DTOs;

/// <summary>
/// طرف ضمن استئناف (لقطة وقت الإنشاء): نوعه المرجعي ومعرّفه واسمه المعروض.
/// kind: "applicant-entity" / "execution-applicant" / "executed-public" /
/// "executed-natural" / "executed-heir" / "borrower" / "guarantor" / "heir" /
/// "intervention" / "intervention-heir".
/// </summary>
public record AppealPartyDto(string Kind, int PartyId, string Name);

/// <summary>اختيار المستأنف من الواجهة: يُعاد بناء الاسم من الملف الأساس على الخادم دائمًا.</summary>
public record AppealPartySelectionDto(string Kind, int PartyId);

/// <summary>
/// إنشاء/تعديل استئناف قبل الإسناد. التواريخ نصوص حرة تُفسَّر وتُخزَّن زمنيًا
/// («1/8/2026» = 1 آب 2026)؛ الفارغ يعني null وغير الصالح يُرفض برسالة اسم الحقل.
/// حقول مستأنِفين: القرار وملخصه وتاريخه وكتاب المطالعة وموجبات الاستئناف.
/// حقول مستأنف علينا: القرار وتاريخه وسند التبليغ والمحكمة ورقم الأساس والسنة
/// وكتاب الإيداع ورأي المحامي بأسباب الاستئناف.
/// </summary>
public record UpsertAppealRequest(
    string? Direction,
    List<AppealPartySelectionDto>? Appellants,
    string? AppealTypeLabel,
    string? AppealedDecisionText,
    string? AppealedDecisionSummary,
    string? AppealedDecisionDate,
    string? InspectionBookNumber,
    string? InspectionBookDate,
    string? GroundsSummary,
    string? NoticeNumber,
    string? NoticeDate,
    string? AppellateCourt,
    string? AppealBaseNumber,
    string? AppealYear,
    string? DepositBookNumber,
    string? DepositBookDate,
    string? DefenseOpinion,
    string? Notes);

/// <summary>تحديث حقول القيد للاستئناف من المحامي المتابع (رقم الأساس/المحكمة/النوع/تاريخ الإقرار).</summary>
public record UpdateAppealRegistrationRequest(
    string? AppealTypeLabel,
    string? AppellateCourt,
    string? AppealBaseNumber,
    string? AppealYear,
    string? RegistrationDate);

/// <summary>حسم الاستئناف: رقم قرار الحسم وتاريخه ومنطوقه ونتيجته (للصالح/للضد).</summary>
public record DecideAppealRequest(
    string? DecisionNumber,
    string? DecisionDate,
    string? DecisionRuling,
    string? Outcome);

/// <summary>شطب الاستئناف: تاريخ الشطب ورقم قرار الشطب.</summary>
public record StrikeAppealRequest(
    string? StruckOffDecisionNumber,
    string? StruckOffDate);

/// <summary>إسناد الاستئناف إلى محامٍ للمتابعة من رئيس القسم.</summary>
public record AssignAppealRequest(int AssignedLawyerId, long? Version = null);

/// <summary>نقل استئناف مفرد بين محامي الفرع (مستقل تمامًا عن نقل الملفات).</summary>
public record TransferAppealRequest(int TargetLawyerId, long? Version = null);

/// <summary>نقل كل استئنافات محامٍ إلى محامٍ آخر ضمن الفرع نفسه.</summary>
public record TransferAllAppealsRequest(int SourceLawyerId, int TargetLawyerId);

/// <summary>إحالة استئناف من رئيس الشعبة لرئيس القسم (اتجاه واحد) — السبب اختياري.</summary>
public record ForwardAppealRequest(string? Reason = null, long? Version = null);

/// <summary>إدخال رقم الأساس الاستئنافي لسنة التدوير الحالية (نمط تدوير أرقام الملفات).</summary>
public record AppealBaseNumberEntry(string? BaseNumber);

public record SaveAppealBaseNumbersRequest(List<AppealBaseNumberEntry> Entries);

/// <summary>
/// سجل رقم أساس استئنافي لسنة سابقة أو حالية. <c>IsCurrent</c> يوسم الهوية الحالية
/// (رقم السنة الحالية) لتمييزها في السجل عن الأرقام المؤرشفة.
/// </summary>
public record AppealBaseNumberHistoryDto(int Year, string BaseNumber, bool IsCurrent = false);

/// <summary>تصحيح رقم أساس استئنافي مسجّل مسبقًا لسنة محددة (تعديل في مكانه بلا إلحاق سجل).</summary>
public record CorrectAppealBaseNumberRequest(string? BaseNumber);

/// <summary>إجراء/ملاحظة على الاستئناف مع تذكيره الاختياري (مدة + لون).</summary>
public record AddAppealActionRequest(
    string? Type,
    string Text,
    string? ActionDate,
    string? ReminderDuration,
    string? ReminderColor);

public record UpdateAppealActionRequest(
    string? Type,
    string Text,
    string? ActionDate);
// لا حقول تذكير عمدًا: تعديل الإجراء لا يكتب حالة تذكير — تُدار من `SetAppealReminderRequest`.

/// <summary>
/// إنشاء/تعديل تذكير إجراء استئناف قائم (المدة/اللون فقط) — نظير `SetActionReminderRequest`
/// للملفات. الحقلان الفارغان يعنيان الإلغاء (كأثر `DELETE`).
/// </summary>
public record SetAppealReminderRequest(
    string? ReminderDuration,
    string? ReminderColor);

/// <summary>
/// نقل تذكير إجراء استئناف إلى يوم استحقاق جديد — نظير `RescheduleActionReminderRequest`
/// للملفات (عرف الفصل بين `DocumentDtos` و`AppealDtos`). المدخل يوم الاستحقاق نفسه،
/// وتُكتب `ReminderBaseDate` خلفيًا بلا أي مساس بـ`ActionDate`.
/// </summary>
public record RescheduleAppealReminderRequest(string? NewDueDate);

public record AppealActionDto(
    int Id,
    string Type,
    string Text,
    string? ActionDate,
    string? ReminderDuration,
    string? ReminderColor,
    string? CreatedByName,
    DateTime CreatedAt);

/// <summary>
/// تذكير إجراء على استئناف يتابعه المحامي، بأسلوب بطاقة التذكيرات في لوحة التحكم.
/// `DueDateSuspect` وسم جودة: تاريخ/مدة قديمة لا تُحلَّل فسقط الحساب إلى احتياط.
/// </summary>
public record AppealReminderDto(
    int ActionId,
    int AppealId,
    int DocumentId,
    string AppealTitle,
    string ActionText,
    string? ActionDate,
    string? ReminderDuration,
    string? ReminderColor,
    DateTime DueDate,
    bool DueDateSuspect,
    /// <summary>اسم عرض الملف المستأنف (مثل «شركة بركات التجارية») — لا يُحشر في `AppealTitle`.</summary>
    string? DocumentLabel = null);

/// <summary>
/// استئناف للعرض: كامل حقوله ولقطتا الأطراف وبيانات الملف الأساس اللازمة للأعمدة،
/// وحالة التدوير (رقم أساس السنة الحالية وهل يحتاج تدويرًا). التواريخ نصية yyyy-MM-dd.
/// </summary>
public record AppealDto(
    int Id,
    int DocumentId,
    string? DocumentLabel,
    string? FileNumber,
    string? FileType,
    string? FileYear,
    string? Court,
    string Direction,
    string DirectionLabel,
    string Status,
    string StatusLabel,
    string? AppealTypeLabel,
    List<AppealPartyDto> Appellants,
    List<AppealPartyDto> Appellees,
    string? AppealedDecisionText,
    string? AppealedDecisionSummary,
    string? AppealedDecisionDate,
    string? InspectionBookNumber,
    string? InspectionBookDate,
    string? GroundsSummary,
    string? NoticeNumber,
    string? NoticeDate,
    string? AppellateCourt,
    string? AppealBaseNumber,
    string? AppealYear,
    string? DepositBookNumber,
    string? DepositBookDate,
    string? DefenseOpinion,
    string? RegistrationDate,
    string? DecisionNumber,
    string? DecisionDate,
    string? DecisionRuling,
    string? Outcome,
    string? OutcomeLabel,
    string? StruckOffDate,
    string? StruckOffDecisionNumber,
    string? Notes,
    bool NeedsRotation,
    string? CurrentBaseNumber,
    int? AssignedLawyerId,
    string? AssignedLawyerName,
    DateTime CreatedAt,
    string? CreatedByName,
    int CreatedById,
    /// <summary>رقم الملف الفعّال — يُحسب مع DocumentEffectiveYear من السجل نفسه، فلا يُعرض أحدهما مع سنة/رقم الزوج الآخر.</summary>
    string? DocumentEffectiveNumber = null,
    /// <summary>سنة رقم الملف الفعّال المرافقة لـ DocumentEffectiveNumber.</summary>
    string? DocumentEffectiveYear = null,
    /// <summary>
    /// وسم جودة اللقطات: إحدى لقطتي الأطراف (`AppellantsJson`/`AppelleesJson`) تالفة فعُرضت
    /// فارغة — تُعرض موسومة «بيانات أطراف تالفة» لا استئنافًا بلا أطراف.
    /// </summary>
    bool PartiesDegraded = false,
    /// <summary>حالة الإحالة (`AppealForwardCatalog`): `Owned` أو `ForwardedToHead` — للبحث والعرض.</summary>
    string ForwardState = "Owned",
    /// <summary>شعبة دائرة الملف المالكة (`null` = ملك القسم) — للبحث والعرض.</summary>
    int? SectionId = null,
    /// <summary>دائرة الملف — للبحث والعرض.</summary>
    int? ExecutionCircuitId = null,
    /// <summary>
    /// رمز التزامن التفاؤلي للصف — يُعاد في القراءة ويُرسَل في طلبات الكتابة
    /// التي تدعمه (`إسناد/نقل/إحالة`) لكشف السباق مبكرًا برسالة ودية.
    /// </summary>
    long Version = 0,
    /// <summary>
    /// سنة الهوية الحالية لرقم الأساس الاستئنافي (سنة أحدث رقم فعّال ≤ السنة الحالية)،
    /// أو `null` إن لم يوجد رقم. تُستخدم لتهيئة نموذج «تعديل القيد» بالرقم الحالي لا الأصلي.
    /// </summary>
    string? CurrentBaseYear = null);
