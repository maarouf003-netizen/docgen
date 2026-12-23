# خطة إضافة نوع السند «احتياطي» (قرار حجز احتياطي)

> **التاريخ:** 2026-12-23
> **الحالة:** نُفِّذت الخطة على الفرع `feature/precautionary-seizure-type` (2026-12-23) — روجعت مراجعة مستقلة (`APPROVE WITH FOLLOW-UP` بعد رفع الحجب) وبانتظار بوابات PostgreSQL ودمج PR.
> **المرجعية:** `AGENTS.md` (المعايير البرمجية الصارمة، قواعد التواريخ الحرة، هجرات PostgreSQL، المراجعة المستقلة)، وقرارات المالك المسجّلة أدناه.

---

## 0. سجل القرارات المعتمدة من المالك

| # | القرار |
|---|---|
| 1 | يُضاف نوع سند جديد باسم **«احتياطي»** إلى قائمة «نوع السند» (`contractTypeSelector`) في نموذج إدخال الملف الجديد. |
| 2 | «احتياطي» **لصفة «الجهة العامة طالبة التنفيذ» فقط**؛ لا يظهر لـ«طالبة ترميم» ولا «متدخلة» ولا «منفذ عليها/عرض وايداع». |
| 3 | حقول «احتياطي» وسلوكه الميداني **مطابقة لـ«عادي»**: المبالغ في `InclusionAmount*`، المحكمة مصدرة القرار/رقم القرار/تاريخ القرار، المتضمن/الملاحظات، «منفذ عليه» بدل «كفيل»، بلا ملاحق عقد. |
| 4 | صياغة مخرجات Word الخاصة بالاحتياطي **مؤجلة** لمرحلة لاحقة بقرار المالك؛ يُمنع في هذه المرحلة أي تغيير في نصوص القوالب. |
| 5 | عند اختيار «احتياطي» يظهر حقل منسدل جديد بعنوان **«نوع الحجز الاحتياطي»** بقيمتين: `عادي` و`مصرفي`، **إلزامي**، وقيمته الافتراضية `عادي`. |
| 6 | **لا يمكن تحويل أي ملف قائم إلى «احتياطي»**؛ الاحتياطي يُنشأ احتياطيًا في الأصل. كما يُقفل تغيير نوع السند **من** «احتياطي» إلى غيره حفاظًا على سلامة البيانات. |
| 7 | **لا يوجد تدخّل (متدخلون) في الحجوز الاحتياطية** إطلاقًا (واجهة + خلفية). |
| 8 | **لا توجد إنابة على الحجوز الاحتياطية إطلاقًا** (واجهة + خلفية). |
| 9 | حالات الاحتياطي المسموحة فقط: **تحت رفع → متداول → منفذ**. ممنوع: تريث، مشطوب، محال الى البداية، مسترد، منفذ جزئيًا، منفذ إنابة. |
| 10 | **لا توجد تسوية ولا تنفيذ جبري في الاحتياطي إطلاقًا**: لا يُستخدم `ExecutedBySettlement` ولا `ExecutedForcibly` ولا `ExecSubStatus` ولا حقول البراءة/الإحالة القطعية/الأموال المباعة. عند اختيار حالة **«منفذ»** (حالة مخزَّنة جديدة بقيمة `منفذ`) يُطلب **حقل تاريخ واحد فقط** (إلزامي) — ويُعتبر الملف منفذًا بهذه الحالة وبهذا التاريخ. |
| 11 | يُبقى **التراجع عن الحالة** من «منفذ» إلى «متداول» متاحًا للاحتياطي (تصحيحًا)، ولا يُنشئ حالة جديدة. |
| 12 | **الإحصاءات:** بطاقة مستقلة بعنوان **«حجوز احتياطية»**، محتواها: (أ) الرقم الكبير = عدد الحجوز الاحتياطية **المسجّلة خلال الفترة**، (ب) سطر **الحالة عند نهاية الفترة**: تحت رفع / متداول / منفذ، (ج) تفصيل النوعين **مصرفي/عادي** مع المبالغ بعملاتها. |
| 13 | يُضاف تفصيل **«منها حجوز احتياطية»** بنوعيه ومبالغه داخل بطاقة **«الملفات المسجلة»**، مع بقاء الاحتياطي داخل إجمالي «المسجلة» وداخل سطر «طالبة تنفيذ» (مجموعة فرعية لا بندًا منفصلًا). |
| 14 | في التفصيلات الثنائية القائمة (مصرفي/عادي) في بطاقات «متداول/تحت رفع/تريث/محال» **يُستبعد الاحتياطي من جزأي مصرفي وعادي**، ويظهر فقط في بطاقته المستقلة (وسطر «منها» في المسجلة)، مع بقائه في الإجماليات العامة (إجمالي الملفات، المبالغ الإجمالية، المسجلة، البوابة). |
| 15 | **اللقطات التاريخية مشمولة**: إحصاءات الاحتياطي تعمل في الوضع التاريخي (`HistoricalMode=true`) وتُخزَّن حقول التصنيف في لقطة تفاصيل الحالة اعتبارًا من الآن (مع رجوع للمستند الحالي للقطات القديمة). |
| 16 | **قائمة الملفات التنفيذية:** ملفات الاحتياطي **لا تظهر** في الجدول الافتراضي بلا بحث/فلتر، ولا في تصدير Excel العام بلا بحث/فلتر، ولا في صفحة «الملفات المنفذة»؛ **تظهر عند البحث في حقل البحث** (حتى بلا اختيار الفلتر، مثل سلوك المنفذ/المشطوب/المحال القائم)، وتظهر **كلها فقط** عند اختيار **«حجوز احتياطية»** من القائمة المنسدلة التي تحوي «كل الملفات / مرمم»، أو من **صفحة مستقلة «الحجوز الاحتياطية»** تُضاف إلى زر **«المزيد»**. |
| 17 | **التصدير (Excel):** يُضاف عمود **«نوع السند»**، ويكفي فيه لفظ **«احتياطي»** للدلالة على النوع (مع «مصرفي»/«عادي» لبقية الأنواع). |
| 18 | **البوابة:** ملفات الاحتياطي تظهر في بوابة مندوب الجهة العامة ضمن القوائم والإحصاءات والتصدير. |
| 19 | **لا ترحيل بيانات قديمة** (البيانات القديمة تجريبية وغير مهمة)، والهجرة إضافية وآمنة (عمود nullable + قيود `CHECK`). |

---

## 1. الهدف والنطاق

### الهدف
إضافة نوع سند «احتياطي» (قرار حجز احتياطي) مع نوع حجز فرعي (عادي/مصرفي)، وفرض قواعده الخاصة (إنشاء فقط، بلا تدخل/إنابة، حالات محدودة، منع ظهوره في القوائم العامة إلا عبر فلتره/صفحته)، وتوسيع الإحصاءات (بطاقة مستقلة + تفصيل داخل «الملفات المسجلة» + اللقطات التاريخية) وتصدير Excel.

### داخل النطاق
- المجال وقاعدة البيانات والهجرة.
- `DocumentUpsertRequest` / `DocumentResponse` / `DocumentListItemDto` / `ManagerStatsDto` وOpenAPI.
- قواعد التحقق والكتابة (إنشاء/تعديل/حالة/تدخل/إنابة/مرآة).
- إحصاءات المدير/المحامي/الرئيس/الشعبة (الحي والتاريخي) وتصنيف البوابة.
- نموذج الإدخال والعرض والبطاقات الإحصائية.
- قائمة الملفات: الفلتر الجديد + صفحة «الحجوز الاحتياطية» + زر «المزيد» + التصدير.
- Excel (تصدير المدير/البوابة).
- الاختبارات والطفرات والتوثيق والحرّاس.

### خارج النطاق (مؤجل بقرار المالك)
- صياغة نصوص قوالب Word الخاصة بقرار الحجز الاحتياطي (تُعامل مؤقتًا معاملة «عادي» في سياق التوليد حتى لا تنكسر دالة التوليد، مع توثيق ذلك).
- أي تغيير في الصلاحيات أو الأدوار أو مسارات الاستئناف.
- إضافة عمود/عرض تفصيلي جديد في قائمة البوابة العامة (تظهر الملفات ضمن البطاقات القائمة).

---

## 2. المصادر الواحدة (Single Source of Truth)

### 2.1 الخلفية (`DocGenerator.Domain`)

1. **`ContractTypeCatalog.cs`** — توسيع الكتالوج:
   - ثابت جديد: `Precautionary = "احتياطي"`.
   - `IsPrecautionary(string?)` بعد التشذيب بنفس مجموعة `IsTrimmable` الحالية.
   - `IsOrdinary(string?)` تبقى كما هي (تطابق `"عادي"` حصرًا).
   - **`IsBanking`** تُعدَّل إلى: `!IsOrdinary(s) && !IsPrecautionary(s)` — أي أن القيم الفارغة/المجهولة/القديمة تبقى «مصرفيًا» للتوافق، و«احتياطي» **ليس مصرفيًا** فيقرأ `Inclusion*`.
   - `IsOrdinaryLike(string?)` = `IsOrdinary(s) || IsPrecautionary(s)` — لاستخدامها في المواضع التي تعني «حقول العادي وقواعده» (المبالغ، التسميات، الملاحق، سياق التوليد المؤقت، تسمية الكفيل).
   - `IsExplicitBanking` تبقى على «مصرفي» الصريح فقط.
   - `Normalize` الحالية (تشذيب الفراغ) لا تُغيّر سلوكها للقيم القديمة.
   - `DisplayLabel(string?)` أو helper منفصل لعرض «قرار حجز احتياطي» للواجهة (وExcel يستخدم القيمة الخام «احتياطي»).

2. **ملف جديد `PrecautionaryTypeCatalog.cs`:**
   - `Ordinary = "عادي"`، `Banking = "مصرفي"`.
   - `Normalize(string?)` بنفس منطق التشذيب (مجموعة `IsTrimmable`).
   - `IsValid(string?)` = بعد التشذيب ضمن القيمتين.
   - `IsRequiredFor(string? selector)` = `ContractTypeCatalog.IsPrecautionary(selector)`.
   - `AllValues` (لقائمة الواجهة واختبارات الثوابت).

3. **قواعد السياسة** (صنف ثابت نقي، مثلاً `PrecautionarySeizurePolicy` في `DocGenerator.Domain/Enums` أو `Application/Common`):
   - `AllowsInterventions(string? selector)` = `!IsPrecautionary(selector)`.
   - `AllowsDelegation(string? selector)` = `!IsPrecautionary(selector)`.
   - `AllowedStatusChanges(string currentState)` (تُستدعى من `ExecutionStatusCatalog` أو منها):
     - `DraftFilter` → `{ PrecautionaryExecuted }` (المنفذ العام — بدون تسوية/جبري/تريث).
     - `StateCirculating` → `{ PrecautionaryExecuted }`.
     - `PrecautionaryExecuted` → لا انتقالات مباشرة (الخروج عبر التراجع فقط).
     - أي حالة أخرى (تريث/تسوية/جبري/محال/مسترد/إنابة/مشطوب) → فارغة.
   - **`PrecautionaryExecuted = "منفذ"`:** حالة `ExecStatus` مخزَّنة جديدة (نفس لفظة فلتر البحث «منفذ»؛ تُضاف مرة واحدة إلى `ExecutionStatusCatalog.OrderedStatuses`/`OrderedStatusesWithStruckOff`/`ValidStatuses` وقيد `CK_Documents_ExecStatus`).
   - **`CanRevert`:** يُضاف `PrecautionaryExecuted` ضمن حالات التراجع (إلى جانب `Deferred`/`ExecutedBySettlement`/`ExecutedForcibly`) مع بقاء التراجع للاحتياطي من «منفذ» فقط.

4. **نقطة مركزية لتصنيف المبالغ**: كل قراءة/إحصاء يعتمد `ContractTypeCatalog.IsBanking`/`IsOrdinaryLike` بدل مقارنات نصية يدوية (مراجعة كل مواضع `IsBanking`/`IsOrdinary` المسرودة في §12.4).

### 2.2 الواجهة (`frontend/src`)

1. **`utils/contractType.ts`** — توسيع المصدر الوحيد:
   - `CONTRACT_TYPE_PRECAUTIONARY = 'احتياطي'`.
   - `PRECAUTIONARY_TYPE_ORDINARY = 'عادي'`، `PRECAUTIONARY_TYPE_BANKING = 'مصرفي'`.
   - `isPrecautionaryContract(selector)`.
   - `isOrdinaryLikeContract(selector)` = `isOrdinaryContract || isPrecautionaryContract`.
   - **تصحيح `isBankingContract`**: تصبح `!isOrdinaryContract && !isPrecautionaryContract` (وليس `!isOrdinary` فقط) — حتى لا يُصنَّف الاحتياطي مصرفيًا.
   - `normalizeContractType` تبقى (تُعيد القيمة المشذّبة؛ الفارغ → `مصرفي`).
   - `contractTypeDisplayLabel(selector)`: للعرض فقط — `احتياطي` → «قرار حجز احتياطي»، `عادي` → «عادي»، `مصرفي` → «مصرفي»، غير المعروف/الفارغ → «مصرفي».
   - `normalizePrecautionaryType(value?)`: تشذيب وإرجاع `''` عند الفراغ.
   - **تحديث كل مستهلكي `isOrdinaryContract`/`isBankingContract`** لاستخدام `isOrdinaryLikeContract` حيث المقصود حقول/سلوك العادي (المراجعة في §12.4).

---

## 3. نموذج البيانات والهجرة

### 3.1 الكيان
- `Document.cs`: إضافة خاصيتين:
  ```csharp
  /// <summary>نوع الحجز الاحتياطي (عادي/مصرفي) — يُملأ حصرًا عند ContractTypeSelector = «احتياطي»، وإلا null.</summary>
  public string? PrecautionaryType { get; set; }

  /// <summary>تاريخ التنفيذ الوحيد لحالة «منفذ» للاحتياطي (يُدخل نصًا حرًا في شاشة الحالة ويُخزَّن DateTime).</summary>
  public DateTime? PrecautionaryExecutionDate { get; set; }
  ```
- `DocumentConfiguration.cs`:
  - `builder.Property(d => d.PrecautionaryType).HasMaxLength(20);`
  - `builder.Property(d => d.PrecautionaryExecutionDate);` (عمود `timestamp with time zone`/nullable وفق نمط التواريخ القائم).
  - قيد `CHECK` (دفاع في العمق، يطابق قواعد التحقق الخلفية):
    - `CK_Documents_PrecautionaryType_Valid`: `"PrecautionaryType" IS NULL OR "PrecautionaryType" IN ('عادي','مصرفي')`.
    - `CK_Documents_PrecautionaryType_RequiresPrecautionarySelector`: `"PrecautionaryType" IS NULL OR btrim("ContractTypeSelector") = 'احتياطي'`.
    - `CK_Documents_PrecautionarySelector_RequiresType`: `"ContractTypeSelector" IS NULL OR btrim("ContractTypeSelector") <> 'احتياطي' OR "PrecautionaryType" IS NOT NULL`.
    - `CK_Documents_PrecautionaryExecutionDate_RequiresPrecautionarySelector`: `"PrecautionaryExecutionDate" IS NULL OR btrim("ContractTypeSelector") = 'احتياطي'`.
    - `CK_Documents_PrecautionaryExecutionDate_RequiresExecuted`: `"PrecautionaryExecutionDate" IS NULL OR "ExecStatus" = 'منفذ'` (اختياري/دفاع إضافي).
    - ملاحظة: `btrim` الافتراضي يقصّ المسافات العادية؛ الكتابة تُطبِّع كل فراغ Unicode عبر `Normalize`، فالبيانات الجديدة متطابقة؛ لا صفوف احتياطية قديمة.
  - **`CK_Documents_ExecStatus`**: إعادة تعريفه ليشمل `'منفذ'` (توسيع `ExecutionStatusCatalog.OrderedStatusesWithStruckOff`)، وهذا يقتضي **إسقاط القيد وإعادة إنشائه** في الهجرة (قفل لحظي `ACCESS EXCLUSIVE` على `Documents` — يُوثَّق في الهجرة وتقرير النشر).

