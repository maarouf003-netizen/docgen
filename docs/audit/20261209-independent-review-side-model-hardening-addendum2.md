# ملحق 2 — مراجعة مستقلة (جولة التحقق الثالثة والنهائية) — `refactor/side-model-hardening`

> **التاريخ:** 2026-12-09 · **المراجع:** جلسة المراجعة المستقلة نفسها (ليست جلسة الكاتب).
> **النطاق:** `git show 486f3fa1` فوق `5ecd0696` (الالتزام الثالث على الفرع، القاعدة `master` = `51b6387a`).
> **الوثائق المجمّدة (لا تُحرَّر):** التقرير الأصلي و`addendum1`.
> **لا أسرار** في هذا الملحق.

**الحكم النهائي: `APPROVE WITH FOLLOW-UP`** — الحاجز B2 أُغلق وأُثبت بالطفرة، وF4 أُغلق، ولم يتبقَّ
إلا **F3** (متابعة موثّقة قبل الإنتاج) + ملاحظتان توثيقيتان صغيرتان.

---

## 1) الفرق — `git show 486f3fa1`

| الملف | التغيير |
|---|---|
| `frontend/src/pages/DocumentView.test.tsx` | نقل حارس غياب زر التوليد الثلاثي (`executed`/`intervener`/`restoration`) إلى **قبل** كتلة `if (generationEnabled)` + تعليق موجز مكانه |
| `frontend/src/pages/documentForm/DocumentBasicsSection.tsx` | سطر واحد: `form.generalEntitySide === 'restoration'` → `isRestorationSide` (المشتق من `sideConfig`) |
| `docs/REVIEW_DEBT.md` | سطر واحد (326) لتوثيق المراجعتين وF3 |
| `docs/audit/…-addendum1.md` | ملحق الجولة الثانية (مُضمَّن — مقبول) |

**صفر تغييرات إنتاجية** في هذه الجولة (اختبارات + توثيق + توحيد تعبير واجهة واحد)، وصفر هجرات.

---

## 2) جدول ادعاءات الجولة الثالثة (موسومة)

| # | الادعاء | الوسم | الدليل |
|---|---|---|---|
| 1 | نُقل اختبارا/اختبارات الغياب الثلاثة **خارج** كتلة `if (generationEnabled) {` | **مثبت** | المواضع الآن: 891 / 901 / 911، وسطر `const generationEnabled = false` = 922 (أي قبلها)؛ الكتلة تُغلق عند 1547 |
| 2 | عدد اختبارات `DocumentView.test.tsx` ارتفع فوق 82 | **مثبت (قياس)** | **84 Passed** (وأصل الفرع عند `5ecd0696` كان **81** مُسجَّلًا) |
| 3 | الحزمة الكاملة ارتفعت 2294 → 2297 | **مثبت (قياس)** | `npx vitest run` = **2297 Passed / 210 ملفًا** |
| 4 | **طفرة `intervener.canGenerate=true` تُفشل** اختبار «الجهة العامة متدخلة» | **مثبت (تشغيل)** | `1 failed | 83 passed (84)` والاختبار الفاشل هو «لا يعرض زر … متدخلة»؛ وبعد الإرجاع: `84 passed` |
| 5 | اختبارا `executed` و`restoration` ليسا أجوفين كذلك | **مثبت (تشغيل)** | طفرة `restoration.canGenerate=true` (مع `intervener`) ⇒ **2 failed**؛ وطفرة `executed.canGenerate=true` ⇒ **1 failed** (اختبار «منفذ عليه») |
| 6 | F4: لا يبقى `=== 'restoration'` صريح في `DocumentBasicsSection` والسلوك مطابق | **مثبت** | `rg "=== 'restoration'"` داخل الملف = **لا نتائج**؛ السطر 201 يستخدم `isRestorationSide`؛ و`hasRestoredFile` صحيح لـ`restoration` وحدها (`sideConfig.ts:47`) ⇒ التكافؤ المنطقي تام؛ `npx tsc -b` و`vitest` أخضران |
| 7 | `docs/REVIEW_DEBT.md` يوثّق F3 صريحًا (نطاق + بوابة + قبل الإنتاج) | **مثبت** | السطر 326: «تغطية `intervener` في الأرشيف/البحث/مرساة الإحصاء على `backend-postgres` (مصفوفة `SideMatrixPostgresTests` تغطي «محال/تذكيرات» فقط)» + «F3 متابعة مطلوبة قبل الإنتاج» |
| 8 | B1 ما زال **غير مغلق تنفيذيًا محليًا** (Postgres-gated) | **مثبت** | `DOCGEN_TEST_POSTGRES` غير مضبوط؛ Api tests = **653 Skipped** (منها الاختباران الجديدان)؛ لا إثبات تنفيذي إلا في بوابة `backend-postgres` |

