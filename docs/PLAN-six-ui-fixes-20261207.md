# خطة تنفيذ الإصلاحات الست (واجهة + خلفية) — 2026-12-07 (نسخة محكّمة)

> الحالة: **مسودة للمراجعة** — لا يُنفَّذ أي تعديل قبل إقرار المالك.
> الفرع: `fix/six-issues-20261207` (لا دفع مباشر إلى `master`).
> **لا توجد أي هجرة قاعدة بيانات** في هذه الخطة (كلها كود/تحقق/حجب/عرض) — فلا تنطبق قاعدة `Deploy Reminder` ولا تُضاف سطور لـ `RUN_GUIDE.md` §9.

---

## 0) القرارات المثبتة من النقاش

| # | القرار |
|---|---|
| 1 | تسجيل `DocumentFieldChange` صريح «رقم الأساس» (قبل/بعد) داخل `CorrectAsync` |
| 2 | استبعاد **الفرع المنيب فقط** من قائمة الفروع في الإنابة الخارجية |
| 3 | **حذف شامل** لحقل «منشئ المستند» (واجهة + عقد/DTO + أنواع + اختبارات) |
| 4 | مندوب الجهة يستطيع مراسلة أي شخص بما فيه رئيس القسم |
| 5 | إظهار اسم المحامي المختص لمندوب الجهة (إيقاف تصفير `Lawyer`) |
| 6 | منع الإنابة إلى نفس دائرة التنفيذ (خلفيًا + واجهةً) |
| 2+6 | الفحص الخلفي الحاسم + الحجب في الواجهة (بلا فلترة نقاط نهاية القوائم) |

---

## 1) تصحيح «رقم أساس الملف» لا يظهر في «سجل التعديلات»

### السبب الجذري
`CorrectAsync` يكتب تدقيقًا نصيًا فقط عبر `_audit.LogAsync` ولا يمر عبر محرّك تتبع الحقول، كما أن فلتر العرض `AuditLogRepository.cs:82` يشترط `FieldChanges.Any()`.

### 1.1 خلفيًا — `backend/src/DocGenerator.Application/Services/DocumentNumberRegistry.Writes.cs` (دالة `CorrectAsync`، الأسطر 165–186)

استبدال الاستدعاء النصي باستدعاء يحمل صفّ حقل واحد (قبل/بعد):

```csharp
var before = row.BaseNumber;
row.BaseNumber = normalized;
// ... (باقي التعديل كما هو: NumberKey/UpdatedAt/UpdatedById، وتحديث FileNumber عند Source==Registration) ...

await _uow.SaveChangesAsync(ct);

var changes = string.Equals(before, normalized, StringComparison.Ordinal)
    ? Array.Empty<DocumentFieldChange>()
    : new List<DocumentFieldChange>
    {
        new()
        {
            FieldKey = "BaseNumber",
            FieldLabel = $"رقم الأساس {year}",
            OldValue = before,
            NewValue = normalized,
        },
    };

await _audit.LogDocumentChangeAsync(
    actorName, "correct_number", documentId, doc.DocumentType,
    DocumentText.AuditWithActor(
        $"صحّح رقم أساس {year}: قبل «{before}» بعد «{normalized}» (صف {row.Id})", doc),
    changes, ct);
```

- `DocumentFieldChange` موجود في `DocGenerator.Domain.Entities` (مستورد أصلًا في الملف). لا كيان/جدول جديد.
- **حالة حدّية:** `before == normalized` ⇒ قائمة فارغة ⇒ `LogDocumentChangeAsync` يتحول تلقائيًا لتدقيق نصي فقط — لا يظهر «تغيير» زائف.
- **قرار مقصود:** عند `Source == Registration` يتحدّث `doc.FileNumber` تلقائيًا (مرآة لرقم الأساس). لا نسجّل صفّ «رقم الملف» منفصلًا تفاديًا لتكرار زائف (القيمتان متطابقتان)، فالصفّ الواحد «رقم الأساس {year}» هو التغيير المعنوي.
- **تحقق تنفيذي:** تأكيد أن `_audit` (AuditLogger) و`_uow` يشتركان في نفس `DbContext` المقيّد بالطلب (نمط DI الحالي) — نفس السلوك القائم في `LogAsync` فلا خطر جديد.