### 3.2 الهجرة
- اسم مقترح: `AddPrecautionarySeizureFields` (PostgreSQL فقط، عبر `DocGeneratorPostgresDbContext`).
- المحتوى:
  - `AddColumn<string>("PrecautionaryType", "Documents", type: "character varying(20)", maxLength: 20, nullable: true)`.
  - `AddColumn<DateTime>("PrecautionaryExecutionDate", "Documents", type: "timestamp with time zone", nullable: true)`.
  - إسقاط `CK_Documents_ExecStatus` وإعادة إنشائه بالقائمة الجديدة (مع `'منفذ'`).
  - إضافة قيود `Precautionary*` الأربعة/الخمسة (§3.1).
- **ملاحظة أمان الهجرة:** إضافة الأعمدة `ADD COLUMN … NULL` لحظية، لكن إعادة إنشاء `CK_Documents_ExecStatus` تقفل `Documents` لحظيًا (`ACCESS EXCLUSIVE`)؛ لا إعادة كتابة جدول ولا ترحيل بيانات. تُحدَّث قائمة الهجرات في الوثائق الثلاث.
- تحديث `DocGeneratorPostgresDbContextModelSnapshot.cs` (عبر `dotnet ef migrations add` ثم مراجعة الهجرة الناتجة).
- **قائمة الهجرات الإلزامية (نفس التغيير):**
  - `RUN_GUIDE.md` §9 (إضافة اسم الهجرة للسجل التراكمي وتحديث العدد إلى 16).
  - `AGENTS.md` قسم «تذكير الهجرات المعلّقة».
  - `docs/DEPLOYMENT_HANDOFF.md` (تحديث «المتوقع: **16 هجرة**» واسم آخر هجرة).
  - تشغيل `node scripts/migration-watchlist-guard.mjs` والتحقق من نجاحه.
