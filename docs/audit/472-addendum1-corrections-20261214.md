# ملحق 1 — تصحيحات ما بعد المراجعة المستقلة (BLOCK → إعادة مراجعة)

> **التاريخ:** 2026-12-14
> **الوثيقة المصحَّحة:** `docs/audit/472-statistics-phase1-independent-review-20261214.md`
> (لقطة الحكم `BLOCK` — لا تُحرَّر).
> **الحالة:** التصحيحات منفَّذة ومختبَرة محليًا؛ **بانتظار إعادة المراجعة المستقلة**.
> **لا أسرار** في هذه الوثيقة.

## 1) إغلاق الحواجز

### B1 — تاريخ العودة الجزئية (مُغلق)

- أُضيف `DocumentStatusEffectiveDates.ForReturnFromReferredToStart(...)`:
  - العودة الجزئية → **لحظة العودة** (`_clock.GetUtcNow()`) لا `ForcedExecutionDate` القديم.
  - غير الجزئية → `RenewalDate` ثم `StruckOffDate` ثم لحظة العودة.
- الاختبارات:
  - وحدة: `DocumentStatusEffectiveDatesTests` (3 حالات).
  - تكامل PostgreSQL: `ReturnFromReferred_Partial_UsesEventDate_NotOldForcedExecutionDate`
    (يُثبت أن الصف الوحيد بتاريخ 1/8 لا 1/6).
- طفرة: إرجاع القيمة لتُفضّل `RenewalDate` في الجزئي ⇒ `PartialReturn_UsesEventDate` **فشل**.

### B2 — الاختبارات المجوّفة (مُغلق)

| الطفرة | اختبار الحماية الجديد | النتيجة |
|---|---|---|
| احتساب المشطوب في `CountsInEndOfPeriod` | `CountsInEndOfPeriod_IsExactlyTheThreeTotalBuckets` (7 حالات) | **Fail** (قُتلت) |
| احتياطي التاريخ = UTC لا دمشق | `RecordTransition_WithoutDate_UsesDamascusLocalToday_Approximate` (ساعة 22:00 UTC) | **Fail** (قُتلت) |
| تجاهل تحويل UTC→محلي للتاريخ القانوني | `RecordTransition_UtcLegalTimestamp_ConvertsToDamascusLocalDate` | **Fail** (قُتلت) |
| صف المسودة بتاريخ القيد بدل `CreatedAt` | `InitialTimeline_DraftOnly_RecordsSingleDraftRowAtCreation` (قيد 15/7 والإنشاء 1/6) | **Fail** (قُتلت) |

### M1 — الحارس المعماري (مُغلق)

- أُعيد بناء `DocumentStatusWriteBoundaryTests`:
  - فحص **على مستوى الدالة** عبر شجرة **Roslyn** (من SDK نفسه بلا حزمة NuGet إضافية):
    يلتقط إسنادات `ExecStatus/ExecSubStatus/ExecutedStatus/IsDraft` في الدوال
    expression-bodied والأنواع المتداخلة وobject initializers لـ`Document` واللاندات.
    كل إسناد يجب أن يكون داخل دالة تستدعي
    `RecordTransitionAsync`/`RecordInitialTimelineAsync` في جسمها.
  - استثناءات موثّقة بالاسم الدقيق: `DocumentUpsertMapper.ApplyRequest`،
    `DocumentText.FillDerivedFields`، وثلاثة مساعدات في `DocumentStatusRules`.
  - اختبارات ضبط إيجابي: الأشكال الأربعة الملتبسة تُكتشف، ومخطّطات DTO لا تُبلَّغ زورًا،
    والاستثناء لا يسري بالاسم وحده في ملف آخر.
- طفرة: إضافة `MutationProbe` تُسند `ExecStatus` في `DocumentStatusCommands` (ملف فيه كاتب)
  ⇒ الاختبار **فشل** وحدد `[MutationProbe]`، ثم أُزيلت الطفرة. أُعيدت الطفرة بأشكال
  expression-bodied ونوع متداخل وعيّن object initializer ⇒ كلها **فشلت** أيضًا (الجولة 2).

### M2 — تسجيل ملف الإنابة (مُغلق)

- `RegisterDocumentDelegationCommandHandler` يحمل الآن `IDocumentStatusHistoryWriter`،
  ويسجّل صف الحدث عند تسجيل المناب بتاريخ قيد الإنابة داخل معاملة التسجيل.