### 1.2 واجهةً — `frontend/src/components/view/DocumentChangesModal.tsx` (الأسطر 10–16)

إضافة تسمية نوع الإجراء (وإلا يظهر النص الخام `correct_number`):

```ts
const ACTION_LABELS: Record<string, string> = {
  create: 'إنشاء الملف',
  update: 'تعديل بيانات الملف',
  status: 'تغيير الحالة التنفيذية',
  'executed-status': 'تغيير حالة الوضع',
  'restore-struck-off': 'فك الشطب وتجديد الملف',
  correct_number: 'تصحيح رقم الأساس',
};
```

### 1.3 الاختبارات
- `backend/tests/DocGenerator.Application.Tests/DocumentNumberRegistryTests.cs:214-231` — تعديل `Correct_UpdatesRowInPlace_AndAuditsBeforeAndAfter` ليفحص `_audit.ChangeLogs` بدل `_audit.Details` (لأن `FakeAuditLogger.LogDocumentChangeAsync` لا يملأ `Details`):
  ```csharp
  var log = Assert.Single(_audit.ChangeLogs.Where(c => c.ActionType == "correct_number"));
  var change = Assert.Single(log.Changes);
  Assert.Equal($"رقم الأساس {_currentYear}", change.FieldLabel);
  Assert.Equal("800", change.OldValue);
  Assert.Equal("801", change.NewValue);
  ```
- إضافة اختبار حدّي: تصحيح بنفس القيمة (`"800"` → `"800"`) ⇒ `ChangeLogs` فارغة (لا صفّ زائف).
- **طفرة:** جعل `changes` فارغة دائمًا ⇒ يفشل الاختبار الأول.

---

## 2) استبعاد الفرع المنيب من قائمة الفروع (إنابة خارجية)

### 2.1 خلفيًا — `backend/src/DocGenerator.Application/Services/DocumentDelegationRules.cs` (فرع `isExternal`، بعد السطر 54)

```csharp
var branch = await branches.GetByIdAsync(externalBranchId.Value, ct);
if (branch is null)
    throw new ArgumentException("الفرع المناب غير موجود");
if (sourceBranchId is not null && externalBranchId == sourceBranchId)
    throw new ArgumentException("الفرع المناب هو فرع الملف المنيب نفسه — الإنابة الخارجية تكون لفرع آخر");
```

### 2.2 واجهةً
- `frontend/src/components/delegation/DelegationFormModal.tsx`:
  - إضافة خاصية `sourceBranchId?: number | null` إلى Props.
  - تصفية المنسدل (السطر 78):
    ```ts
    const branches = (branchesQuery.data ?? []).filter((b) => b.id !== sourceBranchId);
    ```
  - دفاعي في `validate()` (يغطي تعديل إنابة قديمة مرتبطة بالفرع نفسه):
    ```ts
    if (isExternal && sourceBranchId != null && externalBranchId === sourceBranchId)
      return 'الفرع المناب هو فرع الملف المنيب نفسه — اختر فرعًا آخر';
    ```
- `frontend/src/pages/documentView/DocumentViewModals.tsx` (الأسطر 153–170): تمرير `sourceBranchId={doc.branchId}`.

### 2.3 الاختبارات
- `backend/tests/DocGenerator.Application.Tests/DocumentDelegationServiceTests.cs`: حالة «خارجية بفرع المنيب نفسه ⇒ `ArgumentException`».
- `frontend/src/components/delegation/DelegationFormModal.test.tsx`: تأكيد أن الفرع المنيب لا يظهر في المنسدل.
- **طفرة:** حذف الفحص الخلفي ⇒ يفشل الاختبار الخلفي الجديد.

---

## 3) حذف حقل «منشئ المستند» (شامل — آمن بلا أثر جانبي)

> **تأكيد الأمان (فحص استخدام كامل مع تصحيح التقدير السابق):**
> المستهلك الوحيد لـ `DocumentResponse.CreatedByName` هو `FileDataCard.tsx:305`. كل `createdByName` الأخرى في
> `frontend` و`backend` تنتمي إلى DTOs مختلفة (`AppealDto`/`DelegationDto`/`HeadAlert*`/`EntityRegistry*`/
> `PortalExecutionAction`/`Occurrences`…) و**تبقى كما هي**. `CreatedById` **لا يُمس** (مفتاح الملكية).
> تكلفة تنظيف الاختبارات **3 أسطر واجهة** + **5 أسطر خلفية** فقط (مبيّنة أدناه بدقة).