- **تنبيه النشر (يُذكر في تقرير الإنجاز):** التطبيق في نافذة النشر بـ`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** قبل نشر النسخة الجديدة (لأن `AutoMigrate=false` في الإنتاج).

---

## 4. العقود (DTOs / OpenAPI)

### 4.1 طلبات واستجابات المستند
- `DocumentUpsertRequest` (`DTOs/DocumentRequests.cs`):
  - إضافة `public string? PrecautionaryType { get; set; }`.
- `DocumentResponse` (`DTOs/DocumentDtos.cs`):
  - إضافة `public string? PrecautionaryType { get; set; }` و`public string? PrecautionaryExecutionDate { get; set; }` (التاريخ كنص `yyyy-MM-dd` وفق `FreeDateParser.ToResponse` مثل `StartReferralDate`/`ForcibleTransferDate` أو `DateTime?` إن اعتُمد نمط الحقل المجاور — يُثبَّت في الاختبارات والعقد)؛ وتعبئتهما في `FromEntity`.
- `DocumentListItemDto` + `DocumentListRow` + `DocumentListRowProjection`:
  - إضافة `ContractTypeSelector` و`PrecautionaryType` و`PrecautionaryExecutionDate` إلى `DocumentListRow` والـ`Selector`، وإلى `DocumentListItemDto.FromRow`، والحقول الجديدة في `ToDocumentStub` حتى لا يُفقد أي حقل، وإلى `DocumentListItemDto`.
  - الحقول في `DocumentListItemDto`: `ContractTypeSelector`، `PrecautionaryType`، `PrecautionaryExecutionDate` (نص العرض `yyyy-MM-dd`)، و`RegistrationDate` (لعمود تاريخ التسجيل في الصفحة الجديدة إن اعتمدناه بدل `CreatedAt`).

### 4.2 الإحصاءات
- `StatsDtos.cs` إضافة السجلات (وتُضاف `ManagerStatsDto.Precautionary` في آخر المعاملات بقيمة افتراضية `null` للتوافق):
  ```csharp
  /// <summary>عدد + مبالغ بعملاتها لنوع حجز احتياطي واحد (مصرفي/عادي).</summary>
  public record PrecautionaryTypeStatsDto(int Count, List<CurrencyAmountDto> Amounts);

  /// <summary>
  /// إحصاء الحجوز الاحتياطية: المسجلة خلال الفترة (الرقم الكبير + تفصيل النوعين والمبالغ)،
  /// وحالة الرصيد عند نهاية الفترة (تحت رفع/متداول/منفذ).
  /// </summary>
  public record ManagerPrecautionaryStatsDto(
      int RegisteredCount,
      PrecautionaryTypeStatsDto RegisteredBanking,
      PrecautionaryTypeStatsDto RegisteredOrdinary,
      int DraftCount,
      int CirculatingCount,
      int ExecutedCount);

  // داخل ManagerStatsDto (آخر معامل):
  ManagerPrecautionaryStatsDto? Precautionary = null
  ```
  - `RegisteredCount == RegisteredBanking.Count + RegisteredOrdinary.Count` (ثابت يُختبر).
  - `RegisteredAmounts` تُشتق في الواجهة بدمج مبالغ النوعين للعرض الإجمالي إن لزم، ولا نكرر حقلًا زائدًا في العقد.

### 4.3 معاملات الاستعلام الجديدة
- إضافة `contractTypeSelector` (اختياري) إلى نقاط:
  - `GET /api/documents` و`GET /api/documents/list` و`GET /api/documents/export` و`GET /api/documents/filter-options`.
  - وربطه في `SearchDocumentsQuery` / `SearchDocumentListQuery` / `ExportDocumentsQuery` / `GetDocumentFilterOptionsQuery` ومستودع المستندات.
- الدلالة:
  - **غير مُرسَل (الافتراضي):** استبعاد ملفات الاحتياطي من النتائج (ما لم يكن الطلب من البوابة/المسارات الداخلية المخصصة؛ انظر §7).
  - `contractTypeSelector=احتياطي`: إرجاع **ملفات الاحتياطي فقط** (بما فيها جميع حالاتها المسموحة: تحت رفع/متداول/منفذ)، مع تعطيل الاستبعاد الافتراضي للحالات المنفذة/المشطوبة في هذا الوضع.
  - `contractTypeSelector=عادي|مصرفي`: دعم طبيعي اختياري للاتساق (تصفية بالكتالوج) مع بقاء الاستبعاد الافتراضي للاحتياطي عند غياب المعامل.
  - أي قيمة أخرى (بعد التشذيب) → `400` برسالة «قيمة فلتر نوع السند غير صالحة».
- إضافة نفس المعامل إلى حفظ/استعادة موضع القائمة في `useDocumentsList` (`listSession`) إن كان يُحفظ `side` فقط → نحفظ قيمة الفلتر الموحّدة (`side`/scope) دون تغيير مفتاح التخزين بما يكسر القديم (التفصيل في §7.2).

### 4.4 تحديث OpenAPI والعميل
- تحديث لقطة `docs/openapi/docgen-v1.json` بالأمر المعلن في `OpenApiContractTests`:
  `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests` ثم إعادة تشغيلها بدون المتغير للتأكيد.
- إعادة توليد `frontend/src/api/generated.ts` عبر `npm run generate:api` (من `frontend/`).
- تحديث الأنواع اليدوية في `frontend/src/types/document.ts` (`DocumentResponse`/`DocumentListItemDto`/`DocumentUpsertRequest`) و`frontend/src/types/management.ts` إن لزم (عبر مولّد OpenAPI).
- تحديث اختبارات عقود التصدير التي تقارن قائمة العناوين حرفيًا (مثل `Export_PortalHeadersMatchDeclaredAllowlist` في §7.5).

---

## 5. قواعد العمل والتحقق (Backend)

### 5.1 التحقق عند الإنشاء والتعديل (`DocumentValidator` + معالجا الإنشاء/التعديل)
تُضاف دالة `ValidatePrecautionary(DocumentUpsertRequest request, Document? existing, bool isCreate)` تُستدعى في `CreateDocumentCommand` و`UpdateDocumentCommand` بعد `ValidateContractType` (وبعد تثبيت الصفة المخزّنة للتعديل):

- **تطبيع القيمة أولًا:** `request.PrecautionaryType = PrecautionaryTypeCatalog.Normalize(request.PrecautionaryType)` (الفارغ/الأبيض → `null`).
- **إنشاء (`isCreate == true`):**
  - إذا `IsPrecautionary(request.ContractTypeSelector)`:
    - الصفة يجب أن تكون `applicant` (بعد `ValidateSide`)؛ غير ذلك → `400` «نوع السند «احتياطي» متاح فقط لملف «الجهة العامة طالبة التنفيذ»».
    - `PrecautionaryType` إلزامي وصالح (`عادي`/`مصرفي`)؛ غير ذلك → `400` «اختر نوع الحجز الاحتياطي: عادي أو مصرفي».
    - الصفة `executed`/`deposit`/`intervener`/`restoration` مرفوضة أعلاه (وتُعزَّز في `ValidateExecutedRequest`/`ValidateIntervenerRequest` برسائل خاصة عند الحاجة).
  - إذا ليس احتياطيًا: `PrecautionaryType` يجب أن يكون `null`؛ وجوده → `400` «نوع الحجز الاحتياطي يُحدَّد فقط عند اختيار نوع السند «احتياطي»».
- **تعديل (`isCreate == false`, `existing` هو المستند المخزَّن):**
  - `var storedIsPrec = IsPrecautionary(existing.ContractTypeSelector);`
  - `var requestedIsPrec = IsPrecautionary(request.ContractTypeSelector);`
  - `storedIsPrec != requestedIsPrec` → `400`:
    - إذا `requestedIsPrec` (قائم → احتياطي): «لا يمكن تحويل ملف قائم إلى نوع السند «احتياطي» — يُنشأ الملف احتياطيًا منذ الإدخال».
    - إذا `storedIsPrec` (احتياطي → آخر): «لا يمكن تغيير نوع السند لملف «احتياطي» بعد إنشائه».
  - إذا كان احتياطيًا:
    - `PrecautionaryType` إلزامي وصالح (مع السماح بتعديله بين `عادي`/`مصرفي` لأن التصنيف نوع حجز قابل للتصحيح).
    - الصفة لا تتغير أصلًا (حارس الصفة القائم في `UpdateDocumentCommand`).
  - إذا لم يكن احتياطيًا: `PrecautionaryType` يجب أن يكون `null`.
- **الدفاع عند الكتابة:** `DocumentUpsertMapper.ApplyRequest`: تعيين `doc.PrecautionaryType = PrecautionaryTypeCatalog.Normalize(r.PrecautionaryType)` (وبعد التحقق يكون `null` عند غير الاحتياطي).
- **رسائل عربية واضحة** تُختبر نصًا/رمزًا (نفس أسلوب `ApiProblem` القائم: `ArgumentException` → 400). لا استخدام `Contracts` JSON جديدة.
- **المرآة والـ`SourceDelegationId`:** بما أن الإنابة ممنوعة على الاحتياطي أصلًا، لا يُتوقع مستند مناب احتياطي؛ مع ذلك:
  - يُضاف حارس في `ValidateSourceForDelegation` (§5.4) يحسم أصلًا.
  - يُضاف `PrecautionaryType` إلى مقارنة/نسخ المرآة حيث تُنسخ `ContractTypeSelector` (دفاع مزدوج؛ قيمته ستكون `null` دائمًا للمسموح).

### 5.2 التصنيف الميداني (عادي مقابل مصرفي)
- كل مواضع اختيار مجموعة المبالغ والحقول تستخدم `IsOrdinaryLike`/`IsBanking` المحدّثتين:
  - `DocumentContextBuilder.Context.cs` (مؤقتًا حتى مرحلة Word): `IsOrdinaryLike` لتسمية «قرار ...» والحقول؛ `contract_type_selector` يبقى القيمة المخزّنة («احتياطي»).
  - `StatisticsRepository.Aggregate.cs` / `Dashboard.cs` / `EndOfPeriodStatsEngine.cs` / `GetPortalStatsQuery.cs` — انظر §6.
  - `DocumentText.cs` (توليد الكلمات/الحدود) لا تغيير سلوكي للاحتياطي لأنه يقرأ `Inclusion*` بنفس منطق العادي (اختبار).
- **الملاحق:** بما أن نوع «احتياطي» بلا ملاحق عقد، تُمنع إرسال ملاحق معه؟ الإدخال في `DocumentUpsertMapper` يبني الملاحق دائمًا ولا يرفض الحالي؛ لا حاجة لقاعدة جديدة إلا إن ظهرت في التصنيف. تُثبَّت اختبارات أن حقول الملاحق لا تظهر في الواجهة للاحتياطي (مثل العادي)، وأن المبالغ المحفوظة في `InclusionAmount*`.
- **مبالغ العادي/الاحتياطي في `ValidateExecutedRequest`:** الموجود يرفض «مصرفي» الصريح فقط؛ نضيف رفض «احتياطي» لهذه الصفة برسالة «ملف «...» يكون بعقد عادي فقط (لا مصرفي ولا احتياطي)»، مع بقاء تسامح القيم القديمة/الغريبة كما هو موثق.

### 5.3 منع التدخل (Interventions)
- **الخلفية:**
  - `DocumentInterventionRules.EnsureSupportedSide(doc)` (نقطة مركزية لمعالجات الإضافة/التعديل/الحذف — نتحقق من كل استدعاءاتها) تُضاف:
    ```csharp
    if (!PrecautionarySeizurePolicy.AllowsInterventions(doc.ContractTypeSelector))
        throw new ArgumentException("لا يمكن إضافة متدخل على قرار حجز احتياطي");
    ```
  - إضافة حارس مماثل على أي مسار آخر يكتب `doc.Interventions`/يوافق عليها (مراجعة `AddDocumentInterventionCommand`/`Update`/`Delete` + أي مزج من المستند).
- **الواجهة:**
  - `DocumentForm.tsx`: `canManageInterventions` يُضاف إليه `&& !isPrecautionary` (إخفاء زر «إضافة متدخل» للملف الاحتياطي)، وإخفاء/تعطيل قائمة المتدخلين إن وُجدت (لا يجب أن توجد) مع نص توضيحي إن لزم.
  - `PartiesCard`/`DocumentInterventionsList` لا تعرض إضافة متدخل في صفحة العرض إذا كان الملف احتياطيًا (زر العرض للمتخذين موجود في PartiesCard `onOpenIntervention` — يجب فحصه وربطه بالسياسة).

### 5.4 منع الإنابة (Delegation)
- **الخلفية:**
  - `DocumentDelegationService.Helpers.ValidateSourceForDelegation(Document source)`: إضافة أول الحارس:
    ```csharp
    if (!PrecautionarySeizurePolicy.AllowsDelegation(source.ContractTypeSelector))
        throw new ArgumentException("لا تجوز الإنابة على قرار حجز احتياطي");
    ```
  - التأكد من أن كل مسارات بدء الإنابة تمرّ عبر هذه الدالة (`CreateDocumentDelegationCommand` و`AssignDocumentDelegationCommand`/أي مسار اعتماد) — اختبارات لكل مسار.
  - `DocumentDelegationService.Mirror.*`: إضافة `PrecautionaryType` إلى قائمة الحقول المقارَنة/المنسوخة في المرآة دفاعًا، مع اختبار أن المرآة لا يمكن أن تصبح احتياطية.
- **الواجهة:**
  - `utils/documentStatus.ts`: `canDelegateSource(doc)` تُرجع `false` إذا `isPrecautionaryContract(doc.contractTypeSelector)` (مع تحديث التعليق والاختبارات).
  - `DocumentView.tsx`: إخفاء زر «تسطير إنابة» تلقائيًا عبر الدالة؛ ويمكن عرض سطر توضيحي صغير «لا تجوز الإنابة على قرار الحجز الاحتياطي» داخل قسم الإنابات إن كان الملف احتياطيًا فقط.
  - إخفاء/تعطيل أي زر آخر يؤدي لإنشاء إنابة من هذا الملف.

### 5.5 آلة الحالات الخاصة
- **`ExecutionStatusCatalog`**:
  - إضافة ثابت مخزَّن جديد للاحتياطي: `PrecautionaryExecuted = "منفذ"` (ونُبقي `ExecutedFilter = "منفذ"` كقيمة فلتر البحث؛ اللفظ واحد ويفرّق السياق).
  - إضافة القيمة إلى `OrderedStatuses` و`OrderedStatusesWithStruckOff` و`ValidStatuses` (لتُقبل في `UpdateDocumentStatusCommand` وتُسمح في `CK_Documents_ExecStatus`)، **مرة واحدة** دون تكرار.
  - `IsExecuted(status, subStatus)` تشمل `status == PrecautionaryExecuted` (لتصنيف العرض/البوابة/الفلاتر).
  - `CurrentState` و`ToStateLabel`/`ToStatusLabel`: تُعيد «منفذ» عند `PrecautionaryExecuted`.
  - إضافة `AllowedStatusChangesForPrecautionary(string currentState)` (أو تمرير `contractTypeSelector` إلى `AllowedStatusChangesForSide`):
    - `DraftFilter` → `{ PrecautionaryExecuted }`.
    - `StateCirculating` → `{ PrecautionaryExecuted }`.
    - `PrecautionaryExecuted` → فارغة (الخروج عبر التراجع فقط).
    - غير ذلك (بما فيه `Deferred`/`ReferredToStart`/`Recovered`/`DelegationExecuted`/`ExecutedBySettlement`/`ExecutedForcibly`/`StateStruckOff`) → فارغة.
  - `CanRevert(currentState)` تشمل `PrecautionaryExecuted`.
  - **لا تُضاف `PrecautionaryExecuted` إلى `AllowedStatusChanges` العامة** (الغير احتياطية)، ولا تُفتح لها مسارات التسوية/الجبري.
- **`UpdateDocumentStatusCommandHandler`**:
  - اختيار مجموعة الانتقالات بناءً على `doc.ContractTypeSelector`: إن كان احتياطيًا تُستخدم مجموعة الاحتياطي، وإلا الحالية (بلا تغيير).
  - حالة جديدة في `switch (status)` عند `PrecautionaryExecuted`:
    - التحقق `DocumentValidator.RequireField(fields, "precautionaryExecutionDate", "تاريخ التنفيذ")` (أو الاسم النهائي المختار للحقل، انظر §5.6).
    - `doc.PrecautionaryExecutionDate = DocumentValidator.ParseDateTime(fields.GetValueOrDefault("precautionaryExecutionDate"), "تاريخ التنفيذ")` — تاريخ حرّ يُحلَّل بنفس الصيغ الخمس (`FreeDateParser`)، ويُخزَّن `DateTime?`.
    - `doc.ExecSubStatus = null`، وتصفير حقول العائلات غير المعنية (بلا براءة، بلا إحالة قطعية، بلا أموال مباعة، بلا مبالغ محصّلة) وفق نمط `RevertTargetStatus`/`Clear*Fields` — لأن الاحتياطي لا يملك تسوية/جبريًا.
    - `details["precautionaryExecutionDate"] = ...` لوقعة/sجل الحالة.
    - لا حاجة لأي مما يلي: `execSubStatus`، `baraet*`، `forcedExecutionDate`، `soldAssetIds`، `collectedAmount*` (تُرفض/تُتجاهل قيمها لهذا النوع؛ الأفضل رفض أي منها غير المتوقع بـ400، أو تجاهلها مع اختبار — نختار **رفض** `baraet*`/`forcedExecutionDate`/`execSubStatus` مع حالة الاحتياطي برسالة واضحة).
  - عند `ExecutedForcibly`/`ExecutedBySettlement` لملف احتياطي: مرفوضة تلقائيًا لأنها ليست ضمن مجموعة الاحتياطي (رسالة «لا يمكن الانتقال…»).
  - عند `StateStruckOff`/`Deferred`/`ReferredToStart`: مرفوضة تلقائيًا بعدم وجودها في مجموعة الاحتياطي؛ نُبقي رسائل الحرّاس القائمة (شطب/إحالة) للغير.
  - **`RevertDocumentStatusCommandHandler`**: يبقى متاحًا؛ مع إضافة `PrecautionaryExecuted` إلى `CanRevert` يعود الاحتياطي من «منفذ» إلى `متداول` (`ExecStatus = None`) مع تصفير `PrecautionaryExecutionDate` (لا يُنشئ حالة جديدة). اختبار المسار كاملًا.
  - **`ReturnFromReferredToStartCommandHandler`/`RestoreStruckOffDocumentCommandHandler`/`UpdateExecutedStatusCommandHandler`**: غير قابلة للوصول للاحتياطي؛ اختبارات تثبت الرفض (أو حارس صريح إن قَبِل مسارٌ حالة شاذة).
  - **`UpdateDocumentCommand`**: التحقق أن التعديل لا يستطيع تغيير `ExecStatus`/`IsDraft` إلى حالة ممنوعة للاحتياطي (النموذج لا يرسل `execStatus`؛ `IsDraft` يُشتق من رقم/سنة الملف: تفريغهما قد يُعيد الملف إلى «تحت رفع»). **قاعدة:** لا يُسمح بتفريغ رقم/سنة ملف احتياطي حالته «منفذ» عبر التعديل (حارس 400 صريح)، ولا يُمس `PrecautionaryExecutionDate` من نموذج التعديل (يبقى يُدار فقط عبر مساري الحالة والتراجع). اختبارات للحالتين.
- **`DocumentStatusHistoryWriter`**:
  - يجب أن تسجّل حالة «منفذ» الجديدة في اللقطة (`ExecStatus`) وتفاصيلها (`precautionaryExecutionDate`)، وأن يقرأها المحرّك التاريخي ضمن `Executed` (انظر §6.4).
  - `ResolveInitialStatusDate`: إضافة حالة `PrecautionaryExecuted` لتقرأ `document.PrecautionaryExecutionDate` (لتوافق أي إنشاء/استيراد مستقبلي بهذه الحالة).
  - `DocumentStatusHistoryDetails.Build`: **لا تُضاف المفاتيح الجديدة لكل الملفات** (حفاظًا على شكل اللقطات القائمة واختباراتها)؛ تُضاف فقط عند `IsPrecautionary(document.ContractTypeSelector)`.
- **`DocumentStatusEffectiveDates.ForApplicantStatus`:** إضافة `PrecautionaryExecuted => document.PrecautionaryExecutionDate` (نقطة إلزامية لسجل الحالات التاريخي؛ بدونها يسقط التاريخ إلى `null`/approximate).
- **`DocumentStatusResolver.Resolve`:** إضافة `if (doc.ExecStatus == PrecautionaryExecuted) return "منفذ";` (قبل السقوط إلى `تحت رفع/متداول`).
- **`OccurrenceTypeCatalog` (ثابت جديد + اختبار الانعكاسية):**
  - إضافة `Executed = "executed"` (أو اسم نهائي تحت 30 حرفًا) إلى `ValidTypes` و`ToLabel` = «منفذ» و`IsStatusChange`، وإلى اتحاد `OccurrenceType` في `types/document.ts` و`OccurrencesModal`/`OccurrencesCard`/`viewFormat` لعرض تفاصيل الوقعة (تاريخ التنفيذ).
  - في `DocumentStatusCommands`، لا بد من case للوقعة الجديدة وإلا رمى `switch` الاستثناء «حالة غير صالحة»؛ ونعدّل `ExecutionStatus` enum/`Classify` (أو مسارًا خاصًا) ليُخرج نوع الوقعة والتسمية العربية دون خلط مع «منفذ بالتسوية/جبريًا».
  - `EventDate` لوقعة «منفذ»: تُستخدم قيمة `PrecautionaryExecutionDate` المدخلة (وليس `DateTime.UtcNow` وحدها) لتتسق الوقعة مع التاريخ القانوني، مع بقاء `Details` حاملًا `precautionaryExecutionDate`.
- **الواجهة:**
  - `StatusChangeModal.tsx`: حساب `targets` عبر دالة جديدة في `utils/documentStatus.ts` مثل `allowedTargetsOf(state, isTarget, partial, isIntervener, isPrecautionary)`:
    - احتياطي (غير مناب): `draft` → `[EXEC_STATUS_PRECAUTIONARY_EXECUTED]` («منفذ»)؛ `circulating` → `[EXEC_STATUS_PRECAUTIONARY_EXECUTED]`؛ `منفذ` → `[STATUS_ACTION_REVERT]`؛ غير ذلك `[]`.
    - الثابت الجديد في `documentStatus.ts`: `EXEC_STATUS_PRECAUTIONARY_EXECUTED = 'منفذ'` (قيمة مخزَّنة/هدف).
    - لا خيارات «تسوية»/«جبري»/«تريث»/«شطب»/«إحالة» للملف الاحتياطي.
  - `StatusChangeTargetFields.tsx`: عند الهدف «منفذ» لملف احتياطي يعرض **حقل تاريخ واحدًا فقط** (`label="تاريخ التنفيذ"`، `type="text"` مع `placeholder="مثال: 1/8/2026"` وفق Date Fields Rule، `required`/`aria-required`، تطبيع الأرقام العربية عند الإرسال) — بلا أي حقول فرعية أو مبالغ أو أموال.
  - إخفاء خيارات/أزرار الشطب والإحالة تلقائيًا (لا تظهر في `targets`؛ لا علاقة لزر الشطب في `ExecutedStatusSection` لأنه للصفة executed).

### 5.6 «حالة منفذ» وتاريخها والإجراءات
- **القاعدة المعتمدة (بدل أي تفسير سابق):**
  - لا توجد في الاحتياطي حالة «منفذ بالتسوية» ولا «منفذ جبريًا» ولا «منفذ جزئيًا» ولا حقولها (`Baraet*`/`ForcedExecutionDate`/`ExecSubStatus`/`SoldAssetIds`/`CollectedAmount*`).
  - الاحتياطي يصبح «منفذًا» **فقط** باختيار حالة **«منفذ»** الجديدة، وبإدخال **حقل تاريخ واحد فقط** (إلزامي) في نافذة تغيير الحالة؛ يُخزَّن التاريخ في `PrecautionaryExecutionDate` (يُفسَّر كتاريخ حر بالصيغ الخمس عبر `DocumentValidator.ParseDateTime`).
  - عرض/إحصاء «منفذ» للاحتياطي يعتمد هذه الحالة المخزَّنة وتاريخها المدخل (لا `RegistrationDate` ولا `BaraetDate` ولا `ForcedExecutionDate`)؛ ويُعرض التاريخ في صفحة الحجوز الاحتياطية وبطاقاتها.
- **حقل الحالة في الواجهة:** `precautionaryExecutionDate` (اسم الحقل الظاهر: «تاريخ التنفيذ»؛ إن رغب المالك بتسميته «تاريخ التسجيل» فهو تغيير نصي فقط). القيمة تُطبَّع بالأرقام اللاتينية/تشذيب قبل الإرسال ضمن `fields`.
- **الإجراءات:** إضافة/تعديل/حذف `ExecutionActions` تبقى متاحة بعد التنفيذ (لا يوجد حارس حالة في `AddExecutionActionCommand` حاليًا)؛ نضيف اختبار تكامل يثبت إمكانية إضافة إجراء جديد لملف احتياطي حالته «منفذ»، ونتأكد من عدم إضافة أي حارس جديد يمنع ذلك.
- **صفحة «الملفات المنفذة» العامة:** لا تعرض الاحتياطي (استبعاد صريح كما في §7.1)، ويُعرض المنفذ الاحتياطي في صفحته الخاصة وبطاقة الإحصاءات.

### 5.7 سياق التوليد المؤقت (Word)
- `DocumentContextBuilder.Context.cs`: استخدام `IsOrdinaryLike` في `isOrdinary` حتى تُعامل حقول الاحتياطي كعادي (نصوص «قرار ...»، الملاحق تبقى فارغة لعدم وجودها، مفاتيح `amount_*` الحالية كما هي للمصرفي؟ — نراجع: `amount_numeric` مفاتيح القالب الحالية مبنية على المصرفي؛ لا نغيّر قوالب Word الآن). لا تغيير في نصوص القوالب.
- يُسجَّل في الخطة أن «صياغة قرار الحجز الاحتياطي في Word» بند لاحق منفصل.

### 5.8 حالات أخرى
- **الاستئناف:** لا تغيير (يبقى متاحًا كالمعتاد؛ إن أردت منعه لاحقًا فهو قرار منفصل).
- **الإحالة/التحويل:** لا تغيير في نقل/إحالة الملفات (ما لم تنص قاعدة حالة ممنوعة).
- **حذف الملف/الاستعادة:** لا تغيير.
- **التنبيهات/الوقوعات:** تعمل تلقائيًا؛ `DocumentStatusHistoryWriter` يسجّل الوقائع بالحالة الجديدة.

---

## 6. الإحصاءات

### 6.1 التعريفات الدقيقة (مصدر واحد)
- **المسجّل خلال الفترة (registeredFiles):** نفس ضابط البطاقة الحالية: حدث قيد داخل الفترة (غير مناب، غير مسودة، والمشطوب مشمول — والاحتياطي لا يُشطب أصلًا).
- **الحالة عند نهاية الفترة (inventory):** تصنيف كل ملف احتياطي غير محذوف وموجود حتى نهاية الفترة إلى: `Draft` (تحت رفع: `IsDraft` وبلا `ExecStatus`)، `Executed` (`ExecStatus == "منفذ"` فقط — الحالة المخزَّنة الجديدة، لا `منفذ بالتسوية` ولا `منفذ جبريًا`)، `Circulating` (بقية الحالات المسموحة: `ExecStatus` فارغ وغير مسودة).
- **مبالغ الاحتياطي:** من `InclusionAmountNumeric/2/3` بعملاتها `InclusionCurrency/2/3`، بنفس `AddAmount`/`ToCurrencyAmounts` (سلة «أخرى» لغير المعروف، إسقاط الصفر).
- **المسجّل بالتفصيل حسب نوع الحجز:** `PrecautionaryType` المخزّن/اللقطة (وللقطات القديمة الافتراضي `عادي` إن غاب — مع اختبار).

### 6.2 التصنيف في البطاقات القائمة
- **`ContractSplit` (مصرفي/عادي) في `circulatingSplit`/`draftsSplit`/`deferredSplit`/`referredSplit`:** عند حساب العدّادات والمبالغ في `AccumulateContract`: إذا كان الملف احتياطيًا → **لا يُزاد أي من عدّادي/سلّتي banking/ordinary**، لكنه **يُضاف إلى `totalBuckets`** (إجمالي المبالغ) ضمن `includeInTotal` وعدّاداته العامة (`active`/`drafts`/`deferred`) كما كان. ويُضاف إلى `circulatingSideSplit.applicant` عبر `AccumulateApplicantLikeCirculatingSide` (لأن `IsBanking` = false فيستخدم `Inclusion*`) — يبقى سطر «طالبة تنفيذ» شاملاً له في تفصيل الصفات.
- **`registeredSplit`:** يبقى شاملاً للاحتياطي في إجمالي `registeredFiles` وفي `applicant` (كما اعتُمد). يُضاف إلى `Precautionary` بياناته المستقلة.
- **البوابة (`GetPortalStatsQuery`):** تصنيف الحمل/المبالغ يميز `IsBanking` (سيصبح الاحتياطي غير مصرفي تلقائيًا → `Inclusion*`)، والعدّادات تشمله تلقائيًا؛ لا استبعاد من البوابة.
- **التعارض الظاهر (مقصود):** مجموع `bankingCount + ordinaryCount` في البطاقات القائمة لن يساوي قيمة البطاقة عندما يوجد احتياطي. يُعالج بصريًا بملاحظة صغيرة ثابتة بجانب `ContractSplit` («لا يشمل تفصيل مصرفي/عادي الحجوز الاحتياطية — تُفصَّل في بطاقتها») بدل ترك فرق صامت (اختبار واجهة يثبت النص عند وجود `precautionary.registeredCount > 0` أو عند توفره). لا نغيّر أرقام العناوين.

### 6.3 الحساب الحي (`StatisticsRepository.Manager.cs` + `Aggregate.cs`)
- `ManagerStatRow`: إضافة `public string? PrecautionaryType { get; set; }` وتعبئته في استعلامَي `GetManagerStatsAsync` و`GetPersonalStatsAsync` (`PrecautionaryType = d.PrecautionaryType`).
- `AggregateManagerStats(...)` يُضاف له معامل `PrecautionaryStatusCounts precautionaryStatusCounts` (أو DTO صغير) قادم من استعلام/مستودع:
  - أثناء حلقة `rows` في قسم `registeredFiles` (السطور ~131–188):
    ```csharp
    if (ContractTypeCatalog.IsPrecautionary(r.ContractTypeSelector))
    {
        var kind = PrecautionaryTypeCatalog.Normalize(r.PrecautionaryType) == PrecautionaryTypeCatalog.Banking
            ? precautionaryBanking : precautionaryOrdinary;
        kind.Count++;
        AddAmount(kind.AmountsBuckets, r.InclusionCurrency, r.InclusionAmountNumeric);
        AddAmount(kind.AmountsBuckets, r.InclusionCurrency2, r.InclusionAmount2Numeric);
        AddAmount(kind.AmountsBuckets, r.InclusionCurrency3, r.InclusionAmount3Numeric);
    }
    ```
    (مع إبقاء إضافتها إلى `registeredBuckets` و`registeredApplicant*` كما هي.)
  - `ContractSplit` كما في §6.2.
  - **حالة «منفذ» المخزَّنة الجديدة:** `DocumentStatsBucketClassifier` يصنّف `ExecStatus == "منفذ"` كـ`Executed` (للعرض/البوابة/الفلترة). في `AggregateManagerStats` لا تدخل الملفات الاحتياطية المنفذة عدّادات «منفذ بالتسوية/الجبري/للضد/الإيداع» ولا `ExecutedTotal` القائمة (بطاقتها المستقلة تعرضها في سطر «منفذ»)، ولا تُحسب في أي عدّاد آخر؛ تُستبعد صراحة من الفروع القائمة وتُحسب فقط في `Precautionary.ExecutedCount`. كما تُحدَّث مسارات `DocumentStatusResolver` و`ExecutionStatusCatalog.IsExecuted` و`ApplySearchFilters` (فرع `status == ExecutedFilter`) لتعرف «منفذ» — مع بقاء استبعاد الاحتياطي من صفحة «الملفات المنفذة».
  - **نقاط إحصائية/فلترة إضافية مكتشفة في المراجعة الثانية:**
    - `StatisticsRepository.Historical.cs` (`ResolveLegacyExecutionDate`): إضافة حالة `PrecautionaryExecuted` لإرجاع `document.PrecautionaryExecutionDate` (وإلا يسقط من رسم «المنفذ» في الوضع غير التاريخي).
    - `StatisticsRepository.Manager.cs` (`ManagerLawyerMetric.Executed`): إما استبعاد الاحتياطي أو قبوله كـ«منفذ»؛ **القرار المعتمد:** استبعاد الاحتياطي من عدّاد «منفذ» القائم لاتساق «ضمن بطاقته فقط» (مع اختبار يثبت ذلك)، ويُضاف `ContractTypeSelector` إلى إسقاط الصف هناك.
    - `PortalRepository.cs`: فرع فلتر `status == ExecutedFilter` يجب أن يضم `ExecStatus == PrecautionaryExecuted`، وفرع «متداول» يجب أن يستبعد `PrecautionaryExecuted` (وإلا ظهر المنفذ الاحتياطي ضمن «متداول» في فلترة البوابة). للبوابة إجماليات وإحصاءات مستقلة، وتظهر فيها حالة «منفذ».
    - `DocumentRepository.Circuits.cs` (قائمة التدوير): إضافة `ExecStatus != PrecautionaryExecuted` إلى شروط استبعاد المنفذ (وإلا ظهر ملف احتياطي منفذ في التدوير).
    - `DocumentRepository.Archive.cs` (`SearchStrikeOffReminderIdsAsync`): استبعاد ملفات الاحتياطي كليًا من «تذكيرات الشطب» (لأنها لا تُشطب أصلًا)، وتحديث باني `BuildExecutedQuery` ليبقى مستبعدًا للاحتياطي (لا يضيف الحالة الجديدة).
    - `StatisticsRepository.Dashboard.cs` (لوحة قديمة/مرجعية): تحديث عدّاد `Executed` ليعرف الحالة الجديدة أو توثيق استبعادها؛ يُحسم بالاختبار القائم.
    - خطة الاختبارات: إضافة اختبارات لكل نقطة أعلاه (تسرّب/ظهور).
  - **ملاحظة تاريخية للتفاصيل:** إضافة مفاتيح `contractTypeSelector`/`precautionaryType`/`precautionaryExecutionDate` إلى `DocumentStatusHistoryDetails.Build` **فقط** للملفات الاحتياطية (لا للملفات العادية/المصرفية) حتى لا تتغير لقطات/اختبارات `Details` القائمة (`null` للمبالغ الصفرية بلا احتياطي).
- **استعلام حالات الرصيد (وضع حي):** دالة مساعدة جديدة في `StatisticsRepository.Aggregate.cs`/`Manager.cs` (أو مستودع) `LoadPrecautionaryStatusCountsAsync(int? branchId, int? createdById, ownerSectionId, fullAccess, ct)`:
  - تجلب فقط صفوف الملفات غير المحذوفة ذات `ContractTypeSelector` المشذّب = `احتياطي` ضمن النطاق/الفرع/المستخدم (SELECT خفيف: `IsDraft`, `ExecStatus`, `ExecSubStatus`, `GeneralEntitySide`, `ExecutedStatus`).
  - تُصنّف في C# عبر `DocumentStatsBucketClassifier` (بعد أن تصنّف حالة «منفذ» الجديدة كـ`Executed`): `Draft`/`Circulating`/`Executed` (تستبعد `StruckOff`/`Unknown` — لا وجود لها نظريًا؛ تُحسب فقط الثلاثة المطلوبة).
  - في `GetPersonalStatsAsync` تُقيَّد بـ`CreatedById == userId`؛ في `GetManagerStatsAsync` بالنطاق والفرع.
  - هذه هي «الحالة عند نهاية الفترة» في الوضع الحي (للفترة الحالية دقيقة؛ لفترة تاريخية مع `HistoricalMode=false` تمثل الحالة الحالية — قيد قائم موثق، والوضع التاريخي الرسمي يعطي الدقة).
- البناء النهائي: `new ManagerStatsDto(..., Precautionary: new ManagerPrecautionaryStatsDto(...))`.

### 6.4 اللقطة التاريخية (`EndOfPeriodStatsEngine` + `DocumentStatusHistoryDetails` + `StatisticsRepository.Historical.cs`)
- **توسيع اللقطة:** في `DocumentStatusHistoryDetails.Build` (الملف `Persistence/DocumentStatusHistoryWriter.cs`) أضف المفاتيح الثلاثة إلى القاموس (عند وجودها، مع تشذيب/تنسيق `yyyy-MM-dd` للتاريخ):
  - `contractTypeSelector` = `document.ContractTypeSelector` (بعد تطبيع/تشذيب).
  - `precautionaryType` = `document.PrecautionaryType` (إن كان احتياطيًا وغير فارغ).
  - `precautionaryExecutionDate` = `document.PrecautionaryExecutionDate` (إن وُجد).
  - لا تغيير في مفاتيح المبالغ القائمة؛ التوافق العكسي مضمون لأن `Details` قاموس إضافي.
- **قراءة اللقطة:** helper نقي في `EndOfPeriodStatsEngine`:
  - `ReadContractTypeSelector(Document doc, DocumentStatusHistory? row)`: من `Details["contractTypeSelector"]` إن وُجد وغير فارغ، وإلا `doc.ContractTypeSelector` (رجوع للقطات القديمة).
  - `ReadPrecautionaryType(Document doc, DocumentStatusHistory? row)`: من `Details["precautionaryType"]` وإلا `doc.PrecautionaryType`.
  - تُستخدم في `AccumulateContract`/`ResolveAmountTriple`/`SnapshotDebt`/`referred` بحسب الصف (`row`) بدل قراءة `document` مباشرة حيث يتوفر `row`؛ مع الحفاظ على السلوك القديم.
- **حساب `Precautionary` داخل `ComputeManager`:**
  - أثناء مرور الحزم (bundles) في قسم `registered` (السطور ~297–336): إذا كان نوع السند للحدث احتياطيًا → زد عدّاد نوع الحجز واجمع `AmountTriple` (`AmountSource.DebtForContract` مع `Inclusion*`) في سلة نوعه، مع إبقاء الإضافة القائمة لـ`registeredTotalBuckets`/`registeredApplicantAmounts`.
  - بعد الحلقة (أو خلالها) احسب حالة نهاية الفترة لكل حزمة احتياطية (`entryDate <= endDate`):
    - `ResolveEndBucket(endRow, document)` → `Draft`/`Executed`/`Circulating` (استخدم `endRow` و`ReadContractTypeSelector` للاحتياطي؛ `Executed` هنا تعني `ExecStatus == "منفذ"` فقط).
    - زد `DraftCount`/`ExecutedCount`/`CirculatingCount`.
    - الملفات الاحتياطية المنفذة لا تدخل عدّادات «منفذ» القائمة في المحرك التاريخي (نفس فصل §6.3)، بل `Precautionary.ExecutedCount` فقط.
  - أعد `Precautionary` في `ManagerStatsDto`.
- **الحي مقابل التاريخي:** يجب أن ينتج الوضعان نفس `Precautionary` على مجموعة بيانات اختبار واحدة (اختبار تكافؤ).
- **اللقطات القديمة:** لا تحتوي المفاتيح الجديدة → الرجوع للمستند الحالي (قرار المالك: البيانات القديمة تجريبية).

### 6.5 بطاقات الواجهة (`StatsFlowCards` + `StatsCards`)
1. **بطاقة «حجوز احتياطية» المستقلة** (تُضاف في قسم «حركة الملفات» بجوار «الملفات المسجلة»):
   - تظهر فقط إذا `stats.precautionary` غير `null` (توافق خادم أقدم واختبارات قديمة بلا كسر).
   - `LawyerStatCard` بعنوان `حجوز احتياطية`، قيمة كبيرة = `registeredCount`، `deltaPercent` مقابل `prevStats?.precautionary?.registeredCount`، ورابط تعمّق `drill('/documents/precautionary')` عند فعاليته.
   - محتوى البطاقة (دائم الظهور داخل البطاقة):
     - سطر: «الحالة عند نهاية الفترة» ثم ثلاث قيم بأرقام جدولية: `تحت رفع (draftCount)`، `متداول (circulatingCount)`، `منفذ (executedCount)`.
     - تفصيل النوعين: صف `مصرفي` مع `(Count)` و`CurrencyAmountList` لمبالغه، ثم صف `عادي` مع `(Count)` و`CurrencyAmountList` لمبالغه (نفس نمط `AmountRow` في `StatsFlowCards` القائم).
   - الوصولية: `aria-label` واضح للبطاقة/السطور، أرقام `tabular-nums`، `dir="ltr"` للأرقام، تخطيط `flex-wrap`/`min-w-0`، أهداف لمس ≥44px للرابط.
2. **بطاقة «الملفات المسجلة»**:
   - تبقى قيمتها الإجمالية و`registeredSides` (بما فيها `طالبة تنفيذ`) كما هي شاملة للاحتياطي.
   - تُضاف تحتها مجموعة فرعية عند وجود `stats.precautionary` و`registeredCount > 0` (أو دائمًا عند توفر الحقل؟ — نعرضها إذا `>0` لتجنب ضجيج؛ اختبار للحالتين):
     - عنوان صغير: «منها حجوز احتياطية».
     - سطرَا `مصرفي (n) + المبالغ` و`عادي (n) + المبالغ` بنفس نمط سطور الصفات.
   - لا تتغير مجموع الأرقام (الافتراضي أن `طالبة تنفيذ` تشملهم)، فلا ازدواج حساب.
3. **بطاقات التفصيل الثنائي (`ContractSplit` في StatsCards):**
   - لا تغيير في الأرقام (تُستبعد ملفات الاحتياطي من الجزأين حسب §6.2).
   - إضافة ملاحظة صغيرة تحت `ContractSplit` عند `stats.precautionary != null` (أو دائمًا؟ — شرط التوفر): «لا يشمل تفصيل مصرفي/عادي الحجوز الاحتياطية — تُفصَّل في بطاقة «حجوز احتياطية»». تُختبر.
4. **`CirculatingBreakdown`:** يبقى `applicant` شاملاً (لأن `circSideApplicant` يستخدم `AccumulateApplicantLikeCirculatingSide`)، ويبقى تفصيله حسب الصفة صحيحًا؛ لا نضيف تغييرًا.
5. **صفحة `/stats`:** تستخدم نفس `StatsCards`/`StatsFlowCards` للمدير/الرئيس/الشعبة/المحامي تلقائيًا.

---

## 7. القوائم والصفحة الجديدة والتصدير

### 7.1 استبعاد الاحتياطي من القائمة العامة (نقطة مركزية)
- في `DocumentRepository.Search.cs` داخل `ApplySearchFilters` (أو دالة مركزية جديدة `ApplyContractTypeVisibility(q, contractTypeSelector, qText)` تُستدعى في `ApplySearchFilters` بعد `status` وقبل بقية الفلاتر):
  - `contractTypeSelector` يُطبَّع ويُتحقق (قيم الكتالوج)؛ وإلا `ArgumentException` → 400.
  - إذا مُرّر `احتياطي`: `q = q.Where(d => d.ContractTypeSelector != null && d.ContractTypeSelector.Trim() == "احتياطي")` **مع تعطيل الاستبعاد الافتراضي لـ«المنفذ/المشطوب/المحال»** في هذا الوضع (لأن صفحة الاحتياطي وفلتره يجب أن يعرضا جميع حالات الاحتياطي: تحت رفع/متداول/منفذ؛ لا احتياطي مشطوب/محال أصلًا).
  - إذا لم يُمرَّر `contractTypeSelector` (القائمة العامة/البحث العام):
    - عندما يكون نص البحث `q` **فارغًا/أبيض**: يُستبعد الاحتياطي (مثل استبعاد المنفذ/المشطوب/المحال القائم):
      `q = q.Where(d => d.ContractTypeSelector == null || d.ContractTypeSelector.Trim() != ContractTypeCatalog.Precautionary)`.
    - عندما يكون نص البحث `q` **غير فارغ**: **لا يُستبعد الاحتياطي** — تظهر ملفات الاحتياطي المطابقة للبحث (قرار المالك: «عند البحث في حقل البحث يجب أن تظهر ملفات الاحتياطي») جنبًا إلى جنب مع سلوك البحث الشامل الحالي الذي يُظهر المنفذ/المشطوب/المحال عند البحث النصي. (ويبقى الفلتران `مرمم`/`عادي`/`مصرفي` إن مُرّرا مقيِّدين للنتيجة.)
  - إذا مُرّر `عادي/مصرفي`: تصفية مساوية بعد التشذيب، مع استبعاد الاحتياطي (الفلتر الصريح لنوع آخر).
- **نقاط يجب أن تلتزم:**
  - `GET /api/documents` (`SearchAsync`) و`GET /api/documents/list` (`SearchListAsync`) و`GET /api/documents/export` (`ExportRowsAsync`) و`CountExportAsync` و`GetFilterOptionsAsync` (نمرر المعامل ونص البحث إلى `Base(...)` حتى تُحسب الخيارات من نفس النطاق).
  - **`SearchExecutedListAsync`/`SearchExecuted*`**: استبعاد الاحتياطي دائمًا (صفحة «الملفات المنفذة» لا تعرضه — يشمل ذلك حالة «منفذ» الجديدة).
  - صفحات المشطوب/المحال لا يمكن أن تحتوي احتياطيًا (قيود الانتقال)، ويُضاف اختبار يؤكد عدم التسرب.
  - `PortalRepository`/`PortalService` لا تُستبعد (البوابة تعرضه في قائمتها/بحثها تلقائيًا).
  - تنبيه: `useDocumentsList` حالياً `hasActiveFilter` يشمل `side`; إضافة الفلتر الجديد يجب أن تدخل في الحساب حتى يعمل زر التصدير.
- **التصدير من القائمة العامة:** `ExportDocumentsQuery` يمرّر المعامل ونص البحث نفسه، والتحقق «لا تصدير شامل» يعتبر `contractTypeSelector` فلترًا نشطًا (مثل `generalEntitySide`). تصدير «كل الملفات» الافتراضي بلا نص بحث يستبعد الاحتياطي؛ ومع نص بحث يظهر المطابق منه.

### 7.2 القائمة المنسدلة (كل الملفات / مرمم / حجوز احتياطية)
- توسيع `RestorationFilter.tsx` بشكل متوافق:
  - Prop جديد اختياري `allowPrecautionary?: boolean`، وقيمة `side`/`onChange` تصبح `'' | 'restoration' | 'precautionary'` (مع الحفاظ على الاسم/الاستخدام الحالي في الصفحات الأخرى عند عدم التفعيل).
  - خيارات عند التفعيل: `كل الملفات` (قيمة `''`)، `مرمم` (`restoration`)، `حجوز احتياطية` (`precautionary`). `aria-label` يبقى واضحًا («فلترة الملفات» أو كما هو مع إضافة قيمة؛ اختبارات a11y).
- `useDocumentsList`:
  - الحالة `side` تقبل القيم الثلاث (تعقيم القيمة المستعادة: `restoration`/`precautionary` وإلا `''`).
  - `buildListParams`: `precautionary` → `params.set('contractTypeSelector', 'احتياطي')`؛ `restoration` → `params.set('generalEntitySide', 'restoration')`؛ وإلا لا شيء.
  - `filterParams` (لخيارات الفلاتر) و`exportExcel` params يمرّران نفس المعامل (`contractTypeSelector` أو `generalEntitySide`)؛ **تصحيح:** `filterParams` الحالية لا تمرّر `side` أصلًا — نضيف `generalEntitySide` عند «مرمم» و`contractTypeSelector` عند «حجوز احتياطية» (وإلا حُسبت الخيارات من نطاق خاطئ)، وتحديث `hasActiveFilter` ليشمل الحالة الجديدة.
  - `DocumentRepository.Search.cs` `ApplySearchFilters` يُستدعى من `GetFilterOptionsAsync` بقيمة `query=null`؛ لذلك يجب أن يستقبل `contractTypeSelector` ليُطبّق الاستبعاد/التصفية على الخيارات نفسها (مرّر المعامل في `GetDocumentFilterOptionsQuery` + `GetFilterOptionsAsync` وواجهة `IDocumentRepository`).
  - **`IDocumentRepository`/`ExportDocumentsQuery`:** إضافة `contractTypeSelector` إلى توقيعات `SearchAsync`/`SearchListAsync`/`ExportRowsAsync`/`CountExportAsync` و`GetFilterOptionsAsync` (وتحديث كل المنادين والاختبارات المباشرة).
  - **Excel:** إضافة `ContractTypeSelector` إلى `IDocumentSheetFields` و`DocumentExportRow` وإسقاطه في `ExportRowsAsync`.
  - حفظ/استعادة الموضع (`listSession`) يتعامل مع `side: 'precautionary'` (تحقق من النوع في `listSession.ts` وتحديث الاختبارات).
  - تحديث `DocumentsList.tsx` لتمرير `allowPrecautionary` وربط `onChange`.
  - عند اختيار «حجوز احتياطية» تُعرض أعمدة/بطاقات القائمة العادية؛ يُضاف بشكل اختياري وسم صغير بجانب اسم الملف/نوع السند («احتياطي — عادي/مصرفي») للصفوف الاحتياطية للوضوح، دون كسر أعمدة الجدول على الجوال (بطاقات). يمكن استخدام `d.contractTypeSelector`/`d.precautionaryType` الجديدين في `DocumentListItemDto`.

### 7.3 صفحة «الحجوز الاحتياطية» + زر «المزيد»
- **المسار:** `/documents/precautionary` في `App.tsx` (تحت `RequireRole allowed={allowInternal}` مثل `/documents/executed`)، مع `lazy` import إلى `pages/PrecautionaryDocuments.tsx`.
- **زر «المزيد» في `DocumentsListDisplay.MoreMenu`:** إضافة رابط `<Link to="/documents/precautionary" role="menuitem" ...>الحجوز الاحتياطية</Link>` بجوار «الملفات المنفذة/المحالة» (ظاهر مثل زر «الملفات المنفذة»). لا يُضاف إلى `navItems` الجانبية (الصفحة أرشيفية فرعية).
- **الصفحة** تستخدم `ArchivedDocumentsList` بإعدادات:
  - `title: 'الحجوز الاحتياطية'`
  - `searchPlaceholder: 'بحث في الحجوز الاحتياطية...'`
  - `emptyText: 'لا توجد حجوز احتياطية'`
  - `showBackLink: true`
  - `fetchEndpoint: '/documents/list'` + حقل تكوين جديد في `ArchivedDocumentsListConfig`: `extraQueryParams?: Record<string, string>` (أو `fixedParams`) يمرّر `contractTypeSelector=احتياطي` في كل طلب (بما فيه ترقيم الصفحات والبحث) — نتجنب كسر بناء `?` في الرابط.
  - `dateColumnHeader: 'تاريخ التسجيل'`، `dateCell: (d) => formatDate(d.registrationDate ?? d.createdAt, '—')` — يجب إضافة `registrationDate` إلى `DocumentListItemDto` (موجود في `DocumentListRow` لكن غير مُصدَّر في DTO) أو استخدام `createdAt` مع توثيق؛ **القرار:** نُصدِّر `RegistrationDate` في `DocumentListItemDto` من `DocumentListRow` (إضافة `public DateTime? RegistrationDate { get; set; }` في DTO ونسخه في `FromRow`).
  - `cardTopRight`: شارة الحالة (من `getDocumentBadge`؛ حالة «منفذ» الجديدة تظهر «منفذ» تلقائيًا بعد تحديث `documentStatus.ts`).
  - `cardBottomExtra`: سطر «نوع السند: قرار حجز احتياطي — نوع الحجز: عادي/مصرفي»، وعند الحالة «منفذ» يُضاف «تاريخ التنفيذ: <قيمة `⁦precautionaryExecutionDate⁩` المنسّقة>»؛ مع «تاريخ التسجيل» إن رغبنا (مع تنسيق آمن، بلا `Date.parse` يدوي).
  - `displayName: fullName` (الاسم الثلاثي للمقترض كما في القوائم الأرشيفية؛ وإلا `displayFileNumber`).
  - `linkToDocument: true`، `canRestore: false`، `restorationFilter: false`، `restorationBadge: false`.
  - **تحسين `ArchivedDocumentsList`:** إضافة `rowMeta?: (d) => ReactNode` (أو `badge`) لعرض شارة الحالة/النوع بجانب الاسم في الجدول والبطاقة (حاليًا `cardTopRight` للجوال فقط، والجدول لا يعرض حالة). نضيف عنصرًا خفيفًا اختياريًا لا يكسر الصفحات الأخرى.
  - الصفحة تدعم البحث والترقيم والجوال والوصولية (أهداف لمس، `aria-label`، `focus-visible`, `tabular-nums` للتواريخ/الأرقام).
  - رابط من البطاقة الإحصائية (زر التعمّق للمحامي) إلى `/documents/precautionary`.
- **تنبيه:** صفحة الأرشيف للاحتياطي تستخدم `/documents/list?contractTypeSelector=احتياطي`؛ يجب أن تعيد البطاقات حقول `DisplayStatus`/`ContractTypeSelector`/`PrecautionaryType`/`PrecautionaryExecutionDate`/`RegistrationDate` بشكل صحيح (اختبارات API + واجهة).

### 7.4 البوابة
- لا تغيير في `PortalRepository` سوى تأكيد شمول التصنيف؛ `PortalService`/`GetPortalStatsQuery` يستخدم `IsBanking` المحدّثة (الاحتياطي → `Inclusion*`).
- صفحة البوابة تعرض الملفات الاحتياطية في قائمتها/إحصاءاتها تلقائيًا؛ نضيف اختبار تكامل يثبت ظهور ملف احتياطي في البوابة بإجمالياته.
- تصدير البوابة `BuildPortalWorkbook`: عمود «نوع السند» (انظر §7.5).

### 7.5 تصدير Excel — عمود «نوع السند»
- `ExcelExportService`:
  - إضافة `"نوع السند"` إلى `BaseColumns` (موضع ثابت مختار: بعد «رقم الملف» و«لعام» مثلاً `..., "رقم الملف", "لعام", "نوع السند", "ملحق العقد"` — يُوثَّق ويُختبر) وإلى `PortalColumns` (بعد «رقم الملف»/«لعام» أو حسب الترتيب المعتمد؛ يُحدَّث اختبار `Export_PortalHeadersMatchDeclaredAllowlist`).
  - مصدر القيمة: `ContractTypeCatalog.ToExportLabel(selector)` = القيمة المشذّبة المعروفة: `احتياطي`/`عادي`/`مصرفي`؛ المجهول/الفارغ → `مصرفي` (توافق `normalizeContractType`). **لا نطبع «قرار حجز احتياطي» في Excel** (قرار المالك: يكفي «احتياطي»).
  - يحتاج `IDocumentSheetFields`/`DocumentExportRow` إلى `ContractTypeSelector` (إسقاط في `DocumentRepository.Search.cs` ExportRows)؛ أما `PortalWorkbookRow` فيحمل `Document` ويُقرأ منها مباشرة.
  - تحديث `BuildValues`/`BuildPortalValues` ليدرجا القيمة في العمود الجديد.
  - اختبارات: ترتيب العناوين، عدد الأعمدة، قيم الأنواع الثلاثة والقيم الفارغة/القديمة، مطابقة تصدير البوابة.
- ملاحظة: تصدير Excel من صفحة «الحجوز الاحتياطية» غير مطلوب (الصفحة الأرشيفية بلا زر تصدير)، لكن تصدير القائمة العامة بعد اختيار فلتر «حجوز احتياطية» يعمل ويُظهرها.

---

## 8. نموذج الإدخال والعرض

### 8.1 نموذج الإدخال (`DocumentForm.tsx` + `ApplicantContractSection.tsx` + `documentFormPayload.ts` + `useDocumentFormState.ts` + `useDocumentSubmit.ts`)
- **`contractType.ts` helpers** (§2.2) تُستخدم في كل مكان.
- **`useDocumentFormState.setSide`:** عند اختيار الصفة:
  - `executed`/`deposit`: فرض «عادي» (كما هو) + تصفير `precautionaryType`.
  - `restoration`: إذا كان النوع الحالي «احتياطي» → إعادة ضبطه إلى «مصرفي» (أو «عادي»؟ — الافتراضي الحالي للمصرفي هو `مصرفي`؛ نختار `مصرفي` التزامًا بالافتراضي العام) + تصفير `precautionaryType`؛ لا يُسمح باختيار احتياطي.
  - `applicant`: يبقى اختيار المستخدم.
- **`createEmptyUpsertForm`:** لا نضيف قيمة افتراضية لـ`precautionaryType` (تبقى `undefined`/`''` حتى يُختار احتياطي؛ ثم الافتراضي `عادي` عند ظهور الحقل).
- **`ApplicantContractSection`:**
  - Props جديدة: `allowPrecautionary: boolean` (يحسبها `ApplicantSideSections` من `form.generalEntitySide === 'applicant' && !isEdit` لفتح الخيار، و`isEdit` يحدد إظهار الحالة المقفلة).
  - قائمة نوع السند:
    - إنشاء + applicant: `[مصرفي، عادي، احتياطي]`.
    - إنشاء + restoration: `[مصرفي، عادي]`.
    - تعديل + الملف الحالي احتياطي: عرض قيمة «احتياطي» مع `disabled`/`aria-disabled` ونص توضيحي «نوع السند لا يُغيَّر بعد الإنشاء»، **مع** إبقاء حقل «نوع الحجز الاحتياطي» قابلًا للتعديل.
    - تعديل + غير احتياطي: `[مصرفي، عادي]` فقط (بدون احتياطي).
  - عند اختيار «احتياطي»: يظهر حقل `selectField('نوع الحجز الاحتياطي', 'precautionaryType', ['عادي','مصرفي'], form.precautionaryType || 'عادي', set)` مع `required`/`aria-required`؛ عند الاختيار التلقائي «عادي» يُكتب في النموذج. عند مغادرة «احتياطي» (إنشاء) يُصفَّر `precautionaryType` إلى `''` (الواجهة) والخلفية ترفض الإرسال المتضارب.
  - حقول العادي تظهر للاحتياطي: استخدام `isOrdinaryLike` في `ApplicantSideSections` (`isOrdinary` prop الممرَّر لـ`ApplicantContractSection`) والحقول/التسميات/المبالغ (المتضمن/الملاحظات/المبالغ `Inclusion*`/عدم إظهار الملاحق/تسمية «منفذ عليه» بدل «كفيل» في `DocumentForm`).
  - `useDocumentSubmit`/`buildDocumentPayload`:
    - يُضاف `precautionaryType` إلى الحمولة فقط عند `contractTypeSelector === 'احتياطي'` (وإلا يُحذف/`undefined`) — مع التحقق الأمامي: إذا احتياطي ولا يوجد نوع حجز → خطأ «اختر نوع الحجز الاحتياطي» وتركيز أول خطأ (وفق قواعد النماذج).
    - إرسال `precautionaryType` المشذّب عبر `normalizeArabicDigits(...).trim()`? (قيم عربية ثابتة لا تحتاج أرقامًا؛ تشذيب فقط).
    - تحديث `toUpsert` (`documentFormConstants.ts`) لنسخ `precautionaryType` من الاستجابة (مع تطبيع) — وإلا سيُفقد عند التعديل.
- **`IntervenerSideSections`:** يبقى بخيارَي مصرفي/عادي فقط (بدون احتياطي)؛ تأكيد عدم ظهور احتياطي في قائمته باختبار.
- **`ExecutedSideSections`:** لا تغيير (عادي مفروض).

### 8.2 العرض (`ExecutoryDocumentCard.tsx` + `viewFormat.ts` + `PartiesCard.tsx` + `DocumentGenerationSection.tsx` + `DocumentView.tsx`)
- `documentStatus.ts` / `viewFormat.ts`: دعم الحالة المخزَّنة الجديدة «منفذ» (`PrecautionaryExecuted`) في:
  - `getDocumentBadge` / `getDocumentStatus` / `currentStateOf` / `EXEC_STATUS_*`: عرض «منفذ» وشارته (دون اعتباره «منفذ جبريًا/بالتسوية» في العرض الوصفي).
  - `viewFormat` (ملخص الحالة): حالة «منفذ» تعرض «منفذ» فقط، ومعها تاريخ التنفيذ (`precautionaryExecutionDate`) عند توفره؛ لا «براءة ذمة» ولا «إحالة قطعية» ولا «منفذ جزئيا».
- `ExecutoryDocumentCard`:
  - `value` حقل «نوع السند» = `contractTypeDisplayLabel(doc.contractTypeSelector)` → «قرار حجز احتياطي» (بدل «احتياطي» الخام) وفق قرار المالك «نعرض كافة التفاصيل».
  - عند `isPrecautionaryContract`: إضافة `FieldCell` بعنوان «نوع الحجز الاحتياطي» value = `normalizePrecautionaryType(doc.precautionaryType)` (عادي/مصرفي؛ فارغ → «—»? نستخدم `showEmpty` لعرض «—»).
  - عند حالة «منفذ» للاحتياطي: إضافة `FieldCell` بعنوان «تاريخ التنفيذ» value = `doc.precautionaryExecutionDate` (منسّق `yyyy-MM-dd` كما يأتي من الخادم).
  - تسميات `typeLabel`/`numberLabel`/`dateLabel`: تستخدم `isOrdinaryLikeContract` فتُظهر «المحكمة مصدرة القرار/رقم القرار/تاريخ القرار» للاحتياطي مثل العادي.
  - إظهار «خلاصة الحكم/المتضمن» حسب `isOrdinaryLike` (نفس سلوك العادي كما طلب: الحقول نفسها).
- `viewFormat.ts`/`PartiesCard`/`DocumentGenerationSection`: تبديل كل `isOrdinaryContract` التي تقرر حقول/تسميات/عرض بيانات العادي إلى `isOrdinaryLikeContract` حيث يلزم (مراجعة موضعًا موضعًا وتوثيق كل استبدال)؛ وعدم تغيير ما يخصّ «مصرفي» فقط (مثل الملاحق/المبالغ المصرفية).
- `DocumentView.tsx`: `canDelegateSource` تعيد `false` للاحتياطي؛ إخفاء زر التسطير؛ عرض ملاحظة اختيارية عند الحاجة؛ لا أزرار تدخل.
- `DocumentGenerationSection`: يبقى زر التوليد كما هو (سياق Word مؤقت كالعادي).
- **البطاقات/القائمة:** في بطاقة الملف المفصّل (view) يُظهر «نوع الحجز» وتاريخ التنفيذ عند حالة «منفذ»؛ في قائمة صفحة الاحتياطي يُظهر النوعان وحالة «منفذ» وتاريخها.

### 8.3 الجوال وإمكانية الوصول والتصميم
- الالتزام بـ`AGENTS.md` (Mobile-first، أهداف ≥44px، `min-w-0`، `flex-wrap`، `tabular-nums`، `focus-visible:ring-*`، `aria-label` لحقول/أزرار بلا نص، `label` لكل حقل، حالة فراغ واضحة، `prefers-reduced-motion`، لا `transition: all`).
- مراجعة التصميم بإرشادات Vercel Interface Guidelines وأداة `Impeccable` كأداة مراجعة تطويرية فقط (لا مكتبة UI جديدة ولا اعتماد عليها في التطبيق؛ المذكور في `docs/PLAN-statistics-end-of-period.md`).
- البطاقة الجديدة تستخدم `LawyerStatCard` وألوان النظام الأحادية الحالية (`brand`/`gray`)، وتُختبر على عرض 375px بصريًا (Playwright/DevTools) عند توفرها: لا تجاوز أفقي ولا قطع نصوص، وخصائص الجوال في القائمة والصفحة الجديدة.
- تشغيل حرّاس التصميم والوصولية القائمة: `design-guard.mjs`, `a11y-guard.mjs` (ضمن CI إن كانت مفعّلة) والتحقق من عدم فتح مخالفات جديدة.

---

## 9. الاختبارات والطفرات (إلزامي)

### 9.1 الخلفية — اختبارات الوحدة/المجال
- `ContractTypeCatalogTests` (موجود) يُوسَّع:
  - `IsPrecautionary` لكل فراغ Unicode + `U+FEFF`؛ `IsBanking` = false للاحتياطي؛ `IsOrdinaryLike` صحيح للاحتياطي والعادي فقط؛ القيم الفارغة/المجهولة تبقى banking (لا انحدار).
- اختبارات جديدة `PrecautionaryTypeCatalogTests`: التطبيع/التحقق/الفراغ/العربية.
- `PrecautionarySeizurePolicyTests`: منع التدخل/الإنابة، الانتقالات المسموحة/الممنوعة، `AllowsReversed`.
- `DocumentValidatorTests` (ملف جديد أو توسيع القائم):
  - إنشاء احتياطي بلا نوع حجز → رفض؛ بنوع غير صالح → رفض؛ بقيم `عادي`/`مصرفي` (مع فراغات Unicode) → قبول.
  - إنشاء احتياطي لغير applicant (executed/deposit/intervener/restoration) → رفض.
  - إنشاء غير احتياطي مع `precautionaryType` → رفض.
  - تعديل: تحويل قائم إلى احتياطي → رفض؛ تحويل احتياطي إلى غيره → رفض؛ تعديل نوع الحجز لملف احتياطي → قبول؛ تعديل غير احتياطي مع حقل → رفض؛ تعديل عادي/مصرفي بينهما يبقى مسموحًا.
  - `ValidateExecutedRequest` يرفض احتياطيًا صريحًا.
- `DocumentUpsertMapper`/`DocumentText`: تخزين المبالغ في `Inclusion*` للاحتياطي، تفقيط الكلمات، `IsDraft`، `DocumentType`.
- `ExecutionStatusCatalog` tests: المجموعة الخاصة + `AllowedStatusChangesForSide` توافق القديم + قبول القيمة المخزَّنة «منفذ» في `ValidStatuses` و`OrderedStatusesWithStruckOff` (قيد `CHECK`) + خصائص `IsExecuted`/`CurrentState`/`ToStatusLabel`/`Classify` (مع enum `PrecautionaryExecuted` إن أُضيف) و`OccurrenceTypeCatalog` (كشف الانعكاسية).
- `DocumentStatusEffectiveDates`/`DocumentStatusHistoryWriter` tests: `ForApplicantStatus(PrecautionaryExecuted) == PrecautionaryExecutionDate`، `ResolveInitialStatusDate` للاحتياطي، ولقطة `Details` تُخزّن المفاتيح الجديدة للاحتياطي فقط وتبقى `null`/كما هي للعادي/المصرفي.
- `UpdateDocumentStatusCommand`/`Revert` tests: كل انتقال مسموح/ممنوع للاحتياطي (تحت رفع→منفذ، متداول→منفذ، منفذ→لا انتقال، رفض التسوية/الجبري/الجزئي/التريث/الشطب/الإحالة)، إلزام حقل التاريخ الوحيد وتخزينه `PrecautionaryExecutionDate` (يقبل `1/8/2026` والأرقام العربية، يرفض غير الصالح/الفارغ)، تصفير الحقول غير المطلوبة، التراجع من منفذ إلى متداول مع تصفير التاريخ، وعدم قدرة التعديل على كسر الحالة/تفريغ الرقم والسنة أو تعديل تاريخ التنفيذ.
- `DocumentInterventionRules`/أوامر التدخل: رفض إضافة/تعديل/حذف متدخل على احتياطي؛ قبول على عادي/مصرفي.
- `DocumentDelegationService`/`ValidateSourceForDelegation` tests: رفض التسطير من احتياطي لكل مسار، وقبول الإنابة لعادي/مصرفي كما هي؛ اختبار أن المرآة لا تصبح احتياطية.
- `ExecutionAction` integration test: إضافة إجراء جديد بعد حالة «منفذ» لملف احتياطي تنجح (ولا حارس يمنعها).
- `Portal` stats tests: ملف احتياطي يظهر في البوابة ويُجمع مبلغه من `Inclusion*` لا `Amount*`.

### 9.2 الخلفية — الإحصاءات
- `StatisticsTests` / `StatisticsGoldenNumbersTests`: مجموعة بيانات محورية تشمل: احتياطي تحت رفع، احتياطي متداول، احتياطي منفذ (بحالة «منفذ» الجديدة وتاريخها)، عادي، مصرفي، مسودة، مناب، مشطوب → تثبيت:
  - `Precautionary.RegisteredCount` وتفصيل النوعين ومبالغهما بالعملات.
  - `DraftCount/CirculatingCount/ExecutedCount` عند نهاية الفترة (حالة «منفذ» الجديدة = `ExecutedCount`).
  - `Precautionary.RegisteredCount == Banking.Count + Ordinary.Count`.
  - استبعاد الاحتياطي من `circulatingSplit`/`draftsSplit`/`deferredSplit`/`referredSplit` (العدّادات والمبالغ) وبقاؤه في `totalAmounts`/الإجماليات/`registeredSplit` (طالبة تنفيذ شاملة + تفصيل المسجلة).
  - عدم دخول الاحتياطي المنفذ في عدّادات «منفذ بالتسوية/الجبري/للضد/الإيداع» ولا في `ExecutedTotal` القائمة، وعدم كسرها للبيانات غير الاحتياطية.
  - مجموع `طالبة تنفيذ` يشمل الاحتياطي.
- `HistoricalStatisticsRepositoryTests` + `StatisticsRepository.Historical.cs`: مقارنة `HistoricalMode=true` مع الحي على نفس البيانات (تكافؤ `Precautionary` كاملًا) بما يشمل تغيّر الحالة عبر الفترات (تسجيل في شهر، «منفذ» في شهر لاحق بتاريخه)، وقراءة الحالة الجديدة «منفذ» من اللقطة، وسقوط الرجوع للمستند للقطات القديمة.
- اختبار أن `DocumentStatusHistoryDetails` يخزّن `contractTypeSelector`/`precautionaryType`/`precautionaryExecutionDate` عند الانتقال، وأن القيم القديمة/الغائبة لا تكسر `EndOfPeriodStatsEngine`.
- `SubHeadStatsTests`/`StatisticsReadHandlerFactory`/`StatisticsHandlerParityTests`: تحديث تواقيع/بناء DTO إن لزم مع الحفاظ على تمرير المعاملات الجديدة.
- اختبارات `EndOfPeriodStatsEngine` النقية: الحالات الحدّية (مبالغ صفرية، عملات غير معروفة في سلة «أخرى»، مبالغ بعملات مختلفة).

### 9.3 الخلفية — القوائم والتصدير وAPI
- اختبارات `SearchDocumentListQuery`/`DocumentRepository` (unittest + PostgresFact):
  - افتراضيًا بلا بحث/فلتر: ملف احتياطي لا يظهر في `/documents`, `/documents/list`؛ لا يظهر في `/documents/export` ولا في عدّ التصدير/الخيارات.
  - **مع بحث نصي `q` غير فارغ**: ملف احتياطي مطابق يظهر في `/documents/list` و`/documents` (حتى بلا اختيار الفلتر)، ولا يظهر غير المطابق.
  - `contractTypeSelector=احتياطي`: يظهر كل الاحتياطي (تحت رفع/متداول/منفذ) مع البحث النصي والترقيم؛ لا يظهر غير الاحتياطي.
  - `contractTypeSelector` غير صالح → 400.
  - `/documents/executed` و`/executed/list` يستبعدان الاحتياطي (بما فيه حالته «منفذ»).
  - `GET /documents` القديم يلتزم أيضًا.
  - **استعلامات أخرى (مراجعة ثانية):** تذكيرات الشطب (`SearchStrikeOffReminderIdsAsync`) لا تُرجع أي احتياطي؛ قائمة التدوير تستبعد احتياطيًا حالته «منفذ»؛ `PortalRepository` فلتر «منفذ» يشمل الحالة الجديدة وفلتر «متداول» يستبعدها؛ `StatisticsRepository.Dashboard` حسب القرار الموثق؛ `ManagerLawyerMetric.Executed` يستبعد الاحتياطي.
  - **`GetFilterOptionsAsync`:** يجيب من نفس نطاق الفلتر الجديد (يستبعد الاحتياطي عند غياب المعامل، ويقصره عند `contractTypeSelector=احتياطي`).
- تكامل `DocumentsController`: اختبارات 400/فلترة، تحديث اختبارات صلاحيات إن لزم.
- `ExcelExportService` tests: العناوين الجديدة (قائمة مدير + بوابة) والقيم (`احتياطي`/`عادي`/`مصرفي`/فراغ → مصرفي)، وعدد الأعمدة، وتوافق التصدير مع فلتر القائمة.
- تحديث `OpenApiContractTests` (لقطة جديدة) واختبارات عقد `generated.ts`/حرفيات TS.
- `migration-watchlist-guard` + اختبارات الهجرة (تطبيق PostgreSQL في `backend-postgres` إن توفرت البيئة؛ إن لم يتيسر محليًا تُشغَّل عبر CI).

### 9.4 الواجهة — اختبارات Vitest/RTL
- `contractType.test.ts` (جديد/موسع): `isPrecautionaryContract`/`isOrdinaryLikeContract`/`isBankingContract`/`contractTypeDisplayLabel`/`normalizePrecautionaryType` مع فراغات Unicode وBOM.
- `DocumentForm.*.test.tsx`:
  - إنشاء: «احتياطي» يظهر في القائمة للحالة applicant فقط، ولا يظهر في restoration/intervener/executed/deposit.
  - اختيار احتياطي يُظهر «نوع الحجز الاحتياطي» بقيمة افتراضية «عادي»، ويظهر حقول العادي (المتضمن/الملاحظات/المبالغ/المحكمة...) ولا تظهر الملاحق.
  - الحمولة: `contractTypeSelector='احتياطي'` + `precautionaryType='عادي'` (أو «مصرفي» بعد تغييره)؛ ولا يُرسل `precautionaryType` عند غير احتياطي.
  - الرجوع من احتياطي إلى عادي/مصرفي يمسح الحقل ولا يرسله.
  - تعديل ملف احتياطي: نوع السند مقفل ولا خيار احتياطي لغير الاحتياطي، ونوع الحجز قابل للتعديل ويُرسل.
  - تغيير الصفة إلى restoration يُصفّر النوع/الحجز.
  - عرض «إضافة متدخل» مخفي في تعديل ملف احتياطي.
  - اختبار a11y: `label`/`aria-required`/تركيز أول خطأ.
- `DocumentView.test.tsx`:
  - بطاقة السند تعرض «نوع السند: قرار حجز احتياطي» + «نوع الحجز الاحتياطي: عادي/مصرفي» + التسميات القرارية؛ وعند حالة «منفذ» تعرض «تاريخ التنفيذ» القادم من `precautionaryExecutionDate`.
  - عدم عرض زر «تسطير إنابة» للاحتياطي؛ وعدم عرض زر إضافة متدخل.
  - عدم كسر عرض العادي/المصرفي.
- `StatusChangeModal.test.tsx`: خيارات الانتقالات للاحتياطي (تحت رفع→«منفذ»، متداول→«منفذ»، منفذ→«تراجع» فقط، لا تسوية/جبري/تريث/شطب/إحالة)، ونافذة الحالة تعرض حقل تاريخ واحدًا فقط عند اختيار «منفذ» (إلزامي، placeholder، تطبيع أرقام عربية)، ولغير الاحتياطي تبقى كما هي.
- `OccurrencesModal`/`OccurrencesCard`/`viewFormat` tests: عرض وقعة «منفذ» الجديدة وتاريخها (مع إضافة النوع للاتحاد `OccurrenceType`).
- `StatsCards.test.tsx`/`StatsFlowCards`:
  - بطاقة «حجوز احتياطية» تظهر عند توفر `precautionary` بالقيم الصحيحة (الرقم، الحالات الثلاث، النوعان والمبالغ)؛ وتختفي عند `undefined`.
  - بطاقة «الملفات المسجلة» تعرض «منها حجوز احتياطية» بالنوعين عند وجودها، ومع إجمالي «طالبة تنفيذ» شامل.
  - ملاحظة التفصيل الثنائي تظهر عند وجود الاحتياطي.
  - `StatsCards` لا تنكسر للاختبارات القائمة عند غياب الحقل (توافق خادم أقدم).
- `DocumentsList.test.tsx`/`useDocumentsList`:
  - القائمة المنسدلة فيها «حجوز احتياطية»، واختيارها يرسل `contractTypeSelector=احتياطي`، مع الحفاظ على «مرمم»/«كل الملفات».
  - افتراضيًا لا يُرسل المعامل (الخادم يستبعد)؛ ومع كتابة نص بحث يُرسل `q` فقط بلا `contractTypeSelector` (فيظهر الاحتياطي المطابق من الخادم).
  - حفظ/استعادة الموضع مع القيمة الجديدة.
  - التصدير يمرّر الفلتر الجديد (أو `q` البحث).
  - `DocumentsListDisplay.MoreMenu.test`/`DocumentsList.test`: رابط «الحجوز الاحتياطية» موجود ويشير للمسار الصحيح.
- `ArchivedDocumentsList.test.tsx`: دعم `extraQueryParams`/`rowMeta` دون كسر الصفحات القائمة.
- `PrecautionaryDocuments.test.tsx` (جديد): العنوان، جلب `contractTypeSelector=احتياطي`، البحث/الترقيم، عرض «قرار حجز احتياطي»/فرعي/حالة، حالة فارغة، جوال/مكتبي، a11y.
- `App.test.tsx`: تحديث جدول المسارات ليشمل `/documents/precautionary` والأدوار المسموحة.
- اختبارات `PortalStats`/`PortalFiles` إن لزم للتأكد من عدم انكسار الاستجابات.

### 9.5 الطفرات الإلزامية (لكل اختبار جديد/حاسم)
قبل الدمج تُجرَّب الطفرات التالية (تعطيل السلوك ← فشل الاختبار ← إعادة التعديل فورًا) وتُسجَّل النتائج:
- إرجاع `IsBanking` إلى `!IsOrdinary` → يجب أن تسقط اختبارات الكتالوج/الإحصاءات/الواجهة/البوابة.
- إسقاط استبعاد الاحتياطي من `ApplySearchFilters` عند `q=""` (أو إسقاط إظهاره عند `q` غير فارغ) → تسقط اختبارات القائمة/التصدير/الخيارات المقابلة.
- إسقاط حالة «منفذ» الجديدة (إعادتها إلى التسوية/الجبري أو السماح بالجزئي) → تسقط اختبارات آلة الحالات والواجهة والإحصاءات.
- إسقاط إلزام حقل التاريخ الوحيد أو عدم تخزينه → تسقط اختبارات حالة «منفذ» في الخلفية والواجهة.
- إسقاط قيد إنشاء فقط (السماح بالتحويل) → يسقط اختبار validator.
- إسقاط منع التدخل/الإنابة → تسقط اختباراتها المقابلة (خلفية وواجهة).
- إسقاط حقول اللقطة التاريخية → يسقط اختبار التكافؤ التاريخي/تغيير النوع عبر الفترة.
- إسقاط سطر «منها حجوز احتياطية»/بطاقة الإحصاء → تسقط اختبارات الواجهة والإحصاءات.
- إسقاط عمود Excel أو تغيير قيمة «احتياطي» → تسقط اختبارات التصدير.

---

## 10. مراحل التنفيذ (مقترحة — تُنفَّذ بعد اعتماد الخطة)

1. **المجال + الهجرة:** `ContractTypeCatalog`/`PrecautionaryTypeCatalog`/السياسة + حالة `PrecautionaryExecuted = "منفذ"` في `ExecutionStatusCatalog` + `Document.PrecautionaryType`/`PrecautionaryExecutionDate` + `DocumentConfiguration` (وتوسيع `CK_Documents_ExecStatus`) + هجرة `AddPrecautionarySeizureFields` + تحديث الوثائق الثلاث + `migration-watchlist-guard`.
2. **التحقق والكتابة:** `DocumentUpsertRequest`/`DocumentResponse`/`DocumentList*` + `DocumentValidator` + `Create/Update` + `DocumentUpsertMapper` + `ValidateExecutedRequest` + لقطة التاريخ + منع التدخل/الإنابة/الحالة + Word context المؤقت + اختبارات الوحدة.
3. **الإحصاءات:** `StatsDtos` + `ManagerStatRow` + `AggregateManagerStats` + استعلام حالات الرصيد + `EndOfPeriodStatsEngine` + `Portal` + مساعدات التصدير/المبالغ + اختبارات الحي/التاريخي/الذهبية.
4. **القوائم وAPI:** `DocumentRepository`/`Search*`/`Export*`/`FilterOptions` + `contractTypeSelector` + تعديلات `DocumentsController` + تصدير Excel (عمود نوع السند) + تحديث OpenAPI/`generated.ts`.
5. **الواجهة:** `contractType.ts` + نموذج الإدخال/الحالة/الحمولة + العرض/البطاقات + `StatusChangeModal` + `DocumentView` + `RestorationFilter`/`useDocumentsList` + `ArchivedDocumentsList` + صفحة `PrecautionaryDocuments` + `MoreMenu` + `App` route + بطاقات الإحصاءات.
6. **الاختبارات والطفرات والتوثيق:** إكمال مصفوفة الاختبارات، تشغيل الطفرات، تحديث لقطات/اختبارات العقود، مراجعة بصرية للجوال/المكتبي، تقرير الإنجاز.
7. **المراجعة المستقلة والدمج:** جلسة مراجع مستقل تقرأ `git diff` (حسب `independent-review`)، حكم `APPROVE` + عدم وجود `BLOCK`، ثم PR على فرع `feature/…`، وانتظار بوابات CI الست.

---

## 11. التحقق والإغلاق (Release Gate)

1. **الخلفية SQLite:**
   - `dotnet test backend/src/DocGenerator.Application.Tests` (أو الحزمة المعتمدة في CI) — يشمل اختبارات المجال/التحقق/الإحصاءات/الاستعلامات.
   - `dotnet test` لاختبارات API (مع PostgreSQL إن تهيأ محليًا؛ وإلا CI `backend-postgres`).
2. **الواجهة:**
   - `cd frontend && npx oxlint src`
   - `npx tsc -b`
   - `npx vitest run`
   - `npm run build`
   - فحص الحرّاس القائمة ذات الصلة: `node scripts/design-guard.mjs`, `node scripts/a11y-guard.mjs`, `node scripts/module-size-guard.mjs` (إن كانت ضمن CI/المشروع) وحارس `use-effect-fetch-guard.mjs`.
3. **حرّاس المستودع:**
   - `node scripts/migration-watchlist-guard.mjs`
   - `node scripts/migration-safety-guard.mjs`/`migration-concurrency-guard.mjs` إن انطبقت على الهجرة الإضافية.
   - اختبار OpenAPI: `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests` ثم إعادة التشغيل للتأكيد؛ و`npm run generate:api` ثم إعادة تشغيل اختبارات العقد.
4. **المراجعة المستقلة + الطفرات:** توثيق كل ادعاء بـ`مثبت`/`تحليل ثابت`/`غير مثبت` ونتائج الطفرات.
5. **النشر:** تنبيه صريح في تقرير الإنجاز: الهجرة الجديدة `AddPrecautionarySeizureFields` (الهجرة رقم 16) يجب تطبيقها قبل النشر بـ
   `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**؛ `AutoMigrate=false` يرفض الإقلاع إن لم تُطبَّق.