---

## 3) الطفرات (عطّل → شغّل → أرجِع فورًا)

| # | الطفرة | الاختبار | قبل | بعد | أُرجعت؟ |
|---|---|---|---|---|---|
| 1 | `intervener.canGenerate = true` | `src/pages/DocumentView.test.tsx` | 84 Passed | **1 Failed** («… متدخلة») / 83 Passed | ✅ |
| 2 | + `restoration.canGenerate = true` | نفسه | 84 Passed | **2 Failed** («… متدخلة» + «… طالبة ترميم») / 82 Passed | ✅ |
| 3 | `executed.canGenerate = true` (بعد إرجاع 1 و2) | نفسه | 84 Passed | **1 Failed** («… منفذ عليه») / 83 Passed | ✅ |
| 4 | إرجاع الكل | البوابات | — | **84 Passed** + الحزمة 2297 + كل البوابات خضراء | ✅ |

كل الطفرات أُرجعت بـ`git checkout -- frontend/src/utils/sideConfig.ts`، وحُذف ملف التحقق المؤقت
(`DocumentViewOldProbe.test.tsx`) الذي استُخدم لقياس عدد اختبارات نسخة `5ecd0696` (81).

---

## 4) البوابات (على الشجرة النهائية بعد إرجاع الطفرات)

| البوابة | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | **نجاح** — 0 Warning / 0 Error |
| `dotnet format --verify-no-changes --no-restore` | **نجاح** — `EXIT=0` |
| Application tests | **1020 Passed / 0 Failed** (2738 إجمالًا، 1718 Postgres-skipped) |
| Api tests | **957 Passed / 0 Failed** (1610 إجمالًا، **653 Skipped**) |
| Architecture tests | **41 Passed / 0 Failed** |
| `npx oxlint src scripts` | **`EXIT=0`** |
| `npx tsc -b` | **`EXIT=0`** |
| `npx vitest run` | **210 ملفًا / 2297 اختبارًا — كلها ناجحة** |
| `npm run build` | **نجاح** |
| `backend-postgres` | **لم تُشغَّل محليًا** (بيئة بلا Postgres) — B1 يُغلق هناك |

---

## 5) الحكم والبنود

### مغلق ✅
- **B2 (الجولة الثانية):** الاختبارات الثلاثة الآن خارج الكتلة المعطّلة، مُسجَّلة (84)، وكل واحد منها
  **محسوس بالطفرة** (جدول §3). لم يعد هناك حارس أجوف في هذه النقطة.
- **F4:** التعبير وحّد على `isRestorationSide`، بلا أثر سلوكي، ولا بقايا صريحة في الملف.

### F3 — FOLLOW-UP (غير حاجز، بشرط تسجيله — وهو مسجّل)
- النطاق (الأرشيف/البحث/مرساة الإحصاء لـ`intervener`)، والبوابة (`backend-postgres`)، وكونه **مطلوبًا
  قبل الإنتاج** — كلها مذكورة في `docs/REVIEW_DEBT.md:326`.
- **تحسين توثيقي مقترح (غير حاجز):** أضف اسم الاختبار المطلوب صراحةً (مثل
  `SideMatrixPostgresTests.ArchiveLists_Include_Intervener` + صف مرساة `PeriodDate`) حتى يكون بند
  الإغلاق قابلًا للتحقق، وأضف رقم `486f3fa1` إلى عمود المرجع.

### ملاحظة توثيقية (غير حاجزة)
- صف الدين يصف B1 بأنه «أُغلق باختبارَي `[PostgresFact]`» لكنه **لا ينصّ** على أن الإغلاق مشروط
  باخضرار `backend-postgres` (الاختباران لا يُنفَّذان محليًا: Skipped = 653). أوصي بإضافة نصف جملة
  «يُغلق نهائيًا باخضرار بوابة `backend-postgres`».
- بقايا من نفس فئة F4 خارج نطاقه المعلن (لا تُغيّر سلوكًا): `documentFormValidation.ts:77,126`،
  `documentFormPayload.ts:96`، وأزرار الراديو في `DocumentForm.tsx:255` ما زالت تقارن `'restoration'`
  صريحًا — قرارات كتابة/تحقق لا قرارات عرض، فلا تمنع شيئًا.

---

## 6) حالة الشجرة

- لا دفع، لا commits، لم تُلمس `master`؛ الرأس ما زال `486f3fa1`.
- `git status --short` = **فارغ** عدا هذا الملحق الجديد
  (`docs/audit/20261209-independent-review-side-model-hardening-addendum2.md`).
- كل الطفرات أُرجعت وملفات القياس المؤقتة حُذفت.
