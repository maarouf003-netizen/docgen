# PLAN — الحالة الجديدة «الجهة العامة متدخلة»

> **التاريخ:** 2026-12-05 · **الفرع:** `feature/public-entity-intervener` (من `origin/master`) · **الحالة:** خطة معتمدة للمناقشة — **لا كود بعد**.
> **المرجع داخل المستودع:** `docs/audit/463-w13-executed-parties-heir-first-20261205.md` (وملف `HANDOFF-W13-CONTEXT.md` خارج المستودع للسياق).
> **مراجعة ذاتية نقدية (C1–C7) + مراجعة مستقلة (وكيل منفصل) — الحكم `APPROVE WITH FOLLOW-UP`** أُدمجت بنودها أدناه.
> لا يحتوي هذا الملف أي أسرار.

---

## 0) القرارات المعتمدة من المالك (مصدر الحقيقة)

| # | البند | القرار |
|---|---|---|
| 1 | الشكل | **ملف تنفيذي مستقل** (رقم أساس/سنة/دائرة/تدوير) — صفة رابعة `intervener` |
| 2 | الأطراف الأصلية | **طالب تنفيذ + منفذ عليه** بنموذج كامل (طبيعي/اعتباري/جهة عامة) |
| 3 | نموذج الورثة | **«الوارث أولًا»** (كل حيٍّ صف مستقل + المورث حقل `DeceasedName`) |
| 4 | الممثل الشرعي | **اختياري** |
| 5 | الجهة المتدخلة | **جهة عامة واحدة** «طالبة التدخل»؛ غيرها عبر زر «إضافة متدخل» القائم |
| 6 | المطالبة | موضوع التدخل (نص) + مبالغ اختيارية بعملات (مصرفي/عادي)؛ غير المالي بلا مبلغ |
| 7 | منفذ عليه المطالبة | **المنفذ عليه الأصلي في الملف** (دلالي ضمني) |
| 8 | آلة الحالة | آلة «طالبة تنفيذ» **بلا** تريث/محال الى البداية/إنابة/استرداد |
| 9 | تنطبق | الاستئناف والنقل والتدوير وتذكيرات الشطب |
| 10 | لا تنطبق | **الإنابة** |
| 11 | الإحصاء/البحث/التصدير | معاملة **«طالبة تنفيذ»** |
| 12 | تاريخ الفترة | **لا «تاريخ قيد ملف»** — حقل جديد **«تاريخ التدخل»** (`InterventionDate`) |
| 13 | منع التدخل | يبقى منع التدخل في «عرض وايداع» |
| 14 | البيانات | تبدأ فارغة |

### 0.1 قرارات مالك محسومة (2026-12-05)

| # | البند | المرجع | القرار |
|---|---|---|---|
| D1 | المسودة | G10 | **لا «تحت رفع»** — يُقيَّد مباشرة برقم وسنة الملف (الحالة الأولى «متداول») |
| D2 | «منفذ جزئيا» | G4 | **يُبقى** «منفذ جبريا جزئيا»، ومخرجه عبر التراجع إلى «متداول» ثم التنفيذ الكامل |
| D3 | «براءة الذمة» | G11 | **نعم** يلزم «رقم/تاريخ كتاب براءة الذمة» عند «منفذ بالتسوية» (اتساقًا مع «الطالبة») |

---

## 1) القرار المعماري

**صفة رابعة `intervener` في `Documents` + أطراف جديدة + وراثة آلة/إحصاء/بحث/تصدير «الطالبة».**

الكود يفصّل بين **نمطين** (نتيجة المراجعة):

- **النمط أ** `IsExecutedLike(side)` أو `!= executed && != deposit` — `intervener` يسقط في «الطالبة» **كما نريد**
  (حالة/إحصاء/بحث/تصدير/تدوير).
- **النمط ب** `== GeneralEntitySideCatalog.Applicant` **صراحةً** — `intervener` **يُستثنى** إن لم يُصحَّح.

**القرار:** إضافة `IsApplicantLike(side) => side is Applicant or Intervener` واستبدال كل `== Applicant` به.

---

## 2) تعديل الكتالوج `GeneralEntitySideCatalog`

```csharp
public const string Intervener = "intervener";
public static readonly IReadOnlyList<string> OrderedSides = new[]
{ Applicant, Executed, Deposit, Intervener };          // ترتيب قيد CHECK — آخرًا
public static string ToLabel(string side) => side switch
{ Intervener => "الجهة العامة متدخلة", /* ... */ };
public static bool IsIntervener(string? side) => side == Intervener;
public static bool IsApplicantLike(string? side) => side is Applicant or Intervener;
```

