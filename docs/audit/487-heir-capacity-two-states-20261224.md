# `487` — قرار المالك: صفة الوريث حالتان فقط (ملحق على `486`) — 2026-12-24

- **التاريخ:** 2026-12-24
- **الفرع:** `feature/word-templates-restructure` (يحدّث `PR #523`)
- **النطاق:** صفة الوريث (`HeirCapacity`) قراءةً وحفظًا وتوليدًا في الخلفية والواجهة، وتحديث التوثيق والاختبارات.
- **مرجع سابق:** `docs/audit/486-word-templates-summon-review-20261224.md` §2 (بند إقرار المالك للصياغات القانونية).

## 1) قرار المالك المنفَّذ

- صفة الوريث حالتان معتمدتان فقط: `إضافة لتركة` و`أصالة وإضافة`؛ أُزيلت `أصالة` وحدها من قائمة صفة الوريث في النموذج (`HEIR_CAPACITIES`) لأن الوريث دائمًا مضاف لتركة مورثه.
- الصياغة يحددها الحقل المخزَّن `HeirCapacity` (بعد التطبيع):
  - `إضافة لتركة` ⇒ في الاستدعاء `001`: «إضافة لتركة مورثه {اسم المورث الثلاثي}»، وفي الإخطارات: «إضافة لتركة المتوفى ({اسم المتوفى الثلاثي})».
  - `أصالة وإضافة` ⇒ في الاستدعاء `001`: «أصالة عن نفسه وإضافة لتركة مورثه {اسم المورث الثلاثي}»، وفي الإخطارات: «أصالة عن نفسه وإضافة لتركة المتوفى ({اسم المتوفى الثلاثي})».
- القيمة القديمة/غير المعروفة/الفارغة (بما فيها `أصالة` وحدها) تُطبَّع إلى `إضافة لتركة` قراءةً وحفظًا وعند التوليد، دون هجرة قاعدة بيانات (نوع العمود `varchar(30)` لم يتغير).
- قوائم الصفات الأخرى (الطالب/المنفذ عليه الطبيعي/المتدخل) تبقى ثلاثية القيم كما هي؛ التقييد خاص بـ`HeirCapacity` فقط.

## 2) التغييرات

### الخلفية
- `RepresentationTypeCatalog.NormalizeHeirCapacity`: مصدر التطبيع الوحيد (تشذيب + `أصالة وإضافة` ⇒ نفسها، وإلا ⇒ `إضافة لتركة`).
- `DocumentText.NormalizeHeirCapacity`: يفوّض إلى الـ catalog.
- `Heir.HeirCapacity`: القيمة الافتراضية صارت `إضافة لتركة`.
- `DocumentPartyFormatter.FormatHeirCapacityPhrase`: عبارة الصفة الموحّدة بحالتين؛ `BuildHeirLine` يستخدمها.
- `DocumentContextBuilder.Heirs.HeirNoticeCapacityPhrase`: عبارة الإخطارات بحالتين من الحقل المخزَّن؛ `BuildHeirLine` يستخدمها.
- `DocumentDtos.ToHeirDtos` و`DocumentInterventionText.ToHeirDto`: تطبيع الصفة عند القراءة.
- `DocumentInterventionText.NormalizeHeirs`: تطبيع عند الحفظ.
- `DocumentDelegationService.Helpers.CopyHeir`: تطبيع عند النسخ/المرآة.
- `DocumentDelegationService.Mirror.Guard.HeirValueEquals`: مقارنة الصفتين بعد التطبيع لئلا تسبب الصفوف القديمة رفضًا خاطئًا.

### الواجهة
- `representationTypes.ts`: `normalizeHeirCapacity` مطابق للخلفية (اختبارات: حالتان + قديم/فارغ/`null`/`undefined`/غير معروف).
- `documentFormConstants.ts`: `HEIR_CAPACITIES` بحالتين فقط، `emptyHeir().capacity = 'إضافة لتركة'`، و`toHeirPayload` يطبّع `capacity` عند وجودها ويحافظ على حذفها عند `undefined`.
- `HeirsEditors.tsx`: قيمة القائمة تُعرض عبر `normalizeHeirCapacity(h.capacity)` فيظهر الصف القديم `أصالة` كـ`إضافة لتركة`.
- `interventionForm.ts`: `withHeirAdded` يبدأ بـ`إضافة لتركة`.

