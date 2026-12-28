# 492 — إعادة هيكلة قالب قرار حجز المنظومة (`004 seizure`) — 2026-12-27

- **التاريخ:** 2026-12-27
- **الفرع:** `feature/word-template-seizure` من `master` (`b1a45a5c`)
- **النطاق:** استبدال القالب التشغيلي `backend/src/DocGenerator.Api/WordTemplates/Seizure.docx`
  بقالب مُعاد بناؤه من المرجع `word templeats/Seizure.docx` (رسالة إلى «منظومة الحجز الاحتياطي لدى
  وزارة العدل»)، وتفعيل عقده الجديد في باني السياق، وإزالة مفاتيحه القديمة، مع اختبارات عقد/تصيير
  وتحديث الوثائق.
- **مراجع:** `docs/WORD_TEMPLATES_GUIDE.md`، `docs/PLAN-word-templates-restructure.md`،
  `docs/audit/491-record-template-and-precautionary-address-rule-20261226.md`.

## 1) العقد الجديد المعتمد لقالب `004`

| المفتاح | الموضع في `Seizure.docx` | المصدر |
|---|---|---|
| `court` | 6 فقرات في `word/document.xml` (سطر «ع/ط السيد المحامي العام في …»، سطر «تسطير الكتاب…»، سطر العمل على تنفيذ القرار، خليتا جدول التوقيع، سطر «رئيس النيابة العامة في …») + `word/header1.xml` (مرتان) | المفتاح المشترك `Court` |
| `file_number` | سطر «بالملف التنفيذي رقم {{file_number}}» | `EffectiveFileIdentity.Number(doc, currentYear)` |
| `file_type` | سطر «ونوعه {{file_type}}» | `doc.FileType` |
| `file_year` | سطر «لعام {{file_year}}» | `EffectiveFileIdentity.Year(doc, currentYear)` |
| `applicant_parties` | سطر «والمتكون بين الجهة طالبة التنفيذ: {{applicant_parties}}» | `DocumentPartyFormatter.FormatApplicantParties` (الفرع المهيكل يشمل `004`) |
| `execution_debtors_names` | سطر «في مواجهة الجهة المنفذ ضدها: {{execution_debtors_names}}» | `DocumentPartyFormatter.FormatDebtorNames` (أسماء ثلاثية فقط مفصولة بـ «، ») |
| `seizure_date` | سطر «قررت رئاسة التنفيذ المدني في {{seizure_date}} تسطير…» | `(doc.SeizureDate ?? "").Trim()` (تاريخ فقط، فراغ عند الغياب) |
| `seizure_amount_words` | السطر نفسه «…وقدره {{seizure_amount_words}} مع توابعه القانونية» | `isOrdinary ? doc.InclusionAmountWords : doc.AmountWords` مشذّبًا (المصرفي `AmountWords`، العادي/الاحتياطي `InclusionAmountWords`) |

- **المفاتيح القديمة المُزالة:** `seizure_date{n}` و`court_with_prefix{n}` (`n = 1..50`) لم تعد تُولَّد
  في باني السياق ولا في القالب؛ `court_with_prefix` العام يبقى للقوالب الأخرى.
- **المرجع البنيوي المحفوظ:** 17 مدخل zip بنفس الترتيب، و16 مدخلًا غير `word/document.xml` مطابقة
  بايتًا ببايت للمرجع (`header1.xml`، `footer1.xml`، `word/_rels/header1.xml.rels`،
  `media/image1.png`، وغيرها)؛ المتن يحوي 17 فقرة مباشرة في `w:body` (10 منها بنص ظاهر) + جدول
  توقيع بصفّين + `sectPr`، ولا رموز `{{`/`}}`/`{%`/`%}` شاردة.
- **فرق إعادة البناء:** داخل `word/document.xml` دُمجت الـ runs في الفقرات المعدّلة (60 → 23) وأُزيلت
  12 علامة `w:proofErr` وبعض سمات `w:lang` عن الـ runs، وتغيّر حجم placeholder في الفقرتين 5 و7
  (36 بدل 28)؛ بقيت `pPr` للفقرات والجدول و`sectPr` كما هي. لا أثر وظيفي متوقع، والتحقق البصري في
  Microsoft Word غير متاح محليًا.

## 2) ما نُفّذ

