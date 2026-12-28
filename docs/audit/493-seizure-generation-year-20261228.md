# 493 — سنة توليد المستند في قالب `004` (`Seizure.docx`) — 2026-12-28

- **الفرع:** `feature/seizure-generation-year` (أساسه `master` عند `9fadb54c`)
- **الطلب:** في قالب `004` يجب أن تعرض عبارة «بالملف التنفيذي رقم … ونوعه … لعام …» **سنة توليد
  المستند** من ساعة الخادم ومنطقته، لا سنة قيد الملف؛ فمستند يُولَّد في 2027 يعرض «لعام 2027» ولو
  كانت `FileYear = "2026"`.

## 1) التغيير المنفَّذ

- `DocumentTemplateKeys.cs`: ثابت جديد `CurrentYear = "current_year"`.
- `DocumentContextBuilder.Context.cs`: يُعبَّأ `current_year` لكل القوالب من
  `ServerClock.CurrentYear(_clock, _timeZone)` بصيغة `InvariantCulture` (نفس مصدر `current_date`)،
  ويبقى `file_year` كما هو لسنة هوية الملف في القوالب الأخرى.
- `backend/src/DocGenerator.Api/WordTemplates/Seizure.docx`: استبدال `{{file_year}}` بـ`{{current_year}}`
  داخل فقرة «لعام …» فقط. البصمة الجديدة:
  `5D44848585A44D44618FC059DA3C6B94079DEABBC4EF751F44ED0973508D7777` (25,822 بايت)، 17 مدخل
  `zip` بنفس الترتيب، ولم تتغير إلا بايتات `word/document.xml`.
- الاختبارات:
  - `SeizureTemplateContractTests.cs`: تحديث قائمة المفاتيح الثمانية المتوقعة (`current_year` بدل
    `file_year`)، وإضافة `SeizureTemplate_Year_UsesGenerationYearNotFileYear` بساعة
    `2026-12-31 22:30 UTC` (= `2027-01-01 01:30` في دمشق) مع `FileYear = "2026"`، يتحقق من
    «بالملف التنفيذي رقم 520 ونوعه أساس لعام 2027» وغياب «لعام 2026».
  - `DocumentContextBuilderTests.cs`: التحقق من `current_year` في اختبار مفاتيح `004`، وإضافة
    `BuildContext_Seizure_CurrentYear_IsGenerationYearNotFileYear` (`FileYear = "2020"` ⇒
    `current_year = 2026` و`file_year = 2020`).
  - `WordGenerationIntegrationTests.cs`: توقع «لعام {ApiTestClock.CurrentYear}» وغياب «لعام 2024»
    في `Generate_SeizureTemplate_ReturnsValidDocxWithFilledPlaceholders`.
- التوثيق: `docs/WORD_TEMPLATES_GUIDE.md` (إضافة `current_year` للمفاتيح العامة، وشرح أن قالب `004`
  يعرض سنة التوليد لا `doc.FileYear`).
- لا تغيير في `frontend/`، ولا DTO/نقاط نهاية/صلاحيات، ولا هجرة `EF`.

## 2) التحقق المحلي

| الفحص | النتيجة | التصنيف |
|---|---|---|
| `dotnet build backend/DocGenerator.sln --nologo -v q -warnaserror` | نجح — 0 تحذير/0 خطأ | **مثبت** |
| `dotnet format backend/DocGenerator.sln --verify-no-changes --no-restore` | رمز خروج `0` | **مثبت** |
| `DocGenerator.Application.Tests --no-build` | `Failed: 0, Passed: 1289, Skipped: 1761, Total: 3050` | **مثبت** |
| `DocGenerator.Api.Tests --no-build` | `Failed: 0, Passed: 959, Skipped: 667, Total: 1626` | **مثبت** |
| `DocGenerator.Architecture.Tests --no-build` | `Failed: 0, Passed: 44, Total: 44` | **مثبت** |
| اختبارات العقد + `DocumentPartyFormatterTests` | `Failed: 0, Passed: 70, Total: 70` | **مثبت** |
| الواجهة: `oxlint` · `tsc -b` · `vitest run` · `npm run build` | خروج `0`؛ `227` ملفًا/`2528` اختبارًا ناجحًا؛ البناء ناجح | **مثبت** (بلا تغيير واجهة) |
| الحراس المحلية | `node-engines` · `subhead` · `determinism` · `dead-code` · `module-size` · `design` · `design-impact` · `a11y` · `cancellable` · `merge-marker` · `use-effect-fetch` · `migration-watchlist` · `migration-safety` · `secrets` · `observability-config` · `backup-scripts` كلها رمز خروج `0` | **مثبت** |
| `postgres-suite-guard` و`migration-history-check` | يحتاجان PostgreSQL/سلسلة اتصال و`trx`؛ يُغطَّيان في `backend-postgres` على CI | **غير مثبت محليًا** |

