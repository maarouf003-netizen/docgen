# خطة إصلاح نمذجة «الوارث أولًا» في عائلة «منفذ عليها / عرض وايداع»

> **الحالة:** مسودة للموافقة — **لا تنفيذ قبل إذن المالك الصريح**.
> **التاريخ:** 2026-12-05.
> **الفرع:** `feature/…` جديد من `origin/master` (الحالي `e05fcecf`).

---

## 1) الهدف والقرارات المؤكدة

تصحيح نمذجة الأطراف في عائلة «منفذ عليها / عرض وايداع» (`GeneralEntitySideCatalog.Executed` +
`Deposit`) إلى النموذج الصحيح قانونيًا، **قبل** إدخال الحالة الجديدة «الجهة العامة متدخلة في ملف
قائم».

### قرارات مؤكدة من المالك (مرجع المحادثة)

- **ف1:** في «عرض وايداع» «طالب العرض» = «طالب التنفيذ»، ولا مشكلة في تسمية الدولة «منفذ عليها».
  ⇒ لا تعديل على بنية `deposit` من هذا الجانب.
- **ف2:** كل ملف تنفيذي يلزمه ≥1 «طالب تنفيذ» **و** ≥1 «منفذ عليه»:
  - «طالبة تنفيذ»: ≥1 جهة عامة طالبة (`ApplicantPublicEntity`) + ≥1 منفذ عليه (مقترض في المصرفي،
    أو منفذ عليه في العادي).
  - «منفذ عليها / عرض وايداع»: ≥1 طالب تنفيذ/عرض (`ExecutionApplicant`) + ≥1 منفذ عليه
    (`ExecutedPublicEntity` أو `ExecutedNaturalPerson`).
- **ف3 / س4 / س5:** الصفة (`أصالة`/`إضافة لتركة`/`أصالة وإضافة`) **للوريث الحي فقط**، وكل وريث
  صفّ طرف مستقل بصفته ومورثه. «طالبة تنفيذ» تبقى سليمة (المتوفى أولًا ثم ورثته بصفة)، و«منفذ عليها»
  يجب أن تكون **معكوسة**: الوارث (الحي) هو الطرف، والمورث المتوفى حقل إضافي.
- **ف4:** المتوفى قطعًا بلا ممثل شرعي. الممثل الشرعي (`ولي/وصي/قيم`) للحي **ناقص/فاقد الأهلية**
  (قاصر/مجنون/غائب/مسجون…).
- **د1:** كل وريث = صف طرف مستقل (لا «قائمة ورثة» تحت طرف).
- **د2:** حذف كيان `ExecutedHeir` وجدوله فعليًا (هجرة حذف).
- **د3:** الشخص الاعتباري/الجهة العامة بلا صفة ولا مورث ولا ممثل (دائمًا «أصالة» ضمنًا).
- **د4:** توليد مستندات `Word` **مؤجَّل** لمرحلة لاحقة (إعادة هيكلة كاملة).
- **د5:** أسلوب تحسين الواجهة متروك لي (ملتزم بأنماط المشروع، بلا اعتماد خارجي ما لم يحدده المالك).

---

## 2) النموذج المستهدف (عائلة «منفذ عليها / عرض وايداع»)

- الطرف (`ExecutionApplicant` / `ExecutedNaturalPerson`) **حيٌّ دائمًا**، يحمل:
  - اسمه الثلاثي (للطبيعي) أو بياناته الاعتبارية (للاعتباري — بلا صفة/مورث/ممثل).
  - `RepresentationType` (صفة): `أصالة` / `إضافة لتركة` / `أصالة وإضافة`.
  - `DeceasedName/Father/Family` (المورث المتوفى) — فقط عند «إضافة لتركة» أو «أصالة وإضافة».
  - `Representative*` (الممثل الشرعي) — للحي ناقص الأهلية، على أي صفة.
- **لا يوجد** `Heirs` (قائمة ورثة) تحت الطرف. كل وريث = صف طرف مستقل (زر «إضافة طالب تنفيذ/منفذ
  عليه طبيعي» بدل «إضافة وريث»).