- `backend/src/DocGenerator.Api/WordTemplates/Seizure.docx`: أُعيد بناؤه من المرجع ببصمة
  `SHA-256 = B2E7EA37CCC2D0C4FD123E67F0469FF473A3DE8E6843CE3A8D964A83DFC16CE4`
  (25,817 بايت)، بعد تطبيع التوكنات المشوّهة («اللاذقية»/«2026» المثبتتين) إلى المفاتيح أعلاه.
  المرجع `word templeats/Seizure.docx` (بصمة `01E86A90…ABBE830`، 28,745 بايت) بقي غير متتبع وغير معدّل.
- `backend/src/DocGenerator.Application/Rendering/DocumentTemplateKeys.cs`: إضافة الثوابت
  `FileNumber`، `FileType`، `FileYear`، `SeizureDate`، `SeizureAmountWords`، `ExecutionDebtorsNames`
  واستخدام الثوابت بدل النصوص الحرفية لمفاتيح الملف.
- `backend/src/DocGenerator.Application/Rendering/DocumentPartyFormatter.cs`: إضافة
  `FormatDebtorNames(doc, guarantors, heirs)` — تبني على `BuildDebtorLines` (المقترض ثم الكفلاء
  بترتيب أرقامهم والورثة في موضع مورثهم، بما فيهم ورثة الكفيل) وتأخذ `Name` المشذّب فقط وتتجاهل
  الفراغ وتفصل بـ «، ».
- `backend/src/DocGenerator.Application/Services/DocumentContextBuilder.Context.cs`: استبدال فرع
  `004` القديم (مفاتيح `seizure_date{n}`/`court_with_prefix{n}`) بثلاثة مفاتيح جديدة، وتوسيع فرع
  `applicant_parties` المهيكل ليشمل `004` (`"001" or "002" or "004"`).
- تنظيف متابعات المراجعة المستقلة:
  - حُذف `scripts/extend-seizure-template.ps1` (أداة قديمة كانت تستهدف القالب القديم ومفاتيحه
    `seizure_date{n}`/`court_with_prefix{n}`/`guarantor_4_name`، بلا أي مرجع آخر).
  - حُدّثت تعليقات قديمة كانت تشير إلى بنية `004` السابقة/سقفها:
    `DocumentContextBuilder.Context.cs` (تعليق الكفلاء)، `PartyLimitsCatalog.cs`،
    `frontend/src/components/form/documentFormConstants.ts` (تعليق فقط)، وتعليق اختبار
    `ManyGuarantors` في `DocumentContextBuilderTests.cs`. رافق تعديل الواجهة ملف أثر تصميم
    `docs/design/impacts/20261227-seizure-template-comment-cleanup.md` (تعليق فقط، بلا أثر بصري).
- الاختبارات:
  - `backend/tests/DocGenerator.Application.Tests/SeizureTemplateContractTests.cs` (جديد، 12 دالة
    / 14 حالة): مطابقة مجموعة المفاتيح بالضبط، حفظ البنية (صورة/ترويسة/فوتر/جدول/`sectPr`)، التصيير
    للمصرفي/العادي/الاحتياطي، الورثة في موضع المورث، الرجوع إلى `applicant` القديم، التاريخ/المبلغ
    الفارغان، تشذيب المبلغ، انعدام الجهة الطالبة والمنفذ عليهم معًا (فقرة فارغة فعلًا بلا نصوص
    بديلة)، تحقق `OpenXmlValidator` للفروع الثلاثة (بإصدار `Office2010` بسبب `tblLook` الحديث في
    المرجع)، وقراءة الناتج عبر `WordprocessingDocument`.
  - `backend/tests/DocGenerator.Application.Tests/DocumentContextBuilderTests.cs`: إعادة كتابة
    اختبارات `004`: `BuildContext_Seizure_SetsReferenceKeys`،
    `BuildContext_Seizure_GappedGuarantorNumbers_OmittedFromNames`،
    `BuildContext_Seizure_Ordinary_UsesInclusionAmountWords`، وتحديث
    `BuildContext_ManyGuarantors_FillsDynamicSlotsBeyondFive` (6 كفلاء)، مع تأكيد غياب المفاتيح
    القديمة (`seizure_date1`، `court_with_prefix1`، `seizure_date3`).
  - `backend/tests/DocGenerator.Application.Tests/DocumentPartyFormatterTests.cs`: أربعة اختبارات
    لـ `FormatDebtorNames` (ترتيب المقترض/الكفلاء وغياب العناوين، الورثة الصالحون يستبدلون المتوفى
    والوريث الفارغ يُتجاهل، ورثة الكفيل في موضع الكفيل، والحالة الفارغة).
  - `backend/tests/DocGenerator.Api.Tests/WordGenerationIntegrationTests.cs`: تحديث
    `Generate_SeizureTemplate_ReturnsValidDocxWithFilledPlaceholders` (PostgresFact) للتحقق من نص
    الرسالة الجديد: العنوان، `court`، رقم/نوع/سنة الملف، الجهة الطالبة (من `applicant` القديم عبر
    المسار البديل)، أسماء المنفذ عليهم، التاريخ، جدول التوقيع، وترويسة «دمشق»، وبقاء الصورة.
