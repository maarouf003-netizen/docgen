# 466 — حقول «الملف المرمم» لصفة «الجهة العامة طالبة ترميم»

> **التاريخ:** 2026-12-07 · **الفرع:** `feature/restoration-source-fields` (من `origin/master`).
> **الخطة المعتمدة:** `docs/PLAN-restoration-source-fields.md` (قرارات المالك الثمانية، 2026-12-07).
> **الحالة:** تنفيذ مكتمل محليًا؛ بوابات PostgreSQL/OpenAPI الحقيقية تُثبت في `CI`
> (لا PostgreSQL محليًا في هذه البيئة). المراجعتان المستقلتان في الملحق 1.
> لا يحتوي هذا الملف أي أسرار.

---

## 1) ما نُفِّذ

| الطبقة | الملف | التغيير |
|---|---|---|
| الكيان | `backend/src/DocGenerator.Domain/Entities/Document.cs` | `RestoredFileNumber`/`RestoredFileType`/`RestoredFileYear` (`string?`) بجوار هوية الملف. |
| التكوين | `.../Persistence/Configurations/DocumentConfiguration.cs` | أطوال 100/100/50، بلا قيود/فهارس. |
| الهجرة | `.../MigrationsPostgres/20261207061248_AddRestorationSourceFields.cs` | 3 أعمدة `character varying` قابلة للفراغ — إضافة فقط. |
| العقد (طلب) | `.../DTOs/DocumentRequests.cs` | 3 حقول `string?` في `DocumentUpsertRequest`. |
| العقد (استجابة) | `.../DTOs/DocumentDtos.cs` | 3 حقول في `DocumentResponse` + إسنادها في `FromEntity`. |
| المطبع | `.../Services/DocumentUpsertMapper.cs` | فرع صريح `Restoration`: تطبيع رقمي للرقم/السنة (`DigitNormalizer`) وتشذيب النوع؛ تصفير الثلاثة بغير الترميم. |
| التحقق | `.../Common/DocumentValidator.cs` | `ValidateRestorationSourceFields(request, currentYear)`: رقم/سنة إلزاميان، ومنع سنة مستقبلية عبر `ValidateFileYearNotFuture` (النوع اختياري). تُستدعى في `Create`/`Update` بعد `ValidateIntervenerRequest`. |
| تدقيق التغيير | `.../Common/Audit/DocumentChangeTracker.cs` | تسميات عربية للحقول الثلاثة في سجل «قبل/بعد». |
| عقد المرآة | `DocumentDelegationService.Helpers.cs` + `.Mirror.Sync.cs` + `.Mirror.cs` | نسخ عند الاعتماد + مزامنة + قفل في حارس المناب (مفصّل في §5). |
| الواجهة | `frontend/src/types/document.ts` · `documentFormConstants.ts#toUpsert` · `documentFormPayload.ts` · `documentFormValidation.ts` · `DocumentBasicsSection.tsx` · `FileDataCard.tsx` · `components/form/formFields.tsx` | نوع/تعبئة مسبقة/إرسال وتصفير/تحقق/سطر إدخال للترميم فقط/عرض/وسم إلزام (`aria-required`). |
| العقد المولَّد | `docs/openapi/docgen-v1.json` · `frontend/src/api/generated.ts` | 3 خصائص في `DocumentResponse` و`DocumentUpsertRequest` (انظر §6 للتحقق). |
| السجل | `RUN_GUIDE.md` §9 · `AGENTS.md` watchlist | تسجيل الهجرة المعلّقة وأمر التطبيق. |

---

## 2) تدقيق العقد عبر المسار كاملًا (`RestoredFileNumber` نموذجًا)

الحقول الثلاثة متناظرة؛ الجدول يتبع حقلًا واحدًا من النموذج إلى العرض.