6. **دليل الإغلاق:** تحديث `CHANGELOG.md` إن كان ضمن سياسة التغيير، وملف `docs/audit/…` للّقطة/الافتراضات إن طلب المالك، وتقرير نهائي يذكر الملفات المتغيرة والهجرة وأمر التطبيق ونتائج الاختبارات.

---

## 12. المراجعة النقدية للخطة (نقد ذاتي صريح قبل التنفيذ)

### 12.1 نقاط قوة
- **مصدر واحد للحقيقة** في الخلفية (`ContractTypeCatalog`/`PrecautionaryTypeCatalog`/السياسة) والواجهة (`contractType.ts`) يمنع التباعد.
- **قيد إنشاء فقط** يلغي فئة كاملة من تسرّب البيانات (لا تحويل، ولا أطراف/إنابات عالقة)؛ والرفض الخلفي الصارم يقفل حتى الطلبات المباشرة لا الواجهة فقط.
- **فصل الإحصاءات**: بطاقة مستقلة + إبقاء الإجماليات والعجلة العامة سليمة يقلل مخاطر كسر المعادلات القائمة، مع ملاحظة بصرية للتفصيل الثنائي.
- **تغطية الحي والتاريخي** بالتوازي مع اختبارات تكافؤ تمنع انحراف الوضعين.
- **مركزية الاستبعاد من القائمة**: تطبيق الفلتر في `ApplySearchFilters` يقلل فرص نسيان مسار `export`/`filter-options`/`count`.

