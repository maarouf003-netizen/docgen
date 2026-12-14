# المراجعة المستقلة — المرحلة 1 (لقطة الحكم: BLOCK)

> **التاريخ:** 2026-12-14
> **المراجع:** جلسة/وكيل منفصل (لم يكتب الكود) — وفق `AGENTS.md` ومهارة `independent-review`.
> **النطاق:** `refactor/statistics-end-of-period` — المرحلتان 0 و1 (شجرة عمل غير مُودَعة).
> **الحكم الأصلي:** **`BLOCK`**.
> **البصمة أثناء المراجعة:** هاش الفرق `531962489e9c3aabcc6f5d40bfced84379c2d2dc`،
> و22 ملفًا غير متتبع ببصمات SHA-256 مطابقة قبل/بعد، وبلا أي تعديل متروك.
> **لا أسرار** في هذه الوثيقة.

## 1) البوابات التي شغّلها المراجع

| الأمر | النتيجة |
|---|---|
| `dotnet build DocGenerator.sln -nologo -v q` | 0 Warning / 0 Error |
| `dotnet test …Application.Tests --no-build` | Passed 1054 / Failed 0 / Skipped 1723 |
| `dotnet test …Architecture.Tests --no-build` | Passed 43 / Failed 0 |
| `dotnet test …Api.Tests --no-build` | Passed 956 / Failed 0 / Skipped 653 |
| `node scripts/migration-watchlist-guard.mjs` | نظيف — 15 هجرة مسجّلة |
| `node scripts/migration-safety-guard.mjs` | نظيف — لا عمليات هدم |
| `node scripts/migration-concurrency-guard.mjs` | نظيف |
| `dotnet ef migrations has-pending-model-changes …` | لا فرق بين النموذج واللقطة |
| `dotnet ef migrations list … --no-connect` | 15 هجرة، آخرها `AddDocumentStatusHistory` |

**غير مثبت محليًا:** كل اختبارات `PostgresFact` (ومنها `DocumentStatusHistoryPersistenceTests`)
ظهرت `Skipped` لغياب `DOCGEN_TEST_POSTGRES`؛ لا يُدّعى إثبات كتابة الصفوف على PostgreSQL محليًا.

## 2) ادعاءات النطاق

| الادعاء | الوسم | الدليل |
|---|---|---|
| التغييرات = المرحلة 0/1 فقط، بلا ملفات مخفية | **مثبت** | 39 مدخلًا (17 `M` + 22 `??`) لا `frontend/` |
| لا تعديل على لقطات `docs/audit/` المجمّدة | **مثبت** | لا `M` تحت `docs/audit/`؛ 470/471 جديدتان |
| لا أسرار في السكربت/التقارير | **مثبت** | `rg` على أنماط الاتصال/كلمات المرور ⇒ لا نتائج |
| الهجرة جدول جديد فقط | **مثبت** | `CreateTable` + 3 فهارس + `date`، `Down` حذف الجدول |
| أعداد الاختبارات/الهجرات في التقارير | **مثبت** | نتائج التشغيل أعلاه |

## 3) الطفرات (كما نفّذها المراجع)

