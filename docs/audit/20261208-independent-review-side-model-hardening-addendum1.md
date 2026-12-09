# ملحق 1 — مراجعة مستقلة (جولة تحقق ثانية) — `refactor/side-model-hardening`

> **التاريخ:** 2026-12-08 · **المراجع:** جلسة المراجعة المستقلة نفسها (ليست جلسة الكاتب).
> **النطاق:** `git show 5ecd0696` فوق `f09053c3` (الالتزام الثاني على الفرع `refactor/side-model-hardening`،
> القاعدة `master` = `51b6387a`).
> **ملف الجولة الأولى (لا يُحرَّر):** `docs/audit/20261208-independent-review-side-model-hardening.md`.
> **لا أسرار** في هذا الملحق.

**الحكم النهائي: `BLOCK`** — بسبب واحد جديد وقابل للإصلاح بسطور قليلة: **اختبارا الواجهة الجديدان
(F1) داخل كتلة معطّلة `if (generationEnabled)` فلا يُنفَّذان إطلاقًا** (البند B2 أدناه).
البند B1 (اختبار حارس التوليد) سليم بالتحليل ويُغلق تنفيذيًا في بوابة `backend-postgres` فقط، وF2 مثبت
بطفرته.

---

## 1) الفرق — `git show 5ecd0696`

| الملف | التغيير |
|---|---|
| `backend/tests/DocGenerator.Api.Tests/WordGenerationIntegrationTests.cs` | +80 سطرًا: اختباران `[PostgresFact]` + `SeedSideDocumentAsync` |
| `backend/tests/DocGenerator.Application.Tests/GeneralEntitySideProfileTests.cs` | +11: حارس `Golden_Table_Covers_Every_Side_In_OrderedSides` (سطر 22) |
| `frontend/src/utils/sideConfig.ts` | `canGenerate` (سطر 19) + قيم الصفات الخمس + تفسير الفارغ كـ`applicant` |
| `frontend/src/pages/documentView/DocumentViewHeader.tsx` | `canGenerate` بدل `!isExecuted` في 3 مواضع (87، 124، 208، 369) |
| `frontend/src/pages/DocumentView.test.tsx` | +20: اختبارا «متدخلة» و«طالبة ترميم» لا يعرضان زر التوليد |
| `docs/audit/20261208-…-side-model-hardening.md` | تقرير الجولة الأولى (مُضمَّن في نفس الالتزام — مقبول) |

ستة ملفات، **صفر هجرات** (`git diff --name-status f09053c3..5ecd0696` لا يمسّ `MigrationsPostgres`)، ولا
ملفات خارج نطاق B1/F1/F2.

---

## 2) جدول ادعاءات الجولة الثانية (موسومة)