| الطبقة | الموضع | النوع | فراغ؟ | الحالة |
|---|---|---|---|---|
| نموذج | `DocumentBasicsSection.tsx` → `set('restoredFileNumber', …)` | نص حر | مسموح واجهةً ثم يرفضه التحقق للترميم | مطابق |
| تطبيع الإرسال | `documentFormPayload.ts` | `normalizeArabicDigits(...).trim()` | `''` لغير الترميم | مطابق |
| نوع الواجهة | `types/document.ts` (`DocumentResponse`) + `DocumentUpsertRequest` (من `generated.ts`) | `string?`/`string \| null` | نعم | مطابق |
| طلب JSON | `DocumentUpsertRequest.RestoredFileNumber` | `string?` | نعم | مطابق |
| Service/Validator | `DocumentValidator.ValidateRestorationSourceFields` | رمز 400 برسالة عربية عند الفراغ/السنة المستقبلية | الترميم فقط | مطابق |
| Entity | `Document.RestoredFileNumber` | `string?` | نعم | مطابق |
| EF Config | `HasMaxLength(100)` | `character varying(100) NULL` | نعم | مطابق |
| استعلام/إسقاط | `DocumentResponse.FromEntity` | `string?` | نعم | مطابق |
| استجابة JSON | `restoredFileNumber` | `string \| null` | نعم | مطابق |
| العرض | `FileDataCard` | `FieldCell` مع `showEmpty` («—») | نعم | مطابق |

- **الاسم**: `PascalCase` في `C#` و`camelCase` في JSON/TS — بلا اسم بديل في أي طبقة.
- **التواريخ**: لا حقل تاريخ في هذه الميزة (السنة نص في قائمة منسدلة، لا `type="date"`).
- **التعدادات**: صفة `restoration` قائمة ومُتحقَّقة مسبقًا (`GeneralEntitySideCatalog`).
- **الأرقام**: لا حقول نقدية جديدة.
- **الفراغ**: الترميم يرفض الفراغ بـ400؛ الصفات الأخرى تُصفَّر سلكيًا (لا فراغ تاريخي يتسرب).

---

## 3) التحقق من «قرار التصفير»

`DocumentUpsertMapper.ApplyRequest` يُصفّر الثلاثة لأي صفة غير `restoration` (بعد تثبيت
`doc.GeneralEntitySide` من المخزَّن/الطلب)، فلا يمكن حقن قيم ترميم في `applicant`/`executed`/
`deposit`/`intervener` عبر طلب مُلفَّق. مغطّى باختبار `Theory` لكل صفة + اختبار حمولة الواجهة.

---

## 4) الهجرة

**هجرة واحدة:** `20261207061248_AddRestorationSourceFields`.

- `Up`: 3 × `AddColumn<string> nullable: true` على `Documents` فقط — صفر `Drop/Alter/Rename/DeleteData`،
  بلا قيد/فهرس/جدول، وبلا `ACCESS EXCLUSIVE`.
- `Down`: حذف الأعمدة الثلاثة (روتيني، غير مستخدم في النشر).
- G1: `dotnet ef migrations has-pending-model-changes` ⇒ `No changes have been made to the model since the last migration.`
- الحرّاس:
  - `migration-watchlist-guard`: نظيف — **14** هجرة مسجّلة في `RUN_GUIDE.md` §9 و`AGENTS.md`.
  - `migration-safety-guard`: نظيف — 14 هجرة، لا عمليات هدم في `Up`.
- **تنبيه نشر إلزامي:** الهجرة **معلّقة**؛ طبّقها في نافذة النشر بالأمر:

  ```powershell
  dotnet ef database update --context DocGeneratorPostgresDbContext
  ```

  فقط (لا `--context DocGeneratorDbContext`)، بعد نسخة احتياطية مُتحقَّقة، وقبل تشغيل النسخة
  (`Database:AutoMigrate=false` ⇒ إقلاع مرفوض إن بقيت معلّقة).

---

## 5) انحراف موثّق عن بنود الخطة الظاهرة: عقد المرآة

الخطة §2 عدّدت الكيان/العقد/المطبع/التحقق/النموذج/العرض ولم تذكر الإنابة. أثناء «مراجعة المسار
الكامل» ظهر أن الإنابة **مسموحة لصفة الترميم** (`ValidateSourceForDelegation`)، وأن الملف المناب
ينسخ `GeneralEntitySide = restoration`. بلا نقل الحقول الثلاثة يصبح تعديل المناب **مستحيلًا**:

1. المناب بلا رقم/سنة ⇒ `ValidateRestorationSourceFields` يرفض كل تعديل بـ400.
2. الحقول في الواجهة مقفولة للمرآة (كحقول الكتب) ⇒ لا وسيلة تعبئة محلية.
3. بلا حارس، يمكن أن تتفرّع نسخة القضية بين المنيب والمناب بصمت.

لذلك أُضيف عقد المرآة كاملًا وبأقل سطح ممكن:

| المسار | التغيير |
|---|---|
| `CopySourcePartiesAndBond` → `CopyBooks` | نسخ الثلاثة عند الاعتماد. |
| `MirrorBooksInto` | مزامنة تعديلات المنيب إلى المناب المعلّق (نفس مجموعة «الكتب»). |
| `ValidateTargetEdit` | `RequireSame` للثلاثة (مقفولة على المناب). |
| `DocumentBasicsSection` | `isMirror` ⇒ `lockField` للثلاثة. |
| `tests/.../TestHelpers/MirrorRequests.cs` | إعادة إرسال القيم كما هي (وإلا رفضها الحارس وهميًا). |

- الأثر الرجعي الوحيد: ملفات ترميم منابة **سابقة** لهذا التغيير (صفة الترميم عمرها يوم واحد)
  تحمل `NULL`؛ تُصلَح بمجرد تعديل المنيب (تُزامَن)، والمناب المكتمل يبقى للقراءة حتى تُعبَّأ
  قيمه على المنيب. لا يوجد ترحيل بيانات في الخطة (§7) ولا نضيفه.
- اختبار المرآة `RestorationMirror_CopiesSyncsAndLocks_RestoredFileFields` (PostgresFact) يغطي
  النسخ + المزامنة + رفض القلب. **غير قابل للتنفيذ محليًا** (لا PostgreSQL) — يُثبت في `CI`.

كذلك استلزم إضافة الحقول الثلاثة إلى قائمة «مستهلك» في حارس بوابة الجهة العامة
(`PortalRestructureTests`)، لأن `FileDataCard` المشترك يعرضها في تفاصيل البوابة — لا حجب ولا تسريب.

---

## 6) OpenAPI والعميل المولَّد

- لا PostgreSQL محليًا، فاختبار `OpenApiContractTests` (`PostgresFact`) لا يستطيع توليد اللقطة هنا.
- أُضيفت الخصائص يدويًا إلى اللقطة **بالترتيب المعجمي الصحيح** في كل كائن، بالشكل المطابق
  لنظائرها (`{"nullable": true, "type": "string"}`)، ثم:
  - تحقق آلي: `JSON.parse` + فحص ترتيب مفاتيح كل كائنات الملف + وجود الخصائص الثلاث بالشكل
    الصحيح في `DocumentResponse` و`DocumentUpsertRequest` ⇒ `problems: none`، `LF`، سطر أخير واحد.
  - `npm run generate:api` ⇒ `git diff` = 6 أسطر فقط (3 خصائص × كائنين) في `generated.ts`.
- **الإثبات النهائي** لمساواة اللقطة لما يولّده Swashbuckle فعليًا هو وظيفة `CI`
  (`backend-postgres` + خطوة «Generated API types are current»).

---

## 7) الاختبارات المضافة

### خلفية

| الملف | التغطية |
|---|---|
| `DocumentRestorationValidationTests` | إلزام الرقم، إلزام السنة، رفض سنة مستقبلية (بأرقام عربية)، اختيارية النوع، لا أثر لغير الترميم، حفظ/تطبيع المطبع، تصفير بكل صفة أخرى، نسخ حقول المرآة. |
| `DocumentsRestorationIntegrationTests` (PostgresFact) | الإنشاء يحفظ ويعيد الحقول الثلاثة؛ تعديل بلا حقول المصدر ⇒ 400 والإبقاء على المخزَّن. |
| `DocumentsExportIntegrationTests` (PostgresFact) | حمولة تصدير الترميم صارت مطابقة للإلزام الجديد. |
| `DocumentDelegationServiceTests` (PostgresFact) | نسخ/مزامنة/قفل المرآة للترميم. |
| `PortalRestructureTests` | تصريف صريح للحقول الثلاثة في حارس البوابة (مستهلك، لا محجوب). |

