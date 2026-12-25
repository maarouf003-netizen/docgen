# أثر التصميم — تفعيل توليد المستندات من الواجهة

- **التاريخ:** 2026-12-25
- **الفرع:** `feature/enable-ui-document-generation`
- **المرجع:** `docs/audit/490-enable-document-generation-ui-20261225.md`
- **الحالة:** منفّذ — تفعيل مفتاح التوليد دون تغيير تخطيطي/بصري جديد

## النطاق

- تفعيل `DOCUMENT_GENERATION_ENABLED = true` في `frontend/src/utils/documentGeneration.ts` لعرض
  أقسام التوليد داخل نافذة «توليد المستندات التنفيذية» بدل رسالة التعطيل.
- مطابقة مفتاح الخلفية `DocumentGeneration:Enabled = true` في
  `backend/src/DocGenerator.Api/appsettings.json` حتى لا يُرفض التوليد بـ`503`
  (`generation_disabled`).
- تحديث تعليقات المفتاح في `DocumentGenerationSection.tsx` و`DocumentGenerationOptions.cs`
  و`DocumentsController.cs` وتوثيق الخطة `docs/PLAN-word-templates-restructure.md`.
- لا تغيير في التخطيط أو الألوان أو الأبعاد أو التسميات أو ترتيب الأقسام؛ مسار رسالة التعطيل
  يبقى كما هو عند إعادة `false` في الطرفين.

## الشاشات

- صفحة عرض الملف `DocumentView` → زر «توليد مستندات» → نافذة `DocumentGenerationModal`:
  تعرض الآن «المستندات الأساسية» و«إخطار تنفيذي» و«إخطار بيع أموال غير منقولة» مع أزرار التوليد
  بدل رسالة «توليد المستندات معطّل».
- سطح المكتب والجوال: لا تغيير في التخطيط؛ المكوّنات القائمة mobile-first كما هي.
- لا تغيير على صفحات القائمة أو النماذج أو الإحصاءات.

## التحقق والقياسات

- `npx oxlint src scripts` — رمز خروج `0` (تحذيرات قائمة سابقة فقط، بلا أخطاء).
- `npx tsc -b` — بلا أخطاء.
- `npx vitest run` — `226` ملف اختبار ناجح، `2527` اختبارًا ناجحًا (يشمل اختبارات
  `DocumentView.test.tsx` و`DocumentGenerationSection.test.tsx`).
- `npm run build` — نجح البناء (`545 modules transformed`).
- `dotnet build DocGenerator.sln --nologo -v q -warnaserror` — `0 Warning(s), 0 Error(s)`.
- `dotnet format DocGenerator.sln --verify-no-changes --no-restore` — رمز خروج `0`.
- اختبارات الخلفية المحلية: Architecture `44` ناجح، Application `1252` ناجح (`1758` متخطّى
  لاختبارات PostgreSQL المبوّبة لعدم توفر قاعدة محلية)، Api `959` ناجح (`665` متخطّى للسبب ذاته).
- `node frontend/scripts/design-impact-guard.mjs` — أخضر بعد إضافة هذا الملف.
- `design-guard` و`a11y-guard` و`module-size-guard` — خضراء (تحقق بعد إضافة هذا الملف).
- لا لقطات Playwright جديدة: لا تغيير بصري في التخطيط/الأنماط، والتحقق عبر اختبارات المكوّنات
  والحراس.

## التراجع

- إعادة `DOCUMENT_GENERATION_ENABLED = false` في الواجهة و`DocumentGeneration:Enabled = false` في
  `appsettings.json` معًا يعيد رسالة التعطيل ورفض الخلفية كما كانا.
- أو الرجوع عن ملفات التغيير (`documentGeneration.ts`، `DocumentGenerationSection.tsx`،
  `appsettings.json`، `DocumentGenerationOptions.cs`، `DocumentsController.cs` وتحديثات الاختبارات
  والتوثيق).
- لا تغيير في عقود `API`/`DTO` ولا هجرات قاعدة بيانات.
