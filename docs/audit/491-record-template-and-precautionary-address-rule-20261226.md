# 491 — إعادة هيكلة قالب المحضر التنفيذي (`002 record`) وقاعدة استبعاد العناوين في السند الاحتياطي — 2026-12-26

- **التاريخ:** 2026-12-26
- **الفرع:** `feature/word-template-record` من `origin/master` (`bd39f521`)
- **النطاق:** إعادة هيكلة القالب التشغيلي `record.docx` (`002`) وفق المرجع، تفعيل مفاتيحه المشتركة في باني السياق،
  وتطبيق قاعدة المالك باستبعاد عبارات العنوان/الموطن المختار/الوكيل القانوني عند `ContractTypeSelector = احتياطي`
  في قالبَي `001` و`002` مع إبقاء الأسماء الثلاثية وعبارات التمثيل/صفة الإرث.
- **مراجع:** `docs/audit/486-word-templates-summon-review-20261224.md`،
  `docs/audit/487-heir-capacity-two-states-20261224.md`،
  `docs/audit/488-sanad-wording-approved-and-summon-render-validation-20261224.md`،
  `docs/WORD_TEMPLATES_GUIDE.md`، `docs/PLAN-word-templates-restructure.md`.

## 1) قرارات المالك المطبَّقة

1. الإبقاء على صورة المرجع `word/media/image1.png` ومربع النص المجاور لها؛ عند زيادة أسطر المنفذ عليهم ينتقلان
   معًا للأسفل عبر الربط `positionV relativeFrom="paragraph"` للفقرة التالية لفقرة المنفذ عليهم.
2. استخدام المفتاح المشترك `{{contain}}` داخل مربع النص مع اللافتة `المتضمن`.
3. الإبقاء على جملة المرجع بعد `السند` بلا خط منقّط.
4. `طالب التنفيذ` من `applicant_parties` المهيكلة (سطر لكل جهة بمصادر السجل + `CitationFormula` +
   «تمثله إدارة قضايا الدولة»)، والرجوع إلى `doc.Applicant` فقط عند غياب الصفوف المهيكلة.
5. `رقم الأوراق` ومربع «بيان مقدار الرسوم المدفوعة…» نصوص ثابتة بلا مفاتيح.
6. **قاعدة السند الاحتياطي:** عند `ContractTypeSelector = احتياطي` تُستبعد عبارات العنوان/الموطن المختار/
   الوكيل القانوني للمنفذ عليهم ولممثليهم وللورثة في `001` و`002`، وتبقى الأسماء الثلاثية وعبارات
   «يمثله وليه الشرعي …»/«يمثله وصيه الشرعي …»/«يمثله القيم عليه …»/«يمثله …» للشخص الاعتباري
   وعبارتا صفة الإرث («إضافة لتركة…»/«أصالة عن نفسه وإضافة لتركة…»).

## 2) ما نُفّذ

- `backend/src/DocGenerator.Api/WordTemplates/record.docx`: أُعيد بناء القالب التشغيلي من المرجع
  (نفس الصورة والمربعات والنصوص الثابتة) بمفاتيح صالحة فقط:
  `court`، `applicant_parties`، `{{r execution_debtors_rich}}`، `sanad_statement`، `contain` — بلا شروط
  وبلا تعليمات/أقواس معكوسة. المرجع `word templeats/record.docx` بقي دون تعديل (مرجعي فقط).
- `backend/src/DocGenerator.Application/Services/DocumentContextBuilder.Context.cs`: المفاتيح المشتركة
  (`applicant_parties`، `execution_debtors_rich`، `sanad_statement`، `is_precautionary`) تُعبَّأ الآن
  لـ `templateCode` بالقيمتين `"001"` و`"002"` (مع بقاء المفاتيح القديمة مُعبَّأة كما هي).
