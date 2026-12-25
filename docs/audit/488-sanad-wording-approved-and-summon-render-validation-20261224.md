# `488` — إقرار المالك صياغة السند + التحقق من سلامة المستندات المولدة (ملحق على `486` و`487`) — 2026-12-24

- **التاريخ:** 2026-12-24
- **الفرع:** `feature/word-templates-restructure` (يحدّث `PR #523`)
- **النطاق:** إقرار المالك لصياغة السند التنفيذي كما هي، توليد مستندات `001` فعلية للفروع الثلاثة، والتحقق من سلامة OOXML ومحتواها، وإضافة اختبار انحدار دائم.
- **مراجع:** `docs/audit/486-word-templates-summon-review-20261224.md`، `docs/audit/487-heir-capacity-two-states-20261224.md`.

## 1) قرار المالك: صياغة السند التنفيذي

- أقرّ المالك الصياغة الحالية المنفَّذة في `DocumentStatementFormatter.BuildSanadStatement` دون تعديل على كود الإنتاج:
  - المصرفي: `{نوع العقد} رقم {رقم العقد} تاريخ {تاريخ العقد}`.
  - العادي/الاحتياطي: `قرار {المحكمة} رقم {رقم القرار} تاريخ {تاريخ القرار}` (بادئة «قرار » مرة واحدة).
  - لا تُدرَج صيغة الحجز ولا رقم أساس الدعوى في نص السند.
- يغلق هذا الملحق بند «الصياغة القانونية للسند» المفتوح في `487` §5 دون تعديل اللقطة المجمَّدة `487`.
- التحديثات التوثيقية: `docs/PLAN-word-templates-restructure.md` §8 (البند 6 مشطوب ومُثبَت بالقرار) و`docs/WORD_TEMPLATES_GUIDE.md` §6 (مفتاح `sanad_statement`).

## 2) التوليد الفعلي للمستندات (قبل أي نشر)

- وُلِّدت ثلاثة مستندات `001` عبر مسار الإنتاج الفعلي: `DocumentContextBuilder.BuildContext(doc, "001")` ثم `WordTemplateRenderer.RenderAsync(context, "001")`، بدون سياق يدوي.
- سيناريو الاختبار: محكمة دمشق، محامٍ، جهة طالبة مهيكلة (`ApplicantPublicEntities` مع `CitationFormula = add-to-job`)، مقترض له وارثان بالصفتين (`إضافة لتركة` و`أصالة وإضافة`) أحدهما له ممثل شرعي (`قيم` + وكيل قانوني)، وكفيل له وارث بقيمة قديمة `أصالة` لاختبار التطبيع الفعلي.
- مخرجات جاهزة للفحص البصري في `artifacts/word-samples/` (مجلد مستثنى من Git):
  - `summon-001-banking.docx` (`73129` بايت): سند `تعهد رقم 12/2024 تاريخ 1/8/2026`، `contain` «التزام الجهة المنفذ عليها بدفع مبلغ خمسمئة ألف ليرة سورية مع توابعه القانونية»، فرع المواد 275/276/289.
  - `summon-001-ordinary.docx` (`73161` بايت): سند `قرار محكمة البداية المدنية رقم 55 تاريخ 1/8/2026`، و`contain` من حقول الإدراج، فرع المواد 275/276/289.
  - `summon-001-precautionary.docx` (`72741` بايت): سند `قرار محكمة البداية المدنية المصرفية رقم 55 تاريخ 2/2/2026`، فرع المادة 320 والحجز الاحتياطي دون المواد 275/289.
- نص المخرج (تحقق منه عبر `python-docx`):
  - سطور المنفذ عليهم: `علي محمد أحمد إضافة لتركة مورثه أحمد خالد الخطيب، عنوانه المزة`، `محمد علي مصطفى أصالة عن نفسه وإضافة لتركة مورثه أحمد خالد الخطيب، يمثله القيم عليه سمير يحيى الخالد، وكيله القانوني المحامي سامر`، `ليلى حسن العلي إضافة لتركة مورثه سمير حسن العلي، عنوانه حلب` — القيمة القديمة `أصالة` ظهرت `إضافة لتركة`.
  - الجهة الطالبة: `المدير العام للمصرف التجاري السوري إضافة لوظيفته، تمثله إدارة قضايا الدولة`.
  - السطر التاريخي اليدوي `التاريخ: ...........................................` بقي كما هو، ومربعا النص يحويان `محامي الدولة:المحامي أحمد`.