### 12.2 مخاطر وثغرات محتملة (مع العلاج)
1. **تفسير حالة «منفذ» (حُسم بقرار المالك الأخير):** لا تسوية ولا تنفيذ جبري في الاحتياطي؛ تُضاف حالة مخزَّنة عامة بقيمة `منفذ` يختارها المستخدم ومعها حقل تاريخ واحد فقط، ويُعتبر الملف منفذًا بها. المخاطر المتبقية هنا تقنية: (أ) توسيع `CK_Documents_ExecStatus` يتطلب إعادة بناء القيد (قفل لحظي `ACCESS EXCLUSIVE` — موثّق في الهجرة)، (ب) التمييز بين قيمة الفلتر `ExecutedFilter = "منفذ"` والحالة المخزَّنة `PrecautionaryExecuted = "منفذ"` في كل الشروط (كود واضح + اختبارات لمنع الخلط)، (ج) منع دخول الحالة الجديدة إلى آلة انتقالات غير الاحتياطي. **العلاج:** ثابت واحد/مصدر واحد في الكتالوج + اختبارات لكل مسار + مراجعة استعلامات SQL. لم يبقَ غموض وظيفي في هذا البند.
2. **كسر معادلة `bankingCount + ordinaryCount = circulating`:** مقصود بقرار المالك؛ الاختبارات الذهبية القديمة التي تفترض المجموع ستسقط ويجب تحديثها بوعي (لا إسكات). تُضاف ملاحظة واجهة تمنع قراءة الرقم كخطأ عرض.
3. **تسرب الاحتياطي من مسارات لم تُذكر:** `SearchDocumentsQuery` القديم، `CountExportAsync`، `GetFilterOptionsAsync`، `GetDocumentQuery` (مفرد يُفتح بالرابط — مسموح لأنه صفحة الملف)، `PortalRepository` (يجب أن يبقى شاملاً)، `SearchExecuted*`، `PortalService.Export`، `Word` context، `Excel` — تُراجع كلها في §13 وتُختبر. كما يجب أن يبقى «ظهور الاحتياطي عند البحث النصي `q`» **مقصودًا فقط عند وجود نص بحث** مع الاستبعاد الافتراضي عند الفراغ (اختبارات للحالتين: `q=""` مستبعد، `q="اسم"` مطابق ظاهر). **العلاج:** دالة استبعاد مركزية + قائمة تحقق في المراجعة المستقلة + اختبار «لا يتسرب/يظهر» لكل نقطة.
4. **الوضع الحي للإحصاءات التاريخية:** عند `HistoricalMode=false`، «الحالة عند نهاية الفترة» في بطاقة الاحتياطي للفترات الماضية ستكون الحالة الحالية (نفس قيد المحرك الحي القائم). موثّق؛ والوضع التاريخي (`HistoricalMode=true`) هو المسار الدقيق. **العلاج:** توثيق + اختبار يثبت أن HistoricalMode=true يطابق الصحيح، وعدم الادعاء بدقة الحي للفترات القديمة.
5. **اللقطات القديمة بلا نوع سند:** الرجوع للمستند الحالي قد يعطي تصنيفًا مختلفًا إن عُدّل لاحقًا؛ مقبول لأن البيانات القديمة تجريبية. **العلاج:** توثيق + اختبار fallback، ولا نضيف ترحيل بيانات.
6. **تعديل نوع الحجز لاحقًا يؤثر على الإحصاء التاريخي:** اللقطة تُخزَّن عند الانتقالات فقط، وتعديل `PrecautionaryType` من نموذج التعديل لا يُسجَّل في `DocumentStatusHistory` (لا انتقال حالة). **العلاج:** إما اعتماد آخر قيمة عند الحدث (مقبول)، أو تسجيل صف لقطة عند تغيير الحقل (مكلف وغير مطلوب) — نذكر القيد في التوثيق ونختبر السلوك المتوقع.
7. **إشكال `ContractTypeSelector` المنمّط في SQL:** الفحص في الاستعلامات يستخدم `Trim()` (يطابق مسافات ASCII/Unicode حسب المزوّد) بينما `ContractTypeCatalog` يشذّب Unicode كاملًا + `U+FEFF`؛ نفس فجوة `W8b-F3-B-R1` الموثقة في `REVIEW_DEBT`. **العلاج:** الكتابة تُطبّع دائمًا (`Normalize`)، والقيم الجديدة لا تحمل فراغات؛ نستخدم `btrim`/`Trim` بوعي ونضيف اختبار Postgres لقيمة قديمة بفراغ غير عادي، أو نستخدم مقارنة مطبَّعة `btrim` في SQL مع توثيق القيد القائم (دون توسيع نطاق الدين).
8. **تعدد مسارات كتابة الحالة/الإجراءات:** اعتماد الحالة يتم عبر `UpdateDocumentStatusCommand` والتراجع عبر `Revert...` والعودة من المحال عبر `Return...`، و`DocumentUpsertMapper` قد يشتق `IsDraft` من حذف رقم/سنة الملف. **العلاج:** حارس صريح على تفريغ رقم/سنة ملف احتياطي منفذ عبر التعديل + اختبارات لكل مسار (حتى غير القابل للوصول) تثبت الرفض.
9. **`isOrdinary` في `DocumentContextBuilder` وWord:** تغييره إلى `IsOrdinaryLike` قد يغيّر مخرجات Word لملفات احتياطية فقط (جديدة)، لا القديمة؛ وهذا هو المطلوب مؤقتًا. يجب اختبار عدم تغيّر مخرجات العادي/المصرفي القائمة (لقطات/اختبارات توليد).
10. **صفحة الأرشيف الجديدة:** إعادة استخدام `ArchivedDocumentsList` مع `extraQueryParams`/`rowMeta` يغيّر مكوّنًا مشتركًا في 5 صفحات؛ **العلاج:** خصائص اختيارية فقط + اختبارات الصفحات القائمة (struck/executed/referred/deleted) للتأكد من عدم الانحدار، وعدم إضافة `restorationFilter` للصفحة الجديدة.
11. **أثر النموذج والواجهة:** `DocumentForm` معقد ومقسّم على عدة مكونات؛ خطأ في `isBanking`/`isOrdinary` سيظهر كحقول خاطئة (ملاحق للاحتياطي أو مبالغ في `Amount*`). **العلاج:** مصفوفة اختبارات نموذج تصريحية لكل نوع/صفة + طفرة إجبارية، وتحديث كل المستهلكين المذكورين في §13.
12. **الوصولية والجوال:** الحقل الجديد والقائمة الجديدة وصفحة الأرشيف تحتاج تدقيق 375px و`aria` (نصوص الجداول الطويلة). **العلاج:** فحوص الواجهة القياسية + مراجعة بصرية + `a11y-guard`؛ لا نضيف أعمدة جديدة في جدول الأرشيف إلا ضروريًا (نعرض الحالة/النوع بشارة/سطر تحت الاسم).
13. **Excel:** إدراج عمود وسط الأعمدة قد يكسر اختبارات/توثيقات تعتمد الترتيب؛ **العلاج:** إضافة اختبارين يثبتان العنوان والترتيب والقيم، وتحديث اختبار `Export_PortalHeadersMatchDeclaredAllowlist` وإخطار المستخدم بتغيّر بنية ورقة التصدير.
14. **«لا تظهر إلا عند اختيار حجوز احتياطية أو البحث النصي» vs البوابة:** الاستثناءات مقصودة بقرار المالك (البوابة تعرضها، والبحث النصي يكشفها، وفلترها/صفحتها تعرضها كلها)؛ يجب توثيق هذه الاستثناءات في تعليقات الاستعلامات وفي اختبارات التسرّب/الظهور.