- `backend/src/DocGenerator.Application/Rendering/DocumentPartyFormatter.cs`: `BuildDebtorLines` يحسب
  `omitAddresses = ContractTypeCatalog.IsPrecautionary(doc.ContractTypeSelector)` ويمرّره إلى بناء سطور
  المقترض/الكفيل/الوريث؛ عند `true` تُحذف عبارات العنوان/الموطن المختار/الوكيل القانوني للشخص الطبيعي والاعتباري
  ولممثلي الورثة، وتبقى الأسماء وعبارات التمثيل وصفة الإرث. غير الاحتياطي (مصرفي/عادي) بلا تغيير.
- الاختبارات:
  - `backend/tests/DocGenerator.Application.Tests/RecordTemplateContractTests.cs` (جديد، 9 اختبارات):
    عقد المفاتيح بالضبط، الصورة/text-box والربط بالفقر، التصيير للمصرفي/العادي/الاحتياطي، التحقق من OOXML
    (`OpenXmlValidator`) للفروع الثلاثة، والقراءة عبر `WordprocessingDocument`.
  - `backend/tests/DocGenerator.Application.Tests/DocumentPartyFormatterTests.cs`: اختبارات الاحتياطي
    (طبيعي/اعتباري/ممثل ولي/وصي/قيم/كفيل/ورثة) واستبعاد العناوين، وبقاء العناوين للمصرفي/العادي.
  - `backend/tests/DocGenerator.Application.Tests/DocumentContextBuilderTests.cs`: اختبار
    `BuildContext_002_Precautionary_Record_SetsStructuredKeysAndOmitsAddresses`.
  - `backend/tests/DocGenerator.Api.Tests/WordGenerationIntegrationTests.cs`: اختبارا تكامل
    `template=002` (مصرفي + احتياطي) (PostgresFact — متخطّيان محليًا لغياب PostgreSQL).
    اختبار المصرفي ينشئ مستندًا مستقلًا يرسل `contractDate = "1/8/2026"` و`applicantPublicEntities`
    المهيكلة مع `applicant` قديم مضلِّل، ويتحقق من ظهور المسار المهيكل (`المدير العام إضافة لوظيفته،
    تمثله إدارة قضايا الدولة`) وغياب النص القديم و`فرع المزة`، ومن صيغة السند
    `تعهد رقم 12/2024 تاريخ 1/8/2026`.
- التوثيق: `docs/WORD_TEMPLATES_GUIDE.md` (المفاتيح المشتركة لـ `001`/`002`، قاعدة الاحتياطي، خاص `002`)
  و`docs/PLAN-word-templates-restructure.md` (تحديث الحالة).

## 3) التحقق (أوامر ونتائج فعلية)

| البند | الأمر | النتيجة | التصنيف |
|---|---|---|---|
| بناء الخلفية | `dotnet build DocGenerator.sln --nologo -v q -warnaserror` | `0 Warning(s), 0 Error(s)` | **مثبت** |
| التنسيق | `dotnet format DocGenerator.sln --verify-no-changes --no-restore` | رمز خروج `0` | **مثبت** |
| المعمارية | `dotnet test tests/DocGenerator.Architecture.Tests/... --no-build` | `44` ناجح، `0` فاشل | **مثبت** |
| اختبارات التطبيق (كاملة) | `dotnet test tests/DocGenerator.Application.Tests/... --no-build` | `1270` ناجح، `1759` متخطّى، `0` فاشل | **مثبت** |
| اختبارات API (كاملة) | `dotnet test tests/DocGenerator.Api.Tests/... --no-build` | `959` ناجح، `667` متخطّى، `0` فاشل | **مثبت** |
| الاختبارات المستهدفة | `--filter "FullyQualifiedName~RecordTemplate\|~SummonTemplate\|~DocumentPartyFormatterTests\|~DocumentContextBuilderTests\|~OperationalTemplatesSmokeTests"` | `70` ناجح، `47` متخطّى، `0` فاشل | **مثبت** |
| Lint الواجهة | `npx oxlint src scripts` | رمز خروج `0` (تحذيرات قائمة فقط) | **مثبت** |
| Typecheck | `npx tsc -b` | رمز خروج `0` | **مثبت** |
| اختبارات الواجهة | `npx vitest run` | `1` فشل مؤقت في `src/App.test.tsx:115` (مهلة أول تركيب) من `2528`؛ إعادة `npx vitest run src/App.test.tsx --testTimeout=120000` ⇒ `206` ناجح | **مثبت** |
| بناء الواجهة | `npm run build` | نجح (`built in 2.81s`) | **مثبت** |
| CSP guard | `npm run guard` | `csp-guard: نظيف — 103 ملفًا` | **مثبت** |
| OpenAPI | `npm run generate:api` ثم `git diff --exit-code -- src/api/generated.ts` | `0` (لا فرق؛ أُعيدت نسخة العمل لاختلاف CRLF فقط) | **مثبت** |
| الحراس | `subhead` · `determinism` · `migration-watchlist` · `migration-safety` · `secrets` · `postgres-suite --self-test` | كلها `0` | **مثبت** |
| التدقيق | `dependency-audit --self-test` · `dependency-audit` · `npm-audit-guard --self-test` · `npm-audit-guard` | كلها نظيفة (`0` High/Critical) | **مثبت** |
| حارس الهجرات | `dotnet ef migrations has-pending-model-changes --context DocGeneratorPostgresDbContext` | `No changes have been made to the model` | **مثبت** |
| حارس التصميم | `node frontend/scripts/design-impact-guard.mjs` | ناجح — لا تغيير واجهة | **مثبت** |

