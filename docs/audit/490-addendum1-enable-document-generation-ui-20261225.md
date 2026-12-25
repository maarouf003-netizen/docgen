# ملحق 1 — تفعيل توليد المستندات من الواجهة (2026-12-25)

- **مرجع اللقطة المجمّدة:** `docs/audit/490-enable-document-generation-ui-20261225.md` (لا تُحرَّر).
- **الفرع:** `feature/enable-ui-document-generation` (PR #524).
- **السبب:** نتائج المراجعة المستقلة (الحكم: `APPROVE WITH FOLLOW-UP`) كشفت ثلاث ملاحظات
  قابلة للمعالجة الفورية (`F1`, `F2`, `F3`)؛ نُفِّذت كلها في هذا الملحق.
- **الملاحظتان `F4`/`F5` (Info):** لا تتطلبان تغييرًا؛ حارس `appsettings.json` مطابق لنمط
  `RateLimitCoverageTests.FindApiAppSettings` ويوكَّد الربط الفعلي في `Program.cs` وسلوك
  `DocumentsController.Generate` في اختبارات الـAPI.

## 1) تصحيح ادعاءات اللقطة `490`

| البند | ما ورد في `490` | التصحيح الموثَّق |
|---|---|---|
| عدد الاختبارات المعاد تنشيطها | «تحويل عدة اختبارات معطّلة» دون تفصيل | أُعيد تنشيط **29** اختبارًا كانت داخل كتلة `if (generationEnabled)` في `DocumentView.test.tsx` (سطر 925–1549 في `6ddea63c`)، وحُذف اختبار واحد هو `'يعطل توليد المستندات ويعرض رسالة التعطيل'`؛ فكان الصافي `+28` (`2499 → 2527`). |
| تغطية حالة التعطيل | ادُّعي ضمنيًا بقاء التغطية | حُذف الاختبار الوحيد الذي كان يغطي فرع `DOCUMENT_GENERATION_ENABLED=false`؛ أُضيف بديل في `frontend/src/components/view/DocumentGenerationSection.disabled.test.tsx`. |
| توكيد نافذة الإجراءات | «يتوقع `{ signal }`» | التوكيد السابق كان `expect.anything()` (يقبل أي وسيط ثانٍ)؛ صُحِّح إلى `expect.objectContaining({ signal: expect.anything() })` في `DocumentView.test.tsx`. |
| الأعداد النهائية | `226` ملفًا / `2527` اختبارًا | بعد إضافة اختبار التعطيل: **`227` ملفًا / `2528` اختبارًا** (يتغير العدد عند إضافة/حذف اختبارات مستقبلة). |

## 2) مصالحة البندين المفتوحين في `486` و`487`

- البندان في `docs/audit/486-word-templates-summon-review-20261224.md:46` و
  `docs/audit/487-heir-capacity-two-states-20261224.md:69` يطلبان إقرار المالك للصياغات
  القانونية «قبل تفعيل `DocumentGeneration:Enabled=true`».
- **قرار المالك الصريح (2026-12-25):** تفعيل التوليد من الواجهة الآن لاختبار القوالب على
  بيئة Render التجريبية (`docgen-1`)؛ فهذا التفعيل **تجريبي/اختباري** ولا يُعدّ إقرارًا
  قانونيًا نهائيًا للنشر الإنتاجي.
- **يبقى شرطًا معلنًا:** الإقرار القانوني النهائي للصياغات (بند `486` و`487`) شرط قبل
  اعتماد الإنتاج العام/النشر النهائي، ويُسجَّل ضمن دين المراجعة المتبقي إن تقرر النشر
  الإنتاجي دون إقرار مكتوب.

## 3) ما نُفِّذ استجابةً للمراجعة

1. **`frontend/src/components/view/DocumentGenerationSection.disabled.test.tsx` (جديد):**
   يثبّت `DOCUMENT_GENERATION_ENABLED=false` ويؤكد ظهور `role="status"` ونص «توليد المستندات
   معطّل» ورسالة التعطيل، وغياب أزرار التوليد والأقسام، وعدم نداء `api.get`/`api.post`.
2. **`frontend/src/pages/DocumentView.test.tsx`:**
   `expect(api.get).toHaveBeenCalledWith('/documents/1/actions', expect.objectContaining({ signal: expect.anything() }))`.
3. **هذا الملحق:** تصحيح الأعداد وسجل الحذف ومصالحة بندي `486`/`487`.

## 4) التحقق والطفرات (أوامر فعلية)

| البند | الأمر | النتيجة | التصنيف |
|---|---|---|---|
| الاختبارات المستهدفة (3 ملفات) | `npx vitest run src/pages/DocumentView.test.tsx src/components/view/DocumentGenerationSection.test.tsx src/components/view/DocumentGenerationSection.disabled.test.tsx` | `3` ملفات، `114` ناجحًا (`DocumentView`=112، `Section`=1، `disabled`=1) | **مثبت** |
| طفرة `M4` (قلب مفتاح اختبار التعطيل إلى `true`) | `npx vitest run src/components/view/DocumentGenerationSection.disabled.test.tsx` | فشل: تعذّر العثور على `role="status"` (ظهرت أزرار التوليد) ثم أُعيد المفتاح إلى `false` | **مثبت** |
| طفرة `M5` (إزالة `{ signal }` من نداء `ExecutionActionsModal`) | `npx vitest run src/pages/DocumentView.test.tsx -t "يفتح نافذة الإجراءات والملاحظات"` | فشل: النداء الخامس `/documents/1/actions` بلا وسيط ثانٍ ثم أُعيد الكود | **مثبت** |
| اختبارات الواجهة الكاملة | `npx vitest run` | `227` ملفًا، `2528` اختبارًا ناجحًا (`0` فاشل) | **مثبت** |
| Lint / Typecheck / Build | `npx oxlint src scripts`؛ `npx tsc -b`؛ `npm run build` | `oxlint` رمز خروج `0` (تحذيرات قائمة فقط، بلا أخطاء)؛ `tsc` بلا أخطاء؛ البناء نجح (`545 modules transformed`) | **مثبت** |
| حراس التصميم | `design-impact-guard` + `design-guard` + `a11y-guard` + `module-size-guard` | `design-impact-guard`: ناجح لملفَّي واجهة مع ملف أثر؛ `design-guard`: `0` مخالفة؛ `a11y-guard`: نظيف `332` ملفًا؛ `module-size-guard`: نظيف | **مثبت** |

## 5) حالة CI والنشر

- الدفعة السابقة (`89a2f8c1`) اجتازت جميع البوابات: `backend`، `frontend`، `guards`،
  `audit`، `backend-postgres`، `migration-guard`، `e2e`، `CodeQL`، `Dependency review`.
- تعديلات هذا الملحق تُدفَع إلى PR #524 وتُعاد البوابات عليها قبل الدمج.
- **لا هجرات EF جديدة**؛ Supabase تبقى على `18` هجرة مطبّقة و`0` معلّقة، ولا حاجة إلى
  `dotnet ef database update`.
- Render `docgen-1` على `autoDeploy: false` والفرع `master`؛ يلزم نشر يدوي من لوحة Render
  بعد الدمج (لا تتوفر بيانات اعتماد Render محليًا).