### 3.1 واجهةً
- `frontend/src/components/view/FileDataCard.tsx`: حذف الكتلة (الأسطر 303–307):
  ```tsx
  {!isLawyer && (
    <div className="mt-2.5">
      <FieldCell label="منشئ المستند" value={doc.createdByName} />
    </div>
  )}
  ```
  > **اتساق:** هذه الكتلة كانت تظهر أيضًا في البوابة (بـ «—» لأن `CreatedByName` مُصفَّر سلكيًا) — الحذف يصحّح العرضين معًا.
- `frontend/src/types/document.ts`: حذف `createdByName?: string;` (السطر 262).

### 3.2 خلفيًا (العقد)
- `backend/src/DocGenerator.Application/DTOs/DocumentDtos.cs`:
  - حذف الخاصية `public string? CreatedByName { get; set; }` (السطر 205).
  - حذف التعيين `CreatedByName = d.CreatedBy?.FullName,` (السطر 446).
- `backend/src/DocGenerator.Application/Services/PortalService.Reads.cs`:
  - حذف `response.CreatedByName = null;` (السطر 66) وتحديث التعليق (السطر 28).

### 3.3 مزامنة العقد المولَّد (إلزامية — حارس CI يفشل عند الانحراف)
1. تحديث لقطة OpenAPI من الخلفية الحية (يحدّث `docs/openapi/docgen-v1.json`):
   - Windows PowerShell: `$env:UPDATE_OPENAPI_SNAPSHOT=1; dotnet test --filter OpenApiContractTests`
   - (أو `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests` على bash)
2. إعادة توليد العميل في `frontend/` (يحدّث `generated.ts` — حذف `createdByName` من `components["schemas"]["DocumentResponse"]`، السطر 3873 حاليًا):
   - `npm run generate:api`

### 3.4 الاختبارات المتأثرة (الدقيقة — بعد التصحيح)
- **خلفيًا:**
  - `ServiceTests.cs:888` — حذف `Assert.Equal("محامي ثانٍ", transferred.CreatedByName);`.
  - `TransferIntegrationTests.cs:63,200` — حذف تأكيدات `CreatedByName`.
  - `PortalRestructureTests.cs:524` — حذف `Assert.Null(response.CreatedByName)`.
  - `PortalRestructureTests.cs:751` — إزالة `"CreatedByName"` من مجموعة `scrubbed` (حارس `PortalDetailResponse_EveryPropertyHasExplicitDisposition`).
  - **لا تُمس:** `SubHeadContractTests.cs:38,49` (عقدا `AppealDto`/`DelegationDto`).
- **أماميًا (3 أسطر فقط):**
  - `DocumentView.test.tsx:92` — حذف `createdByName: 'الرئيس',` من `mockDoc`.
  - `DocumentView.test.tsx:526,535` — حذف تأكيد `getByText('منشئ المستند')` وتعديل اسم الاختبار إلى «يعرض المحامي المختص لرئيس القسم…».
  - `PortalFileDetail.test.tsx:36` — حذف `createdByName: 'المحامي سامر',` من مصنع `portalDoc`.
  - **لا تُمس:** `PortalFileDetail.test.tsx:71,83,103` (استئناف/إجراء/إنابة) و`DocumentView.test.tsx:595,2012,…` (مكائن `DelegationDto`) و`factories.ts:25,120` (مصانع تنبيهات/مراسلات).
  - `npx tsc -b` هو المرجع النهائي لأي موضع فات.

---

## 4) مراسلة رئيس القسم من مندوب جهة عامة

### 4.1 السبب والنطاق
المندوب بلا `BranchId` (`ActorBranchId = null`)، وشرط «الرئيس الافتراضي» يشترط `target.BranchId == actorBranchId` فيفشل دائمًا.

**النطاق الحصري:** المراسلة **العامة** (بلا ملف). المراسلة **المربوطة بملف** إلى رئيس قسم تبقى مرفوضة عمدًا (تصميم قائم: الرئيس يستلم عبر نطاق دائرته لا بالتسمية — `IsEligibleTargetAsync`)، ولم تُغيّر في هذه النقطة.