**ملاحظات:** لا هجرات EF جديدة ولا تغيير في عقود `DTO`/الصلاحيات/نقطة النهاية. اختبارات `PostgresFact`
متخطّاة محليًا لعدم توفر PostgreSQL؛ تُنفَّذ في بوابة `backend-postgres` على CI. لم يُجرَ فحص بصري في
Microsoft Word محليًا (غير متوفر)؛ التحقق بنيوي/OOXML فقط.

## 4) فحوص الطفرات

| # | الطفرة (ثم أُعيدت فورًا) | الاختبار | النتيجة | التصنيف |
|---|---|---|---|---|
| M1 | `templateCode is "001" or "002"` ← `templateCode == "001"` | `--filter "FullyQualifiedName~RecordTemplate"` | `Failed: 7, Passed: 2, Total: 9` (استثناء `applicant_parties` غير معرّف) | **مثبت** |
| M2 | `var omitAddresses = ContractTypeCatalog.IsPrecautionary(...)` ← `false` | `DocumentPartyFormatterTests` + `RecordTemplate_Precautionary` | `Failed: 8, Passed: 44, Total: 52` | **مثبت** |
| M3 | استبدال `{{contain}}` بـ `{{court}}` داخل `record.docx` | `RecordTemplateContractTests` | `Failed: 5, Passed: 4, Total: 9` | **مثبت** |

- تحقق الاستعادة: `record.docx` بعد الاستعادة `SHA-256 = 4E1DA495B630FACC402BBD0547FDADA37308CBCA3EAFF48DD8A2A22F4889570C`
  (مطابق لما قبل الطفرة)، والاختبارات المستهدفة `70` ناجح بعد إعادة البناء.

## 5) المراجعة المستقلة

- أُجريت مراجعة مستقلة **قراءة فقط** بجلسة/وكيل منفصل على فرق الفرع قبل الالتزام، ولم يُعدَّل أي ملف
  من شجرة العمل بواسطتها.
- **الحكم الأول:** `BLOCK` — السبب الوحيد: اختبار التكامل الجديد `Generate_Record_Banking_...` كان
  يستخدم `CreateFullDocumentAsync` التي لا ترسل `contractDate`، بينما كان التوقع يشترط
  «تعهد رقم 12/2024 تاريخ 1/8/2026»؛ أي أن الاختبار كان سيفشل في بوابة `backend-postgres` رغم
  تخطّيه محليًا.