### 12.3 تعارضات/نقاط تحتاج تأكيدًا قبل الكود
- **حُسمت وظيفيًا بقرار المالك الأخير:** لا تسوية ولا تنفيذ جبري في الاحتياطي؛ حالة مخزَّنة جديدة **«منفذ»** تُختار بآلة حالات خاصة، ومعها **حقل تاريخ واحد فقط** (إلزامي)، والبحث النصي في حقل البحث يُظهر ملفات الاحتياطي.
- **نقطة منخفضة الأثر (نصية):** تسمية حقل التاريخ في نافذة الحالة والعرض — الخطة تستخدم **«تاريخ التنفيذ»**؛ إن فضّل المالك «تاريخ التسجيل» فهو تغيير نصّي في ثابت واحد + اختبارات، بلا أثر على التخزين.
- **نقطة منخفضة الأثر:** هل يعرض جدول القائمة العادية (عند فلتر «حجوز احتياطية») عمودًا/وسمًا لنوع الحجز؟ الخطة تقترح وسمًا صغيرًا ولا تغيّر الأعمدة.
- **نقطة منخفضة الأثر:** هل يعرض سطر «منها حجوز احتياطية» في بطاقة «المسجلة» دائمًا أم عند وجود عدد > 0؟ الخطة تعرضه عند وجود احتياطي مسجل > 0.
- **نقطة منخفضة الأثر:** قيمة افتراضية عند العودة من «احتياطي» إلى نوع آخر في وضع الإنشاء: الخطة تمسح `precautionaryType` (والحقل يختفي)، وتعيد الخلفية الرفض عند الإرسال المتضارب.

