# 463 — W13: نمذجة «الوارث أولًا» لأطراف «منفذ عليه/عرض وايداع» (حذف `ExecutedHeir`)

> **التاريخ:** 2026-12-05. **الفرع:** `feature/executed-parties-heir-first` (من `origin/master` @ `e05fcecf`).
> **الحالة:** منفَّذ ومُتحقَّق آليًا، والمراجعة المستقلة = `APPROVE WITH FOLLOW-UP` (أُغلقت بنودها
> البرمجية)؛ **النشر محجوب** بحاجز بيانات `ExecutedHeirs` (§10) حتى يُقاس على البيئة الهدف.

## 1) السبب

كانت أطراف عائلة «منفذ عليها/عرض وايداع» مبنيّة على نموذج **«المتوفى أولًا»** (الطرف = متوفى،
وقائمة `ExecutedHeir` تحته بلا صفة)، بينما المنطق القانوني الصحيح أن **الوارث الحي هو الطرف**،
وصفته (`أصالة`/`إضافة لتركة`/`أصالة وإضافة`) تصف مظهره، والمورث المتوفى حقلٌ عليه
(`DeceasedName`). «طالبة تنفيذ» كانت سليمة أصلًا (المتوفى أولًا ثم ورثة بصفة) فلا تُمس.

## 2) نطاق التغيير

- **حذف كيان `ExecutedHeir`** (Domain + EF configuration + DbSet + كل `Include`/بحث/تدقيق).
- `ExecutionApplicant`/`ExecutedNaturalPerson`: إزالة `Heirs`؛ الإبقاء على `RepresentationType`
  + `Deceased*` + `Representative*` (الممثل للحي فقط).
- `DocumentUpsertMapper`: لم يعد يبني ورثة تحت الطرف؛ يبقي المورث للصفتين التركة.
- `DocumentValidator`: `ValidateRepresentativeHeirExclusivity` لم يعد يخصّ عائلة «منفذ عليها»
  (الطرف حيٌّ دائمًا). **جديد:** `ValidatePartiesPresent` (ف2) — عائلة «منفذ عليها/عرض وايداع»
  تتطلب ≥1 طالب تنفيذ/عرض و≥1 منفذ عليه؛ «طالبة تنفيذ» تبقي شرط المقترض.
- `DocumentAppealService.Parties`: حذف `IsEstateOnly`؛ الطرف (الوارث) دائمًا في الأطراف.
- `DocumentSearchTextBuilder`: البحث (`SearchText`) يشمل اسم المورث المتوفى (كان الحقل غائبًا عن
  `SearchText` ويُبحث به في فلتر الأطراف وحده).
- الواجهة: إزالة محرر ورثة «منفذ عليه»؛ كل وارث صفّ طرف مستقل؛ ربط حقول المورث بملصقاتها
  (`htmlFor`/`id`) لتحسين الوصول.
- **توليد `Word` مؤجَّل** بقرار المالك (إعادة هيكلة لاحقة) — مؤكَّد أنه لا يقرأ `ExecutedHeirs` مباشرة.
- **المتدخلون:** أُبقوا كما هم («المتوفى أولًا») بقرار المالك — لا تغيير.

## 3) تغييرات العقود

- `ExecutedHeirDto` **محذوف** من `ExecutionApplicantDto`/`ExecutedNaturalPersonDto` (حقل `heirs`).
- `docs/openapi/docgen-v1.json` و`frontend/src/api/generated.ts` أُعيد توليدهما (`generate:api`).

## 4) الاختبارات والطفرات (مثبت)

| الطفرة | الملف | النتيجة |
|---|---|---|
| عكس `if (!hasApplicant)` → `if (hasApplicant)` | `DocumentValidator.cs` | **قاتلة**: سقطت 3 من `DocumentPartiesPresenceTests` |
| `DeceasedName = null` بدل `hasEstate ? … : null` | `DocumentUpsertMapper.cs` | **قاتلة**: سقطت 2 من `DocumentHeirsRepresentationTests` |
| حذف شرط §5.2 (اسم المورث إلزامي) | `DocumentUpsertMapper.cs` | **قاتلة**: سقط `ApplyRequest_EstateWithoutName_Throws` |

