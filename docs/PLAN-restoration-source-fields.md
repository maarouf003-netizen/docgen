# PLAN — حقول «الملف المرمم» لصفة «الجهة العامة طالبة ترميم»

> **التاريخ:** 2026-12-07 · **الحالة:** **مُنفَّذة** على الفرع `feature/restoration-source-fields`
> (التنفيذ والتحقق في `docs/audit/466-restoration-source-fields-20261207.md` وملحقه 1).
> **السياق:** الصفة الخامسة `restoration` منشورة (PR #463). تضيف هذه الخطة 3 حقول مصدر للملف المُرمَّم،
> تُخزَّن الآن وتُستخدم لاحقًا عند توليد المستندات (إعادة هيكلة التوليد مؤجَّلة بقرار المالك).
> **المرجع:** `docs/PLAN-public-entity-restoration.md` و`docs/audit/465-*`.
> لا يحتوي هذا الملف أي أسرار.

---

## 0) القرارات المعتمدة من المالك (2026-12-07)

| # | البند | القرار |
|---|---|---|
| 1 | التسميات الظاهرة | «رقم الملف المرمم» · «نوع الملف المرمم» · «سنة الملف المرمم» — حرفيًا |
| 2 | الأسماء التخزينية | `RestoredFileNumber` · `RestoredFileType` · `RestoredFileYear` (نصوص حرة `string?`) |
| 3 | أنواع الإدخال | الرقم نص حر · السنة قائمة منسدلة حتى الحالية · النوع نص حر |
| 4 | الإلزامية | **رقم الملف المرمم وسنة الملف المرمم إلزاميان** لصفة الترميم · نوع الملف المرمم اختياري |
| 5 | السنة | منع السنة المستقبلية (كنمط `FileYear`) |
| 6 | النطاق | الإنشاء **والتعديل** معًا — تظهر للترميم فقط وتُصفَّر بغيرها |
| 7 | العرض | تُعرض في صفحة بيانات الملف (بطاقة «بيانات الملف») للترميم |
| 8 | التوليد | مؤجَّل — لا يُمس الآن |

---

## 1) النطاق

- 3 حقول جديدة على `Documents` + العقد (طلب/استجابة) + النموذج (للترميم فقط) + العرض (بطاقة بيانات
  الملف للترميم) + التحقق (إلزام الرقم/السنة + منع سنة مستقبلية).
- **لا** تغيير على `applicant`/`executed`/`deposit`/`intervener`، ولا على توليد Word، ولا على خطة
  توحيد نموذج الصفات (منفصلة ومعلّقة بموافقتها).

---

## 2) الخلفية

### 2.1 الكيان `Document.cs`

3 خصائص جديدة `string?` بجوار `FileNumber`/`FileType`/`FileYear`:

```csharp
/// <summary>رقم الملف المُرمَّم (مصدر الترميم) — صفة «الجهة العامة طالبة ترميم» فقط.</summary>
public string? RestoredFileNumber { get; set; }
public string? RestoredFileType { get; set; }
public string? RestoredFileYear { get; set; }
```

### 2.2 التكوين `DocumentConfiguration.cs`

بنفس أطوال نظائرها: `RestoredFileNumber` (100) · `RestoredFileType` (100) · `RestoredFileYear` (50) —
**بلا قيود ولا فهارس** (نصوص حرّة اختيارية؛ الرقم/السنة إلزاميان على مستوى التحقق لا القاعدة).

### 2.3 العقد (DTO)

- `DocumentUpsertRequest` (`DocumentRequests.cs`): 3 حقول `string?` بجوار `FileNumber`/`FileYear`.
- `DocumentResponse` (`DocumentDtos.cs`): 3 حقول + إسنادها في `FromEntity`.

### 2.4 المطبع `DocumentUpsertMapper.ApplyRequest`

فرع صريح للترميم (لا `IsApplicantLike`): إذا `side == Restoration` يُطبَّع:
`RestoredFileNumber`/`RestoredFileYear` عبر `DigitNormalizer.NormalizeDigitsOrNull` (كـ`FileNumber`/
`FileYear`)، و`RestoredFileType` نصًا مشذَّبًا؛ وإلا تُصفَّر الثلاثة.

### 2.5 التحقق `DocumentValidator`

دالة جديدة `ValidateRestorationSourceFields(request, currentYear)` تُستدعى في Create وUpdate بعد
`ValidateIntervenerRequest`:

- غير الترميم → `return` (بلا أثر).
- `RestoredFileNumber` فارغ → «رقم الملف المرمم مطلوب لملف «الجهة العامة طالبة ترميم»».
- `RestoredFileYear` فارغ → «سنة الملف المرمم مطلوبة لملف «الجهة العامة طالبة ترميم»».
- `RestoredFileYear` مستقبلية → تُرفض عبر `ValidateFileYearNotFuture` القائمة (نفس الرسالة).
- `RestoredFileType` اختياري (لا تحقق).

### 2.6 OpenAPI (إلزامي)

إضافة 3 حقول في `DocumentUpsertRequest` و`DocumentResponse` تغيّر اللقطة ⇒
`UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests` ثم `npm run generate:api`
(في CI — لا PostgreSQL محليًا)، وتُضاف الأنواع يدويًا في `types/document.ts` كما جرى مع `intervener`.

---

## 3) الهجرة

**هجرة واحدة جديدة** `AddRestorationSourceFields`:

- 3 أعمدة على `Documents`: `RestoredFileNumber` (varchar 100, nullable) · `RestoredFileType`
  (varchar 100, nullable) · `RestoredFileYear` (varchar 50, nullable).
- **بلا** قيد/فهرس/جدول، وبلا `ACCESS EXCLUSIVE` (إضافة أعمدة قابلة للفراغ).
- التسجيل في `RUN_GUIDE.md` §9 و`AGENTS.md` watchlist **في نفس التغيير**.
- تنبيه التقرير النهائي (إلزامي): اسم الهجرة وعددها (1) + أمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** قبل النشر
  (`Database:AutoMigrate=false`).

---

## 4) الواجهة

| # | الملف | التغيير |
|---|---|---|
| 1 | `types/document.ts` | 3 حقول اختيارية على `DocumentResponse` ونوع حالة النموذج/الحمولة |
| 2 | `pages/documentForm/DocumentBasicsSection.tsx` | سطر جديد **تحت** سطر دائرة التنفيذ/رقم الملف/سنة الملف/نوع الملف، يُعرض فقط عند `generalEntitySide === 'restoration'`: «رقم الملف المرمم» (نص) + «سنة الملف المرمم» (قائمة `fileYearsUpto(currentYear)`) + «نوع الملف المرمم» (نص) — مع وسم الإلزام على الرقم/السنة |
| 3 | `pages/documentForm/documentFormValidation.ts` | رسالتا إلزام الرقم/السنة للترميم + منع سنة مستقبلية (مرآة الخلفية) |
| 4 | `pages/documentForm/documentFormPayload.ts` | إدراج الحقول الثلاثة للترميم (فارغة بغيره) |
| 5 | `components/view/FileDataCard.tsx` | كتلة للترميم تعرض الحقول الثلاثة (`RestoredFileNumber/Type/Year`) — بجانب بيانات الملف الحالية |

- قواعد الجوال/الوصولية: نفس أنماط الحقول القائمة (`min-h-11`، `label`، `autocomplete`، `placeholder…`)،
  والمنسدلة كـ«سنة الملف».

---

## 5) الاختبارات والطفرات

### 5.1 خلفية
- **تحقق**: ترميم بلا رقم ⇒ رسالة «رقم الملف المرمم مطلوب»؛ بلا سنة ⇒ «سنة الملف المرمم مطلوبة»؛
  سنة مستقبلية ⇒ رفض؛ نوع اختياري؛ غير الترميم ⇒ لا أثر/تُصفَّر.
- **مطبع**: حفظ ترميم يُبقي الثلاثة (مطبَّعة الأرقام)؛ حفظ `applicant`/`executed`/`intervener` يُصفّرها.
- **تكامل (Postgres)**: إنشاء ترميم بالحقول الثلاثة يُحفظها؛ تعديل بلا رقم/سنة ⇒ 400؛ عقد
  `OpenApiContractTests` مطابق للقطة.

### 5.2 واجهة (`vitest`)
- النموذج: الحقول تظهر للترميم فقط (لا `applicant`)؛ رسالتا الإلزام عند الحفظ ناقصًا؛ الحمولة ترسل
  الحقول الثلاثة للترميم؛ عرض بطاقة «بيانات الملف» يعرضها للترميم.

### 5.3 طفرات
طفرة قاتلة لكل اختبار جديد/حاسم (worktree معزول + استرجاع + `SHA256` + `-t:Rebuild`): تعطيل شرط
إظهار الحقول، حذف الإلزام، قلب التصفير لغير الترميم، حذف حقل من الحمولة/العرض.

---

## 6) البوابات والمراجعة

1. `dotnet build -warnaserror` · `dotnet format --verify-no-changes` · `dotnet test` صنفًا صنفًا ·
   `npx oxlint src` · `npx tsc -b` · `npx vitest run` · `npm run build` · الحرّاس.
2. مراجعة ذاتية نقدية على `git diff` + **مراجعتان مستقلتان** (جلسة/وكيل منفصل، جدول ادعاء/وسم/دليل،
   حكم `BLOCK`/`APPROVE WITH FOLLOW-UP`/`APPROVE`) — الكاتب لا يكون المراجع، والتوابع تُغلق باختبارات.
3. `PR` + البوابات الست + `e2e` + `CodeQL` ثم الدمج (لا دمج مع `BLOCK`).
4. توثيق `docs/audit/466-restoration-source-fields-20261207.md` (+ ملاحق عند الحاجة).

---

## 7) خارج النطاق

توليد Word (مؤجَّل) · أي تغيير على الصفات الأخرى · خطة توحيد نموذج الصفات (منفصلة) · أي قيد/فهرس
على الحقول الجديدة (نصوص حرّة الآن) · بيانات حالية (الأعمدة فارغة للصفوف القائمة).

---

## 8) لا بنود مفتوحة

القرارات الثمانية محسومة (§0). بانتظار الموافقة الصريحة لبدء التنفيذ على فرع
`feature/restoration-source-fields` من `origin/master`.