- التوثيق: `docs/WORD_TEMPLATES_GUIDE.md` (القسم الخاص بـ `004` وحالة OOXML) و
  `docs/PLAN-word-templates-restructure.md` (تحديث حالة المرحلة 3 وسطر المرحلة 4).

## 3) التحقق (أوامر ونتائج فعلية)

| البند | الأمر | النتيجة | التصنيف |
|---|---|---|---|
| بناء الخلفية | `dotnet build backend/DocGenerator.sln --no-restore --nologo -v q -warnaserror` | `0 Warning(s), 0 Error(s)` | **مثبت** |
| التنسيق | `dotnet format backend/DocGenerator.sln --verify-no-changes --no-restore` | رمز خروج `0` | **مثبت** |
| المعمارية | `dotnet test backend/tests/DocGenerator.Architecture.Tests/... --no-build` | `44` ناجح، `0` فاشل، `0` متخطّى | **مثبت** |
| اختبارات التطبيق (كاملة) | `dotnet test backend/tests/DocGenerator.Application.Tests/... --no-build` | `1288` ناجح، `1760` متخطّى، `0` فاشل | **مثبت** |
| اختبارات API (كاملة) | `dotnet test backend/tests/DocGenerator.Api.Tests/... --no-build` | `959` ناجح، `667` متخطّى، `0` فاشل | **مثبت** |
| اختبارات العقد + المنسّق | `--filter "FullyQualifiedName~SeizureTemplateContractTests\|FullyQualifiedName~DocumentPartyFormatterTests"` | `69` ناجح، `0` فاشل | **مثبت** |
| Lint الواجهة | `npx oxlint src scripts` | رمز خروج `0` (تحذيرات قائمة فقط) | **مثبت** |
| Typecheck | `npx tsc -b` | رمز خروج `0` | **مثبت** |
| اختبارات الواجهة | `npx vitest run` | `227` ملفًا / `2528` اختبارًا ناجحًا | **مثبت** |
| بناء الواجهة | `npm run build` | نجح (`built in 1.69s`) | **مثبت** |
| الحراس | `migration-watchlist-guard` · `migration-safety-guard` · `determinism-guard` · `dead-code-guard` · `subhead-guards` · `secrets-guard` · `design-impact-guard` · `design-guard` · `a11y-guard` · `module-size-guard` | كلها رمز خروج `0`؛ سجل الهجرات `18` مطبّقة | **مثبت** |

**ملاحظات:** لا هجرات EF جديدة ولا تغيير في `DTO`/الصلاحيات/نقاط النهاية. تعديل `frontend/` تعليق
فقط. اختبارات `PostgresFact` (منها اختبارات `004` في `DocumentContextBuilderTests` واختبار التكامل)
متخطّاة محليًا لعدم توفر PostgreSQL؛ تُنفَّذ في بوابة `backend-postgres` على CI. لم يُجرَ فحص بصري في
Microsoft Word محليًا (غير متوفر)؛ التحقق بنيوي/OOXML فقط.

## 4) فحوص الطفرات