| # | الادعاء | الوسم | الدليل |
|---|---|---|---|
| 1 | أُضيف `Generate_IntervenerSide_ReturnsGenerationNotAllowed` (`[PostgresFact]`) يبذر ملف `intervener` ويؤكد 400 + `generation_not_allowed` + «متدخلة» | **مثبت (اكتشاف + بناء)** · **تحليل ثابت (منطق)** · **غير مثبت تنفيذيًا محليًا** | `WordGenerationIntegrationTests.cs:397–416`؛ `dotnet test` أظهر `Skipped` 653 بعد أن كان 651 ⇒ الاختباران مكتشفان ومتخطّيان لغياب `DOCGEN_TEST_POSTGRES` |
| 2 | صفّا الانحدار يحفظان رسائل `executed/deposit` و`restoration` حرفيًا | **تحليل ثابت** + **مثبت** (تطابق الرسائل مع `master` من الجولة الأولى) | `…:418–447`؛ الرسائل تحتوي «منفذ عليها»+«عرض وايداع» و«طالبة ترميم»+«قيد الإعداد» |
| 3 | الاختباران **يمسكان الطفرة** (إعادة الحارس القديم تُبقي `intervener` بلا منع) | **تحليل ثابت** | ترتيب `Generate`: تعطيل الميزة → فراغ قالب → `GetDocument` → `RequireDocumentAccess` → **حارس الصفة** → `_generator`. لو أُعيد `IsExecutedLike\|\|IsRestoration` لذهب ملف `intervener` إلى `_generator.GenerateAsync` ⇒ استجابة ≠ 400/`generation_not_allowed` ⇒ يفشل `Assert.Equal(BadRequest)` أو `Assert.Equal("generation_not_allowed", code)` |
| 4 | بذر الملف لا يفشل فحص الوصول (`lawyer1` مالك الملف) | **تحليل ثابت** | `DocumentAccessHandler.cs:88–91`: لدور `Lawyer` الوصول = `document.CreatedById == user.GetUserId()`، والبذر يضبط `CreatedById = lawyer.Id`؛ `Lawyer` نفسه من `Username == "lawyer1"` وهو حساب `LoginLawyerAsync` (`…:23–24`) |
| 5 | البذر مباشر في القاعدة ولا يصطدم بقيود | **تحليل ثابت** | القيود المتعلقة: `CK_Documents_GeneralEntitySide` تقبل الخمس، `Version >= 0` (افتراضي 0)، فهرس `(ExecutionCircuitId, FileNumber, …)` مفلتر بـ`FileNumber IS NOT NULL` والبذر بلا رقم ⇒ صفوف متعددة آمنة؛ `ExecutionCircuitId` عمود اختياري (`int?`) |
| 6 | `canGenerate` في `sideConfig` = `applicant` فقط، ومربوط في الترويسة | **مثبت** | `sideConfig.ts:28,35,42,49,56` (true لـapplicant فقط)؛ `DocumentViewHeader.tsx:87,124,208,369` |
| 7 | اختبارا الواجهة الجديدان يحرسان `intervener`/`restoration` من ظهور الزر | **غير مثبت — أجوف** | **طفرة #2**: `intervener.canGenerate=true` ⇒ المجموعة كاملة تمرّ (82/82). السبب: الاختباران داخل `if (generationEnabled) {` (`DocumentView.test.tsx:893`) و`const generationEnabled = false` (سطر 892؛ الكتلة تُغلق عند 1544) ⇒ لا يُسجَّلان. الدليل القاطع: `npx vitest run src/pages/DocumentView.test.tsx` = **82 اختبارًا** بينما الملف يحوي **115 `it(`**، ومجموع الحزمة الكامل بقي **2294** قبل الإضافة وبعدها |
| 8 | `Golden_Table_Covers_Every_Side_In_OrderedSides` يربط الجدول الذهبي بـ`OrderedSides` | **مثبت** | `GeneralEntitySideProfileTests.cs:21–30`؛ **طفرة #1** تُفشله |
| 9 | `sideConfig('')` = `applicant` لا يكسر مستهلكًا | **مثبت** | المستهلكون 4 (`AssetsSection:19`، `DocumentForm:103,105`، `DocumentBasicsSection:77`، `DocumentViewHeader:87`)؛ السلوك لم يتغيّر إلا في `AssetsSection` لحالة صفة `null` (كان `false` ⇒ صار `true`) وهي حالة غير ممكنة من الخادم (عمود NOT NULL + `CHECK` + `ValidateSide`)؛ الحزمة كاملة 2294/2294 خضراء |

---

## 3) الطفرات (عطّل → شغّل → أرجِع فورًا)

| # | الطفرة | الاختبار | قبل | بعد | النتيجة |
|---|---|---|---|---|---|
| 1 | حذف صف `restoration` من `GoldenRows()` | `GeneralEntitySideProfileTests` | 23 Passed | **1 Failed** (`Golden_Table_Covers_Every_Side_In_OrderedSides`) | ✅ أُمسكت |
| 2 | `intervener.canGenerate = true` | `src/pages/DocumentView.test.tsx` | 82 Passed | **82 Passed** | ❌ **لم تُمسك** — الاختباران غير مُسجَّلين أصلًا |
| 3 | نفس طفرة #2 + إعادة **نفس تأكيد الغياب** في اختبار مؤقت **خارج** الكتلة المعطّلة (أعلى الملف) | `DocumentView.test.tsx` (الاختبار المؤقت) | Passed (بالقيم المشحونة) | **Failed** (`متوقع غياب زر «توليد مستندات»`) | ✅ يثبت أن مسار الكود قابل للاختبار وأن العيب هو **موضع** الاختبار لا الكود |
| 4 | إرجاع كل الطفرات | كل البوابات | — | خضراء | ✅ |

كل الطفرات أُرجعت: `git checkout --` على `sideConfig.ts` و`DocumentView.test.tsx`، وحُذف الاختبار
المؤقت وملفا التحقق المؤقتان؛ `git status --short` بعد ذلك **فارغ**.

---

## 4) البوابات (أُعيد تشغيلها على الشجرة النهائية بعد إرجاع الطفرات)

