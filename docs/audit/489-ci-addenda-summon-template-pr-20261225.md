# `489` — ملحق CI لـ `PR #523`: حارس أثر التصميم، قيد النوع الاحتياطي، واستخراج نص XML في اختبار التكامل — 2026-12-25

- **التاريخ:** 2026-12-25
- **الفرع:** `feature/word-templates-restructure` (يحدّث `PR #523`)
- **النطاق:** إصلاحات اختبارية/توثيقية ظهرت في CI بعد `2763e14c`؛ لا تغيير في كود الإنتاج ولا هجرات.
- **مراجع:** `docs/audit/487-heir-capacity-two-states-20261224.md`، `docs/audit/488-sanad-wording-approved-and-summon-render-validation-20261224.md`.

## 1) `guards`: ملف أثر التصميم

- **السبب (مثبت):** `node frontend/scripts/design-impact-guard.mjs` على `DESIGN_IMPACT_BASE=e72e031c…` فشل:
  `تغيير الواجهة (4 ملفًا) يتطلب تحديث/إضافة ملف أثر تحت docs/design/impacts/ في نفس التغيير.`
- **الإصلاح (مثبت):** أُضيف `docs/design/impacts/20261224-heir-capacity-two-states.md` (الأقسام الأربعة الإلزامية) في الالتزام `3bb0c289`.
- **التحقق (مثبت):** `DESIGN_IMPACT_BASE=origin/master node frontend/scripts/design-impact-guard.mjs` ⇒
  `design-impact-guard: ناجح — 4 ملف واجهة معه ملف أثر تصميم محدَّث`، و`guards` أخضر في تشغيل CI `51760628164`.

## 2) `backend-postgres`: قيد `CK_Documents_PrecautionarySelector_RequiresType`

- **السبب (مثبت):** في تشغيل CI `51760628164` فشل اختبار
  `DocumentContextBuilderTests.BuildContext_001_Precautionary_SetsFlagAndDecisionSanadWithoutLawsuitBase`
  أثناء الإدراج في PostgreSQL: `23514: new row for relation "Documents" violates check constraint
  "CK_Documents_PrecautionarySelector_RequiresType"` لأن الكيان الاختباري كان يضبط
  `ContractTypeSelector = "احتياطي"` دون `PrecautionaryType`.
- **الإصلاح (مثبت):** أُضيف `PrecautionaryType = "مصرفي"` إلى الكيان في الاختبار (الالتزام `3f290b03`)،
  وهو ما يفرضه القيد نفسه على أي سند احتياطي.
- **التحقق (مثبت جزئيًا):** البناء المحلي نجح، وتشغيل الاختبار محليًا بدونه `DOCGEN_TEST_POSTGRES`
  يُظهر `Skipped: 46`؛ الحكم النهائي من `backend-postgres` في CI.

## 3) `backend-postgres`: فشل `Generate_Summon_Precautionary_RendersArticle320Branch`

- **السبب (مثبت من سجل CI `51762202521`):** الفشل الوحيد في التشغيل كان:
  `Assert.Contains() Failure: Sub-string not found` عند
  `WordGenerationIntegrationTests.cs:512` للعبارة `بإلقاء الحجز الاحتياطي`.
  السبب أن قالب `summon.docx` (المأخوذ من المرجع) يقسم العبارة داخل الفقرة إلى run‑ين:
  `… بإلقاء الحجز ` ثم `الاحتياطي …`، والاختبار كان يبحث في XML الخام بدل النص المرئي.
- **الدليل (مثبت):** فحص المخرجات المحفوظة في `artifacts/word-samples/summon-001-precautionary.docx`
  أظهر `raw=False` و`text=True` للعبارة، بينما بقية الفروع `raw=False text=False`؛ والقالب نفسه
  يحوي `<w:t>… بإلقاء الحجز </w:t><w:t>الاحتياطي</w:t>`.
- **الإصلاح (مثبت):** أُضيف مساعد `ExtractDocumentText(string xml)` (يجمع `<w:t>` لكل `<w:p>`
  بفاصل أسطر) في `WordGenerationIntegrationTests.cs`، ونُقلت تأكيدات المحتوى في اختباري
  `Generate_Summon_Banking_UsesStructuredKeysAndRegularBranch` و
  `Generate_Summon_Precautionary_RendersArticle320Branch` لتفحص النص المستخرج، مع إبقاء فحوص
  علامات القوالب (`{{`، `}}`، `{%`) على XML الخام.
- **التحقق (مثبت):** `dotnet build tests\DocGenerator.Api.Tests\DocGenerator.Api.Tests.csproj`
  ⇒ `0 Warning(s), 0 Error(s)`؛ `dotnet format DocGenerator.sln --verify-no-changes --no-restore`
  ⇒ نظيف؛ تشغيل الاختبارات محليًا بدونه PostgreSQL ⇒ `Skipped: 18`. التحقق الفعلي للاختبارين
  يجري في `backend-postgres` بالـ CI.

## 4) بنود مفتوحة

- `backend-postgres` و`CodeQL (csharp)` و`Dependency review` بعد التشغيل الجديد قيد الانتظار.
- لا تغيير في كود الإنتاج ولا في الهجرات؛ حالة الهجرات تبقى 18 مطبّقة و0 معلّقة.