`ValidSides` يُشتق من `OrderedSides`. `IsExecutedLike` **لا يتغير** (`executed || deposit`).

---

## 3) كيانات جديدة

### 3.1 `IntervenerPublicEntity` (الجهة العامة طالبة التدخل — صف واحد)

`Id · DocumentId · Name · Branch · Governorate · RegistryId (int?) · Registry · Document`
— **≤1**، والاسم/الفرع/المحافظة من السجل عبر **تعميم** `ResolveRegistryAsync` (انظر §6.2) لأن
توقيعه الحالي مقيّد بـ`DocumentIntervention` حصرًا.

### 3.2 `IntervenerParty` (الأطراف الأصلية — موحّد بعمود `Role`)

`Id · DocumentId · Role (applicant|executed) · PartyNature (natural|legal|public)`

| الطبيعة | الحقول |
|---|---|
| `natural` | `Name` `Father` `Family` `Mother` `Birth` `Register` `NationalId` · `AddressType` `Address` · `RepresentationType` · `Deceased*` · `Representative*` (اختياري) |
| `legal` | `Name` (اعتباري) · `RegistrationNumber` `RepresentedBy` · `AddressType` `Address` · `Governorate` |
| `public` | `RegistryId` + `Name` `Branch` `Governorate` · `Registry` |

### 3.3 حقول جديدة على `Document`

| الحقل | الكيان | العقد (DTO) | ملاحظة |
|---|---|---|---|
| `InterventionDate` | `DateTime?` | `string?` (نص حر) | **«تاريخ التدخل»** — مرساة الفترة |
| `PublicEntityLetterNumber` | `string?` (100) | `string?` | رقم كتاب الجهة العامة |
| `PublicEntityLetterDate` | `DateTime?` | `string?` (نص حر) | تاريخ كتاب الجهة العامة |
| `InterventionSubject` | `string?` (2000) | `string?` | موضوع التدخل |

- المبالغ: إعادة استخدام `ContractTypeSelector` + `Amount*`/`InclusionAmount*` + `Annexes` +
  `ContractNumber`/`ContractDate` (المبلغ اختياري).
- `FileReceiptNumber`/`FileReceiptDate` و`Notes` تُعاد استخدامها.

### 3.4 «المتدخل (إن وجد)»

إعادة استخدام `DocumentIntervention` (طبيعي/اعتباري/جهة عامة)؛ `EnsureSupportedSide` يسمح
`intervener` ويبقى يمنع `deposit`.

---

## 4) آلة الحالة المُقيّدة

`intervener` يستخدم `ExecStatus`/`ExecSubStatus` (لا `ExecutedStatus`).

| الحالة الحالية | الانتقالات |
|---|---|
| «متداول» | منفذ بالتسوية · منفذ جبريا (جزئيا/كاملا) · مشطوب |
| «منفذ بالتسوية» | (نهائية) |
| «منفذ جبريا» | (نهائية) |
| «مشطوب» | (نهائية) |

**كل مسارات الحالة يجب ربطها (لا نقطة واحدة):**

1. **خلفية تغيير الحالة**: `DocumentStatusCommands.cs:111` — دالة `AllowedStatusChangesForIntervener(currentState)`.
2. **واجهة تغيير الحالة** (G2): `frontend/src/utils/documentStatus.ts:165-191` (`allowedTargetsOf`) —
   فرع `intervener` يقصّ الأهداف على (منفذ بالتسوية/منفذ جبريا/مشطوب/تراجع) بلا تريث/محال/إنابة.
3. **التراجع** (`CanRevert`): من «منفذ بالتسوية» و«منفذ جبريا» فقط (لا تريث).
4. **الشطب** و**التجديد** (`RenewalModal.tsx:56/65/70`): يتأكدان أن `intervener` لا يمر بمسارات تريث/محال.
5. **منع الإنابة** (G3): تحويل `DocumentDelegationService.Helpers.cs:24` (`ValidateSourceForDelegation`)
   وواجهة `documentStatus.ts:122` (`canDelegateSource`) من **قائمة سوداء** (`IsExecutedLike`) إلى
   **قائمة بيضاء** (صفة `applicant` فقط) — وإلا `intervener` (غير executed-like) يجتاز الفحص ويُقبل
   تسطير إنابة خلافًا للقرار 10.

قيد `CK_Documents_ExecStatus` لا يتغير. حقول «منفذ بالتسوية» (`baraet*`) والجبري (`forcedExecutionDate`
+ `execSubStatus` + `Collected*`) تُعاد استخدامها.

---