> استرجاع الملفين تحقّق بـ`SHA256` (مطابقة)، ثم **إعادة بناء كاملة** (`-t:Rebuild`) — تجنّبًا لفخ
> الثنائيات القديمة بعد الاسترجاع (`Copy-Item` يحفظ ختم الوقت فيتخطّاه MSBuild).

- **جديد:** `DocumentPartiesPresenceTests` (5 حالات) للتحقق من ف2، و3 اختبارات API (`DocumentsIntegrationTests`:
  POST بلا طالب/بلا منفذ عليه ⇒ 400، وPUT بإزالة الطالب ⇒ 400).
- **محدَّث:** `DocumentHeirsRepresentationTests` (6 حالات) للنموذج الجديد + §5.2، و`DocumentAppealServiceTests`/
  `DocumentsIntegrationTests` (API) لاستبدال «الورثة» بالصفة + المورث، وواجهة `DocumentForm.*`/
  `DocumentView`/`appealOptions`/`HeirsEditors`.
- الواجهة: 2171 اختبارًا ناجحًا (205 ملفًا).

## 5) البوابات المُشغَّلة (نتائج فعلية)

| البوابة | النتيجة |
|---|---|
| `dotnet build … -warnaserror` | نجح — 0 تحذير/خطأ |
| `dotnet format … --verify-no-changes` | نجح (exit 0) |
| `dotnet test` Architecture | 41/41 |
| `dotnet test` Application (الصنوف المتأثرة + `ServiceTests` 846 + `DocumentAppealServiceTests` 80 + `ExecutionCircuitServiceTests` 65) | نجحت جميعها |
| `dotnet test` Api (`DocumentsIntegrationTests` 117، `DocumentInterventionIntegrationTests` 5، `AuditIntegrationTests` 6) | نجحت |
| `npx oxlint src` / `npx tsc -b` / `npx vitest run` (2171) / `npm run build` | نجحت |
| الحرّاس (dead-code/determinism/subhead/migration-watchlist/migration-safety/secrets/module-size/a11y/merge-marker/cancellable/use-effect-fetch + self-tests) | نجحت |

> **ملاحظة:** تشغيل `dotnet test` على المشروع كاملًا بالتوازي محليًا أنتج إخفاقات عابرة بسبب تشارك
> قاعدة الاختبار (كما ينبّه `AGENTS.md`)، وبإعادة تشغيل كل صنف منفردًا نجحت جميعها.

## 6) الهجرة (إلزامي قبل النشر)

- `20261205113752_RemoveExecutedHeirsTable` — **حذف** جدول `ExecutedHeirs` (هجرة هدم، مستثناة في
  `scripts/migration-safety-allowlist.json` بسبب موثّق).
- **التطبيق قبل نشر هذه النسخة فقط**:
  `dotnet ef database update --context DocGeneratorPostgresDbContext` (بعد نسخة احتياطية مُتحقَّقة).
- أُضيفت إلى `RUN_GUIDE.md` §9 وقائمة `AGENTS.md` في نفس التغيير.

## 7) الحدود

- توليد مستندات `Word` (عرض الصفة/المورث).— مؤجَّل.
- الحالة الجديدة «الجهة العامة متدخلة في ملف قائم» — خطة مستقلة لاحقة.
- ف2 في الواجهة غير مكرَّر (الخلفية هي المصدر القاطع) كي لا تُمنع مسودات لم تُعبّأ أطرافها.

## 8) المراجعة الذاتية النقدية (تحضير — ليست «مستقلة»)

راجع الكاتب الـdiff نقديًا فكشف/صحّح:

- **مدقّق التغييرات** كان يتجاهل تغيّر صفة/مورث الطرف (بصمة الاسم فقط) ⇒ أُضيف `RepresentationType`
  + `Deceased*` إلى بصمتي `ExecutionApplicants`/`ExecutedNaturalPersons`.