### واجهة

| الملف | التغطية |
|---|---|
| `DocumentForm.restoration.test.tsx` | ظهور الحقول للترميم فقط؛ رسالتا الإلزام؛ إرسال القيم وتطبيع الأرقام؛ عدم كسر رسالة الربط السجلي. |
| `documentFormValidation.test.ts` | إلزامان + سنة مستقبلية + عدم فرضها على الصفات الأخرى. |
| `documentFormPayload.test.ts` | إرسال/تطبيع/تشذيب، تصفير بغير الترميم، تعبئة مسبقة عبر `toUpsert`. |
| `FileDataCard.test.tsx` | عرض الحقول للترميم فقط (مع القيم). |

---

## 8) الطفرات (كلها أُعيدت فورًا؛ `rg "if \(false|false &&|restorationSubmit = true"` ⇒ صفر)

| الطفرة | الاختبار الذي سقط | النتيجة |
|---|---|---|
| تعطيل فحص رقم الملف المرمم في `DocumentValidator` | `Missing_RestoredFileNumber_Throws` | قُتلت (1 failed/22 passed) |
| تعطيل فرع الترميم في `DocumentUpsertMapper` | `Mapper_Preserves_RestoredFileFields_And_Normalizes_Digits` | قُتلت (1 failed/22 passed) |
| `restorationSubmit = true` في الحمولة | اختبار «يصفّر الحقول الثلاثة في الصفات الأخرى» | قُتلت |
| تعطيل كتلة العرض في `FileDataCard` | اختبار عرض حقول الترميم | قُتلت |
| تعطيل شرط إظهار السطر في `DocumentBasicsSection` | 4 اختبارات في `DocumentForm.restoration` | قُتلت |
| حذف الحقول من `toUpsert` | اختبار التعبئة المسبقة | قُتلت |

**غير قابل للقتل محليًا (PostgresFact):** حذف استدعاء التحقق من `Create/Update`، ونسخ/مزامنة/حارس
المرآة، ومطابقة لقطة OpenAPI. تُثبتها اختبارات `PostgresFact` في `CI` — لا أدّعي تشغيلها محليًا.

---

## 9) البوابات المنفَّذة (2026-12-07)

| الأمر | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | نجاح — 0 تحذير/0 خطأ. |
| `dotnet format backend/DocGenerator.sln --verify-no-changes` | نظيف. |
| `dotnet test .../DocGenerator.Application.Tests` | 924 ناجح · 1708 متخطى (PostgresFact) · 2632 إجمالًا. |
| `dotnet test .../DocGenerator.Api.Tests` | 947 ناجح · 651 متخطى (PostgresFact) · 1598 إجمالًا. |
| `npx oxlint src` | نظيف. |
| `npx tsc -b` | نظيف. |
| `npx vitest run` | 208 ملفًا · 2225 اختبارًا — كلها ناجحة. |
| `npm run build` | نجاح. |
| `npm run budget` | ضمن الميزانية (إجمالي 1843.2kB · أكبر 388.2kB · دخول 273.0kB). |
| `npm run guard` (CSP) | نظيف — 98 ملفًا. |
| حرّاس `subhead/determinism/dead-code/module-size/a11y/cancellable/merge-marker/use-effect-fetch/secrets` | كلها نظيفة. |
| `migration-watchlist-guard` + `migration-safety-guard` | نظيفان — 14 هجرة. |
| فحص تصريف البوابة (ساكن) | 166/166 خاصية في `DocumentResponse` مصرَّفة. |

---

## 10) خارج النطاق (كما في الخطة)

توليد Word · الصفات الأخرى · خطة توحيد الصفات (`docs/PLAN-side-model-hardening.md` غير مضمَّنة
في هذا التغيير) · أي قيد/فهرس على الحقول · تعبئة الصفوف القائمة.

---

## 11) المراجعة المستقلة

الكاتب ليس المراجع. المراجعتان المستقلتان (خلفية/عقد/هجرة، وواجهة/وصولية/اختبارات) موثقتان في:

- `docs/audit/466-addendum1-independent-reviews-20261207.md`

ولا دمج مع `BLOCK`. التوابع تُغلق باختبارات لا بوعود.