- تقرير النص الكامل: `artifacts/word-samples/summon-text-dump.txt`.

## 3) نتائج التحقق من السلامة

- `OpenXmlValidator` (من `DocumentFormat.OpenXml`): **0 أخطاء** للمستندات الثلاثة (`banking` / `ordinary` / `precautionary`) وللقالب `summon.docx`. التقرير: `artifacts/word-samples/summon-validation-report.txt`.
- فحص ZIP: `testzip` سليم (CRC OK) للمستندات الثلاثة؛ كل منها **21** جزءًا، وجميع أجزاء XML تُحلَّل بنجاح، ولا توجد بقايا `{{` أو `}}` أو `{%` أو `%}`.
- فحص البنية: عدد فقرات `python-docx` = 23 / 23 / 21؛ `textbox_count = 2` لكل مستند وقيمة المحامي ظاهرة فيهما؛ `leftover_markers = []`.
- فحص التنسيق: أسماء المنفذ عليهم في runs منفصلة عريضة (`w:b`) وRTL (`w:rtl`)، مع `<w:br/>` بين السطور؛ النمط الافتراضي `Normal` يحمل `<w:bidi/>`؛ جزء التذييل `word/footer1.xml` موجود. التفاصيل: `artifacts/word-samples/summon-deep-check.txt`.

## 4) اختبار انحدار دائم

- أُضيف في `backend/tests/DocGenerator.Application.Tests/SummonTemplateContractTests.cs` اختبار:
  `SummonTemplate_AllBranches_OutputPassesOpenXmlValidation` (نظرية `[Theory]` بثلاث حالات: `مصرفي` / `عادي` / `احتياطي`) يفتح مخرج كل فرع بـ `WordprocessingDocument` ويتحقق أن `OpenXmlValidator().Validate(doc)` بلا أخطاء.
- الاختبار يفشل عند إدخال أي عنصر OOXML غير صالح في المخرج (انظر الطفرة أدناه)، ولا يحتوي أي ملفات توليد مؤقتة (حُذف مولّد العينة المؤقت بعد الاستخدام).

## 5) الطفرة الفعلية ونتائج الأوامر

| الخطوة | الأمر/الإجراء | النتيجة الفعلية |
|---|---|---|
| طفرة | إضافة `clone.Add(new XElement(W + "bogus"));` في `WordTemplateRenderer.CreateValueRun` | — |
| اختبار الطفرة | `dotnet test ... --filter "FullyQualifiedName~SummonTemplate_AllBranches_OutputPassesOpenXmlValidation"` | `Failed: 3, Passed: 0, Skipped: 0, Total: 3` |
| إعادة الكود | حذف السطر والتحقق بـ `git diff --exit-code -- backend/src/DocGenerator.Application/Services/WordTemplateRenderer.cs` | الملف نظيف |
| الاختبار المستهدف | `dotnet test ... --filter "FullyQualifiedName~SummonTemplateContractTests"` | `Passed: 9, Failed: 0` |
| الحزمة الكاملة | `dotnet test tests\DocGenerator.Application.Tests\DocGenerator.Application.Tests.csproj --nologo -v minimal` | `Passed: 1252, Skipped: 1758, Failed: 0` |
| فحوص النظافة | `git diff --check` و`rg "false &&" backend/src frontend/src` | لا نتائج (المطابقتان الوحيدتان لكلمة `bogus` في `frontend` نصّ اختبار مقصود) |

## 6) غير مثبت محليًا / بنود مفتوحة

- **الفحص البصري في Microsoft Word:** لم يُجرَ محليًا لعدم توفر Word/LibreOffice؛ التحقق أعلاه بنيوي/OOXML/نصي. يلزم فتح الملفات في `artifacts/word-samples/` على جهاز فيه Word للتحقق من التقسيم الصفحي والخطوط ومربعات النص.
- **بوابات CI:** `PostgreSQL`/`Api` وفحوص `frontend` ليست جزءًا من هذا الملحق؛ تبقى مطلوبة قبل الدمج حسب قواعد الفرع.
- **القالب التالي:** `word templeats/record.docx` موجود غير متتبع في مساحة العمل وبانتظار قرار المالك بالبدء به.
- **ملاحظة توافق قديمة (خارج نطاق هذا الملحق):** صياغة `contain` للعادي تدمج حقلي الإدراج بالصيغة الحالية `{InclusionText} و دفع مبلغ {InclusionAmountWords} …`؛ لم تُغيَّر هنا حفاظًا على نطاق إقرار صياغة السند.