### 4.2 خلفيًا — `backend/src/DocGenerator.Application/Services/CorrespondenceService.Targets.cs` (دالة `ResolveHeadRecipientSectionAsync`)

```csharp
if (recipientSectionId is null)
{
    // الافتراضي رئيس القسم: رئيس قسم فرع المنشئ المفعّل حصرًا؛ والمندوب (بلا فرع)
    // يقبل أي رئيس قسم نشط حدّده صراحةً في البحث.
    if (target.Role == UserRole.Head && target.IsActive
        && (actorBranchId is null || target.BranchId == actorBranchId))
    {
        return null;
    }
    // مستلم الشعبة المسمّى بالاسم (قرار 24) — كما هو الآن دون تغيير.
    if (target.Role != UserRole.SubHead || !target.IsActive || target.SectionId is null)
        throw new ArgumentException("يجب اختيار المستلم — حدّد رئيس القسم أو شعبة نشطة برئيس مفعّل");
    var ownSection = await _sections.GetByIdAsync(target.SectionId.Value, ct);
    var ownHead = ownSection is not null
        ? await _users.FindActiveHeadAsync(UserRole.SubHead, ownSection.BranchId, ownSection.Id, ct)
        : null;
    if (ownSection is null || !ownSection.IsActive || ownHead?.Id != target.Id)
        throw new ArgumentException("يجب اختيار المستلم — حدّد رئيس القسم أو شعبة نشطة برئيس مفعّل");
    return ownSection.Id;
}
```

- **تكافؤ سلوكي كامل** مع القديم في كل الحالات عدا الحالة الجديدة (رئيس نشط + منشئ بلا فرع). رئيس معطّل/رئيس فرع آخر/رئيس شعبة: كما هي.
- **لا تغيير واجهة** لهذه النقطة: القائمة تعرض رئيس القسم فعلًا، والخطأ كان خلفيًا فقط.

### 4.3 الاختبارات
- إضافة اختبار «مندوب ⇒ رئيس قسم (مراسلة عامة) ينجح» في `backend/tests/DocGenerator.Application.Tests/CorrespondenceServiceTests.cs` (محاكاة `actorBranchId = null`, `role = EntityManager`).
- إبقاء اختبارات الرفض (رئيس معطّل/رئيس فرع آخر للمحامي).
- **طفرة:** إزالة `actorBranchId is null ||` من الشرط ⇒ يفشل الاختبار الجديد.

---

## 5) إظهار اسم المحامي المختص لمندوب الجهة

### 5.1 خلفيًا — `backend/src/DocGenerator.Application/Services/PortalService.Reads.cs` (دالة `ScrubForPortal`)

- حذف السطر `response.Lawyer = null;` (67).
- تحديث التعليقات (الأسطر 28 و35–38) لتوثيق أن `Lawyer` صار **محفوظًا** للعرض في بلاطة «المحامي المختص» (`FileDataCard` يُستدعى بـ `showLawyer={true}` في البوابة).
- `CreatedByName` يبقى **محجوبًا** (وقد أُزيل من العقد أصلًا في النقطة 3).

> **ملاحظة مقصودة:** سياسة الحجب الواحدة يستهلكها مسار التفاصيل والتصدير معًا، فإيقاف تصفير `Lawyer` ينعكس على التصدير أيضًا — متسق (مرآة) ومطلوب.

### 5.2 الاختبارات
- `backend/tests/DocGenerator.Application.Tests/PortalRestructureTests.cs:525`: تغيير `Assert.Null(response.Lawyer)` إلى تأكيد حفظ القيمة.
- `PortalRestructureTests.cs:752`: نقل `"Lawyer"` من مجموعة `scrubbed` إلى مجموعة `consumed`.
- **أماميًا:** إضافة اختبار في `PortalFileDetail.test.tsx` يؤكد أن بلاطة «المحامي المختص» تعرض `doc.lawyer` مباشرة (بلا نقر) — بتغذية `portalDoc({ lawyer: 'المحامية لينا' })` وتأكيد ظهور الاسم في البلاطة.
- **طفرة:** إعادة تصفير `Lawyer` ⇒ يفشل الاختبار المحدّث.