| # | الطفرة (ثم أُعيدت فورًا) | الاختبار | النتيجة | التصنيف |
|---|---|---|---|---|
| M1 | فاصل `FormatDebtorNames`: `"، "` ← `"،"` | `SeizureTemplateContractTests` + `DocumentPartyFormatterTests` | `Failed: 5, Passed: 61, Total: 66` | **مثبت** |
| M2 | `seizure_amount_words`: إسقاط `isOrdinary ? InclusionAmountWords : AmountWords` ← `AmountWords` دائمًا | نفس المجموعة | `Failed: 2, Passed: 64, Total: 66` (العادي/الاحتياطي) | **مثبت** |
| M3 | إسقاط `.Trim()` عن `seizure_date` | نفس المجموعة | `Failed: 1, Passed: 65, Total: 66` (`BlankDateAndAmount`) | **مثبت** |
| M4 | تغيير ثابت `SeizureDate`: `"seizure_date"` ← `"seizure_dt"` | نفس المجموعة | فشل (منها `ContractKeys_AreExactlyTheSupportedSet`) | **مثبت** |
| M5 | إخراج `004` من فرع `applicant_parties` المهيكل (`"001" or "002"`) | نفس المجموعة | فشل اختبارات التصيير الثلاثة (المفتاح مفقود) | **مثبت** |
| M6 | حذف أحد `{{court}}` من `header1.xml` في نسخة البناء من القالب | `SeizureTemplateContractTests` (`--no-build`) | فشل (فقدان أحد التوكنين) | **مثبت** |
| M7 | `FormatDebtorNames`: تمرير `null` بدل `heirs` إلى `BuildDebtorLines` | نفس المجموعة (69) | `Failed: 3, Passed: 66, Total: 69` (منها `DebtorNames_GuarantorHeirReplacesGuarantorAtSamePosition`) | **مثبت** |
| M8 | إسقاط `.Trim()` عن `seizure_amount_words` | نفس المجموعة (69) | `Failed: 1, Passed: 68, Total: 69` (`AmountWords_TrimmedAroundAmount`) | **مثبت** |
| M9 | إضافة بديل «—» عند غياب الجهة الطالبة (`doc.Applicant ?? "—"`) | نفس المجموعة (69) | `Failed: 1, Passed: 68, Total: 69` (`NoApplicantNoDebtors_RendersBlankWithoutErrors`) | **مثبت** |
| M10 | إضافة نص بديل «غير محدد» عند فراغ `execution_debtors_names` | نفس المجموعة (69) | `Failed: 1, Passed: 68, Total: 69` (`NoApplicantNoDebtors_RendersBlankWithoutErrors`) | **مثبت** |

- تحقق الاستعادة: `Seizure.docx` بعد الاستعادة ببصمة
  `B2E7EA37CCC2D0C4FD123E67F0469FF473A3DE8E6843CE3A8D964A83DFC16CE4` في المصدر وفي نسخة البناء،
  والاختبارات المستهدفة `69` ناجحة بعد إعادة البناء.

## 5) المراجعة المستقلة

- أُجريت مراجعة مستقلة **قراءة فقط** بجلسة/وكيل منفصل (`ses_d49eddc54ffefmdBsMT9jaobaj`) على فرق
  الفرع قبل الالتزام، ولم يُعدَّل أي ملف من شجرة العمل بواسطتها (ولا مسّ بالمرجع غير المتتبع).
  تحققت الجلسة من: بصمة القالب وتطابق 16 مدخلًا مع المرجع، مفاتيح القالب (8 بالضبط)، صحة
  `FormatDebtorNames` واختيار المبلغ حسب الفرع، بناء الحل والاختبارات (`66` ناجحًا وقتها)،
  وتحليل مسار اختبار التكامل وغياب الهجرات.
- **الحكم الأول:** `APPROVE WITH FOLLOW-UP` — لا عيب وظيفي مانع ظاهر، مع بنود متابعة موثّقة:
  1. `scripts/extend-seizure-template.ps1` أداة قديمة تستهدف القالب السابق ومفاتيحه القديمة.
  2. تعليقات قديمة تشير إلى بنية `004` السابقة/سقفها (`DocumentContextBuilder.Context.cs`،
     `PartyLimitsCatalog.cs`، `documentFormConstants.ts`، تعليق اختبار `ManyGuarantors`).
  3. تصحيح أرقام/مواضع الفقرات في هذه الوثيقة وعدد فقرات المتن وذكر «تحديث قائمة القوالب».
  4. (اختياري) فحص بصري في Word + اختبارات صغيرة إضافية (وريث الكفيل في `FormatDebtorNames`،
     تشذيب المبلغ، حالة غياب الجهة الطالبة والمنفذ عليهم معًا).
- **الإصلاحات المنفَّذة:**
  1. حُذف `scripts/extend-seizure-template.ps1` بـ`git rm` (لا مرجع له في المستودع).
  2. حُدّثت التعليقات الأربعة المذكورة (لا تغيير سلوكي).
  3. صُحّح هذا القسم/الوثيقة (المواضع الوصفية للمفاتيح، 17 فقرة مباشرة في `w:body` منها 10 بنص
     ظاهر، وإزالة ذكر تعديل جدول القوالب الذي لم يحدث).
  4. أُضيفت ثلاثة اختبارات (`DebtorNames_GuarantorHeirReplacesGuarantorAtSamePosition`،
     `SeizureTemplate_AmountWords_TrimmedAroundAmount`،
     `SeizureTemplate_NoApplicantNoDebtors_RendersBlankWithoutErrors`) وطفراتها M7–M10 كلها قُتلت.
     ملاحظة الملفات المركّبة (دمج runs/إزالة `proofErr`) موثّقة في §1؛ الفحص البصري في Word يبقى غير
     متاح محليًا (غير مثبت) وليس مانعًا.