## 5) التحقق الجديد

`DocumentValidator.ValidateIntervenerRequest` (لصفة `intervener` بعد `ValidateSide`):

1. مقيد برقم وسنة الملف (**لا مسودة** — D1؛ الحالة الأولى «متداول»).
2. مصرفي **وعادي** مسموح.
3. **≥1 طالب أصلي** و**≥1 منفذ عليه أصلي** و**=1 جهة عامة متدخلة** (فرع مخصص في `ValidatePartiesPresent`).
4. الطرف الطبيعي: `RepresentationType` صالح؛ `DeceasedName` مع صفتي التركة؛ الممثل اختياري.
5. الطرف `public`: `RegistryId` إلزامي ويُحل من السجل.
6. لا مقترض/كفلاء/أموال.
7. المبالغ اختيارية.
8. استثناء `intervener` من `ValidateRegistrationDate` + إلزام `InterventionDate`.
9. **التقاط الصفة قبل التطبيع** (G9): `ValidateSide` يطبّع الفارغ إلى `applicant` — يلزم اختبار يثبت
   وصول `'intervener'` من `DocumentForm`/payload دائمًا (وليس السقوط الصامت إلى `applicant`).
10. **`NormalizeCollections`** (G7-ت): إضافة قائمتَي `intervener` الجديدتين (لا تُسقَط عناصر `null` فقط).

---

## 6) مصفوفة الأثر ملف-بملف (مكتملة بعد المراجعة المستقلة)

### 6.1 يتغيّر (جديد)
`GeneralEntitySideCatalog.cs` · `IntervenerPublicEntity.cs` · `IntervenerParty.cs` · `Document.cs`
(4 حقول + مجموعتا تنقل) · `Intervener*Configuration.cs` · `DocumentConfiguration.cs` (قيد + فهارس) ·
هجرة جديدة.

### 6.2 يتغيّر (تحقق/خدمة/مزامنة)
`DocumentValidator.cs` (كل §5) · `DocumentUpsertMapper.cs` (فرع `intervener` صريح) ·
`DocumentInterventionRules.cs` (تعميم `ResolveRegistryAsync` ليقبل الكيانات الثلاثة) ·
`DocumentAppealService.Parties.cs` (أطراف الاستئناف — G5) ·
`AppealSnapshotSerializer` (أنواع `Kind` جديدة + `UpdateEntityParties`) ·
`PublicEntityService.Sync.cs` (امتداد مزامنة الأسماء) ·
`DocumentSearchTextBuilder.cs` · `DocumentChangeTracker.cs` · `DocumentStatusCommands.cs` ·
`DocumentDelegationService*.cs` (قائمة بيضاء) · `DTOs/*`.

### 6.3 مواضع `== Applicant` الصريحة (تحويل إلى `IsApplicantLike`)

| الموضع | الأثر إن تُرك |
|---|---|
| `Archive.cs:111-112` | المشطوب `intervener` يختفي |
| `Archive.cs:170` | تذكيرات الشطب لا تشمله |
| `Archive.cs:307-313` | المنفذ يختفي |
| `Search.cs:295-304` | المنفذ يتسرب للمتداول |
| `Archive.cs:410-411` | (غير مؤثر — محال مستبعد) |
| `UpsertMapper.cs:237` | فرع `intervener` صريح |

### 6.4 الإحصاء — مرساة الفترة (يتغيّر في **5 مواضع**)

`intervener → InterventionDate ?? LocalDateOf(CreatedAt)` في:

1. `StatisticsRepository.Manager.cs:65/141` (`PeriodDate`)
2. `StatisticsRepository.Manager.cs:223/238` (`GetManagerLawyerStatsAsync`) — **كان مغفلًا (G1)**
3. `StatisticsRepository.Periods.cs:28` (`GetAvailablePeriodsAsync`) — **كان مغفلًا (G1)**
4. `StatisticsRepository.Dashboard.cs:85` (`GetMonthlyStatsAsync`) — **كان مغفلًا (G1)**
5. أعلام `PeriodDateFromCreatedAt`/`PeriodDateReceiptMissing` (فرع `intervener`)

### 6.5 البوابة — ثلاث دوال (G8)

`PortalRepository.cs`: `ScopePredicate` (`:27-38`) + `GetDocumentScopeKeysAsync` (`:53-83`) +
`CountDocsPerEntryAsync` (`:363-395`) — تُضاف الروابط `IntervenerPublicEntity.RegistryId` و
`IntervenerParty.RegistryId` (حيث `public`). عمود `ApplicantRegistryId` **لا يُعاد استخدامه**.