### سيناريوهات الصفة الستة (مرجع التصحيح)

| # | الصفة | الاسم (حي) | المورث | الممثل | العرض |
|---|---|---|---|---|---|
| 1 | أصالة | ياسر محمد علي | — | — | «ياسر محمد علي» |
| 2 | أصالة | ياسر محمد علي | — | الوصي فلان | «ياسر محمد علي — يمثله الوصي فلان» |
| 3 | إضافة لتركة | ياسر محمد علي | محمد ياسر علي | — | «ياسر محمد علي إضافةً لتركة مورثه محمد ياسر علي» |
| 4 | إضافة لتركة | ياسر محمد علي | محمد ياسر علي | الوصي فلان | «… — يمثله الوصي فلان» |
| 5 | أصالة وإضافة | ياسر محمد علي | محمد ياسر علي | — | «ياسر محمد علي أصالةً عن نفسه وإضافةً لتركة مورثه محمد ياسر علي» |
| 6 | أصالة وإضافة | ياسر محمد علي | محمد ياسر علي | الوصي فلان | «… — يمثله الوصي فلان» |

---

## 3) نطاق التنفيذ على مرحلتين

### المرحلة 1 — الآن (نموذج البيانات + التحقق + الواجهة + الاستئناف + البحث + العرض)

### المرحلة 2 — مؤجَّلة (بطلب المالك): توليد مستندات `Word`

---

## 4) تفاصيل المرحلة 1 (بالملفات)

### 4.1 خلفية — حذف الكيان وربطه

| الملف | التغيير |
|---|---|
| `Domain/Entities/ExecutedHeir.cs` | **حذف الملف** |
| `Infrastructure/Persistence/Configurations/ExecutedHeirConfiguration.cs` | **حذف الملف** |
| `Infrastructure/Persistence/DocGeneratorDbContext.cs` | إزالة `DbSet<ExecutedHeir>` |
| `Domain/Entities/Document.cs` | إزالة `ICollection<ExecutedHeir> ExecutedHeirs` |
| `Domain/Entities/ExecutionApplicant.cs` | إزالة `ICollection<ExecutedHeir> Heirs` |
| `Domain/Entities/ExecutedNaturalPerson.cs` | إزالة `ICollection<ExecutedHeir> Heirs` |
| `Infrastructure/Persistence/Repository.cs` | إزالة `Include(d => ((Document)(object)d).ExecutedHeirs)` |
| `Infrastructure/Persistence/PublicEntityRepository.cs` | إزالة `ThenInclude(d => d.ExecutedHeirs)` (×3) |
| `Infrastructure/Persistence/DocumentRepository.Search.cs` | إزالة `Include(d => d.ExecutedHeirs)` |
| `Infrastructure/Persistence/DocumentPartySearch.cs` | إزالة فرع `db.ExecutedHeirs` من `childIds` |

### 4.2 خلفية — التطبيق

| الملف | التغيير |
|---|---|
| `Application/Common/DocumentText.cs` | حذف `NormalizeExecutedHeirs` |
| `Application/Services/DocumentUpsertMapper.cs` | `NormalizeExecutionApplicants`/`NormalizeExecutedNaturalPersons`: إزالة بناء `Heirs`؛ الإبقاء على `RepresentationType` + `Deceased*` + `Representative*` |
| `Application/Common/DocumentValidator.cs` | إلغاء فرع عائلة «منفذ عليه» من `ValidateRepresentativeHeirExclusivity` (الطرف حيٌّ فالممثل سليم دائمًا)؛ **إضافة** `ValidatePartiesPresent` (ف2) |
| `Application/Services/DocumentAppealService.Parties.cs` | حذف `IsEstateOnly`؛ تضمين `ExecutionApplicant`/`ExecutedNaturalPerson` كأطراف دائمًا؛ إزالة `ExecutedHeir` من `BuildAllParties`/`BuildOptions` |
| `Application/Common/DocumentSearchTextBuilder.cs` | استبدال `doc.ExecutedHeirs` بأسماء الأطراف نفسها (الوريث = الطرف)؛ ضمّ `Deceased*` عند وجوده |
| `Application/Common/Audit/DocumentChangeTracker.cs` | إزالة بصمة `__Col_ExecutedHeirs` |
| `Application/DTOs/DocumentPartyDtos.cs` | حذف `ExecutedHeirDto` و`Heirs` من `ExecutionApplicantDto`/`ExecutedNaturalPersonDto` |
| `Application/DTOs/DocumentDtos.cs` | حذف `ToExecutedHeirDtos` وتمرير `Heirs` |
| `Application/Common/DocumentDisplayName.cs` | ضمّ `Deceased*`/الصفة إلى اسم العرض عند الحاجة (اختياري تحسين) |

