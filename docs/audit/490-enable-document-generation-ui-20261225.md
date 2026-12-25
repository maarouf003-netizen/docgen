# 490 — تفعيل توليد المستندات من الواجهة (2026-12-25)

- **القرار:** موافقة المالك الصريحة «نعم فعل التوليد من الواجهة» على بيئة Render التجريبية.
- **الفرع:** `feature/enable-ui-document-generation` من `origin/master` (`6ddea63c`).
- **الطبيعة:** تفعيل إعداد/مفتاح توليد + تحديث اختبارات وتوثيق؛ بلا تغيير في العقود أو الخدمات
  أو هجرات قاعدة البيانات.

## ما نُفّذ

- `frontend/src/utils/documentGeneration.ts`: `DOCUMENT_GENERATION_ENABLED = true` مع تحديث الشرح.
- `frontend/src/components/view/DocumentGenerationSection.tsx`: تحديث تعليق المفتاح فقط؛ منطق
  التوليد عبر `api.post('/documents/{id}/generate', null, ...)` كما هو.
- `backend/src/DocGenerator.Api/appsettings.json`: `DocumentGeneration.Enabled = true`.
- `backend/src/DocGenerator.Application/Common/Options/DocumentGenerationOptions.cs`: تحديث الشرح
  ليعكس التفعيل الافتراضي في `appsettings.json` وإمكان التعطيل بـ`DocumentGeneration__Enabled=false`.
- `backend/src/DocGenerator.Api/Controllers/DocumentsController.cs`: تحديث تعليق فحص المفتاح.
- `frontend/src/pages/DocumentView.test.tsx`: إزالة غلاف التخطي `generationEnabled` وإعادة
  اختبارات التوليد للنشاط، وتحويل توكيداتها من `api.get` إلى `api.post(url, null, ...)` حسب عقد
  `M-11`، وتصحيح توكيد قديم لطلب `/documents/1/actions` ليتوقع `{ signal }` كما ينفّذه
  `ExecutionActionsModal` (كان مخفيًا داخل الكتلة المعطّلة).
- `backend/tests/DocGenerator.Api.Tests/DocumentGenerationDisabledTests.cs`: إضافة حارس
  `AppSettings_EnableDocumentGenerationByDefault` يتحقق من قيمة `DocumentGeneration:Enabled` في
  `appsettings.json`.
- تحديث تعليق `ApiFactory.cs` وتوثيق الخطة `docs/PLAN-word-templates-restructure.md`.
- إضافة ملف أثر التصميم `docs/design/impacts/20261225-enable-document-generation-ui.md`.

## التحقق (أوامر فعلية)

| البند | الأمر | النتيجة | التصنيف |
|---|---|---|---|
| بناء الخلفية | `dotnet build DocGenerator.sln --nologo -v q -warnaserror` | `0 Warning(s), 0 Error(s)` | **مثبت** |
| تنسيق الخلفية | `dotnet format DocGenerator.sln --verify-no-changes --no-restore` | رمز خروج `0` | **مثبت** |
| اختبارات المعمارية | `dotnet test tests/DocGenerator.Architecture.Tests/... --no-build` | `44` ناجح، `0` فاشل | **مثبت** |
| اختبارات التطبيق (محلي) | `dotnet test tests/DocGenerator.Application.Tests/... --no-build` | `1252` ناجح، `1758` متخطّى، `0` فاشل | **مثبت** |
| اختبارات API (محلي) | `dotnet test tests/DocGenerator.Api.Tests/... --no-build` | `959` ناجح، `665` متخطّى، `0` فاشل | **مثبت** |
| حارس إعداد التوليد | `--filter "FullyQualifiedName~DocumentGenerationDisabledTests"` | `2` ناجح | **مثبت** |
| Lint الواجهة | `npx oxlint src scripts` | رمز خروج `0` (تحذيرات قائمة فقط) | **مثبت** |
| Typecheck | `npx tsc -b` | بلا أخطاء | **مثبت** |
| اختبارات الواجهة الكاملة | `npx vitest run` | `226` ملفًا، `2527` ناجحًا | **مثبت** |
| اختبارات التوليد المستهدفة | `npx vitest run src/pages/DocumentView.test.tsx src/components/view/DocumentGenerationSection.test.tsx` | `2` ملف، `113` ناجحًا | **مثبت** |
| بناء الواجهة | `npm run build` | نجح (`545 modules transformed`) | **مثبت** |
| حراس التصميم | `design-impact-guard` + `design-guard` + `a11y-guard` + `module-size-guard` | خضراء بعد إضافة ملف الأثر | **مثبت** |

**ملاحظة محلية:** اختبارات PostgreSQL المبوّبة (`PostgresFact`) متخطّاة محليًا لعدم توفر قاعدة
محلية/Docker؛ ستُنفَّذ في CI ضمن `backend-postgres`. لم تُشغَّل اختبارات Postgres محليًا، ولا
يُدَّعى نجاحها محليًا.

## فحوص الطفرات (Mutation checks)

| # | الطفرة | الاختبار المتأثر | النتيجة | التصنيف |
|---|---|---|---|---|
| M1 | قلب `DOCUMENT_GENERATION_ENABLED` إلى `false` | `DocumentView.test.tsx -t "ينزّل استدعاء تنفيذي عند النقر"` | فشل (تعذّر العثور على صف «استدعاء تنفيذي» بعد ظهور رسالة التعطيل) ثم أُعيدت القيمة | **مثبت** |
| M2 | تغيير `api.post` إلى `api.get` في `downloadOne` | `DocumentGenerationSection.test.tsx` | فشل (عدد نداءات `api.post` = 0) ثم أُعيد | **مثبت** |
| M3 | قلب `DocumentGeneration:Enabled` إلى `false` في `appsettings.json` | `DocumentGenerationDisabledTests.AppSettings_EnableDocumentGenerationByDefault` | فشل (`Failed: 1`) ثم أُعيد | **مثبت** |

## ملاحظات نشر

- **لا هجرات EF جديدة**؛ قاعدة Supabase الحية تبقى على `18` هجرة مطبّقة و`0` معلّقة، ولا حاجة
  لتشغيل `dotnet ef database update`.
- خدمة Render `docgen-1` على `autoDeploy: false` والفرع `master`؛ يلزم بعد دمج الـ`PR` نشر يدوي
  من لوحة Render (أو hook نشر). لا تتوفر بيانات اعتماد Render محليًا.
- `render.yaml` لا يضبط `DocumentGeneration__Enabled`؛ إن وُجد هذا المتغير في لوحة Render بقيمة
  `false` فيجب تغييره إلى `true` أو حذفه، وإلا سيتجاوز قيمة `appsettings.json`.
- التحقق النهائي من التوليد يتم من واجهة Render بعد النشر: فتح ملف «طالبة تنفيذ»، الضغط على
  «توليد مستندات»، ثم توليد «استدعاء تنفيذي» وفحص الملف الناتج.
- الاختبارات المعاد تنشيطها زادت العدد الإجمالي من `2499` إلى `2527` اختبارًا في الواجهة (كانت
  محجوبة داخل غلاف `generationEnabled = false`).