### الاختبارات والتوثيق
- جديد: `backend/tests/DocGenerator.Application.Tests/HeirNoticeContextTests.cs` (حالات `003` + القيم القديمة).
- محدَّث/موسَّع: `DocumentPartyFormatterTests`، `RepresentationTypeCatalogTests`، `SummonTemplateContractTests` (يختبر الصياغتين في المخرج الفعلي لـ`001`)، `DocumentContextBuilderTests`، واختبارات الواجهة `representationTypes.test.ts`، `documentFormConstants.test.ts`، `HeirsEditors.test.tsx`، `DocumentForm.heirsAndAssets.test.tsx`، `interventionForm.test.ts`.
- التوثيق: `docs/PLAN-word-templates-restructure.md` (§3.2، §5.2، §8 البند 2) و`docs/WORD_TEMPLATES_GUIDE.md` (§6). هذا الملحق يُغلق شقّ «صفة الوريث» من البند المفتوح في `486` دون تعديل اللقطة المجمَّدة `486`.

## 3) الطفرات الفعلية

كل طفرة عُطّل فيها السلوك المقصود، شُغّل الاختبار المتأثر، ثم أُعيد الكود فورًا (تحقق: `rg "false &&" backend/src frontend/src` بلا نتائج، و`git diff --check` سليم).

| الطفرة | الاختبار | النتيجة الفعلية |
|---|---|---|
| عكس شرط `FormatHeirCapacityPhrase` (`==` ← `!=`) | `DocumentPartyFormatterTests` + `SummonTemplateContractTests` | فشل 9 من 48 اختبارًا ← أُعيد |
| جعل `HeirNoticeCapacityPhrase` ثابتة «إضافة لتركة المتوفى» | `HeirNoticeContextTests` | فشل 1 من 6 ← أُعيد |
| جعل `NormalizeHeirCapacity` يفوّض إلى `Normalize` (فتبقى «أصالة») | الحزمة المستهدفة (74 اختبارًا) | فشل 5 ← أُعيد |
| جعل `normalizeHeirCapacity` في الواجهة يعيد القيمة الخام | `representationTypes.test.ts` + `documentFormConstants.test.ts` | فشل 2 ← أُعيد |
| إعادة `RepresentationType.Original` إلى `HEIR_CAPACITIES` | `HeirsEditors.test.tsx` | فشل 1 (قائمة الخيارات) ← أُعيد |

## 4) نتائج التحقق (مثبتة بأوامر فعلية)

- `dotnet build DocGenerator.sln --nologo -v minimal` (من `backend/`): `Build succeeded. 0 Warning(s), 0 Error(s)`.
- `dotnet test tests\DocGenerator.Application.Tests\... --no-build`: `Passed: 1249, Skipped: 1758, Failed: 0`.
- `dotnet test tests\DocGenerator.Architecture.Tests\... --no-build`: `Passed: 44, Failed: 0`.
- `dotnet test tests\DocGenerator.Api.Tests\... --no-build`: `Passed: 958, Skipped: 665, Failed: 0`.
- الاختبارات المستهدفة (فورمة/كتالوج/عقد `001`/إخطارات): `74 passed, 0 failed`.
- `npx oxlint src`: رمز خروج `0` (تحذيرات قائمة سابقة فقط، لا أخطاء).
- `npx tsc -b`: بلا أخطاء.
- `npx vitest run`: `226` ملف اختبار ناجح، `2499` اختبارًا ناجحًا.
- `npm run build`: نجح البناء (`545 modules transformed`).

## 5) غير مثبت محليًا / بنود مفتوحة

- **بوابات PostgreSQL:** اختبارات `PostgresFact`/التكامل (منها عقد `001` مع ورثة في `DocumentContextBuilderTests` و`DocumentsIntegrationTests.Create_WithRepresentativesAndHeirCapacity_RoundTrips`) متخطّاة محليًا لغياب `DOCGEN_TEST_POSTGRES`؛ يجب خضرة بوابة CI قبل الدمج.
- **الفحص البصري في Word:** لم يُجرَ بعد.
- **الصياغة القانونية للسند** (شقّ آخر من البند المفتوح في `486`): ما زال يحتاج إقرار المالك قبل تفعيل `DocumentGeneration:Enabled=true`.
- **تنظيف الصفوف القديمة** (`HeirCapacity = 'أصالة'`): لا هجرة بيانات؛ الصفوف تُطبَّع عند القراءة/الحفظ/التوليد، ويمكن تنظيفها بسكربت منفصل إن رغب المالك.
- **القالب التالي:** بانتظار بقية القوالب المرجعية من المالك.