---

## 6) منع الإنابة إلى نفس دائرة التنفيذ (خلفيًا + واجهةً)

### 6.1 خلفيًا
- `backend/src/DocGenerator.Application/Services/DocumentDelegationRules.cs`:
  - إضافة معامل `int? sourceExecutionCircuitId` إلى `ValidateAndBuildAsync`.
  - في فرع `!isExternal` (بعد فحص `circuit.IsActive`، السطر 68):
    ```csharp
    if (sourceExecutionCircuitId is not null && circuit.Id == sourceExecutionCircuitId)
        throw new ArgumentException("الدائرة المنابة هي دائرة التنفيذ المختصة بالملف نفسه — الإنابة تكون لدائرة أخرى");
    ```
- `backend/src/DocGenerator.Application/UseCases/Delegations/DocumentDelegationWriteCommands.cs`:
  - السطران 84–85 و257–258: تمرير `source.ExecutionCircuitId` إلى `ValidateAndBuildAsync`.

### 6.2 واجهةً
- `frontend/src/components/delegation/DelegationFormModal.tsx`:
  - إضافة خاصية `sourceCircuitId?: number | null`.
  - تمرير `excludeId={sourceCircuitId}` إلى `CircuitPickerModal` (السطر 424).
  - دفاعي في `validate()`:
    ```ts
    if (!isExternal && sourceCircuitId != null && delegatedCircuitId === sourceCircuitId)
      return 'الدائرة المنابة هي دائرة التنفيذ المختصة بالملف نفسه — اختر دائرة أخرى';
    ```
- `frontend/src/components/circuit/CircuitPickerModal.tsx`:
  - إضافة خاصية `excludeId?: number | null`.
  - تصفية القائمة (السطر 39):
    ```ts
    const circuits = (circuitsQuery.data ?? EMPTY_CIRCUITS).filter((c) => c.id !== excludeId);
    ```
- `frontend/src/pages/documentView/DocumentViewModals.tsx`: تمرير `sourceCircuitId={doc.executionCircuitId}`.

### 6.3 الاختبارات
- `backend/tests/DocGenerator.Application.Tests/DocumentDelegationServiceTests.cs`: حالة «داخلية بدائرة الملف نفسه ⇒ `ArgumentException`».
- `frontend/src/components/delegation/DelegationFormModal.test.tsx`: تأكيد أن دائرة الملف لا تظهر في المنتقي.
- **طفرة:** حذف الفحص الخلفي ⇒ يفشل الاختبار الجديد.

---

## 7) التحقق الإلزامي بعد التنفيذ

1. خلفي: `dotnet test` (SQLite + PostgreSQL).
2. واجهة: `npx oxlint src` + `npx tsc -b` + `npx vitest run` + `npm run build`.
3. عقد: `git diff --exit-code -- frontend/src/api/generated.ts` (بعد `npm run generate:api`) + `dotnet test --filter OpenApiContractTests`.
4. حارس الهجرات: لا تغيير (لا هجرات).
5. مراجعة المسار الكامل لكل نقطة (واجهة → DTO → خدمة → عرض) حقلًا بحقل.
6. فحص بقايا `createdByName`/`CreatedByName` في عقد `DocumentResponse` فقط (لا غيره).
7. مراجعة مستقلة (جلسة منفصلة) + طفرات + حكم `APPROVE/BLOCK` قبل الدمج.

---

## 8) ترتيب التنفيذ المقترح

> **ملاحظة تجميع:** النقطتان 2 و6 تتشاركان نفس الملفات (`DocumentDelegationRules.cs`, `DelegationFormModal.tsx`, `DocumentViewModals.tsx`) — يُفضَّل تنفيذهما معًا في تغيير واحد لتجنّب تعارض التعديل في نفس الأسطر.

1. النقطتان 2 + 6 معًا (إنابة: خلفية + واجهة).
2. النقطة 4 (خلفية فقط، لا واجهة).
3. النقطة 5 (خلفية + حارس البوابة + اختبار واجهة).
4. النقطة 3 (حذف شامل + مزامنة العقد الثلاثية بالترتيب).
5. النقطة 1 (أخيرًا لتداخل الاختبارات مع `FakeAuditLogger`).

كل نقطة تُختم باختباراتها وطفراتها قبل الانتقال للتالية.

