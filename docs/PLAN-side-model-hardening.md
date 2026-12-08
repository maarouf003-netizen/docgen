# PLAN — توحيد نموذج الصفات (`GeneralEntitySide`) بعد صفتي «متدخلة» و«طالبة ترميم»

> **التاريخ:** 2026-12-06 · **الحالة:** خطة معروضة للموافقة — **لا كود بعد**.
> **السياق:** دُمجت ونُشرت صفتا `intervener` (PR #461/#462) و`restoration` (PR #463)، والهجرة مطبّقة
> (13 صفًّا). هذه الخطة تحسين جودة **غير عاجل** — الميزتان تعملان وسليمتان.
> **المرجع:** `docs/PLAN-public-entity-intervener.md`، `docs/PLAN-public-entity-restoration.md`،
> لقطات `docs/audit/463/464/465*`.
> لا يحتوي هذا الملف أي أسرار.

---

## 0.1) قرارات المالك المحسومة (2026-12-06)

| # | البند | القرار |
|---|---|---|
| 1 | نطاق التنفيذ | **PR واحد محايد سلوكيًا** يجمع P1 + P2 + P3 (أصغر سطح مراجعة وأسهل إثبات حياد) |
| 2 | `IsApplicantLike` | **يُبقى** كمرجعية دلالية للاستهلاك في C#/الاختبارات (لا يُحذف) — والتعبيرات الفعلية في `DocumentSidePredicates` |
| 3 | اسم الخريطة | **`GeneralEntitySideProfile`** معتمد كما هو مقترح |
| 4 | منتقي «مرمم» | **مكوّن مشترك** `RestorationFilter` يوحّد النسخ الخمس (بلا تغيير سلوك/`aria-label`) |

---

## 0) الخلاصة التنفيذية

الإضافتان أُنشئتا وفق أنماط المشروع وبلا عيب بنيوي، لكنهما كشفتا نمط مخاطرة واحدًا: **توزيع قرار
الصفة على شروط صريحة متعددة** (11 موضعًا `GeneralEntitySideCatalog.Applicant` خلفيًا، و29 `IsExecutedLike`
و18 `IsIntervener`)، فيُصبح «نسيان صفة جديدة في شرط صريح» هو عيب هذه البنية. الحل المقترح **توحيد
موجّه** (لا إعادة هيكلة شاملة): تعبيرات عائلات موحّدة + اختبار «مصفوفة الصفات» + خريطة قدرات، مع
إبقاء استعلامات EF صريحة/قابلة للترجمة.

---

## 1) الدافع (مُقاس لا انطباع)

| المؤشر | القيمة | الملاحظة |
|---|---|---|
| `GeneralEntitySideCatalog.Applicant` صريحًا في الخلفية | 11 موضعًا | قوائم/أرشيف/بحث/مطبع/إنابة |
| `IsExecutedLike` / `IsIntervener` / `IsRestoration` | 29 / 18 / 3 | تفريع عبر التحقق/الحالة/الإحصاء/البوابة/العرض |
| مواضع قوائم عائلة الطالبة الصريحة في EF | 5 (`Archive.cs` ×4 + `Search.cs` ×1) | `Applicant \|\| Intervener \|\| Restoration` مكررة |
| مواضع مرساة الإحصاء بالصفة | 5 (`Manager` ×2، `Periods`، `Dashboard`، الأعلام) | ternary على `Executed`/`Intervener`/باقي |
| منتقي فلتر «مرمم» مكرر في الواجهة | 5 ملفات | `DocumentsList`/`ArchivedDocumentsList`/`PortalFiles`/`Rotation`/`StrikeOffReminders` |

**الخلاصة:** التكرار حقيقي لكن محدود ومختبَر. القيمة الأعلى هي **منع الفئة** (نسيان الصفة الجديدة)
بوسيلتين رخيصتين: تعبيرات موحّدة + اختبار مصفوفة — لا إعادة كتابة المنطق.

---

## 2) النطاق

### داخل النطاق
- **P1** — تعبيرات عائلات الصفة (EF) + اختبار مصفوفة الصفات (Side Matrix).
- **P2** — `GeneralEntitySideProfile` (خريطة قدرات) تستهلكها الخلفية؛ وإعداد `sideConfig` + مكوّن
  فلتر مشترك في الواجهة.
- **P3** — تنظيف: تسميات `DocumentChangeTracker` على `ToLabel`، وحسم مصير `IsApplicantLike`.

### خارج النطاق (قرار صريح — لا تُنفَّذ الآن)
- دمج جداول الأطراف (`ExecutionApplicant`/`ExecutedNaturalPerson`/`ExecutedPublicEntity`/
  `IntervenerParty`/`ApplicantPublicEntity`) في نموذج موحّد — هجرة بيانات + كل الاستعلامات والواجهة.
- محرّك صفات ديناميكي (plugin/registry وقت التشغيل) — هندسة زائدة لخمس صفات مستقرة.
- أي تغيير سلوكي على الصفات القائمة (P1–P3 يجب أن تكون **محايدة سلوكيًا** حرفيًا).

---

## 3) P1 — تعبيرات العائلات + اختبار المصفوفة

### 3.1 تعبيرات العائلات (مصدر واحد، قابل للترجمة)

ملف جديد `DocGenerator.Infrastructure/Persistence/DocumentSidePredicates.cs`:

```csharp
/// تعبيرات عائلات الصفة القابلة للترجمة في EF — المصدر الوحيد لقوائم «طالبة تنفيذ».
public static class DocumentSidePredicates
{
    /// عائلة «طالبة تنفيذ»: applicant + intervener + restoration (القوائم/الأرشيف/البحث/تذكيرات الشطب).
    public static readonly Expression<Func<Document, bool>> ApplicantFamily =
        d => d.GeneralEntitySide == GeneralEntitySideCatalog.Applicant
            || d.GeneralEntitySide == GeneralEntitySideCatalog.Intervener
            || d.GeneralEntitySide == GeneralEntitySideCatalog.Restoration;

    /// «طالب التنفيذ/طالب الترميم» فقط (يستثني التدخل): ورود الملف وقائمة الجهات الطالبة.
    public static readonly Expression<Func<Document, bool>> ApplicantOrRestoration =
        d => d.GeneralEntitySide == GeneralEntitySideCatalog.Applicant
            || d.GeneralEntitySide == GeneralEntitySideCatalog.Restoration;
}
```

**الاستبدال:** المواضع الخمسة الصريحة في `DocumentRepository.Archive.cs:111,175,319,426` و
`DocumentRepository.Search.cs:322` تستدعي `DocumentSidePredicates.ApplicantFamily` بدل القوائم
الحرفية (سلوك مطابق — نفس البنية المنطقية). لا تُلمس `ScopePredicate` في البوابة (يعتمد على
المجموعات لا الصفة). تُحدَّث تعليقات `GeneralEntitySideCatalog.IsApplicantLike` للإشارة إلى أن
التعبير الفعلي صار هنا (وأنهما ليسا مترادفين: التعبير EF، والدالة C# للاستهلاك الدلالي).

> **قاعدة ملزمة:** لا تُستدعى أي دالة C# داخل `Where`؛ تُستخدم التعبيرات أعلاه حصرًا (تُترجم إلى
> SQL). تُثبَّت الحياد السلوكي باختبارات القوائم القائمة (خضراء قبل/بعد بلا تغيير توقع).

### 3.2 اختبار مصفوفة الصفات (الضمانة الحقيقية)

اختبار جديد `DocGenerator.Api.Tests/SideMatrixPostgresTests.cs` (نمط `PostgresTestDatabase` كسائر
اختبارات Postgres): لكل صفة في `GeneralEntitySideCatalog.OrderedSides` يُزرع ملف ويُتحقق من:

1. **القوائم/الأرشيف/البحث/تذكيرات الشطب** — الصفة تدخل حيث تنتمي عائلتها وتُستثنى من غيرها
   (الفلتر `generalEntitySide` يعيد الصفة وحدها في كل نقاط القائمة السبع).
2. **مرساة الإحصاء** — `PeriodDate` ينتخب المرساة الصحيحة لكل صفة (`FileReceiptDate`/`InterventionDate`/
   `RegistrationDate`).
3. **آلة الحالة** — `AllowedStatusChangesForSide` يعطي الكاملة للطالبة/الترميم والمقيّدة للتدخل.
4. **الإنابة** — القائمة البيضاء تسمح `applicant`/`restoration` فقط.
5. **حارس التوليد** — يمنع `executed`/`deposit`/`restoration` ويسمح `applicant`.

> كل حالة تُشتق توقعاتها من **بيانات الخريطة/العائلة** (لا توقعات مكتوبة يدويًا لكل صفة) — فأي صفة
> سادسة تُضاف لـ`OrderedSides` تُمرَّر تلقائيًا عبر المصفوفة وتسقط إن لم تُعرَّف قدراتها.

### 3.3 حياد سلوكي إلزامي

P1 **يجب** أن يمرّ كل اختبار قائم بلا تعديل توقع؛ أي تغيير توقع = إشارة انحراف عن الحياد (يُحسم قبل
الاستمرار).

---

## 4) P2 — خريطة القدرات (خلفية) + إعداد الواجهة

### 4.1 `GeneralEntitySideProfile` (Domain)

سجل ثابت (لا كيان ولا هجرة) يصف قدرات كل صفة كمصدر واحد للقرارات **غير الاستعلامية**:

```csharp
public sealed record GeneralEntitySideProfile(
    string Side,
    bool IsExecutedLike,
    bool HasFileArrival,           // حقلا ورود الملف
    bool HasApplicantEntities,      // قائمة الجهات الطالبة
    bool HasBorrowerParties,        // مقترض/كفلاء/ورثة/أموال
    bool AllowsInterventions,       // المتدخلون (deposit = false)
    bool AllowsDelegation,          // الإنابة (applicant/restoration فقط)
    bool AllowsDraft,               // المسودة (executed/deposit/intervener = false)
    bool RequiresRegistrationDate,  // تاريخ القيد (applicant/restoration فقط)
    bool GenerationAllowed,         // توليد Word (applicant فقط حاليًا؛ restoration مؤجَّل)
    Func<string, IReadOnlySet<string>> StatusTargets); // آلة الحالة

public static class GeneralEntitySideProfiles
{
    public static GeneralEntitySideProfile Of(string side) => side switch { ... }; // جدول صريح
}
```

**الاستهلاك (بدون تغيير سلوك):**
- `DocumentUpsertMapper.ApplyRequest`: `HasFileArrival`/`HasApplicantEntities` بدل الشرطين الصريحين.
- `DocumentValidator` (ValidateExecutedRequest/ValidateIntervenerRequest/ValidatePartiesPresent/
  ValidateRegistrationDate): فحص القدرات بدل `IsExecutedLike`/`IsIntervener` المتفرقة.
- `DocumentDelegationService.Helpers`: `AllowsDelegation` بدل القائمة البيضاء الحرفية (مع الإبقاء على
  رسالة الخطأ).
- `DocumentsController.Generate`: `GenerationAllowed` بدل حارسَي `IsExecutedLike`/`IsRestoration`.
- `DocumentStatusCommands`: يبقى على `AllowedStatusChangesForSide` (الخريطة تستدعيه).

> **مهم:** خريطة القدرات **لا** تدخل استعلامات EF ولا مراسي الإحصاء في SQL (تُبقى تعبيرات P1/
> النمط الحالي للترجمة). هدفها تقليص قرارات التحقق/المطبع/الأوامر في C# إلى مصدر واحد.

### 4.2 إعداد الواجهة `sideConfig` + مكوّن فلتر مشترك

- `frontend/src/utils/sideConfig.ts`: خريطة `side → { label, sections, canManageInterventions, ... }`
  تستبدل ternaries في `DocumentForm.tsx` (راديو/`sideLabel`/`canManageInterventions`) و
  `DocumentBasicsSection.tsx` (تسمية القسم).
- `frontend/src/components/RestorationFilter.tsx`: مكوّن منتقي «مرمم» مشترك (label/value/queryKey)
  يستبدل النسخ الخمس (في `DocumentsList`/`ArchivedDocumentsList`/`PortalFiles`/`Rotation`/
  `StrikeOffRemindersPage`).

---

## 5) P3 — تنظيف التسميات

- `DocumentChangeTracker.ValueMaps["GeneralEntitySide"]`: استبدال القيم الحرفية بمصدر `ToLabel`
  (يوحّد «طالبة/طالب» ويشمل `restoration` تلقائيًا). لاحظ: الصفة غير قابلة للتغيير فلا يظهر الصف
  اليوم؛ التغيير وقائي للعرض.
- `GeneralEntitySideCatalog.IsApplicantLike`: **يُبقى** كمرجعية دلالية (قرار 0.1.2) — لا يُحذف؛
  وتُحدَّث تعليقاته للإشارة إلى أن التعبيرات الفعلية في `DocumentSidePredicates`.

---

## 6) مصفوفة الأثر ملف-بملف

| الملف | P1 | P2 | P3 |
|---|---|---|---|
| `Infrastructure/Persistence/DocumentSidePredicates.cs` | جديد | — | — |
| `Infrastructure/Persistence/DocumentRepository.Archive.cs` | ✓ | — | — |
| `Infrastructure/Persistence/DocumentRepository.Search.cs` | ✓ | — | — |
| `Domain/Enums/GeneralEntitySideCatalog.cs` | تعليق | — | حسم `IsApplicantLike` |
| `Domain/Enums/GeneralEntitySideProfile.cs` | — | جديد | — |
| `Application/Services/DocumentUpsertMapper.cs` | — | ✓ | — |
| `Application/Common/DocumentValidator.cs` | — | ✓ | — |
| `Application/Services/DocumentDelegationService.Helpers.cs` | — | ✓ | — |
| `Application/UseCases/Documents/DocumentStatusCommands.cs` | — | (استدعاء الخريطة) | — |
| `Api/Controllers/DocumentsController.cs` (Generate) | — | ✓ | — |
| `Api/Controllers/PortalController.cs` / `PortalRepository.cs` | — | (لا تغيير) | — |
| `Application/Common/Audit/DocumentChangeTracker.cs` | — | — | ✓ |
| `frontend/src/utils/sideConfig.ts` | — | جديد | — |
| `frontend/src/components/RestorationFilter.tsx` | — | جديد | — |
| `frontend/src/pages/DocumentForm.tsx` + `DocumentBasicsSection.tsx` + صفحات الفلتر الخمس | — | ✓ | — |
| `tests/.../SideMatrixPostgresTests.cs` | جديد | — | — |
| `tests/.../DocumentRestorationValidationTests.cs` | — | (تحديث للمصدر) | — |

---

## 7) الاختبارات والطفرات

- **اختبار المصفوفة** (P1): يُعامل على `OrderedSides` لكل القدرات (§3.2) — يُشغَّل في `backend-postgres`.
- **حياد سلوكي**: كل الاختبارات القائمة (خلفية/واجهة) خضراء بلا تعديل توقع — شرط قبول.
- **اختبارات وحدة للخريطة** (P2): كل صفة تُرجع القدرات المتوقعة؛ واختبار أن الخريطة تغطي `OrderedSides`
  كلها (صفة ناقصة = فشل).
- **طفرة قاتلة لكل تغيير حاسم** (worktree معزول + استرجاع + `SHA256` + `-t:Rebuild`): إزالة صفة من
  تعبير العائلة، قلب علم قدرة، حذف صفة من `sideConfig`.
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

**لا هجرة.** خريطة القدرات والتعبيرات و`sideConfig` منطق صرف بلا تغيير مخطط قاعدة البيانات؛
`migration-guard` يُشغَّل للتأكيد. إن تطلّب P2 أي تغيير عمود لاحقًا (غير متوقع) يُدار كتغيير منفصل
بخطة هجرة كاملة.

---

## 10) خارج النطاق (إعادة تأكيد)

دمج جداول الأطراف · محرّك صفات ديناميكي · أي تغيير سلوكي · توليد Word · إعادة فتح الصفات المنشورة.

---

## 11) قرارات محسومة (لا بنود مفتوحة)

كل بنود الحسم السابقة **حُسمت** (انظر §0.1): PR واحد محايد، إبقاء `IsApplicantLike`، اعتماد
`GeneralEntitySideProfile`، وتوحيد منتقي «مرمم» في `RestorationFilter`. لا توجد أسئلة متبقية —
بانتظار الموافقة الصريحة على الخطة لبدء التنفيذ على فرع `refactor/side-model-hardening` من
`origin/master`.
