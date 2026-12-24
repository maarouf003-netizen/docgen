# مراجعة مستقلة وقائمة متابعة — إعادة هيكلة القوالب: الاستدعاء التنفيذي `001`

- **التاريخ:** 2026-12-24
- **الفرع:** `feature/word-templates-restructure`
- **الالتزام الأولي المراجَع:** `8ce055f1`
- **النطاق:** `git diff master..HEAD` — محرك القوالب، باني السياق، مفاتيح `001`، قالب `summon.docx`، الاختبارات والتوثيق.
- **المراجع:** جلسة/وكيل مستقل منفصل (`independent-review` skill) — لم يُعدّل الملفات.

## 1) الحكم الأولي

**`APPROVE WITH FOLLOW-UP`** — لا `BLOCK` مثبت في المسار التشغيلي لقالب `001`.

### ادعاءات مثبتة بأمر فعلي (من المراجع)

| الادعاء | الدليل |
|---|---|
| الفرع `8ce055f1` وشجرة العمل نظيفة عند المراجعة | `git status --short --branch` |
| `git diff --check master..HEAD` سليم | خرج بالرمز `0` |
| `25 files changed, 2389 insertions(+), 92 deletions(-)` | `git diff --stat master..HEAD` |
| 73 اختبارًا متخصصًا ناجحًا | `dotnet test tests\DocGenerator.Application.Tests\... --filter "...WordTemplateRendererTests\|DocumentPartyFormatterTests\|SummonTemplateContractTests\|OperationalTemplatesSmokeTests"` → `Passed: 73` |
| البناء الكامل ناجح | `dotnet build DocGenerator.sln` → `0 Warning(s), 0 Error(s)` |
| قالب `summon.docx` يستخدم المفاتيح الجديدة و`is_precautionary` والتاريخ اليدوي | فحص حزمة `docx` + اختبارات `SummonTemplateContractTests` |

### ادعاءات موسومة `غير مثبت` محليًا

- اختبارات `PostgreSQL` (`[PostgresFact]` في `DocumentContextBuilderTests` و`WordGenerationIntegrationTests`) متعلّقة بغياب `DOCGEN_TEST_POSTGRES` محليًا (تم تخطّيها: `Skipped: 1757` في `Application.Tests` و`665` في `Api.Tests`).
- الفحص البصري الفعلي للمخرج داخل Word (المتوفر اختبار OpenXML ونصوص).
- تنفيذ الطفرات لم يستطع المراجع المستقل إعادة إنتاجها لأنه لا يعدّل الملفات؛ نُفّذت لاحقًا من الكاتب ودُوّنت أدناه.

## 2) بنود `FOLLOW-UP` ومعالجتها

| # | البند | الإجراء المنفّذ |
|---|---|---|
| 1 | فحص الرموز يتخطى جزءًا لا يحتوي `{` أو `%` (مثل `}}` وحده) | صار الشرط `Contains('{') \|\| Contains('}') \|\| Contains('%')` + اختبار `Render_StrayClosingBracesOnly_ThrowsEvenWithoutAnyOpenBrace` |
| 1 | رموز داخل runs غير مباشرة (`hyperlink`/`sdt`/`ins`) تُترك صامتة | `EnsureNoUnsupportedNestedMarkers` يجمع نص الـ runs المتداخلة المتصلة ويرفضها بـ `TemplateSyntaxException` + اختبارا `Render_MarkerInsideNestedRun_IsRejectedExplicitly` و`Render_MarkerSplitAcrossNestedRuns_IsRejectedExplicitly` |
| 2 | `{{r key}}` تعتمد على الاصطلاح لا قائمة بيضاء | `AllowedRichTextKeys` صريحة في `WordTemplateRenderer.cs` + رفض المفاتيح غير المسموحة + اختبار `Render_RichPrefixOnNonWhitelistedKey_ThrowsEvenForXmlValue` |
| 2 | XML غني غير صالح يرمي `XmlException` بدل `TemplateSyntaxException` | `ParseRawXml` يلفّ الاستثناء بـ `TemplateSyntaxException` + اختبار `Render_RichPrefixWithMalformedXml_ThrowsTemplateSyntaxException` |
| 2 | `{{r}}` داخل run نصي مجاور لرسم يُستبدل فراغًا صامتًا | رفض صريح بـ `TemplateSyntaxException` + اختبار `Render_RichPrefixBesideDrawingRun_ThrowsTemplateSyntaxException` |
| 3 | اختبار `GetForGenerationAsync` لم يثبت تحميل `Registry` بسياق نظيف | أُضيف `GetForGenerationAsync_LoadsApplicantRegistryFromFreshContext` بسياق `NewContext()` جديد |
| 3 | `SummonTemplateContractTests` يبني سياقًا يدويًا مكررًا | استُخدم `DocumentContextBuilder.BuildContext(doc, "001")` الحقيقي + استخراج الفقرات بمحلل XML فعلي + إضافة فرع `عادي` |
| 3 | `OperationalTemplatesSmokeTests` يفحص runs مباشرة فقط ولا يفحص بقايا الرموز | يستخرج النص عبر `Descendants(w+t)` ويفحص الأجزاء القابلة للتصيير (`document/header/footer/footnotes/endnotes`) بعد التصيير من بقايا `{{`/`}}`/`{%`/`%}` |
| 5 | توثيق: حالة الخطة، مدى `004` (`1..50`)، مسار الباني، عبارة فحص الرموز، والقائمة البيضاء | حُدّث `docs/PLAN-word-templates-restructure.md` و`docs/WORD_TEMPLATES_GUIDE.md` |