### 4.3 واجهة

| الملف | التغيير |
|---|---|
| `types/document.ts` / `api/generated.ts` | حذف `ExecutedHeirDto` (وإعادة توليد `generated.ts`) |
| `components/form/HeirsEditors.tsx` | حذف `ExecutedHeirsEditor` (إبقاء `HeirsEditor` للمقترض/الكفيل/المتدخل) |
| `components/form/executedSide/ExecutedApplicantSection.tsx` | إزالة `ExecutedHeirsEditor` و`heirs`؛ إبقاء صفة + مورث + ممثل |
| `components/form/executedSide/ExecutedNaturalPersonSection.tsx` | نفس أعلاه |
| `components/form/ExecutedSideSections.tsx` | إزالة خصائص `on*Heir*` |
| `components/form/documentFormConstants.ts` | حذف `emptyExecutedHeir`/`toExecutedHeirPayload` |
| `pages/documentForm/useDocumentParties.ts` | إزالة معالجات `heir` |
| `pages/documentForm/documentFormPayload.ts` | إزالة `toExecutedHeirPayload` |
| `pages/documentForm/documentFormValidation.ts` | إزالة `hasExecutedHeirName` واعتماد «الطرف بلا اسم يُرفض» (ف2) |
| `components/appeal/appealOptions.ts` | حذف `executedHeirOptions`/`isEstateOnly` |
| `components/view/viewFormat.ts` / `PartiesCard.tsx` | عرض الطرف بصفته ومورثه (بدل `buildExecutedHeirLines`) |

### 4.4 الهجرة (تستلزم إذن المالك الصريح — ممنوحة هنا)

- هجرة **حذف** جدول `ExecutedHeirs` وفهرساته وقيوده (اسم مقترح
  `RemoveExecutedHeirsTable`).
