# PLAN — توحيد نموذج الصفات (`GeneralEntitySide`) بعد صفتي «متدخلة» و«طالبة ترميم»

> **التاريخ:** 2026-12-06 · **رُوجعت:** 2026-12-08 · **نُفِّذت:** 2026-12-09 · **الحالة: منفَّذة
> بالكامل** — `P1/P2/P3` في `PR` [#475](https://github.com/maarouf003-netizen/docgen/pull/475)
> (`46ea2b7f`)، ومتابعة `F3` في `PR` [#476](https://github.com/maarouf003-netizen/docgen/pull/476)
> (`462d2386`)، عبر 3 جولات مراجعة مستقلة (`APPROVE WITH FOLLOW-UP`). **صفر هجرات.**
> **السياق:** دُمجت ونُشرت صفتا `intervener` (PR #461/#462) و`restoration` (PR #463)، والهجرة مطبّقة
> (13 صفًّا). ثم أُضيفت هجرة `AddRestorationSourceFields` (PR #467) بحقول «الملف المرمم» لصفة
> `restoration` وحدها — **14 صفًّا مطبّقة** على البيئة الحية منذ 2026-12-07. هذه الخطة تحسين جودة
> **غير عاجل** — الميزات تعمل وسليمة.
> **المرجع:** `docs/PLAN-public-entity-intervener.md`، `docs/PLAN-public-entity-restoration.md`،
> لقطات `docs/audit/463/464/465*`، و`docs/audit/466-addendum2-ci-and-migration-applied-20261207.md`.
> لا يحتوي هذا الملف أي أسرار.

---

## 0.1) قرارات المالك المحسومة (2026-12-06)

| # | البند | القرار |
|---|---|---|
| 1 | نطاق التنفيذ | **PR واحد محايد سلوكيًا** يجمع P1 + P2 + P3 (أصغر سطح مراجعة وأسهل إثبات حياد) |
| 2 | `IsApplicantLike` | **يُبقى** كمرجعية دلالية للاستهلاك في C#/الاختبارات (لا يُحذف) — والتعبيرات الفعلية في `DocumentSidePredicates` |
| 3 | اسم الخريطة | **`GeneralEntitySideProfile`** معتمد كما هو مقترح |
| 4 | منتقي «مرمم» | **مكوّن مشترك** `RestorationFilter` يوحّد النسخ الخمس (بلا تغيير سلوك/`aria-label`) |

> **قرار المالك (2026-12-08):** **لا يُسمح بتوليد مستندات صفة «الجهة العامة متدخلة».** هذا هو
> **التغيير السلوكي الوحيد المسموح** في هذا الـPR (كان مسموحًا قبل التعديل بلا حارس؛ يُحجب الآن
> صراحةً برسالة واضحة). ما عداه يبقى محايدًا سلوكيًا حرفيًا. `GenerationAllowed` = `applicant` فقط.

---

## 0) الخلاصة التنفيذية

الإضافتان أُنشئتا وفق أنماط المشروع وبلا عيب بنيوي، لكنهما كشفتا نمط مخاطرة واحدًا: **توزيع قرار
الصفة على شروط صريحة متعددة** (11 موضعًا `GeneralEntitySideCatalog.Applicant` خلفيًا، و28/19/3
استخدامًا لـ`IsExecutedLike`/`IsIntervener`/`IsRestoration`)، فيُصبح «نسيان صفة جديدة في شرط صريح»
هو عيب هذه البنية. وقد تأكّد هذا العيب فعليًا بهجرة `AddRestorationSourceFields` (PR #467) التي
أضافت **مجموعة قدرة جديدة** لصفة `restoration` وحدها («الملف المرمم») موزّعةً على التحقق والمطبّع
والمزامنة والعرض — ولم تكن مذكورة في الخريطة. الحل المقترح **توحيد موجّه** (لا إعادة هيكلة شاملة):
تعبيرات عائلات موحّدة + اختبار «مصفوفة الصفات» بجدول توقعات ذهبي + خريطة قدرات، مع إبقاء استعلامات
EF صريحة/قابلة للترجمة.

---

## 1) الدافع (مُقاس لا انطباع)

> الأرقام لحظية وتتحرك مع كل PR — **أعد قياسها أول خطوة تنفيذ** (أمر `rg` لكل معرّف في `backend/src`
> غير الاختبارات، وقابلها بالجدول قبل أي تعديل).

| المؤشر | القيمة | الملاحظة |
|---|---|---|
| `GeneralEntitySideCatalog.Applicant` صريحًا في الخلفية | 11 موضعًا | قوائم/أرشيف/بحث/مطبع/إنابة |
| `IsExecutedLike` / `IsIntervener` / `IsRestoration` | 28 / 19 / 3 (استخدامات، غير التعريفات) | تفريع عبر التحقق/الحالة/الإحصاء/البوابة/العرض |
| مواضع قوائم عائلة الطالبة الصريحة في EF | 5 (`Archive.cs` ×4 + `Search.cs` ×1) | **4 ثلاثية** (`Applicant \|\| Intervener \|\| Restoration`) + **1 ثنائية** (`Applicant \|\| Restoration` في `Archive.cs:426`) |
| مواضع مرساة الإحصاء بالصفة | 5 (`Manager` ×2، `Periods`، `Dashboard`، الأعلام) | ternary على `Executed`/`Intervener`/باقي |
| منتقي فلتر «مرمم» مكرر في الواجهة | 5 ملفات | `DocumentsList`/`ArchivedDocumentsList`/`PortalFiles`/`Rotation`/`StrikeOffReminders` |

**الخلاصة:** التكرار حقيقي لكن محدود ومختبَر. القيمة الأعلى هي **منع الفئة** (نسيان الصفة الجديدة)
بوسيلتين رخيصتين: تعبيرات موحّدة + اختبار مصفوفة — لا إعادة كتابة المنطق.

---

## 2) النطاق

### داخل النطاق
- **P1** — تعبيرات عائلات الصفة (EF) لعائلة «طالبة تنفيذ» + اختبار مصفوفة الصفات (Side Matrix)
  بجدول توقعات ذهبي.
- **P2** — `GeneralEntitySideProfile` (خريطة قدرات) تستهلكها الخلفية؛ وإعداد `sideConfig` + مكوّن
  فلتر مشترك في الواجهة.
- **P3** — تنظيف: تسميات `DocumentChangeTracker` على `ToLabel`، وحسم مصير `IsApplicantLike`.

### خارج النطاق (قرار صريح — لا تُنفَّذ الآن)
- دمج جداول الأطراف (`ExecutionApplicant`/`ExecutedNaturalPerson`/`ExecutedPublicEntity`/
  `IntervenerParty`/`ApplicantPublicEntity`) في نموذج موحّد — هجرة بيانات + كل الاستعلامات والواجهة.
- محرّك صفات ديناميكي (plugin/registry وقت التشغيل) — هندسة زائدة لخمس صفات مستقرة.
- أي تغيير سلوكي على الصفات القائمة (P1–P3 يجب أن تكون **محايدة سلوكيًا** حرفيًا).
- **توحيد عائلة «منفذ عليها» (`Executed || Deposit`) في تعبير EF موحّد** — مواضعها القائمة
  (`DocumentRepository.Circuits.cs:284`، `PortalRepository.cs:322/339/342`، وفرع المنفذ في
  `Archive.cs`/`Search.cs`) **تبقى كما هي**: P1 يوحّد عائلة «طالبة تنفيذ» فقط، وعائلة «منفذ عليها»
  تُغطّى سلوكيًا بالجدول الذهبي (§3.2) والاختبارات القائمة لا بتعبير جديد. (سبب الاستثناء: شروط
  المنفذ في البوابة/الدوائر متشابكة مع `ExecutedStatus` لا عضوية صفة خالصة، فلا تُختزل في تعبير
  واحد بلا تغيير خطر.)

---

## 3) P1 — تعبيرات العائلات + اختبار المصفوفة

### 3.1 تعبيرات العائلات (مصدر واحد، قابل للترجمة)

ملف جديد `DocGenerator.Infrastructure/Persistence/DocumentSidePredicates.cs`:

```csharp
/// مجموعات عائلات الصفة القابلة للترجمة في EF — المصدر الوحيد لقوائم «طالبة تنفيذ».
/// تُستهلك عبر `Collection.Contains(d.GeneralEntitySide)` الذي يُترجم إلى `IN (...)`؛
/// اخترنا المصفوفات لا `Expression<Func<...>>` لأنها تُركَّب داخل شروط أعقد بلا محرّك تركيب.
public static class DocumentSidePredicates
{
    /// عائلة «طالبة تنفيذ»: applicant + intervener + restoration (القوائم/الأرشيف/البحث/تذكيرات الشطب).
    public static readonly string[] ApplicantFamily =
    {
        GeneralEntitySideCatalog.Applicant,
        GeneralEntitySideCatalog.Intervener,
        GeneralEntitySideCatalog.Restoration,
    };

    /// «طالب التنفيذ/طالب الترميم» فقط (يستثني التدخل): قائمة «محال الى البداية»
    /// (آلة المتدخلة لا تمرّ بـ `ReferredToStart`).
    public static readonly string[] ApplicantOrRestoration =
    {
        GeneralEntitySideCatalog.Applicant,
        GeneralEntitySideCatalog.Restoration,
    };
}
```

**الاستبدال:** المواضع الخمسة الصريحة تنقسم إلى فئتين — **لا يجوز توحيدها كلها تحت عائلة واحدة**:

- **أربعة مواضع ثلاثية** → `ApplicantFamily`: `DocumentRepository.Archive.cs:113,175,319` و
  `DocumentRepository.Search.cs:318` (`Applicant || Intervener || Restoration`).
- **موضع واحد ثنائي** → `ApplicantOrRestoration`: `DocumentRepository.Archive.cs:426`
  («محال الى البداية» — يستثني `intervener` عمدًا).

استبدال `Archive.cs:426` بـ`ApplicantFamily` خطأً سيُدخل ملفات المتدخلة في قائمة «محال الى البداية»
= **كسر حياد**. تُثبَّت الأرقام السطرية وقت التنفيذ (قد تزحف) بمطابقة **النمط** لا الرقم. لا تُلمس
`ScopePredicate` في البوابة ولا عائلة «منفذ عليها» (خارج النطاق — §2). تُحدَّث تعليقات
`GeneralEntitySideCatalog.IsApplicantLike` للإشارة إلى أن التعبير الفعلي صار هنا (وأنهما ليسا
مترادفين: التعبير EF، والدالة C# للاستهلاك الدلالي).

> **قاعدة ملزمة:** لا تُستدعى أي دالة C# شرطية غير قابلة للترجمة داخل `Where`؛ تُستخدم مجموعات
> `DocumentSidePredicates` عبر `.Contains` حصرًا (تُترجم إلى `IN`). تُثبَّت الحياد السلوكي باختبارات
> القوائم القائمة (خضراء قبل/بعد بلا تغيير توقع).

### 3.2 اختبار مصفوفة الصفات (الضمانة الحقيقية)

اختبار جديد `DocGenerator.Api.Tests/SideMatrixPostgresTests.cs` (نمط `PostgresTestDatabase` كسائر
اختبارات Postgres): لكل صفة في `GeneralEntitySideCatalog.OrderedSides` يُزرع ملف ويُتحقق من:

1. **القوائم/الأرشيف/البحث/تذكيرات الشطب** — الصفة تدخل حيث تنتمي عائلتها وتُستثنى من غيرها
   (الفلتر `generalEntitySide` يعيد الصفة وحدها في كل نقاط القائمة المشمولة).
2. **مرساة الإحصاء** — `PeriodDate` ينتخب المرساة الصحيحة لكل صفة (`FileReceiptDate` لـ`executed`/
   `deposit`، و`InterventionDate` لـ`intervener`، و`RegistrationDate.DateParsed` لـ`applicant`/
   `restoration`)، **مع تغطية الاحتياط `?? CreatedAt`** عند غياب المرساة.
3. **آلة الحالة** — `AllowedStatusChangesForSide` يعطي الكاملة للطالبة/الترميم والمقيّدة للتدخل.
4. **الإنابة** — القائمة البيضاء تسمح `applicant`/`restoration` فقط.
5. **حارس التوليد** — يسمح `applicant` فقط، ويمنع `executed`/`deposit`/`restoration` **و`intervener`**
   (قرار المالك 2026-12-08 — التغيير السلوكي الوحيد في الـPR).
6. **حقول «الملف المرمم»** — تُقبل وتُحفظ لصفة `restoration` وحدها وتُصفَّر بغيرها (التحقق + المطبّع).

> **مصدر التوقعات (إلزامي — يمنع الدائرية):** تُلتقط التوقعات من **جدول ذهبي ثابت** يصف السلوك
> الحالي للصفات الخمس (يُكتب ويُراجع **قبل** أي تعديل في الـPR)، **لا** من الخريطة/التعبيرات
> نفسها — وإلا صار الاختبار مرآة للخريطة فلا يمسك خطأً فيها (مثال: `HasRestoredFile: true` خاطئًا
> لـ`applicant` سيمرّ الاختبار وينشر الخطأ). يُستعمل الاشتقاق التلقائي من `OrderedSides` **فقط**
> كحارس اكتمال: كل صفة يجب أن تملك صفًّا ذهبيًا، وأي صفة سادسة بلا صف ذهبي تُفشل الاختبار (تنبيه
> «عرّف قدراتها»). يغطي الجدول الذهبي البنود 1–6 كلها (قوائم/مرساة/آلة/إنابة/توليد/ملف مرمم) —
> فالقوائم والمرساة (وهما خارج خريطة §4.1) لا تُكشف إلا عبره، لا عبر الخريطة.

### 3.3 حياد سلوكي إلزامي

P1 **يجب** أن يمرّ كل اختبار قائم بلا تعديل توقع؛ أي تغيير توقع = إشارة انحراف عن الحياد (يُحسم قبل
الاستمرار). رسائل الخطأ (خلفية وواجهة) تُحفَظ **حرفيًا** في كل تعديلات التحقق/الأوامر/الإنابة، لا
الإنابة فقط.

---

## 4) P2 — خريطة القدرات (خلفية) + إعداد الواجهة

### 4.1 `GeneralEntitySideProfile` (Domain)

سجل ثابت (لا كيان ولا هجرة) يصف قدرات كل صفة كمصدر واحد للقرارات **غير الاستعلامية**:

```csharp
public sealed record GeneralEntitySideProfile(
    string Side,
    bool IsExecutedLike,
    bool IsIntervener,
    bool HasFileArrival,           // حقلا ورود الملف
    bool HasApplicantEntities,      // قائمة الجهات الطالبة
    bool HasRestoredFile,           // حقول «الملف المرمم» (restoration فقط)
    bool HasBorrowerParties,        // مقترض/كفلاء/ورثة/أموال
    bool AllowsInterventions,       // المتدخلون (deposit = false)
    bool AllowsDelegation,          // الإنابة (applicant/restoration فقط)
    bool RequiresRegistrationDate,  // تاريخ القيد (applicant/restoration فقط)
    bool GenerationAllowed);        // توليد Word (applicant فقط)

public static class GeneralEntitySideProfiles
{
    public static GeneralEntitySideProfile Of(string? side) => ...; // جدول صريح + رفض المجهول
    public static bool CoversAllSides() => ...;                     // حارس اكتمال للاختبارات
}
```

> أُسقطت من السجل الأوليتان `AllowsDraft` (لا قرار صفة مباشر — المسودة تُحدَّد برقم/سنة الملف) و
> `StatusTargets` (مكررة مع `AllowedStatusChangesForSide` التي يستدعيها مسار الحالة مباشرة)، وأُضيفت
> `IsIntervener` (يستهلكها حارسا التحقق/المطبّع). كل علم باقٍ له مستهلك فعلي.

**الاستهلاك (بدون تغيير سلوك):**
- `DocumentUpsertMapper.ApplyRequest`: `HasFileArrival`/`HasApplicantEntities`/`HasRestoredFile` بدل
  الشروط الصريحة الثلاثة (ورود الملف، قائمة الجهات، وحقول «الملف المرمم»).
- `DocumentValidator` (ValidateExecutedRequest/ValidateIntervenerRequest/ValidateRestorationSourceFields/
  ValidatePartiesPresent/ValidateRegistrationDate): فحص القدرات بدل `IsExecutedLike`/`IsIntervener`/
  `IsRestoration` المتفرقة.
- `DocumentDelegationService.Helpers`: `AllowsDelegation` بدل القائمة البيضاء الحرفية (مع الإبقاء على
  رسالة الخطأ).
- `DocumentsController.Generate`: `GenerationAllowed` بدل حارسَي `IsExecutedLike`/`IsRestoration`،
  **ويُضاف حجب `intervener`** (قرار المالك — التغيير السلوكي الوحيد؛ تُحفَظ رسائل الرفض المخصوصة
  لكل صفة).
- `DocumentStatusCommands`: يبقى على `AllowedStatusChangesForSide` (الخريطة تستدعيه).

> **مهم:** خريطة القدرات **لا** تدخل استعلامات EF ولا مراسي الإحصاء في SQL (تُبقى تعبيرات P1/
> النمط الحالي للترجمة). هدفها تقليص قرارات التحقق/المطبع/الأوامر في C# إلى مصدر واحد.
> **ملاحظة سياق:** حقول «الملف المرمم» تمرّ أيضًا عبر مزامنة الإنابة (`DocumentDelegationService.
> Mirror.cs`/`.Sync.cs`/`.Helpers.cs`) لكن ذلك **نسخ حقول عام** لا قرار قدرة — لا يلمسه P2 (مذكور
> هنا لمنع اعتباره فجوة).

> **حدود الخريطة (حُسمت في التنفيذ):**
> 1. **`IsExecutedLike` لا يميّز `Executed` عن `Deposit`.** مواضع تفرّق بينهما تبقى مقارنات نصية
>    (`== Executed`/`== Deposit`) — الخريطة تستبدل **الاتحاد فقط** (`Executed || Deposit`)، لا
>    التمييز. المواضع المعنية: `DocumentStatusCommands.cs` (819/824/836/903/917)،
>    `UpdateDocumentCommand.cs:245`، `DocumentUpsertMapper.cs:186/203/206/212`،
>    `StatisticsRepository.Aggregate.cs:64/90`، `DocumentInterventionRules.cs:19`.
> 2. **`AllowsDraft` أُسقطت** (لا قرار صفة مباشر؛ المسودة تُحدَّد برقم/سنة الملف عبر
>    `DocumentText.cs:370`)، و**`IsIntervener` أُضيفت** (يستهلكها حارسا التحقق/المطبّع). أما
>    `HasBorrowerParties`/`AllowsInterventions` فمُستهلكتان (`ValidatePartiesPresent`/حرّاس التدخل).
> 3. **`StatusTargets` أُسقطت** (مكررة مع `AllowedStatusChangesForSide` التي يستدعيها مسار الحالة
>    مباشرة)، فلم يبقَ عضو `Func` يُفسد المساواة التلقائية للسجل.

### 4.2 إعداد الواجهة `sideConfig` + مكوّن فلتر مشترك

- `frontend/src/utils/sideConfig.ts`: خريطة `side → { label, sections, canManageInterventions,
  hasRestoredFile, ... }` تستبدل ternaries في `DocumentForm.tsx` (راديو/`sideLabel`/
  `canManageInterventions`) و`DocumentBasicsSection.tsx` (تسمية القسم وحقول «الملف المرمم») و
  `AssetsSection.tsx:19` (`applicant || restoration`).
- `frontend/src/components/RestorationFilter.tsx`: مكوّن منتقي «مرمم» مشترك (label/value/queryKey)
  يستبدل النسخ الخمس (في `DocumentsList`/`ArchivedDocumentsList`/`PortalFiles`/`Rotation`/
  `StrikeOffRemindersPage`). **مختلف عن** `RestorationBadge.tsx` القائم (شارة الصف لا المنتقي) —
  لا يُستبدل ولا يُلمس.
- **علاقة بمُساعدات `documentDisplay.ts` القائمة** (`isExecutedLike`/`isIntervener`/`isRestoration`):
  لا يُنشأ نظام موازٍ لها؛ `sideConfig` خريطة **بيانات** تستهلكها المكوّنات، وتُترك المُساعدات كما
  هي أو تُشتق من الخريطة إن كان ذلك أنظف — يُحسم وقت التنفيذ بلا تغيير سلوك.

---

## 5) P3 — تنظيف التسميات

- `DocumentChangeTracker.ValueMaps["GeneralEntitySide"]`: استبدال القيم الحرفية بمصدر `ToLabel`
  لتوحيد التناقض القائم («طالب التنفيذ» في `ValueMaps` مقابل «طالبة التنفيذ» في `ToLabel`).
  ملاحظة: `restoration` **موجود يدويًا الآن** في الخريطة؛ الفائدة الفعلية توحيد التسمية لا إضافة
  الصفة. الصفة غير قابلة للتغيير فلا يظهر الصف اليوم؛ التغيير وقائي للعرض.
- `GeneralEntitySideCatalog.IsApplicantLike`: **يُبقى** كمرجعية دلالية (قرار 0.1.2) — لا يُحذف؛
  وتُحدَّث تعليقاته للإشارة إلى أن التعبيرات الفعلية في `DocumentSidePredicates`. الدقة: الدالة
  **لا تُستهلك في كود C# اليوم** (اختبارات وتعليقات فقط) — إبقاؤها قرارٌ توثيقي لا سلوكي.

---

## 6) مصفوفة الأثر ملف-بملف

| الملف | P1 | P2 | P3 |
|---|---|---|---|
| `Infrastructure/Persistence/DocumentSidePredicates.cs` | جديد | — | — |
| `Infrastructure/Persistence/DocumentRepository.Archive.cs` | ✓ (4 مواضع) | — | — |
| `Infrastructure/Persistence/DocumentRepository.Search.cs` | ✓ (1 موضع) | — | — |
| `Infrastructure/Persistence/DocumentRepository.Circuits.cs` | (خارج النطاق — لا تغيير) | — | — |
| `Infrastructure/Persistence/PortalRepository.cs` | (خارج النطاق — لا تغيير) | — | — |
| `Domain/Enums/GeneralEntitySideCatalog.cs` | تعليق | — | حسم `IsApplicantLike` |
| `Domain/Enums/GeneralEntitySideProfile.cs` | — | جديد | — |
| `Application/Services/DocumentUpsertMapper.cs` | — | ✓ (ثلاثة شروط صريحة) | — |
| `Application/Common/DocumentValidator.cs` | — | ✓ (يشمل `ValidateRestorationSourceFields`) | — |
| `Application/Services/DocumentDelegationService.Helpers.cs` | — | ✓ | — |
| `Application/UseCases/Documents/DocumentStatusCommands.cs` | — | (استدعاء الخريطة فقط؛ تمييز Executed/Deposit يبقى نصيًا) | — |
| `Api/Controllers/DocumentsController.cs` (Generate) | — | ✓ | — |
| `Api/Controllers/PortalController.cs` / `PortalRepository.cs` | — | (لا تغيير) | — |
| `Application/Common/Audit/DocumentChangeTracker.cs` | — | — | ✓ |
| `frontend/src/utils/sideConfig.ts` | — | جديد | — |
| `frontend/src/components/RestorationFilter.tsx` | — | جديد | — |
| `frontend/src/pages/DocumentForm.tsx` + `DocumentBasicsSection.tsx` + `AssetsSection.tsx` + صفحات الفلتر الخمس | — | ✓ | — |
| `tests/.../SideMatrixPostgresTests.cs` | جديد (بجدول ذهبي) | — | — |
| `tests/.../DocumentRestorationValidationTests.cs` | — | (تحديث للمصدر) | — |

> «الملف المرمم» في `FileDataCard.tsx`/`DocumentBasicsSection.tsx`/`Mirror.cs`/`.Sync.cs`/`.Helpers.cs`
> عرضٌ ونسخٌ قائمان — لا تتغيّر سلوكيًا، وتُغطّى باختبار المصفوفة (البند 6 من §3.2) لا بتعديل مباشر.

---

## 7) الاختبارات والطفرات

- **اختبار المصفوفة** (P1): يُعامل على `OrderedSides` مقابل **جدول ذهبي ثابت** (§3.2) — يُشغَّل في
  `backend-postgres`.
- **حياد سلوكي**: كل الاختبارات القائمة (خلفية/واجهة) خضراء بلا تعديل توقع — شرط قبول.
- **اختبارات وحدة للخريطة** (P2): كل صفة تُرجع القدرات المتوقعة (من الجدول الذهبي نفسه لا من تنفيذ
  الخريطة)؛ واختبار أن الخريطة تغطي `OrderedSides` كلها (صفة ناقصة = فشل) — يشمل القدرة الجديدة
  `HasRestoredFile`.
- **طفرة قاتلة لكل تغيير حاسم** (worktree معزول + استرجاع + `SHA256` + `-t:Rebuild`): إزالة صفة من
  تعبير العائلة، قلب علم قدرة (منها `HasRestoredFile` و`GenerationAllowed`)، حذف صفة من `sideConfig`.
- **مراجعتان مستقلتان** (جلسة/وكيل منفصل، قراءة فقط + جدول ادعاء/وسم/دليل) بحكم
  `BLOCK`/`APPROVE WITH FOLLOW-UP`/`APPROVE` — الكاتب لا يكون المراجع.

---

## 8) البوابات

`dotnet build -warnaserror` · `dotnet format --verify-no-changes` · `dotnet test` صنفًا صنفًا ·
`npx oxlint src` · `npx tsc -b` · `npx vitest run` · `npm run build` · الحرّاس (dead-code/determinism/
subhead/module-size/a11y/merge-marker/secrets/migration-watchlist/migration-safety/cancellable/
use-effect-fetch) · `backend-postgres` · `e2e` · `CodeQL`.

---

## 9) الهجرة

**لا هجرة** تضيفها هذه الخطة. خريطة القدرات والتعبيرات و`sideConfig` منطق صرف بلا تغيير مخطط قاعدة
البيانات؛ `migration-guard` يُشغَّل للتأكيد. (السياق الخارجي: هجرة `AddRestorationSourceFields`
مطبّقة فعلًا على البيئة الحية — 14 صفًّا — ولا علاقة لها بتنفيذ هذه الخطة.) إن تطلّب P2 أي تغيير
عمود لاحقًا (غير متوقع) يُدار كتغيير منفصل بخطة هجرة كاملة.

---

## 10) خارج النطاق (إعادة تأكيد)

دمج جداول الأطراف · محرّك صفات ديناميكي · توحيد عائلة «منفذ عليها» في EF · أي تغيير سلوكي ·
توليد Word · إعادة فتح الصفات المنشورة.

---

## 11) قرارات محسومة (لا بنود مفتوحة)

كل بنود الحسم السابقة **حُسمت** (انظر §0.1): PR واحد، إبقاء `IsApplicantLike`، اعتماد
`GeneralEntitySideProfile`، وتوحيد منتقي «مرمم» في `RestorationFilter`، **وحسم قرار توليد
«المتدخلة» (2026-12-08): لا توليد لها** — التغيير السلوكي الوحيد.

**الإغلاق:** نُفِّذت الخطة في `PR` [#475](https://github.com/maarouf003-netizen/docgen/pull/475)
(`46ea2b7f`)، وأُغلقت متابعة `F3` (تغطية `intervener` في الأرشيف/البحث/مرساة الإحصاء) في `PR`
[#476](https://github.com/maarouf003-netizen/docgen/pull/476) (`462d2386`) باخضرار
`backend-postgres`. المراجعة المستقلة: 3 جولات (`docs/audit/20261208-…` + الملحقان +
`docs/audit/20261209-independent-review-F3-side-matrix.md`) — الحكم النهائي
`APPROVE WITH FOLLOW-UP`. سطر الدين في `docs/REVIEW_DEBT.md` **مغلق**. **صفر هجرات.**