### 6.6 العرض/التصدير/التسمية (G6)

`DocumentDisplayName.cs:18/21` · `DocumentText.cs:36` (`RotationDisplayName`) ·
`ExcelExportService.cs:274/292` (`ApplicantText`/`FullName`) · واجهة `documentDisplay.ts:29-30/37-73`
(`fullName`/`applicantName`/`identityName`) — تُوسَّع لتشمل اسم الجهة المتدخلة و/أو الأطراف الأصلية
بدل عرض اسم فارغ.

### 6.7 الواجهة (كاملة)

`types/document.ts` (`GeneralEntitySide` union) · `types/entity.ts:104` (منتقي السجل) ·
`utils/documentStatus.ts:122/165` (`canDelegateSource`/`allowedTargetsOf`) ·
`utils/documentDisplay.ts` · `docs/openapi/docgen-v1.json` + `api/generated.ts` ·
`pages/DocumentForm.tsx` + `pages/documentForm/*` (`documentFormValidation.ts:42-54`
`documentFormPayload.ts:82` `useDocumentFormState.ts:161` `useDocumentParties` `useDocumentSubmit`) ·
`components/form/IntervenerSideSections.tsx` + `intervenerSide/*` ·
`components/view/PartiesCard.tsx:354/361` · `components/view/FileDataCard.tsx:30/142` ·
`components/view/ExecutoryDocumentCard.tsx:9-10` · `components/view/viewFormat.ts:404/413` ·
`components/appeal/appealOptions.ts:124/148` · `components/RenewalModal.tsx:56/65/70` · فلاتر القوائم والتصدير.

---

## 7) الهجرة

**هجرة واحدة جديدة:**

1. جدول `IntervenerPublicEntities` + جدول `IntervenerParties` (بفهارس FK على `DocumentId` — G7).
2. أعمدة `Documents`: `InterventionDate` (timestamptz) · `PublicEntityLetterNumber` (varchar 100) ·
   `PublicEntityLetterDate` (timestamptz) · `InterventionSubject` (varchar 2000).
3. إعادة بناء قيد `CK_Documents_GeneralEntitySide` ليشمل `'intervener'` — **يستلزم `ACCESS EXCLUSIVE`
   lock** على `Documents` (قفل كتابة لحظي) ⇒ تُخطَّط **نافذة نشر** (G7).

**إلزاميات:** الهجرة باسمها وعددها في التقرير؛ `dotnet ef database update --context
DocGeneratorPostgresDbContext` **فقط**؛ تُضاف إلى `RUN_GUIDE §9` + `AGENTS.md` watchlist +
`scripts/migration-safety-allowlist.json`؛ `Database:AutoMigrate=false`.

---

## 8) العقود والاختبارات والطفرات

- عقود: تتبّع كل حقل من الواجهة → `DTO` → `Service` → قاعدة → عرض/إحصاء؛ `InterventionDate`/
  `PublicEntityLetterDate` نص حر → `DateTime?` عبر `ParseDateTime`/`FreeDateParser`.
- اختبارات: التحقق (مقبول/مرفوض + إلزام `InterventionDate` + التقاط الصفة قبل التطبيع) · التدخل ·
  الحالة (منع تريث/محال/إنابة في كل المسارات) · الإحصاء (مرساة `InterventionDate` في المواضع الخمسة) ·
  البوابة (الدوال الثلاث) · مزامنة الأسماء + لقطات الاستئناف · القوائم (مشطوبة/منفذة/تذكيرات/تصدير) ·
  واجهة (نموذج/بطاقة/حالة/جوال 375px).
- **طفرة قاتلة لكل اختبار جديد/حاسم** (worktree معزول + استرجاع + `SHA256` + `-t:Rebuild`).

---

## 9) البوابات والمراجعة

البوابات الست + `e2e` · مراجعة ذاتية نقدية على `git diff` · **مراجعة مستقلة على الكود قبل الدمج**
(جلسة منفصلة + طفرات + جدول «ادعاء/وسم/دليل» حيث يصبح «مثبت» ممكنًا) · توثيق
`docs/audit/NNN-public-entity-intervener-…`.

---

## 10) خارج النطاق

توليد `Word` · لا تغيير على «المتدخل» الحالي أو «عرض وايداع» · لا هجرة بيانات.

---

## 11) تنبيه توثيقي منفصل

تناقض `RemoveExecutedHeirsTable` («معلّقة» في `AGENTS.md`/`RUN_GUIDE §9` رغم تطبيقها على Supabase)
يُصحَّح بتغيير وثائقي منفصل (بموافقة المالك المسبقة).