### 12.4 مراجعة مواضع الكود التي ستنقلب دلالتها (قائمة إلزامية قبل التنفيذ)
- الخلفية: `DocumentValidator.ValidateExecutedRequest`/`ValidateContractType`، `StatisticsRepository.Dashboard.cs` (`.Trim() == Ordinary`)، `Aggregate.cs` (`IsBanking` في 3 مواضع/`AccumulateApplicantLikeCirculatingSide`/`registered`/فرع الحالة «منفذ»)، `EndOfPeriodStatsEngine.cs` (4 مواضع `IsBanking` + `ResolveAmountTriple`/`SnapshotDebt`/`AccumulateContract`/`referred` + `ResolveEndBucket` للحالة «منفذ»)، `DocumentStatsBucketClassifier.cs`، `DocumentStatusResolver.cs`، `ExecutionStatusCatalog.cs`، `GetPortalStatsQuery.cs`، `DocumentContextBuilder.Context.cs` (`IsOrdinary`)، `DocumentDelegationService.Mirror*`/`Helpers`، `DocumentInterventionRules.cs`، `DocumentStatusCommands.cs`، `ExcelExportService.cs`، `DocumentListRowProjection.cs`، `DocumentRepository.Search.cs`/`Archive.cs`/`Owner.cs`، `PortalRepository.cs`، `DocumentStatusHistoryWriter.cs`، `DocumentUpsertMapper.cs`، `DocumentUpsertRequest`/`DocumentResponse`/`DocumentListItemDto`، `OpenAPI`.
- الواجهة: `contractType.ts`، `DocumentForm.tsx`، `ApplicantContractSection.tsx`، `ApplicantSideSections.tsx`، `IntervenerSideSections.tsx`، `documentFormConstants.ts` (`toUpsert`)، `documentFormPayload.ts`، `useDocumentFormState.ts`، `useDocumentSubmit.ts`، `ExecutoryDocumentCard.tsx`، `viewFormat.ts`، `PartiesCard.tsx`، `DocumentGenerationSection.tsx`، `DocumentView.tsx`، `documentStatus.ts` (الحالة «منفذ» + `targets` + `canDelegate`)، `StatusChangeModal.tsx`، `StatusChangeTargetFields.tsx`، `statusChangeModel.ts`، `useDocumentsList.ts`، `DocumentsList.tsx`، `DocumentsListDisplay.tsx` (MoreMenu)، `RestorationFilter.tsx`، `ArchivedDocumentsList.tsx`، `StatsCards.tsx`، `StatsFlowCards.tsx`، `CurrencyAmountList.tsx` (إن أضفنا ملاحظة/نوعًا)، `App.tsx`، `types/document.ts`، `api/generated.ts`، `listSession.ts`، واختباراتها.