- **إعادة التقييم:** `APPROVE WITH FOLLOW-UP` — تحققت الجلسة المستقلة (`ses_d49eddc54ffefmdBsMT9jaobaj`)
  من الإصلاحات فعليًا: حذف الأداة، التعليقات الأربعة، تصحيح الوثيقة، الاختبارات الثلاثة الجديدة،
  واجتياز `69` اختبارًا (`Failed: 0, Passed: 69`)، وثبات بصمة القالب (`B2E7…6CE4`) والمرجع
  (`01E8…E830`) ونسخة البناء. بند المتابعة الوحيد المتبقي كان تحديث هذا السطر بنتيجة المراجعة،
  وهو ما أُنجز هنا. يبقى خارج القدرة المحلية: تشغيل اختبارات `PostgresFact` (ومنها اختبار تكامل
  `004` واختبارات باني السياق) على بوابة `backend-postgres` في CI، والفحص البصري في Word — وكلاهما
  **غير مثبت** محليًا ولا يغيّر الحكم.

## 6) ملحق CI — 2026-12-27/28

- **المحاولة الأولى** (الالتزام `c6341cfc`): التشغيل `52067748545` (CI) و`52067748582` (Security).
  فشل `guards` خلال `13s` في الخطوة «Frontend design impact guard» (job `160995222305`) لأن تعديل
  التعليق في `frontend/src/components/form/documentFormConstants.ts` يُعدّ تغيير واجهة عند الحارس
  (`design-impact-guard` يتطلب ملف أثر تصميم في التغيير نفسه). أُصلح في الالتزام `486b0175` بإضافة
  `docs/design/impacts/20261227-seizure-template-comment-cleanup.md`، وتحققت الحراس المعنية محليًا
  (`design-impact-guard` · `design-guard` · `a11y-guard` · `module-size-guard` رمز خروج `0`).
  (**مثبت**)
- **المحاولة الثانية** (الالتزام `486b0175`): التشغيل `52067890793` (CI) — `audit` `57s`،
  `backend` `2m18s`، `backend-postgres` `21m9s`، `e2e` `4m17s`، `frontend` `1m46s`، `guards` `21s`،
  `migration-guard` `57s` — كلها `pass`؛ والتشغيل `52067890796` (Security) — `CodeQL (csharp)` `4m31s`،
  `CodeQL (javascript-typescript)` `1m25s`، `Dependency review (PR)` `7s` — كلها `pass`؛ وفحص `CodeQL`
  الإضافي `pass`. حالة الدمج على `486b0175`: `mergeStateStatus = CLEAN` وكل الفحوص `SUCCESS`
  (`gh pr view 526`). (**مثبت**)
- **دليل `backend-postgres` (`52067890793`، job `160995767979`):** نجحت اختبارات `PostgresFact` فعليًا:
  - `DocGenerator.Api.Tests.WordGenerationIntegrationTests.Generate_SeizureTemplate_ReturnsValidDocxWithFilledPlaceholders`
    (`[188 ms]`).
  - `DocumentContextBuilderTests.BuildContext_Seizure_SetsReferenceKeys`،
    `BuildContext_Seizure_GappedGuarantorNumbers_OmittedFromNames`،
    `BuildContext_Seizure_Ordinary_UsesInclusionAmountWords`،
    `BuildContext_ManyGuarantors_FillsDynamicSlotsBeyondFive`.
  - المجموعات: `DocGenerator.Application.Tests` `3150/3150` ناجح (`11.8 min`)، و`DocGenerator.Api.Tests`
    `1667/1667` ناجح (`7.15 min`) + `5/5` لمجموعة `Sequential`. (**مثبت** من سجل المهمة)
- **رفع الحكم:** استُوفي شرط المراجعة المستقلة المتبقي (توثيق نتائج CI)، والحكم النهائي `APPROVE`.
  لا هجرات EF في هذا التغيير، ولا يلزم `dotnet ef database update`.
