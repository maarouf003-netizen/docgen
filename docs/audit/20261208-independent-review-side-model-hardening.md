# مراجعة مستقلة — `refactor/side-model-hardening` (توحيد نموذج الصفات)

> **التاريخ:** 2026-12-08 · **المراجع:** جلسة مراجعة مستقلة (ليست جلسة الكاتب) · **الطبيعة:** قراءة فقط +
> طفرات مؤقتة أُرجعت.
> **النطاق:** `git diff master..HEAD` — الفرع `refactor/side-model-hardening`، القاعدة `master`
> (`51b6387a`)، الرأس `f09053c3` (التزام واحد).
> **حجم الفرق:** 24 ملفًا، **+956/−118** (`git diff --stat master..HEAD`).
> **لا أسرار** في هذا التقرير.

---

## 1) سرد الفرق — مطابقة المزعوم

| # | الادعاء | الوسم | الدليل |
|---|---|---|---|
| 1 | `DocumentSidePredicates.cs` جديد بمصفوفتين: `ApplicantFamily` (applicant+intervener+restoration) و`ApplicantOrRestoration` (applicant+restoration) | **مثبت** | قراءة الملف (سطور 21–33)؛ `rg` على `Archive.cs`/`Search.cs` يعيد **صفر** مقارنات صريحة لـ`Applicant`/`Intervener`/`Restoration` بعد التعديل |
| 2 | استُبدلت **4 مواضع ثلاثية** بـ`ApplicantFamily`: `Archive.cs` ×3 + `Search.cs` ×1 | **مثبت** | `git diff`: `Archive.cs:110,172,316` و`Search.cs:318`؛ `rg -n "GeneralEntitySideCatalog\.(Applicant\|Intervener\|Restoration)"` داخل الملفين = لا نتائج |
| 3 | الموضع الخامس في `Archive.cs` (كان 426) **ثنائي** عمدًا («محال الى البداية») → `ApplicantOrRestoration` **بلا** `Intervener` | **مثبت** | قراءة `BuildReferredToStartQuery` (`Archive.cs:408–431`): الشرط الحالي `ApplicantOrRestoration.Contains(...) && ExecStatus == ReferredToStart`؛ النمط الأصلي في `master` كان `Applicant \|\| Restoration` فقط (ثنائي فعلًا) |
| 4 | `GeneralEntitySideProfile.cs` جديد: سجل قدرات + جدول صريح + `Of()` + `CoversAllSides()` | **مثبت** | قراءة الملف (84 سطرًا)؛ `dotnet test --filter GeneralEntitySideProfileTests` = 23/23 أخضر |
| 5 | الخريطة مستهلكة في `DocumentUpsertMapper` / `DocumentValidator` / `DocumentDelegationService.Helpers` / `DocumentsController.Generate` / `DocumentInterventionRules` | **مثبت** | `git diff` + قراءة المواضع الخمسة |
| 6 | تعديلات P2 الخلفية **محايدة سلوكيًا** (عدا البند 7) | **مثبت** (مطابقة شرط بشرط) + طفرات #6/#7/#10 | استبدال كل شرط صريح بعلم مكافئ حرفيًا: `IsExecutedLike`→`IsExecutedLike`، `IsIntervener`→`IsIntervener`، `==Restoration`→`HasRestoredFile`، `Applicant\|\|Restoration`→`HasFileArrival`/`HasApplicantEntities`/`AllowsDelegation`، `==Deposit`→`!AllowsInterventions`. `git diff` لا يُظهر تغيير أي **نص رسالة** |
| 7 | `Of(null/blank)` = `applicant` لا يُغيّر سلوكًا عمليًا | **تحليل ثابت** | `Documents.GeneralEntitySide` = `IsRequired()` (`DocGeneratorPostgresDbContextModelSnapshot.cs:970`) + قيد `CHECK … IN (...)` (سطر 1242) + `DocumentValidator.ValidateSide` يطبّع الفارغ إلى `applicant` ويُستدعى **قبل** بقية المدققين (`CreateDocumentCommand.cs:86`، `UpdateDocumentCommand.cs:101`) |
| 8 | **التغيير السلوكي الوحيد:** توليد Word ممنوع لـ`intervener`، مسموح لـ`applicant`، ممنوع لـ`executed/deposit/restoration` | الكود: **مثبت (تحليل ثابت)** · الاختبار: **غير مثبت** | `DocumentsController.cs:956–977`؛ الحارس `if (!sideProfile.GenerationAllowed)` و`GenerationAllowed` = `true` لـ`applicant` فقط. **لا اختبار محلي ولا في `WordGenerationIntegrationTests` يغطي هذا الحارس** (طفرة #8 أدناه) |
| 9 | رسائل رفض `executed/deposit` و`restoration` **لم تتغيّر حرفيًا** | **مثبت** | مقارنة برمجية بين `git show master:…/DocumentsController.cs` والملف الحالي: `Contains` = `True` لكلتا الرسالتين، مع بقاء `ApiErrorCodes.GenerationNotAllowed` |
| 10 | الواجهة: `sideConfig.ts` و`RestorationFilter.tsx` جديدان، والنسخ الخمس استُبدلت، والمستهلكة في `DocumentForm`/`DocumentBasicsSection`/`AssetsSection` | **مثبت** | `git diff` (5 صفحات + 3 مستهلكين)؛ `DocumentsList` انتقل من `FilterSelect` إلى `RestorationFilter` داخل الخريطة نفسها (`options=['مرمم']`, `allLabel` نفسه) |
| 11 | `aria-label="فلترة مرمم"` محفوظ بلا تغيير | **مثبت** | `RestorationFilter.tsx:27`؛ اختبارات `getByRole('combobox', { name: 'فلترة مرمم' })` في `StrikeOffRemindersPage.test.tsx:241`، `Rotation.test.tsx:405`، `DocumentsList.test.tsx:1003`، `ExecutedDocuments.test.tsx:191`، `PortalFiles.test.tsx:225` |
| 12 | P3: `ValueMaps["GeneralEntitySide"]` من `ToLabel`، وتحديث تعليق `IsApplicantLike` | **مثبت** | `DocumentChangeTracker.cs:187–191`؛ تعليق `GeneralEntitySideCatalog.cs:57–64`؛ `rg IsApplicantLike(` = تعريف + اختبارات فقط (الادعاء التوثيقي صحيح) |
| 13 | لا هجرات ولا ملفات غير مقصودة | **مثبت** | `git diff --name-status master..HEAD` = 24 ملفًا كلها في نطاق P1/P2/P3 + ملف الخطة `docs/PLAN-side-model-hardening.md` (إضافة مقصودة في نفس الالتزام). **صفر** ملفات في `MigrationsPostgres` |

> انحراف ملاحظ (غير مخالف): الخطة §4.2 ذكرت أن `sideConfig` تستبدل أيضًا «راديو» الصفة في
> `DocumentForm`، لكن أزرار الراديو الخمسة ما زالت JSX صريحًا (`DocumentForm.tsx:215–256`) — لا فرق
> سلوكي، وتبقى إحدى حالات `=== 'restoration'` غير مُوحَّدة (البند F4 أدناه).

---

## 2) البوابات (شُغّلت من المراجع، لا منقولًا عن الكاتب)

| البوابة | الأمر | النتيجة |
|---|---|---|
| بناء الخلفية | `dotnet build backend/DocGenerator.sln --nologo -v q -warnaserror` | **نجاح** — 0 Warning / 0 Error |
| التنسيق | `dotnet format backend/DocGenerator.sln --verify-no-changes --no-restore` | **نجاح** — `EXIT=0` بلا مخرجات |
| اختبارات Application | `dotnet test …Application.Tests.csproj --no-build` | **Passed 1019 / Failed 0 / Skipped 1718** |
| فلتر الاختبارات ذات الصلة | `--filter "GeneralEntitySideProfileTests\|DocumentRestorationValidationTests\|DocumentIntervenerValidationTests\|DocumentPartiesPresenceTests"` | **Passed 67 / Failed 0 / Skipped 0** |
| اختبارات Api | `dotnet test …Api.Tests.csproj --no-build` | **Passed 957 / Failed 0 / Skipped 651** |
| اختبارات Architecture | `dotnet test …Architecture.Tests.csproj --no-build` | **Passed 41 / Failed 0** |
| `oxlint` | `npx oxlint src scripts` | **نجاح** — `EXIT=0` |
| `tsc` | `npx tsc -b` | **نجاح** — `EXIT=0` |
| `vitest` (كامل) | `npx vitest run` | **210 ملف / 2294 اختبار — كلها ناجحة** |
| بناء الواجهة | `npm run build` | **نجاح** — `built in 1.38s` |
| حرّاس الواجهة | `merge-marker` / `cancellable` / `use-effect-fetch` / `csp` | **نظيفة** — كلها `EXIT=0` |
| **`backend-postgres`** | — | **لم تُشغَّل محليًا**: `DOCGEN_TEST_POSTGRES` غير مضبوط (`ENV=''`). **لا أدّعيها مثبتة**؛ تُغطّى في بوابة `backend-postgres` فقط |
| `migration-guard` | — | لم تُشغَّل؛ لا هجرات في الفرق (`git diff --name-status` بلا `MigrationsPostgres`) |

> **تحذير دقة:** اختبارات Postgres في هذا المستودع تُرجع `Passed` محليًا بلا أي تحقق (تعود من
> `RequireOrSkip()` بـ`null` ثم `return`) — لذلك ظهور `SideMatrix` كـ«Passed 2/Skipped 0» محليًا
> **لا يعني أنها جُرّبت** (التقرير يصرّح بذلك، والبوابة الحقيقية هي `backend-postgres`).

---

## 3) الطفرات الفعلية (عطّل → شغّل → أرجِع فورًا → تحقّق)

| # | الطفرة | الاختبار المستهدف | قبل | بعد | أُرجعت؟ |
|---|---|---|---|---|---|
| 1 | `GeneralEntitySideProfile`: `HasRestoredFile` لـ`applicant` = `true` | `GeneralEntitySideProfileTests` | 23 Passed | **1 Failed** (`Golden_Capabilities_Match`, applicant) | ✅ `git checkout` |
| 2 | `GenerationAllowed` لـ`intervener` = `true` | `GeneralEntitySideProfileTests` | 23 Passed | **2 Failed** (`Golden_Capabilities_Match` + `GenerationAllowed_Is_Applicant_Only`) | ✅ |
| 3 | `AllowsDelegation` لـ`intervener` = `true` | `GeneralEntitySideProfileTests` + `DocumentRestorationValidationTests` + `DocumentIntervenerValidationTests` | 62 Passed | **2 Failed** (`Golden…` + `AllowsDelegation_Is_Applicant_And_Restoration_Only`) | ✅ |
| 4 | `RestorationFilter.tsx`: `onChange(() => onChange(''))` (تعطيل المرمم) | `DocumentsList` / `ExecutedDocuments` / `PortalFiles` / `Rotation` / `StrikeOffRemindersPage` | 165 Passed | **5 Failed / 160 Passed** (اختبار «يفلتر بصفة مرمم ويرسل `generalEntitySide=restoration`» في الصفحات الخمس) | ✅ |
| 5 | `ApplicantOrRestoration` += `Intervener` (كسر «محال الى البداية») | Application (1019) + Api (957) محليًا | Passed | **Passed — لم يفشل شيء** | ✅ |
| 6 | `RequiresRegistrationDate` لـ`applicant` = `false` | Application كامل | Passed | **3 Failed** (`ValidateRegistrationDate_ApplicantWithFileNumberButNoDate_Throws` + `…InvalidFreeDate…` + `Golden…`) | ✅ |
| 7 | `HasFileArrival` لـ`applicant` = `false` | Application كامل | Passed | **1 Failed** (`Golden…` فقط) — مستهلك المطبّع مُختبَر في Postgres فقط (`ApplicantAndAssignmentTests` = `[PostgresFact]`) | ✅ |
| 8 | **إعادة حارس `Generate` إلى سلوك `master`** (`&& !sideProfile.IsIntervener`) | Api (957) + Architecture (41) | Passed | **Passed — 0 Failed** ⇒ **التغيير السلوكي الوحيد غير مُختبَر** | ✅ |
| 9 | `sideConfig`: `hasRestoredFile` لـ`restoration` = `false` | `DocumentForm.restoration.test.tsx` | 6 Passed | **5 Failed / 1 Passed** | ✅ |
| 10 | `ValidateRestorationSourceFields`: الحارس `HasRestoredFile` → `IsIntervener` | Application كامل | Passed | **3 Failed** (`Missing_RestoredFileNumber/Year`, `Future_RestoredFileYear`) | ✅ |

**حالة الشجرة بعد كل طفرة:** `git status --short` فارغ، وبعد آخر طفرة أُعيد تشغيل
`dotnet build -warnaserror` + الاختبارات الثلاثة = كلها خضراء (نفس أرقام الجدول أعلاه).

**استنتاج الطفرة #5 و#8:**
- #5: كسر «محال الى البداية» **لا يُمسَك محليًا**؛ يُمسَك فقط في بوابة `backend-postgres` عبر
  `SideMatrixPostgresTests.ReferredToStart_List_Is_ApplicantOrRestoration_Only`.
- #8: **لا يوجد أي اختبار (محلي أو Postgres) يمسك إعادة السماح بتوليد `intervener`** — لا في
  `WordGenerationIntegrationTests` (لا اختبار لـ`GenerationNotAllowed` إطلاقًا) ولا في الواجهة.

---

## 4) النتائج

### B1 — **مانع (BLOCK): التغيير السلوكي الوحيد بلا أي اختبار**

- الادعاء «صار التوليد ممنوعًا لـ`intervener`» مُثبت **قراءةً** فقط (`DocumentsController.cs:959–977`).
- الطفرة #8 (إعادة الحارس إلى سلوك `master`) تمرّ خضراء على 957 اختبار Api + 41 Architecture.
- لا يوجد في المستودع أي اختبار يتحقق من `GenerationNotAllowed` لأي صفة (`rg "يُولَّد\|توليد مستندات" backend/tests` = صفر)،
  فالحارس القديم (executed/deposit/restoration) كان أيضًا بلا اختبار — لكن هذا الـPR **يضيف تغييرًا
  سلوكيًا جديدًا** يخالف قاعدة `AGENTS.md`: «أضف/حدّث الاختبارات مع كل تغيير سلوكي».
- **المطلوب للإغلاق:** اختبار واحد على الأقل (`[PostgresFact]` في `WordGenerationIntegrationTests`
  أو نظيره) يزرع ملف `intervener` ويؤكد `400` + `ApiErrorCodes.GenerationNotAllowed` + رسالة
  «غير متاح»، مع صفوف انحدار تحفظ رسالتي `executed/deposit` و`restoration` (منع «تغيير رسالة صامت»).
  وتشغيله في `backend-postgres`.

### F1 — الواجهة تُظهر إجراءً يفشل دائمًا لـ`intervener` (يُنصح بإصلاحه في نفس الـPR)

- `DocumentViewHeader.tsx:120,204,365` تُظهر «توليد مستندات» عند `!isExecuted && !isDelegationExecuted`،
  و`isExecuted = isExecutedLike(doc.generalEntitySide)` (`DocumentView.tsx:150`) = `false` لـ`intervener`.
- النتيجة: مستخدم ملف «متدخلة» يرى الزر، ثم يحصل على `400` — **انحدار تجربة استخدام** ناتج عن هذا
  الـPR (لـ`restoration` كان التعارض قائمًا قبل الـPR). الإصلاح المقترح: أضف `canGenerate: true`
  لـ`applicant` فقط في `sideConfig` واستخدمه في `moreItemKeys` والزر داخل الترويسة (يغلق الحالتين).

### F2 — حارس اكتمال «الجدول الذهبي» غائب (انحراف عن الخطة §3.2)

- `GoldenRows()` (`GeneralEntitySideProfileTests.cs:34–62`) يُستهلك عبر `MemberData` فقط، ولا اختبار
  يتحقق أن **كل صفة في `OrderedSides` لها صف ذهبي**. إضافة صفة سادسة إلى `OrderedSides` + الخريطة
  تمرّ كل الاختبارات (`CoversAllSides` يفحص الخريطة لا الجدول).
- الخطة نصّت: «أي صفة سادسة بلا صف ذهبي تُفشل الاختبار». **تحليل ثابت.**

### F3 — مصفوفة Postgres أضيق من الخطة §3.2 (البنود 1–6)

- `SideMatrixPostgresTests` يغطي نقطتين فقط: «محال الى البداية» و«تذكيرات الشطب» (وهما بالضبط
  المميّزتان لعائلتي المصفوفتين — جيد).
- غير المغطّى في المصفوفة: قوائم الأرشيف (`Archive.cs:110,316`)، استثناء البحث (`Search.cs:318`)،
  مرساة الإحصاء `PeriodDate`، ملف «المرمم» حقليًا. التغطية الحالية لهذه البنود إما اختبارات وحدة
  على الخريطة، أو اختبار Postgres قائم يزرع **`restoration` فقط** (`RestorationFilterPostgresTests`)
  ولا يزرع `intervener` — أي أن عضوية `intervener` في قوائم الأرشيف/المنفذة **غير مُدّعاة باختبار**.

### F4 — بقايا نمط «الشرط الصريح» في الواجهة

- `DocumentBasicsSection.tsx:201` ما زال `form.generalEntitySide === 'restoration'` لتسمية جهة
  «طالب التنفيذ (طالب الترميم)» — نفس فئة العيب التي يعالجها الـPR؛ يُنقل إلى `sideConfig`
  (حقل `applicantEntitiesLabel` أو ما يعادله) في متابعة.

### ملاحظات لا تُحتسب دينًا

- `SideMatrixPostgresTests` يستخدم `[Fact]` + عودة صريحة عند غياب Postgres (نمط قائم في
  `PostgresBaselineTests`)، فيظهر «Passed» محليًا بلا تحقق — تُقرأ النتيجة الصحيحة من
  `backend-postgres` فقط.
- 1718 اختبار Application + 651 اختبار Api متخطّاة محليًا (Postgres)؛ البوابات المحلية الخضراء
  **جزئية بطبعها**.

---

## 5) الحكم

**`BLOCK`** — سبب واحد فقط: **B1** (التغيير السلوكي الوحيد بلا أي اختبار، وأثبتت الطفرة #8 أن
إعادته إلى سلوك `master` تمرّ خضراء). بقية الفرق **محايد سلوكيًا ومُثبت** (بوابات + طفرات + مطابقة
شرط بشرط)، وP1/P3 متطابقان مع الخطة.

**بنود المتابعة المطلوبة (مرتبطة بالإغلاق):**

| # | البند | الأمر/الدليل |
|---|---|---|
| B1 | اختبار رفض التوليد لـ`intervener` + حماية رسائل `executed/deposit/restoration` | طفرة #8؛ `DocumentsController.cs:956–977`؛ لا اختبار في `WordGenerationIntegrationTests` |
| F1 | إخفاء «توليد مستندات» حيث `canGenerate=false` (applicant فقط) | `DocumentViewHeader.tsx:120,204,365`؛ `DocumentView.tsx:150` |
| F2 | حارس اكتمال الجدول الذهبي مقابل `OrderedSides` | `GeneralEntitySideProfileTests.cs:34–62`؛ `CoversAllSides` لا يغطي الجدول |
| F3 | توسيع مصفوفة Postgres (أرشيف/بحث/مرساة/ملف مرمم) أو توثيق القبول الناقص | `SideMatrixPostgresTests.cs` (اختباران)؛ `RestorationFilterPostgresTests` لا يزرع `intervener` |
| F4 | توحيد بقية `=== 'restoration'` في `DocumentBasicsSection.tsx:201` | `rg -n "=== 'restoration'" frontend/src` |

> **لا دمج قبل إغلاق B1** (اختبار + `backend-postgres` أخضر). F1 يُنصح بإغلاقه مع B1 لأنه انحدار
> تجربة استخدام ظاهر للمستخدم.

---

## 6) ضبط الشجرة

- كل الطفرات أُرجعت بـ`git checkout -- <file>`، و`git status --short` بعد آخر طفرة **فارغ**.
- الفرق لم يتغيّر: `git diff --stat master..HEAD` = 24 ملفًا، +956/−118 (مطابق لبداية المراجعة).
- الملف الوحيد المضاف بهذه المراجعة هو هذا التقرير.
- لا دفع، لا commits، لم تُلمس `master`.