### 12.5 حكم المراجعة
- **المخاطر الحرجة** (تسرب القوائم، كسر الإحصاءات، سماح بتحويل/تدخل/إنابة، خطأ الحالة «منفذ» الجديدة) مغطاة بحُرّاس مركزية واختبارات/طفرات؛ ونقطة «منفذ» حُسمت بقرار المالك الأخير (بلا تسوية/جبري، بحقل تاريخ واحد). **لا تبقى نقطة عالية الأثر قبل التنفيذ**؛ يكفي اعتماد الخطة والبدء.
- لا توجد تعارضات هيكلية مع الكود الحالي متجاوزةَ ما وُصف؛ التغيير الأوسع أثرًا هو تغيير دلالة `IsBanking` في `ContractTypeCatalog` **بالإضافة إلى** إضافة حالة `ExecStatus = "منفذ"` وتوسيع `CK_Documents_ExecStatus`؛ يُنفَّذان أولًا ويُختبران (مع طفرات إجبارية)، ثم تُبنى عليهما بقية الطبقات.
- **الخطة صالحة للتنفيذ على مراحل** مع مراجعة مستقلة بعد التنفيذ وعدم الدمج قبل مرور بوابات CI الست.

### 12.6 مراجعة نقدية ثانية (2026-12-23) — تدقيق على الكود الفعلي بعد قرار «منفذ بحقل تاريخ فقط» والبحث النصي

تم فحص المسارات المستهلكة للحالات والأفعال والاستعلامات في المستودع الفعلي. النتيجة: **الخطة سليمة هيكليًا لكن كانت ناقصة في سبع نقاط تنفيذية**، ثُبّتت أعلاه؛ ملخصها:

| # | الثغرة المكتشفة | الدليل من الكود | العلاج المثبَّت في الخطة |
|---|---|---|---|
| 1 | إضافة `ExecStatus = "منفذ"` بلا نوع وقعة جديد تُسقط `UpdateDocumentStatusCommand` في `switch` («حالة غير صالحة») | `DocumentStatusCommands.cs:245-254` يرمي على أي حالة خارج التسوية/الجبري/التريث/الإحالة | ثابت في `OccurrenceTypeCatalog` + `ValidTypes`/`ToLabel`/`IsStatusChange` + اتحاد TS `OccurrenceType` + واجهة الوقوعات + `ExecutionStatus.Classify` |
| 2 | `DocumentStatusEffectiveDates.ForApplicantStatus` و`ResolveInitialStatusDate` لا يعرفان الحالة الجديدة → لقطة تاريخية بتاريخ `null` تقديري | `DocumentStatusEffectiveDates.cs:14-29`، `DocumentStatusHistoryWriter.cs:134-168` | إضافة فرعين يعيدان `PrecautionaryExecutionDate` |
| 3 | `DocumentStatusResolver` يسقط الحالة الجديدة إلى «تحت رفع/متداول» في العرض الموحد | `DocumentStatusResolver.cs:23-37` | إضافة `PrecautionaryExecuted => "منفذ"` + اختبارات |
| 4 | إضافة مفاتيح التصنيف إلى `DocumentStatusHistoryDetails.Build` لكل الملفات تلوّث اللقطات القائمة (تُحوّل `null` إلى JSON) وتكسر اختبارات `Details` | `DocumentStatusHistoryWriter.cs:235-267` (يرجع `null` عند غياب القيم) | تُضاف المفاتيح **للاحتياطي فقط** |
| 5 | استعلامات الحالة/الفلاتر لا تعرف «منفذ»: فلترة «متداول» في البوابة ستُدخل المنفذ الاحتياطي، وقائمة التدوير ستعرضه، وتذكيرات الشطب ستؤذيه | `PortalRepository.cs:315-355` (فرع circulating يقبل أي حالة غير محظورة)، `DocumentRepository.Circuits.cs:287-294`، `DocumentRepository.Archive.cs:158-182` | تحديث الفروع الثلاثة + `ManagerLawyerMetric.Executed` + `ResolveLegacyExecutionDate` (`StatisticsRepository.Historical.cs:319-353`) + اختبارات تسرّب/ظهور |
| 6 | `GetFilterOptionsAsync` يُستدعى بـ`query=null`؛ إضافة الاستبعاد الافتراضي للاحتياطي دون تمرير `contractTypeSelector` تُفرغ/تشوّه خيارات الفلاتر عند اختيار «حجوز احتياطية»، و`filterParams` في الواجهة لا تمرر `side` أصلًا | `DocumentRepository.Search.cs:473-543`، `useDocumentsList.ts:374-382` | تمرير المعامل في `GetDocumentFilterOptionsQuery`/الواجهة/المستودع + `filterParams` |
| 7 | عقد `IDocumentRepository`/`ExportDocumentsQuery`/`IDocumentSheetFields` يحتاج حقولًا جديدة (نوع السند للتصدير/`PrecautionaryExecutionDate`/`PrecautionaryType`) لولاها لا يصل الحقل للتصدير/القائمة | `DocumentExportRow.cs:39-63`، `DocumentRepository.Search.cs:150-213`، `IDocumentRepository` | تحديث التوقيعات والإسقاطات واختبارات العقد |

**ملاحظات تحقق إيجابية:**
- `DocumentStatsBucketClassifier` هو مصدر التصنيف الموحد (تستخدمه البوابة والمدير والمحامي)، وإضافة فرع «منفذ» في `ClassifyApplicantFamily` كافية لانتشار التصنيف، مع الانتباه إلى `ManagerLawyerMetric.Executed` أعلاه.
- `DocumentDelegationService.ValidateSourceForDelegation` يمر عبره كل بدء إنابة (Create/Assign) — الحارس في أوله يمنع الاحتياطي قبل فحص `IsExecuted`.
- `DocumentStatusCommand` يستخدم `DocumentStatusRules.ApplyDelegationInheritanceOrRecoveryAsync` التي تتجاهل الحالة الجديدة تلقائيًا (لا `actionable`)؛ لا أثر جانبي على إنابات المنيب.
- `DocumentStatusRules.Clear*Fields` متاحة لإعادة الاستخدام في تصفير حقول العائلات عند حالة «منفذ» الاحتياطية.
- `DocumentRepository.Search.ApplySearchFilters` يطبّق استبعاد الحالات على المدخلات الأربعة (بحث/تصدير/عدّ/خيارات) — إضافة شرط الاحتياطي هناك تغطي المسارات الأربعة.

**بقايا للمراجعة المستقلة عند التنفيذ (ليست حاجزة للخطة):**
- التحقق العملي من استعلامات EF مع `Trim()` على PostgreSQL لكل من `ContractTypeSelector` و`PortalRepository` (قيمة `"منفذ"` الجديدة لا فراغات فيها).
- تحديث `DocumentStatusHistoryBackfillPlanner` غير مطلوب للبيانات الجديدة؛ تُترك بياناته القديمة كما هي (القرار: بيانات قديمة تجريبية)، ويُختبر عدم انكساره.
- `StatisticsRepository.Dashboard.cs` (اللوحة القديمة) تُترك معروفة السلوك أو تُحدَّث بوعي حسب نتيجة اختبارها الذهبي (لا تُكسر بلا قرار).

**الحكم:** بعد هذه التدقيقات، الخطة **سليمة برمجيًا وقابلة للتنفيذ**؛ لا نقاط عالية الخطورة غير محلولة، والخطوات الأولى الإلزامية هي: توسيع `ContractTypeCatalog`/الحالات + الهجرة (`PrecautionaryType`/`PrecautionaryExecutionDate`/توسيع `CK_Documents_ExecStatus`) + اختبارات المجال، ثم بقية الطبقات حسب المراحل.

---

## 13. خريطة الملفات المتأثرة (مبدئية)

**الهجرة/المجال:**
- `backend/src/DocGenerator.Domain/Entities/Document.cs`
- `backend/src/DocGenerator.Domain/Enums/ContractTypeCatalog.cs`
- `backend/src/DocGenerator.Domain/Enums/PrecautionaryTypeCatalog.cs` (جديد)
- `backend/src/DocGenerator.Domain/Enums/PrecautionarySeizurePolicy.cs` (جديد) و`ExecutionStatusCatalog.cs` و`OccurrenceTypeCatalog.cs` و`DocumentStatusHistoryCatalogs.cs` (إن لزم)
- `backend/src/DocGenerator.Infrastructure/Persistence/Configurations/DocumentConfiguration.cs`
- `backend/src/DocGenerator.Infrastructure/Persistence/MigrationsPostgres/<timestamp>_AddPrecautionarySeizureFields.cs` (+ Designer) و`DocGeneratorPostgresDbContextModelSnapshot.cs`

**الخلفية/التطبيق:**
- `backend/src/DocGenerator.Application/DTOs/DocumentRequests.cs`، `DocumentDtos.cs`، `DocumentListDtos.cs`، `DocumentExportRow.cs`، `StatsDtos.cs`
- `backend/src/DocGenerator.Application/Common/DocumentValidator.cs`، `DocumentText.cs`، `EndOfPeriodStatsEngine.cs`، `DocumentStatsBucketClassifier.cs`، `Common/Interfaces/IPortalRepository.cs`، `IDocumentRepository.cs`/`IStatisticsRepository.cs` (إن لزم توقيع)
- `backend/src/DocGenerator.Application/Services/DocumentUpsertMapper.cs`، `DocumentDelegationService.Helpers.cs`، `DocumentDelegationService.Mirror*.cs`، `DocumentInterventionRules.cs`، `DocumentContextBuilder.Context.cs`، `ExcelExportService.cs`، `DocumentStatusRules.cs` (إن لزم)
- `backend/src/DocGenerator.Application/Common/DocumentStatusResolver.cs`، `DocumentStatusEffectiveDates.cs` (إن لزم لمسارات حالة «منفذ»)، `DocumentStatsBucketClassifier.cs`
- `backend/src/DocGenerator.Application/UseCases/Documents/CreateDocumentCommand.cs`، `UpdateDocumentCommand.cs`، `DocumentStatusCommands.cs`، `SearchDocumentsQuery.cs`، `SearchDocumentListQuery.cs`، `SearchExecutedDocumentsQuery.cs`، `SearchExecutedDocumentListQuery.cs`، `ExportDocumentsQuery.cs`، `GetDocumentFilterOptionsQuery.cs`
- `backend/src/DocGenerator.Application/UseCases/Portal/GetPortalStatsQuery.cs` (مراجعة `IsBanking` فقط + `PortalBucketClassifier.cs` لتصنيف حالة «منفذ»)
- `backend/src/DocGenerator.Application/Common/DocumentStatusResolver.cs`، `DocumentStatusEffectiveDates.cs`، `DocumentStatsBucketClassifier.cs`، `PortalBucketClassifier.cs`، `DocumentStatusHistoryModels.cs` (إن لزم)
- `backend/src/DocGenerator.Infrastructure/Persistence/DocumentRepository.Search.cs`، `DocumentRepository.Archive.cs`، `DocumentRepository.Circuits.cs`، `DocumentRepository.Owner.cs`، `DocumentListRowProjection.cs`، `DocumentStatusHistoryWriter.cs`، `StatisticsRepository.Manager.cs`، `StatisticsRepository.Aggregate.cs`، `StatisticsRepository.Dashboard.cs`، `StatisticsRepository.Historical.cs`، `PortalRepository.cs`
- `backend/src/DocGenerator.Api/Controllers/DocumentsController.cs` (+ أي DTO Swagger تلقائي)

**الواجهة:**
- `frontend/src/utils/contractType.ts`، `documentStatus.ts`، `listSession.ts`، `types/document.ts`، `api/generated.ts`
- `frontend/src/components/form/ApplicantSideSections.tsx`، `applicantSide/ApplicantContractSection.tsx`، `IntervenerSideSections.tsx`، `documentFormConstants.ts`
- `frontend/src/pages/DocumentForm.tsx`، `pages/documentForm/useDocumentFormState.ts`، `useDocumentSubmit.ts`، `documentFormPayload.ts`
- `frontend/src/pages/DocumentView.tsx`، `components/view/ExecutoryDocumentCard.tsx`، `viewFormat.ts`، `PartiesCard.tsx`، `DocumentGenerationSection.tsx`
- `frontend/src/components/StatusChangeModal.tsx`، `StatusChangeTargetFields.tsx`، `statusChangeModel.ts`، `components/view/OccurrencesModal.tsx`، `OccurrencesCard.tsx`، `types/document.ts` (اتحاد `OccurrenceType`)
- `frontend/src/pages/DocumentsList.tsx`، `pages/documentsList/useDocumentsList.ts`، `DocumentsListDisplay.tsx`، `components/RestorationFilter.tsx`، `components/ArchivedDocumentsList.tsx`، `pages/PrecautionaryDocuments.tsx` (جديد)، `App.tsx`
- `frontend/src/components/dashboard/StatsCards.tsx`، `StatsFlowCards.tsx`، `CurrencyAmountList.tsx` (إن لزم)، وأي اختبارات/مكونات مرتبطة

**الوثائق واللقطات:**
- `docs/openapi/docgen-v1.json` (مولَّد)
- `RUN_GUIDE.md` §9، `AGENTS.md` (تذكير الهجرات)، `docs/DEPLOYMENT_HANDOFF.md`
- `CHANGELOG.md` إن اعتُمد ضمن الإغلاق
- اختبارات الخلفية/الواجهة المذكورة في §9