- **الإصلاح:** أُعيد بناء الاختبار بطلب إنشاء مستقل يرسل `contractDate = "1/8/2026"` و
  `applicantPublicEntities` مهيكلة مع `applicant` قديم مضلِّل، وأُضيفت توكيدات المسار المهيكل وغياب
  الفرع/النص القديم وصيغة السند الكاملة، وحُدِّث سطر المرحلة 4 في `docs/PLAN-word-templates-restructure.md`.
- **إعادة التقييم:** `APPROVE WITH FOLLOW-UP`؛ أُزيل الحاجب، وثبت بالقراءة/التشغيل أن الطلب يمرّ
  تحقق الإنشاء، وأن الجهة المهيكلة تتغلب على النص القديم (`DocumentUpsertMapper.cs:281-289` و
  `DocumentPartyFormatter.cs:21-44`)، وأن الاختبارات القائمة غير متأثرة، وأن `record.docx` التشغيلي
  ببصمة `4E1DA495…4889570C` والمرجعي غير متتبع/غير معدّل.
- **بنود المتابعة:**
  1. تحديث هذا التدقيق بنتيجة المراجعة — أُنجز في هذا القسم.
  2. تشغيل اختبارات `PostgresFact` فعليًا في بوابة `backend-postgres` على CI: نجاحها **غير مثبت محليًا**
     (متخطّاة لغياب PostgreSQL) ويُثبَت في الـ`PR` قبل الدمج/الإصدار وفق قاعدة الفرع.
- بعد خضرة `backend-postgres` وتوثيقها يُرفع الحكم إلى `APPROVE`.

## 6) ملحق CI — 2026-12-27

- **أول تشغيل لـ`backend-postgres` على الـ`PR #525`: `FAILURE`** — اختبار واحد:
  `DocumentContextBuilderTests.BuildContext_002_Precautionary_Record_SetsStructuredKeysAndOmitsAddresses`
  (شغّله `PostgresFact`، بينما كان متخطّى محليًا). الخطأ الحرفي من السجل:
  `23514: new row for relation "Documents" violates check constraint "CK_Documents_PrecautionarySelector_RequiresType"`.
  السبب: صف الاختبار يضع `ContractTypeSelector = "احتياطي"` بلا `PrecautionaryType`، والقيد
  `CK_Documents_PrecautionarySelector_RequiresType` (هجرة `AddPrecautionarySeizureFields`) يفرض
  إرسال `PrecautionaryType` مع الاختيار الاحتياطي؛ والاختبار المماثل لـ`001` يضع `PrecautionaryType = "مصرفي"`.
- **الإصلاح:** `ccddaab0` — إضافة `PrecautionaryType = "مصرفي"` إلى صف الاختبار في
  `backend/tests/DocGenerator.Application.Tests/DocumentContextBuilderTests.cs` فقط (لا تغيير إنتاجي،
  ولا هجرة، ولا تغيير في عقد `DTO`). القيمة داخل القيد `CK_Documents_PrecautionaryType_Valid`
  (`"مصرفي"`/`"عادي"`). تحقق محلي: البناء `0 Warning(s), 0 Error(s)`، `dotnet format` رمز `0`،
  الاختبارات المتأثرة متخطّاة محليًا لغياب PostgreSQL.
- **إعادة تشغيل CI على `ccddaab0`:** التشغيل `51940495903` (و`51940495904` لـSecurity/CodeQL)
  **كل البوابات خضراء**: `backend` · `backend-postgres` (19m35s — يشمل الاختبار المذكور والاختبارين
  التكامليين `template=002`) · `frontend` · `guards` · `audit` · `migration-guard` · `e2e` ·
  `CodeQL` · `Dependency review`. التصنيف: **مثبت** (سجل `gh pr checks 525` وحالة التشغيل).
- **بند المتابعة 2 أُغلق:** اختبارات `PostgresFact` الجديدة نُفِّذت فعليًا ونجحت على PostgreSQL في
  `backend-postgres` (CI). التصنيف: **مثبت**.
- **إعادة تقييم المراجعة المستقلة:** `APPROVE` (بعد التحقق من الإصلاح وسجل CI والتحديثات).