- اختبارات `PostgresFact` (ومنها الاختبار الجديد في `DocumentContextBuilderTests` واختبار التكامل
  المعدَّل) متخطّاة محليًا لغياب PostgreSQL، وتُثبَت في بوابة `backend-postgres` على CI.

## 3) فحوص الطفرات

| # | الطفرة (ثم أُعيدت فورًا) | الاختبار | النتيجة | التصنيف |
|---|---|---|---|---|
| M1 | تعبئة `current_year` من `doc.FileYear` بدل `ServerClock.CurrentYear` | `SeizureTemplateContractTests` | `Failed: 1, Passed: 14, Total: 15` (`Year_UsesGenerationYearNotFileYear`) | **مثبت** |
| M2 | إرجاع توكن نسخة البناء من القالب إلى `{{file_year}}` | `SeizureTemplateContractTests` (`--no-build`) | `Failed: 2, Passed: 13, Total: 15` (قائمة المفاتيح + اختبار سنة التوليد) | **مثبت** |
| M3 | استخدام سنة UTC (`_clock.GetUtcNow().Year`) بدل سنة المنطقة | `SeizureTemplateContractTests` | `Failed: 1, Passed: 14, Total: 15` (اختبار حدود السنة الزمنية) | **مثبت** |

- تحقق الاستعادة: بصمة `Seizure.docx` في المصدر وفي نسخة البناء =
  `5D44848585A44D44618FC059DA3C6B94079DEABBC4EF751F44ED0973508D7777`، وإعادة البناء نجحت
  `0` تحذير/`0` خطأ، والاختبارات المستهدفة `70` ناجحة.

## 4) المراجعة المستقلة

- أُجريت مراجعة مستقلة **قراءة فقط** بجلسة/وكيل منفصل (`ses_d44b52d6afferpCiXZi0gnWGS1`) على فرق
  شجرة العمل مقابل `master`، ولم يُعدَّل أي ملف بواسطتها.
- تحققت الجلسة من: وجود ثابت `current_year` وتعبئته من `ServerClock.CurrentYear` بمنطقة الخادم،
  وبقاء `file_year` دون تغيير، وبصمة القالب `5D4484…7777` و17 مدخلًا بنفس الترتيب مع تغيّر
  `word/document.xml` وحده، وتطابق بصمة نسخ البناء في مشروعَي الاختبار، واختبار العقد الجديد منفردًا
  (`1/1`) ومجموعة الاختبارات المستهدفة (`70/70`) وكل اختبارات عقود القوالب (`33/33`). كما فحصت
  عدم ظهور `current_year` في قوالب أخرى وعدم كسر القوالب القائمة، وتوثيق الدليل، وغياب أي تغيير
  واجهة يستلزم ملف أثر تصميم. (**مثبت** / **تحليل ثابت** وفق ما ورد في تقريرها)
- **الحكم:** `APPROVE` — التنفيذ مطابق للمطلوب، مع ملاحظتين غير مانعتين: تشغيل اختبار `PostgresFact`
  الجديد في `backend-postgres` على CI (متخطّى محليًا)، وحسم إضافة ملف التدقيق هذا إلى الالتزام
  (سيُضاف مع التغيير) مع إبقاء ملفَي `word templeats/` المرجعيين خارج الالتزام.

## 5) ملحق CI — 2026-12-28

- **التشغيل على الالتزام `0c05cce9`:** التشغيل `52238366799` (CI) — `audit` `1m3s`، `backend` `2m48s`،
  `backend-postgres` `13m2s`، `e2e` `3m15s`، `frontend` `2m17s`، `guards` `22s`، `migration-guard` `1m4s`
  — كلها `pass`؛ والتشغيل `52238366831` (Security) — `CodeQL (csharp)` `4m22s`،
  `CodeQL (javascript-typescript)` `1m44s`، `Dependency review (PR)` `8s`، وفحص `CodeQL` الإضافي `3s`
  — كلها `pass`. (**مثبت**)
- **دليل `backend-postgres` (`52238366799`، job `161541898525`):**
  - `DocumentContextBuilderTests.BuildContext_Seizure_CurrentYear_IsGenerationYearNotFileYear` ناجح
    (`[74 ms]`).
  - `WordGenerationIntegrationTests.Generate_SeizureTemplate_ReturnsValidDocxWithFilledPlaceholders`
    ناجح (`[99 ms]`).
  - المجموعات: `DocGenerator.Application.Tests` `3152/3152` ناجح، و`DocGenerator.Api.Tests`
    `1667/1667` ناجح + `5/5` لمجموعة `Sequential`. (**مثبت** من سجل المهمة)
- **رفع الحكم:** استُوفي بند المتابعة الوحيد (تشغيل اختبار `PostgresFact` الجديد على CI)، والحكم
  النهائي `APPROVE`. لا هجرات `EF`، ولا يلزم `dotnet ef database update`.