---

## 9) المخاطر والتراجع

- **النقطة 3 (كسر عقد):** الخطر الوحيد هو نسيان مزامنة `docs/openapi/docgen-v1.json`/`generated.ts` — لكن حارس CI `git diff --exit-code -- src/api/generated.ts` واختبار `OpenApiContractTests` يمنعان الدمج. التراجع: `git revert` (حذف خاصية `CreatedByName` قابل للعكس بلا أثر بياناتي).
- **النقطة 1:** لا ترحيل بيانات مطلوب؛ إدخالات `correct_number` التاريخية بلا صفوف حقل لن تظهر بأثر رجعي (مقبول). التراجع بسيط.
- **النقطتان 2/6:** إضافة تحقق أشدّ قد يرفض بيانات قديمة (إنابة قديمة لنفس الفرع/الدائرة) عند تعديلها — يُعرض برسالة واضحة لا بخطأ صامت.
- **النقطتان 4/5:** توسيع وصول المندوب (رئيس القسم/اسم المحامي) بقرار مالك صريح — موثّق في القرارات.
- **حدّ نادر (النقطة 6):** إن كانت دائرة الملف هي الدائرة **الوحيدة** في المحافظة، تفرغ قائمة «الدائرة المنابة» بعد الاستبعاد (لا دائرة أخرى للإنابة الداخلية). السلوك آمن (الخلفية ترفض الإنابة للنفس)، ورسالة «لا توجد دوائر مسجلة» مقبولة توضيحًا لهذه الحالة النادرة — بلا بناء UX خاص لها.

---

## 10) المراجعة النقدية العدائية (مراجعة الخبير)

مراجعة ذاتية **عدائية** لكشف الضعف قبل التنفيذ — ولا تغني عن المراجعة المستقلة الإلزامية قبل الدمج.

### 10.1 النقطة 1 — هل المسار اليدوي لصف الحقل هو الأفضل؟
- **اعتراض:** تجاوزُ `DocumentChangeTracker` وبناءُ `DocumentFieldChange` يدويًا يكسر الاصطلاح.
- **ردّ:** البديل (إضافة `BaseNumbers` إلى `CollectionSignatures`) سيعرض فرق **المجموعة كاملة** (كل السنوات) بدل سنة التصحيح، ويلزم التقاط لقطة `Capture` قبل التعديل في مسار لا يستخدم المحرّك. اليدوي أدق (سنة بعينها) وأقل عرضة للخطأ. **الحكم: مقبول، وهو الأفضل.**
- **قرار `FileNumber`:** عدم تسجيل مرآة «رقم الملف» للـ registration مقصود (القيمتان متطابقتان، والتسجيل المزدوج إيهام بتغييرين).

### 10.2 النقطة 2 — هل `sourceBranchId` مرجع صحيح دائمًا؟
- **اعتراض:** `source.BranchId == null` (ملف قديم بلا فرع)؟
- **ردّ:** الشرط `is not null` يتخطى الفحص وفلتر الواجهة، فلا كسر. وبما أن «لا أكثر من فرع في المحافظة»، استبعاد الفرع المنيب يعادل استبعاد المحافظة المنِيبة فعلًا. **الحكم: آمن.**

### 10.3 النقطة 3 — الخطر الحقيقي هو كسر العقد بصمت
- **اعتراض:** حذف خاصية من `DocumentResponse` تغيير كاسر للعقد.
- **ردّ:** الترتيب إلزامي (DTO ← لقطة OpenAPI ← `generate:api` ← `types`)، وحارس CI يمنع الانحراف. تكلفة الاختبارات بعد التدقيق **3 أسطر واجهة + 5 خلفية** فقط (صُحّح التقدير المبالغ سابقًا).
- **ملاحظة جوهرية:** `CreatedById`/`CreatedBy` يرمزان إلى **المالك الحالي** لا «المنشئ» (يُستبدل عند الإحالة عمدًا)، والمنشئ الحقيقي في `Assignments` — فالحذف صحيح بلا إصلاح أعمق لمفتاح الملكية. **الحكم: الحذف الشامل سليم ونظيف.**