- **تصحيح وصف:** المناب الجاري يُصنَّف `Circulating` حتى قبل التسجيل (خطة §1.3 بند 2)،
  فالصف `FromBucket = ToBucket = Circulating` مع تغيّر `IsDraft` فقط — لا «Draft → Circulating»
  كما ورد سابقًا. أُضيف اختبار وحدة يثبت شكل الصف (`DelegationTargetRegistration_RecordsRow…`).
- تحديث مصنع الاختبار `DelegationWriteHandlerFactory.Register`.

### M4 — تغطية PostgreSQL (موسَّعة، غير مثبتة محليًا)

أُضيفت اختبارات `PostgresFact`:
- `UpdateStatus_Revert_WritesDeferredThenCirculatingAtLegalDates`.
- `UpdateExecutedStatus_ToExecuted_WritesHistoryAtExecutionDate`.
- `ReturnFromReferred_Partial_UsesEventDate_NotOldForcedExecutionDate`.
- القائمة السابقة (إنشاء+تسوية، إنشاء منفذ، rollback).

**الوسم:** `غير مثبت محليًا` (Skipped لغياب `DOCGEN_TEST_POSTGRES`)؛ تُثبت في بوابة
`backend-postgres`.

## 2) البنود المؤجلة صراحةً (لا وعد شفهي)

### M3 — تصحيح التاريخ القانوني عبر `SupersedesId`

**المرحلة:** 2 (التعبئة والتحقق)، بند قبول صريح:
- عند تعديل تاريخ قانوني (تسوية/تنفيذ/شطب/إحالة) يُكتب **صف تصحيح** `SupersedesId` يشير
  للصف السابق، وتُعاد الحالة as-of، ويُثبت اختبار أن الحالة as-of «الآن» تطابق `Documents`.
- الحقل موجود في الكيان/المخطط والواجهة منذ المرحلة 1، لكن لا مسار كتابة يستخدمه بعد.
- لا يُغلق هذا البند قبل اختبار التصحيح في المرحلة 2.

### الملاحظات الصغرى

- أُضيف وسم `IsLegacySide` للصفة الفارغة (واختبار).
- المناب بحالة تسوية/جبري أصبح `IsAnomaly = true` (واختبار).
- `Details` لا تُبنى لمبالغ المناب (`SourceDelegationId != null`).
- سكربت المرحلة 0: الصفة `NULL` تُعدّ legacy لا `Unknown`، ومقارنات التواريخ تستخدم
  `AT TIME ZONE 'Asia/Damascus'` بدل `::date` المعتمد على جلسة القاعدة.
- توضيح وصف صف المناب في 471 (مسودة عند الإنشاء ثم مقيد عند التسجيل).
- `ToBucket = DelegationExecuted` في الملحق أ خطة: التنفيذ يستخدم `Executed` +
  `SourceDelegationId`؛ التمييز يُستهلك في المرحلة 3 بالحقل الخام/المصدر — بند موثّق.

## 3) البوابات بعد التصحيح (أُعيد تشغيلها)

| الأمر | النتيجة |
|---|---|
| `dotnet build DocGenerator.sln -nologo -v q` | 0 Warning / 0 Error |
| `dotnet test …Application.Tests --no-build` | Passed 1067 / Failed 0 / Skipped 1726 |
| `dotnet test …Architecture.Tests --no-build` | Passed 44 / Failed 0 |
| `dotnet test …Api.Tests --no-build` | Passed 956 / Failed 0 / Skipped 653 |
| حراس الهجرة الثلاثة | نظيفة (15 هجرة) |
| `has-pending-model-changes` | لا فرق |

## 4) الحكم المطلوب

هذه الوثيقة **لا تُغلق** المراجعة. المطلوب:
1. إعادة تشغيل المراجع المستقل على الالتزام/الشجرة الجديدة (نفس النطاق).
2. التحقق من الطفرات الخمس المصلَحة (B2، M1) ومن اختبار B1.
3. تأكيد أن `SupersedesId` منقول لمرحلة 2 ببند قبول.
4. حكم جديد: `APPROVE` / `APPROVE WITH FOLLOW-UP` / `BLOCK`.

> **تنبيه الهجرة:** `20261214092444_AddDocumentStatusHistory` ما تزال **غير مطبّقة**.
> قبل نشر نسخة المرحلة 1: نسخة احتياطية مُتحقَّقة ثم
> `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** ⇒ 15 صفًّا، 0 معلّقة.