- تحديث `RUN_GUIDE.md` §9 وقائمة `AGENTS.md` بنفس التغيير (اسم الهجرة + سطر السجل).
- أمر التطبيق عند النشر: `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط.

---

## 5) قواعد التحقق الجديدة

1. **ف2 — وجود الأطراف:** رفض الملف بلا ≥1 طالب تنفيذ و≥1 منفذ عليه (لكل صفة حسب خريطة ف2).
2. **الصفة والمورث:** «إضافة لتركة»/«أصالة وإضافة» تتطلبان `DeceasedName` غير فارغ (المورث إلزامي
   عند اختيارهما)؛ و«أصالة» تُصفّر `Deceased*` (سلوك التطبيع الحالي).
3. **الممثل للحي:** السماح بالممثل على أي صفة (الطرف حيٌّ)؛ إلغاء حصر القاعدة على «طالبة تنفيذ»
   مع بقائها هناك للمقترض/الكفيل (المتوفى بلا ممثل).

---

## 6) مراجعة المتدخلين (ملاحظة المالك — منفصلة عن المرحلة 1)

انظر القسم التفاعلي في المحادثة. الخلاصة الأولية (تُستكمل بعد إجابة المالك):

- **سليم قانونيًا وبرمجيًا:** المتدخلون يستخدمون `DocumentInterventionHeir` بـ`Capacity` (صفة) +
  ممثل شرعي، مع قاعدة «لا يجتمع الممثل مع الورثة»، وتواريخ «القبول قبل الورود» صحيحة، والطبيعة
  `public` مربوطة بالسجل المرجعي. **لا تتأثر** بحذف `ExecutedHeir` (تستخدم `HeirDto` لا
  `ExecutedHeirDto`).
- **قرار المالك:** يُبقى المتدخل كما هو («المتوفى أولًا» مطابق «طالبة تنفيذ») — **لا تغيير**.

---

## 7) خطة الاختبارات والطفرات

- تحديث الاختبارات القائمة التي تلمس `ExecutedHeir` (خلفية + واجهة).
- إضافة اختبارات: سيناريوهات الصفة الستة؛ تعدد الورثة كأطراف مستقلين؛ رفض «أصالة + مورث»؛ الممثل
  للحي فقط؛ تحقق ف2 (بلا طالب/بلا منفذ ⇒ 400).
- **طفرة واحدة على الأقل لكل اختبار جديد** في `worktree` معزول، ثم استرجاع الملف وتحقق `SHA256`
  وإعادة بناء (لا `--no-build` بعد الطفرة).
- بوابات التحقق الست قبل أي عرض: `dotnet test` (خلفية)، `npx oxlint src`، `npx tsc -b`،
  `npx vitest run`، `npm run build`، والحارس `migration-guard` + `node scripts/*-guard.mjs`.

---

## 8) المخاطر

1. **هجرة حذف لا رجعة سهلة لها** — تُنفَّذ بعد نسخة احتياطية مُتحقَّقة، وتُسجَّل في `RUN_GUIDE §9`.
2. **كسر الاستئناف/البحث/العرض** إن نُسّيت مرجعية `ExecutedHeir` في أي موضع (تُمسك بالبحث الشامل
   `grep ExecutedHeir` قبل الإغلاق).
3. **توليد `Word`** مؤجَّل؛ يُتحقق ألا يقرأ `ExecutedHeirs` (مؤكد حاليًا أنه لا يقرأه مباشرة).

---

## 9) قرارات مُحسَمة أخيرًا

- **المتدخل:** يُبقى كما هو («المتوفى أولًا») — لا تغيير.
- **الهجرة:** تُنشأ ضمن المرحلة 1 (اسم مقترح `RemoveExecutedHeirsTable`)، ويُراجَع سكربت الحذف في
  تقرير الإنجاز قبل التطبيق على البيئة، مع نسخة احتياطية مُتحقَّقة (اختيار المنفّذ).
- **تسلسل الحالة الجديدة:** الإصلاح أولًا، ثم الحالة الجديدة في تعديل لاحق مستقل (انظر §11).

---

## 10) تسلسل التنفيذ المقترح (المرحلة 1 فقط)

1. فرع جديد من `origin/master`.
2. خلفية: حذف `ExecutedHeir` + التطبيق + DTOs + الهجرة.
3. واجهة: حذف `ExecutedHeirDto` + النماذج + العرض + الاستئناف.
4. التحقق الجديد (ف2) + اختبارات + طفرات.
5. بوابات التحقق الست + `grep ExecutedHeir` (يجب ألا تظهر إلا في الهجرات التاريخية وملفات `Designer`).
6. مراجعة مستقلة (الكاتب ليس المراجع) + توثيق `docs/audit/463-w13-executed-parties-heir-first-20261205.md`.

---

## 11) الحالة الجديدة «الجهة العامة متدخلة في ملف قائم» (لاحقة — ليست ضمن هذه الخطة)

**القرار: تنفيذ الإصلاح أولًا، وإضافة الحالة الجديدة في تعديل لاحق مستقل.** الأسباب:

1. الحالة الجديدة لم تُوصف تفصيليًا بعد (س6 مؤجَّلة من المالك).
2. الإصلاح **شرط مسبق** لبنية الحالة الجديدة (أطرافها ومتدخلوها ستُبنى على النموذج المُصحَّح)،
   فيجب أن يستقر ويُختبر أولًا.
3. تغيير أصغر = مراجعة مستقلة وطفرات أوضح وأسهل تتبعًا (قاعدة المستودع: أصغر تغيير صحيح).

عند وصول وصف الحالة الجديدة، تُوضع خطة مستقلة (ملف جديد) بنفس منهجية «ادعاء/دليل/طفرة».