### 10.4 النقطة 4 — `actorBranchId is null` أم `role == EntityManager`؟
- **اعتراض:** استخدام `actorBranchId is null` مؤشّر غير مباشر لدور المندوب.
- **ردّ:** البديل `role == EntityManager` أدق نصيًا، لكن `actorBranchId is null` أعمّ (يغطي أي منشئ بلا فرع مستقبلًا)، وهو نفس المؤشر في التعليق القائم «مندوب (بلا فرع)». أُعيد تتبع كل حالة يدويًا (10.4 أعلاه في 4.2) فالتكافؤ سلوكي كامل. **الحكم: أُبقي `actorBranchId is null` للعمومية.**
- **نطاق مؤكد:** المراسلة المربوطة بملف لرئيس تبقى مرفوضة (تصميم قائم لم يُمسّ).

### 10.5 النقطة 5 — أثر التصدير
- **اعتراض:** إيقاف تصفير `Lawyer` ينعكس على `ExportWorkbookAsync` أيضًا.
- **ردّ:** متسق (التصدير مرآة)، والاسم لا يضيف حساسية تُذكر لأن `Assignments` يكشف أسماء المحامين للمندوب أصلًا. **الحكم: مقصود ومقبول.**

### 10.6 النقطة 6 — الحالات الحدّية
- **اعتراض:** `source.ExecutionCircuitId == null` أو مسار النص الحر الانتقالي (بلا `DelegatedCircuitId`).
- **ردّ:** محميان بالشرط `is not null`/غياب `DelegatedCircuitId`، والحجب الأمامي + الفحص الخلفي معًا يغلقان أي ثغرة. **الحكم: آمن.**

### 10.7 الحكم الإجمالي للخطة
**`APPROVE WITH FOLLOW-UP`** — المسارات الست صحيحة برمجيًا وهي أقصر طريق سليم لكل إصلاح، مع بندين متابعة موثّقين:
1. تنفيذ النقطة 3 بمزامنة العقد الثلاثية **بنفس الترتيب** (DTO ← لقطة OpenAPI ← `generate:api` ← `types`).
2. مراجعة مستقلة (جلسة منفصلة) + طفرات فعلية لكل اختبار جديد **قبل الدمج**.

---

## 11) ملحق ما بعد المراجعة المستقلة (2026-12-07)

راجع وكيل مستقل عدائي الالتزام `f77c9a63` وحكمه `BLOCK` بحاجزين، ثم أُصلحا في الالتزام `5add2711` وأُعيدت المراجعة فحكم `APPROVE WITH FOLLOW-UP`. يوثّق هذا الملحق ما تغيّر بعد الخطة الأصلية:

- **BLOCK-1 (النقطة 6):** تحديث `DelegationScopeIsolationTests` ليُنابا إلى **دائرة أخرى** ضمن النطاق نفسه (دائرتان في الشعبة/القسم) بدل دائرة الملف نفسها، مع الحفاظ على غرضهما (عزل اعتماد الشعبة/سير الرفض).
- **BLOCK-2 (النقطة 4):** صندوق رئيس القسم (`SearchForBranchAsync`) صار يشمل الرسائل الموجَّهة إليه مباشرةً (`TargetUserId == userId`) كي تصل رسالة مندوب من محافظة أخرى إلى قائمته، مطابقةً لعدّاد غير المقروء و`CanViewAsync` (إغلاق صفر كاذب لا توسيع صلاحيات). تغيّر توقيع المستودع (إضافة `userId`) وعُدّل مستدعيه الوحيد والتنفيذ الوهمي في الاختبار.
- **D1 (قرار المالك المؤكَّد):** المنع على **نفس الدائرة** فقط؛ الإنابة بين دائرتين مختلفتين في **نفس الشعبة مسموحة** (كما يُوثّق الآن اختبار عزل الاعتماد).
- **تصحيح ادعاء التصدير:** إيقاف تصفير `Lawyer` في `ScrubForPortal` **لا أثر تصديري** (مصنّف البوابة أعمدة مغلقة بلا عمود محامٍ) — خلافًا لما ورد في القسم 5.1/10.5 سابقًا.

**الشرط الحاسم المتبقّي:** بوابة CI `backend-postgres` (لا Postgres محليًا) — إثبات السلوك الخلفي للنقاط 1/2/4/5/6 + `OpenApiContractTests` مؤجَّل إليها.