### بنود مفتوحة (تحتاج بيئة/قرار مالك)

- **إقرار المالك للصياغات القانونية:** صياغة `HeirCapacity = أصالة` (تُعرض حاليًا «إضافة لتركة مورثه…» ما لم تكن «أصالة وإضافة») وصيغة السند «قرار … رقم قرار 55» تحتاج تأكيدًا قانونيًا قبل تفعيل `DocumentGeneration:Enabled=true`.
- **بوابات PostgreSQL:** يجب تشغيلها على CI/بيئة فيها `DOCGEN_TEST_POSTGRES` قبل الدمج (أو البوابة السحابية `backend-postgres`).
- **الفحص البصري في Word:** يُنصح به بعد النشر التجريبي للحالات الثلاث (مصرفي/عادي/احتياطي).

## 3) الطفرات الفعلية

كل طفرة عُطّل فيها السلوك المقصود، شُغّل الاختبار المتأثر، ثم أُعيد الكود فورًا (التحقق: `rg "false &&"` بلا نتائج و`git diff --check` سليم).

| الطفرة | الاختبار | النتيجة المتوقعة/الفعلية |
|---|---|---|
| عكس تقييم فرع الشرط (`InElse ? !Condition : Condition` ← `InElse ? Condition : !Condition`) | `WordTemplateRendererTests` + `SummonTemplateContractTests` | فشل 8 اختبارات ← أُعيد |
| تعطيل `EnsureNoStrayMarkers` | `Render_StrayTemplateMarkers_Throw` | فشل ← أُعيد |
| إرجاع فراغ بدل استثناء للمفتاح المفقود | `Render_MissingKey_ThrowsTemplateSyntaxException` + `MissingOneOfTwoKeys` | فشل 2 ← أُعيد |
| تحويل `CitationFormulaCatalog.DisplayLabel` دائمًا لـ `AddToJobLabel` | `DocumentPartyFormatterTests` | فشل 3 ← أُعيد |
| تعطيل شرط `أصالة وإضافة` في صياغة الوارث | `Debtor_BorrowerHeirs_ReplaceDeceasedWithIndividualLines` | فشل ← أُعيد |
| إزالة العريض عن اسم المنفذ عليه | `RichText_BuildsBoldNamesAndBreaksAndEscapes` + `SummonTemplate_Banking...` | فشل 2 ← أُعيد |
| تعطيل `IsOrdinaryLike` في صياغة السند | `Sanad_OrdinaryLike_PrefixesDecisionAndIgnoresLawsuitBaseNumber` | فشل 2 ← أُعيد |
| تعطيل القائمة البيضاء لـ `{{r}}` | `Render_RichPrefixOnNonWhitelistedKey_ThrowsEvenForXmlValue` | فشل ← أُعيد |
| إعادة تخطي الأجزاء التي لا تحتوي `{`/`%` | `Render_StrayClosingBracesOnly_ThrowsEvenWithoutAnyOpenBrace` | فشل ← أُعيد |
| تعطيل رفض الرموز داخل runs غير المباشرة (والمنقسمة عبر عدة runs) | `Render_MarkerInsideNestedRun_IsRejectedExplicitly` + `Render_MarkerSplitAcrossNestedRuns_IsRejectedExplicitly` | فشل 2 ← أُعيد |
| إرجاع إفراغ صامت بدل رفض `{{r}}` المجاور لرسم | `Render_RichPrefixBesideDrawingRun_ThrowsTemplateSyntaxException` | فشل ← أُعيد |
| تعطيل لفّ `XmlException` بـ `TemplateSyntaxException` | `Render_RichPrefixWithMalformedXml_ThrowsTemplateSyntaxException` | فشل ← أُعيد |

## 4) نتائج التحقق بعد الإصلاحات

- `dotnet build DocGenerator.sln --nologo -v minimal` ← `Build succeeded. 0 Warning(s), 0 Error(s)`.
- `dotnet test DocGenerator.sln --no-build`:
  - `DocGenerator.Architecture.Tests`: `Passed: 44, Failed: 0`.
  - `DocGenerator.Api.Tests`: `Passed: 958, Skipped: 665, Failed: 0`.
  - `DocGenerator.Application.Tests`: `Passed: 1229, Skipped: 1757, Failed: 0`.
- الاختبارات المتخصصة بعد الإصلاحات: `80 passed, 0 failed, 0 skipped`.
- `DOCGEN_TEST_POSTGRES` غير مضبوط محليًا ⇒ اختبارات `PostgreSQL` تظل غير مثبتة محليًا وتُشغَّل في بوابة CI.

## 5) الخلاصة

أُغلقت بنود الكود/الاختبار/التوثيق من `FOLLOW-UP`. يبقى فقط: تشغيل بوابة `PostgreSQL` قبل الدمج، وإقرار المالك للصياغات القانونية قبل تفعيل الميزة.

**الحكم النهائي من المراجع المستقل بعد الالتزام `cbf9965a` وتحقق إضافي:** **`APPROVE`** (الاختبارات المستهدفة: `80 passed, 0 failed, 0 skipped`)؛ البنود المتبقية تشغيلية/قانونية موثّقة أعلاه وليست عيوب كود.