| # | الطفرة | الاختبار | قبل | بعد |
|---|---|---|---|---|
| a | تجاهل تاريخ التسوية في الخط الابتدائي | `InitialTimeline_RegisteredInJuneExecutedInAugust…` | Pass | **Fail** |
| b | استخدام `CreatedAt` بدل تاريخ الدخول | `DocumentStatsEntryDateTests` | Pass | **3/4 Fail** |
| c | حالة غير معروفة → `Circulating` | `Applicant_UnknownStatus…` | Pass | **Fail** |
| d | إدخال «منفذ إنابة» في الإحصاء الرئيسي | `Delegation_TerminalOrInheritedStates…` | Pass | **Fail** |
| e1 | احتساب المشطوب (علم المصنّف) | `StruckOff_WinsOverEveryOtherField` | Pass | **Fail** |
| e2 | احتساب «محال» عبر `CountsInEndOfPeriod` | `ApplicantFamily_FollowsTheMatrix` | Pass | **Fail** |
| e3 | احتساب المشطوب عبر `CountsInEndOfPeriod` | `ClassifierTests` + `WriterTests` (28) | Pass | **Pass (مجوّف)** |
| e4 | استبعاد المناب الجاري من «متداول» | `Delegation_Active…` | Pass | **Fail** |
| f | إغفال `ReturnDate` عند إتمام الإنابة | `InitialTimeline_DelegationTargetExecuted…` | Pass | **Fail** |
| g | حذف صفوف الخط الابتدائي | `InitialTimeline_DraftOnly…` | Pass | **Fail** |
| h | احتياطي التاريخ = تاريخ UTC لا دمشق | `WriterTests` + `EntryDateTests` (10) | Pass | **Pass (مجوّف)** |
| i | تجاهل تحويل UTC→محلي للتاريخ القانوني | `WriterTests` + `EntryDateTests` (10) | Pass | **Pass (مجوّف)** |
| j | صف المسودة بتاريخ القيد بدل `CreatedAt` | `InitialTimeline_DraftOnly…` | Pass | **Pass (مجوّف)** |
| k | إسناد حالة في دالة بلا كاتب داخل ملف فيه كاتب آخر | `DocumentStatusWriteBoundaryTests` | Pass | **Pass (تجاوز ناجح)** |

## 4) النتائج

### BLOCKER

- **B1 — تاريخ فعّال خاطئ في «العودة من محال — منفذ جزئيًا».**
  `DocumentStatusCommands.cs` كان يسجّل صف العودة بتاريخ `ForcedExecutionDate` **القديم**
  (قبل الإحالة) بوسم `exact`، فيسبق صف «محال» ويبقى «محال» آخر صف في as-of بدل
  `Circulating`. يخالف §3.4/§3.5 (as-of الآن = الحالة الحالية).
- **B2 — اختبارات مجوّفة في نقاط حاكمة:**
  - `CountsInEndOfPeriod` مع المشطوب (المعادلة) بلا اختبار.
  - احتياطي التاريخ/تحويل UTC→دمشق لا يكشفه أي اختبار (الساعة الثابتة 09:00).
  - صف المسودة لا يميّز `CreatedAt` عن تاريخ القيد (تاريخان متساويان في العيّنة).

### MAJOR

- **M1 — الحارس المعماري per-file لا per-assignment:** وجود الكاتب في أي مكان بالملف
  يُمرّر إسنادًا جديدًا في دالة أخرى؛ `IsDraft` غير مشمول بالـ regex.
- **M2 — تسجيل ملف الإنابة يغيّر `IsDraft` بلا سجل** (`DelegationLifecycleCommands.cs`).
- **M3 — `SupersedesId` غير منفّذ:** لا مستدعي يضبطه، وتعديل تاريخ قانوني لا ينتج صف تصحيح.
- **M4 — تغطية PostgreSQL ضعيفة:** مسارات الإنابة/التراجع/العودة/حالة المنفذ عليها غير مغطاة.

### MINOR

- لا وسم `legacy` للصفة الفارغة في نتيجة المصنّف.
- المناب بحالة تسوية `IsAnomaly=false` مع أنه شاذ.
- خطة الملحق أ تذكر `ToBucket = DelegationExecuted` غير الموجود في enum السلّات.
- وصف صف المناب الابتدائي في 471 غير دقيق.
- سكربت المرحلة 0: `NULL` صفة تُعدّ `Unknown` (يجب legacy)، و`::date` يعتمد منطقة الجلسة.
- `Details` للمناب المنفذ تحفظ مبالغ مستبعدة أصلًا.
- مسودة المناب: تعليق الوثيقة يخالف السلوك المقصود.

## 5) ما طلبه المراجع للإغلاق

1. إصلاح B1 + اختبار يثبت as-of بعد العودة.
2. اختبارات للطفرات المجوّفة (المعادلة، UTC→دمشق، المسودة).
3. تقوية الحارس ليشمل `IsDraft` وعلى مستوى الدالة.
4. تسجيل `IsDraft` عند تسجيل الإنابة أو توثيق استثنائه.
5. إغلاق `SupersedesId` أو نقله صراحةً لمرحلة محددة.
6. توسيع اختبارات PostgreSQL للمسارات المذكورة.
