# ملحق 3 — إغلاق متابعات الجولة الثالثة (APPROVE WITH FOLLOW-UP)

> **التاريخ:** 2026-12-14
> **الوثيقة:** تكملة `docs/audit/472-addendum2-round2-corrections-20261214.md` بعد حكم
> الجولة الثالثة `APPROVE WITH FOLLOW-UP`.
> **الحالة:** المتابعات القابلة للإغلاق أُغلقت؛ **التحقق النهائي المطلوب** من المراجع
> المستقل (جولة رابعة) + بوابة `backend-postgres`.
> **لا أسرار** في هذه الوثيقة.

## 1) FU-1 — الدين الأمني (مُغلق بالترقية لا بالكبح)

- **الترقية:** `Microsoft.Bcl.Cryptography` → **10.0.16** (الإصدار المُصحَّح؛ النطاق المتأثر
  ≤ 10.0.15) عبر تثبيت صريح في `Directory.Packages.props` +
  `DocGenerator.Api` + `DocGenerator.Infrastructure`، وتحديث كل `packages.lock.json`.
- **إزالة الكبح:** حُذف `NuGetAuditSuppress` نهائيًا من `backend/Directory.Build.props`.
- **الدليل (مثبت):**
  - `dotnet restore DocGenerator.sln --force-evaluate` ⇒ نجاح.
  - `dotnet list DocGenerator.sln package --vulnerable --include-transitive` ⇒
    «no vulnerable packages» لكل المشاريع التسعة.
  - `dotnet build DocGenerator.sln` (بلا `--no-restore`) ⇒ 0 Warning / 0 Error.
- **ملاحظة runtime:** نصيحة `GHSA-jhxf-6qff-p2jg` تشمل `Microsoft.NETCore.App.Runtime.*`
  و`System.Text.Json` في runtime 10.0.x المتأثر. **بند إصدار صريح:** ترقية runtime المضيف
  إلى **10.0.16+** (أو 11.0.1+) قبل النشر — خارج المستودع. أُضيف تنبيه في `RUN_GUIDE.md §9`
  وفي `docs/REVIEW_DEBT.md`.

## 2) FU-2 — توسيع حارس المعمارية (مُغلق)

أُضيف إلى محلّل Roslyn:

| الشكل | قبل | الآن |
|---|---|---|
| `public void M() => d.ExecStatus = …` | غير مغطى سابقًا | **مكتشف** |
| نوع متداخل | غير مغطى سابقًا | **مكتشف** |
| `new Document { IsDraft = … }` | مكتشف | مكتشف |
| `Document d = new() { IsDraft = … }` (target-typed) | غير مغطى | **مكتشف** |
| target-typed في property initializer | غير مغطى | **مكتشف** (الدالة الحاوية غائبة ⇒ مخالفة صريحة) |
| `d with { IsDraft = … }` | كان يُبلَّغ لأي مستقبِل | **لا يُفحص**: `Document` صنف (لا `with`)، و`dto with` يجب ألا يُبلَّغ |
| `(doc.IsDraft, doc.ExecStatus) = …` (tuple) | غير مغطى | **مكتشف** |
| إسناد داخل lambda بلا كاتب في الـlambda (كاتب للأم فقط) | غير مغطى | **مكتشف** (الكاتب يجب أن يكون داخل نفس الـlambda) |
| مخطّطات DTO (`new DocumentResponse { IsDraft = … }`) | لا تُبلَّغ | لا تُبلَّغ |

- الضبط الإيجابي في `Analyzer_FlagsEveryShape_WithoutWriter_AndPassesMethodWithWriter`
  يثبت الأشكال الملتبسة، و`Analyzer_IgnoresDtoObjectInitializers…` يثبت عدم الإيجابية الكاذبة.
- استثناء `DocumentListRow.ToDocumentStub` موثّق: بناء كيان مؤقت للعرض لا كتابة.

**القيود المتبقية (معلنة):** alias نوع (`new Doc()`) وtarget-typed في collection initializer
أو كوسيط دالة لا يُعرف نحويًا بلا نموذج دلالي؛ property initializers مغطاة لـDocument؛
`with` غير منطبق على `Document` (صنف) ولا يُبلَّغ عن `dto with`. الإسناد غير المباشر عبر
دالة أخرى يعتمد على مراجعة بشرية + اختبارات. هذه قيود موثّقة لا تُخفى.

## 3) FU-3 — اختبار M2 على مستوى المعالج (مُغلق كاختبار، غير مثبت محليًا)

- أُضيف `PostgresFact`:
  `DocumentDelegationServiceTests.Register_WritesStatusHistoryRowAtRegistrationDate`.
- يستدعي `DelegateLifecycleCommands.Register` فعليًا عبر المصنع، ويتحقق:
  - صف التسجيل بتاريخ `5/8/2026`، ويُختار بـ**`Source = manual`** لا بترتيب `rows[^1]`
    (الصف الابتدائي للمناب يُسجَّل بـ`CreatedAt` وقد يكون بعد تاريخ القيد).
  - `FromBucket = ToBucket = Circulating` (المناب الجاري «متداول» وفق §1.3).
  - `Source = manual`.
- **الوسم:** الاختبار موجود ومكتشف؛ **`Skipped` محليًا** لغياب PostgreSQL — يُثبت في
  بوابة `backend-postgres`.

## 4) FU-4 — بوابة PostgreSQL (مفتوح، خارج البيئة الحالية)

- B1 + M2 + M4 + اختبار التسجيل كلها `PostgresFact`، السكيب المحلي 1727.
- **شرط دمج:** تشغيل `backend-postgres` (أو `DOCGEN_TEST_POSTGRES`) حتى تصبح خضراء.
- لا يُدّعى إثباتها محليًا.

## 5) FU-5 — تصحيح المراجع/الوصف (مُغلق)

- `Directory.Build.props` لم يعد يحوي إشارة إلى `§3.0` (الكبح محذوف).
- `docs/REVIEW_DEBT.md` صار قسم «دين أمني مُغلق» مع الإصدار الصحيح 10.0.16 والدليل.

## 6) البوابات بعد الإغلاق

| الأمر | النتيجة |
|---|---|
| `dotnet restore DocGenerator.sln --force-evaluate` | نجاح |
| `dotnet build DocGenerator.sln` | 0 Warning / 0 Error |
| `dotnet list … --vulnerable --include-transitive` | لا حزم متأثرة |
| `Application.Tests` | Passed 1068 / Failed 0 / Skipped **1727** |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Api.Tests` | Passed 956 / Failed 0 / Skipped 653 |
| حراس الهجرة الثلاثة | نظيفة (15 هجرة) |
| `has-pending-model-changes` | لا فرق |

## 7) الحكم المطلوب

إعادة مراجعة مستقلة رابعة للتحقق من:
1. إغلاق FU-1 بالترقية (لا كبح) وخلو تقرير الثغرات.
2. أشكال الحارس السبعة في الجدول أعلاه + عدم الإيجابية الكاذبة.
3. اختبار معالج التسجيل (وجود/شكل) — مع تسجيل أنه `PostgresFact`.
4. تطابق الأعداد والبصمة.
5. حكم: `APPROVE` / `APPROVE WITH FOLLOW-UP` (بأي بند متبقٍ) / `BLOCK`.

> **تنبيه الهجرة:** `20261214092444_AddDocumentStatusHistory` ما تزال غير مطبّقة.
> قبل النشر: نسخة احتياطية مُتحقَّقة ثم
> `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط ⇒ 15 صفًّا، 0 معلّقة.