- **بحث الأطراف** لـ`ExecutedNaturalPersons` لم يشمل `DeceasedName` (خلافًا لـ`ExecutionApplicants`)
  ⇒ أُضيف للاتساق.
- **تعليق `RepresentationTypeCatalog`** كان يصف «إضافة لتركة» بالمتوفى ⇒ صُحّح إلى «وريث حيّ يمثّل تركة».
- **وصول الواجهة**: حقول المورث كانت بلا `htmlFor`/`id` ⇒ رُبطت.
- تأكيد عدم بقاء مرجع حيّ لـ`ExecutedHeir` خارج الهجرات التاريخية ووثائق لقطات قديمة.

## 9) المراجعة المستقلة (وكيل/جلسة منفصلة) — `APPROVE WITH FOLLOW-UP`

راجعت جلسة مستقلة `git diff --cached` والملفات النهائية (قراءة فقط)، وشغّلت الحرّاس والواجهة
وطبّقت جدول ادعاء/دليل. الحكم: **APPROVE WITH FOLLOW-UP** — لا `BLOCK` للدمج، لكن **النشر محجوب**
حتى يُغلق حاجز البيانات (§10). الادعاءات المُثبتة: حذف الكيان وربطه، النموذج الجديد، ف2 في
create/update، الأطراف/البحث/التدقيق، إعادة توليد العقود، الهجرة تحذف الجدول فقط، الوثائق متسقة.

**بنود المتابعة — أُغلقت في هذا التغيير:**
- [x] §5.2: صار اسم المورث **إلزاميًا** مع صفتي التركة (خلفية + واجهة)، وحُدِّث الاختبار المضاد.
- [x] اختبارا API يثبتان ف2 على `POST` (بلا طالب/بلا منفذ عليه ⇒ 400) و`PUT` (إزالة الطالب ⇒ 400).
- [x] حذف الاختبار الأجوف، والتصدير الميت `originalHeirsConflictMessage`، وتصحيح التعليقات المعلّقة/القديمة.
- [x] توثيق تشديد مسار التعديل: نقل شرط المقترض إلى `ValidatePartiesPresent` المستدعى في التعديل
      أيضًا ⇒ أي صف «طالبة تنفيذ» قديم بلا `BorrowerName` يصير غير قابل للتعديل (أثر نظري؛ الإنشاء يفرضه).

**حاجز النشر (غير مغلق — يتطلب قياسًا على البيئة الهدف):** §10.

## 10) حاجز النشر قبل الهجرة (بيانات `ExecutedHeirs` القائمة)

الهجرة `RemoveExecutedHeirsTable` تحذف صفوف `ExecutedHeirs` الحقيقية، وتنقلب دلالة صف
«إضافة لتركة/أصالة وإضافة» الأب (من «متوفى» إلى «وارث حيّ»). التدقيق الحي السابق
(`459-addendum1`) قاس **فقط** الصفوف المتناقضة («أصالة/فارغ» + ورثة) = `NO_LEGACY_ROWS`،
ولم يقس صفوف صفة التركة + ورثة.

**قبل `dotnet ef database update` (إلزامي):**
1. شغّل `scripts/audit/w13-executed-heirs-preflight.sql` (قراءة فقط) على البيئة الهدف.
2. إن كانت `total_heirs > 0`: قرار مالك موثّق (تحويل الورثة إلى أطراف مستقلة بسكربت بيانات، أو
   قبول الحذف صراحةً) يُضاف كملحق مؤرخ لهذا المستند.
3. نسخة احتياطية مُتحقَّقة قبل التطبيق.
4. بلا هذا لا تُطبَّق الهجرة.

> **إقرار المالك (2026-12-05):** بيئة `Render` تجريبية ولا تحوي بيانات حقيقية ⇒ تُخطّي قياس
> `ExecutedHeirs` لهذه البيئة (السكربت يبقى مرجعًا لأي بيئة جديدة بها بيانات).