| البوابة | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | **نجاح** — 0 Warning / 0 Error |
| `dotnet format --verify-no-changes --no-restore` | **نجاح** — `EXIT=0` |
| Application tests | **1020 Passed / 0 Failed** (2738 إجمالًا، 1718 Skipped-Postgres) |
| Api tests | **957 Passed / 0 Failed** (1610 إجمالًا، **653 Skipped** = +2 جديدان) |
| Architecture tests | **41 Passed / 0 Failed** |
| `npx oxlint src scripts` | **`EXIT=0`** |
| `npx tsc -b` | **`EXIT=0`** |
| `npx vitest run` | **210 ملفًا / 2294 اختبارًا — كلها ناجحة** (نفس رقم الجولة الأولى ⇒ تأكيد أن اختبارَي F1 لا يُنفَّذان) |
| `npm run build` | **نجاح** |
| `backend-postgres` | **لم تُشغَّل** (`DOCGEN_TEST_POSTGRES` غير مضبوط) — إثبات B1 التنفيذي عليها وحدها |

---

## 5) الحكم والبنود

### B2 — **مانع (BLOCK): اختبارا الواجهة الجديدان أجوفان**

- `frontend/src/pages/DocumentView.test.tsx`: `const generationEnabled: boolean = false;` (سطر 892)
  ثم `if (generationEnabled) {` (893) وتُغلق عند 1544. الاختباران المُضافان (949–967) **داخلها**،
  وكذلك اختبار `executed` القائم (939) — أي أن الحارس الثلاثي للغياب لم يُنفَّذ يومًا.
- الأدلة المقاسة: (أ) الطفرة #2 تمرّ خضراء؛ (ب) عدد اختبارات الملف في التشغيل الفعلي 82 من 115 `it(`؛
  (ج) مجموع الحزمة بقي 2294 قبل وبعد إضافة الاختبارين.
- **المطلوب للإغلاق:** نقل الاختبارات الثلاثة (غياب الزر لـ`executed`/`intervener`/`restoration`) إلى
  **خارج** كتلة `if (generationEnabled)` (هي لا تحتاج تفعيل ميزة التوليد؛ تأكيد الغياب صالح دائمًا)، ثم
  إثبات: `intervener.canGenerate=true` ⇒ يفشل اختبار «متدخلة»، وبالقيم المشحونة ⇒ يمرّ. (أو اختبار
  `sideConfig` وحدةً لـ`canGenerate` — لكن يبقى ربط الترويسة بلا حارس.)

### B1 — مقبول، يُغلق في `backend-postgres`
- الاختباران سليمان بنيويًا (بذر صحيح، وصول `lawyer1` صحيح، رسائل ورمز الخطأ مطابقان، والطفرة
  المنطقية تُفشلهما). **غير مثبت تنفيذيًا هنا** لغياب Postgres؛ يُغلق باخضرار بوابة `backend-postgres`
  (الاختباران `[PostgresFact]` ومكتشفان: Skipped ارتفع 651 → 653).
- **تحفّظ واحد مطلوب مراقبته في البوابة:** بذر ملفات بلا `FileNumber`/`ExecutionCircuitId`؛ إن فشل
  `DocumentResponse.FromEntity` أو `GetByIdAsync` لملف ناقص الحقول فسيظهر كـ500 لا 400 — لكن ذلك
  سيُكشف في البوابة، لا يُخفى.

### F2 — **مغلق** ✅ (طفرة #1)
### F3 — **مقبول كـFOLLOW-UP** (لا يمنع الموافقة لاحقًا)
- مصفوفة Postgres تغطي «محال/تذكيرات» فقط؛ الأرشيف/البحث/مرساة الإحصاء لـ`intervener` بلا تغطية.
  يُسجَّل في `docs/REVIEW_DEBT.md` ببند صريح (نطاق + اختبار مطلوب + بوابة `backend-postgres`).
### F4 — ما زال متابعة (من الجولة الأولى): `DocumentBasicsSection.tsx:201` تحمل `=== 'restoration'` صريحة.

---

## 6) حالة الشجرة

- لا دفع، لا commits، لم تُلمس `master`.
- الطفرات كلها أُرجعت، والملفات المؤقتة حُذفت: `git status --short` **فارغ** عدا هذا الملحق.
- الرأس ما زال `5ecd0696`؛ فرق الفرع عن `master` لم يتغيّر بسبب هذه المراجعة.
