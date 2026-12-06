# PLAN — الصفة الخامسة «الجهة العامة طالبة ترميم» (النسخة المحكمة)

> **التاريخ:** 2026-12-06 (جولة ثانية بعد حسم بنود المالك) · **الفرع المقترح:** `feature/public-entity-restoration` (من `origin/master`) · **الحالة:** خطة معروضة للموافقة — **لا كود بعد**.
> **النموذج المرجعي:** `docs/PLAN-public-entity-intervener.md` + لقطتا `docs/audit/463-w13-executed-parties-heir-first-20261205.md` و`docs/audit/464-public-entity-intervener-20261205.md`.
> لا يحتوي هذا الملف أي أسرار.

---

## 0) القرارات المعتمدة من المالك (مصدر الحقيقة — محادثة 2026-12-06، جولتان)

| # | البند | القرار |
|---|---|---|
| 1 | الشكل | **صفة خامسة** `restoration` في `GeneralEntitySide` — ملف تنفيذي مستقل، **نسخة طبق الأصل** من `applicant` في الحقول والحالات والمنطق كله |
| 2 | التسمية | «الجهة العامة طالبة ترميم» في خيار الصفة وكل مواضع العرض |
| 3 | قسم الجهات الطالبة | «طالب التنفيذ (الجهات العامة)» يصبح **«طالب التنفيذ (طالب الترميم)»** — نص حرفي محسوم — **في ملفات الترميم فقط**، والملفات العادية تبقى بلا تغيير |
| 4 | آلة الحالة | **كاملة بلا أي قيد**: تريث، منفذ بالتسوية/جبريًا (جزئيًا/كاملًا)، محال الى البداية، مشطوب، تجديد، استرداد |
| 5 | الإنابة | **مسموحة تمامًا** (تسطير إنابة على ملف الترميم + كونه ملفًا منابًا) |
| 6 | المسودة | مسموحة («تحت رفع» ثم القيد) |
| 7 | المتدخلون | زر «إضافة متدخل» مسموح |
| 8 | الترقيم | رقم الأساس من **نفس تسلسل الدائرة/السنة المشترك**، والتدوير نفسه |
| 9 | الإحصاء/القوائم/البوابة | نفس خانات «طالبة تنفيذ» (بلا عدّاد مستقل) **+ فلتر «مرمم»** في سبع صفحات: القائمة الرئيسية + المنفذة + المشطوبة + المحال الى البداية + **البوابة + التدوير + تذكيرات الشطب** (توسعة 2026-12-06) |
| 10 | التمييز البصري | **شارة «مرمم»** في: القائمة الرئيسية + صفحة العرض + المنفذة + المشطوبة + المحال + **البوابة (القائمة والتفاصيل) + التدوير + تذكيرات الشطب** (توسعة 2026-12-06) |
| 11 | الربط بالملف الأصلي | **لا حقل مرجعي** للملف المتلف |
| 12 | الهجرة | **قيد `CHECK` فقط** — صفر جداول وأعمدة |
| 13 | توليد Word | مؤجَّل + **منع مؤقت لزر التوليد** لملفات الترميم برسالة واضحة (§2.3) |

### 0.1 السبب المعماري (مُتحقَّق بالقراءة)

الكود يفصّل على الصفة بنمطين:

- **النمط «وإلا»**: كل فحص `IsExecutedLike(...)` أو `IsIntervener(...)` يليه مسار «طالبة تنفيذ».
  أي صفة غير `executed/deposit` وغير `intervener` **ترث مسار الطالبة تلقائيًا** في نحو 30 موضعًا:
  التحقق (مقترض إلزامي، تاريخ قيد، سند مصرفي/عادي، مسودة، كفلاء/ورثة/أموال)، آلة الحالة الكاملة،
  حلّ الحالة (`DocumentStatusResolver`/`PortalBucketClassifier`)، الإحصاء (مرساة `RegistrationDate`
  والمبالغ)، البوابة (روابط `ApplicantPublicEntities`)، العرض/البحث/التدقيق/التصدير/الاستئناف/
  مزامنة أسماء الجهات، والترقيم والتدوير.
- **النمط الصريح `== Applicant`**: المواضع القليلة التي تُقصي الصفة الجديدة صامتةً — وهي كل نطاق
  التعديل (§1–§2).

---

## 1) تعديل الكتالوج `GeneralEntitySideCatalog`

```csharp
public const string Restoration = "restoration";
// OrderedSides: { Applicant, Executed, Deposit, Intervener, Restoration }  // آخرًا
// ToLabel: Restoration => "الجهة العامة طالبة ترميم"
public static bool IsRestoration(string? side) => side == Restoration;
// IsApplicantLike => side is Applicant or Intervener or Restoration  (تحديث التوثيق)
```

- `ValidSides` يُشتق من `OrderedSides` (تلقائي). `IsExecutedLike` **لا يتغير**.
- تحديث تعليق `IsApplicantLike` ليوضح أن العائلة ثلاثية، مع بقاء القاعدة: **لا تُستدعى داخل تعبير
  EF `Where`** (الشرط يُكتب صريحًا).

---

## 2) الخلفية — اللمسات الصريحة (كل لمسة مبررة بالأثر إن تُركت)

| # | الموضع | التغيير | الأثر إن تُرك |
|---|---|---|---|
| 1 | `DocumentUpsertMapper.cs:132` | شرط حقلي ورود الملف: `Applicant || Restoration` | `FileArrivalNumber/Date` تُصفَّران عند الحفظ |
| 2 | `DocumentUpsertMapper.cs:256` | تعبئة `ApplicantPublicEntities`: `Applicant || Restoration` | **قائمة «طالب الترميم» تُصفَّر عند كل حفظ** (الأخطر) |
| 3 | `DocumentDelegationService.Helpers.cs:25` | القائمة البيضاء: `Applicant || Restoration` + نص الخطأ «الإنابة تخص ملفات «الجهة العامة طالبة التنفيذ» أو «طالبة الترميم»» | إنابة ممنوعة رغم قرار 5 |
| 4 | `UpdateDocumentCommand.cs:93-94` | إضافة `IsRestoration(doc.GeneralEntitySide)` إلى قائمة الإلزام الصريح في التعديل | التعديل بلا صفة يُقبل (انحراف عن صرامة الصفات الجديدة) |
| 5 | `DocumentRepository.Archive.cs:111-112` | «المشطوبة»: `Applicant || Intervener || Restoration` | المشطوب المرمَّم يختفي |
| 6 | `DocumentRepository.Archive.cs:171-172` | تذكيرات الشطب: `Applicant || Intervener || Restoration` | الترميم خارج تذكيرات الشطب |
| 7 | `DocumentRepository.Archive.cs:309-310` | «المنفذة»: `Applicant || Intervener || Restoration` | المنفذ المرمَّم يختفي |
| 8 | `DocumentRepository.Archive.cs:413` | «محال الى البداية»: `Applicant || Restoration` (التدخل مستثنى لأن آلته بلا محال؛ الترميم آلته كاملة فيدخل) | المحال المرمَّم لا يظهر في صفحته |
| 9 | `DocumentRepository.Search.cs:299-300` | استبعاد المنفذ من القائمة الرئيسية: `Applicant || Intervener || Restoration` | المنفذ المرمَّم يتسرب للمتداول |
| 10 | `DocumentsController.Generate` (سطر 947) | حارس جديد `IsRestoration` → `400` برمز `GenerationNotAllowed` ورسالة «توليد مستندات صفة «الجهة العامة طالبة ترميم» قيد الإعداد» — **بنفس نمط حارس `IsExecutedLike` القائم حرفيًا** (§2.3) | توليد قالب الطالبة بمحتوى مضلل لملف الترميم |

### 2.1 الفلتر الجديد «مرمم» (قرار 9 — سبع صفحات بعد التوسعة)

- **الخلفية**: بارامتر اختياري `generalEntitySide` على **سبع نقاط قائمة**:
  1. `GET /documents/list` → `DocumentsController.List` + `SearchDocumentListQuery` + تطبيقه في `DocumentRepository.SearchAsync`.
  2. `GET /documents/executed/list` → `GetExecutedList` + `SearchExecutedDocumentListQuery` + `SearchExecutedAsync`.
  3. `GET /documents/struck-off/list` → `GetStruckOffList` + `SearchStruckOffDocumentListQuery` + `SearchStruckOffAsync`.
  4. `GET /documents/referred-to-start/list` → `GetReferredToStartList` + `SearchReferredToStartDocumentListQuery` + `SearchReferredToStartAsync`.
  5. `GET /portal/files` → `PortalController.Files` + `ListPortalFilesQuery` + تطبيقه في مسار قائمة البوابة (`PortalRepository`).
  6. `GET /documents/rotate` → `DocumentsController.GetRotationList` + `GetDocumentRotationListQuery` + `GetRotationCandidatesAsync`.
  7. `GET /documents/strike-off-reminders/list` → `GetStrikeOffRemindersList` + `GetStrikeOffReminderListQuery` + `SearchStrikeOffReminderIdsAsync`.
- التحقق الموحّد: الفارغ/الأبيض = بلا فلتر؛ أي قيمة خارج `ValidSides` = **400** (على نمط
  `RejectUnsupportedGeneralListStatus` — لا سقوط صامت). البارامتر يُضاف **في نهاية** قائمة
  البارامترات والمنشئات (لا كسر عقد قائم)، وهو فلتر ثابت لا يمس منطق الترقيم المفاتيحي (keyset).
- **الواجهة**: `FilterSelect` «مرمم» (خيار «مرمم» + `allLabel` «كل الملفات») في:
  `DocumentsList.tsx` (شريطا الفلترة المكتبي والجوال) + المكوّن المشترك `ArchivedDocumentsList.tsx`
  عبر علم config اختياري `restorationFilter?: boolean` **مفعَّل للصفحات الثلاث فقط**
  (`ExecutedDocuments`/`StruckOffDocuments`/`ReferredToStartDocuments`) — ولا يظهر في
  `DeletedDocuments` + `PortalFiles.tsx` + `Rotation.tsx` + `StrikeOffRemindersPage.tsx`.
  إرسال `generalEntitySide=restoration` + إدخال القيمة في `queryKey` والتصفير عند التغيير.
- **إصرار الجلسة وتعقيمها** (تصحيح المراجعة النقدية C3): حيثما تُحفَظ الفلاتر في الجلسة
  (`DocumentsList` و`PortalFiles` — نمط `isStatusOption`) تُعقَّم القيمة المستعادة ضد
  `['restoration']` كي لا يعلق المستخدم في قيمة فلتر بائدة أو مكتوبة يدويًا.
- **توسعة عقود العرض** (ضرورية للشارة في التدوير والبوابة): `RotationDocumentDto` و
  `PortalFileListItemDto` يكتسبان `generalEntitySide` (خلفية + أنواع واجهة) — يدخل ضمن إعادة
  توليد `OpenAPI` الإلزامية (§2.2). تفاصيل ملف البوابة لا تحتاج تغييرًا: `DocumentResponse`
  يحمل `generalEntitySide` أصلًا ولا يحجبه `ScrubForPortal` (يحجب `GeneralEntitySideLabel` فقط —
  مُتحقَّق، واختبار الحارس `PortalDetailResponse_EveryPropertyHasExplicitDisposition` يبقى ساريًا).

### 2.2 لا تغيير (يُثبَّت باختبارات لا بافتراض — §6)

- التحقق: `ValidatePartiesPresent` (فرع الطالبة)، `ValidateRegistrationDate`، `ValidateGuarantorCount`،
  `ValidateRepresentativeHeirExclusivity`، `ValidateAnnexes` — عبر الفرع العام.
- آلة الحالة: `DocumentStatusCommands` → `AllowedStatusChanges` الكاملة (بلا تقييد التدخل).
- الإحصاء: مرساة `RegistrationDate.DateParsed` والمبالغ عبر مسار الطالبة (مواضع المرساة لا تُلمس).
- البوابة: `ScopePredicate`/`GetDocumentScopeKeysAsync`/`CountDocsPerEntryAsync`/جهات القائمة — عبر
  `ApplicantPublicEntities` القائمة (بلا فلتر «مرمم» في البوابة — قرار 9/10).
- العرض/التصدير/الاستئناف/مزامنة الأسماء/التدقيق/`FillDerivedFields`/الترقيم/التدوير — عبر «وإلا».
- `WithIncludes`/`WithStandardIncludes`: **لا مجموعات جديدة** — لا تغيير.
- **`OpenAPI` — إعادة توليد إلزامية** (تصحيح المراجعة النقدية C2): إضافة بارامتر `generalEntitySide`
  إلى النقاط السبع وحقلَي `generalEntitySide` الجديدين في `RotationDocumentDto`/`PortalFileListItemDto` (§2.1) **تُغيّر لقطة `OpenAPI`** (مصفوفة `parameters` لكل عملية — مُتحقَّق في
  `docs/openapi/docgen-v1.json` لـ`/api/documents/list`) فيفشل `OpenApiContractTests`. الخطوة
  الإلزامية: `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests` ثم
  `npm run generate:api` (نفس التغيير). أما حقول DTO `generalEntitySide` نفسها فتبقى `string`
  بلا enum — union الواجهة يدويًا كما جرى مع `intervener`.

### 2.3 منع التوليد المؤقت (قرار 13)

- الخلفية: حارس في `DocumentsController.Generate` بعد حارس `IsExecutedLike` القائم
  (400 + `ApiErrorCodes.GenerationNotAllowed` + الرسالة العربية أعلاه) — يحمي قبل
  `_generator.GenerateAsync`.
- الواجهة: `DocumentGenerationSection` معطّلة كليًا حاليًا بمفتاح توليد موقوف (لا أزرار تُعرض ولا
  نداءات) — **لا تغيير واجهي الآن**؛ وعند إعادة تفعيل المفتاح مستقبلًا يبقى حارس الخلفية هو الحاجز،
  وتُضاف حينها رسالة الواجهة المناسبة (خارج هذا النطاق).
- اختبار تكامل: `GET /documents/{id}/generate` لملف ترميم ⇒ 400 برسالة «قيد الإعداد» (وبقاء 400
  القائمة لعائلة «منفذ عليها» بلا تغيير).

---

## 3) الواجهة

| # | الملف | التغيير |
|---|---|---|
| 1 | `types/document.ts:30` | `GeneralEntitySide` union + `'restoration'` |
| 2 | `utils/documentDisplay.ts` | دالة `isRestoration(side)` (للشارة/الفلتر/العرض) |
| 3 | `pages/DocumentForm.tsx` | خيار راديو «الجهة العامة طالبة ترميم» (`setSide('restoration')`) + `sideLabel` + إدراجها في `canManageInterventions` |
| 4 | `pages/documentForm/useDocumentFormState.ts` | لا تغيير وظيفي (فرع «وإلا» يعطي `مصرفي` كالطالبة) — يُؤكَّد باختبار |
| 5 | `pages/documentForm/DocumentBasicsSection.tsx:152` | التسمية حسب الصفة: الترميم ⇒ **«طالب التنفيذ (طالب الترميم)»** (نص محسوم)، والبقية تبقى «طالب التنفيذ (الجهات العامة)» |
| 6 | شارة «مرمم» | مكوّن صغير `RestorationBadge` يُعرض عند `isRestoration(side)` في: صفوف القائمة الرئيسية `DocumentsList`، رأس `DocumentView`، صفوف/بطاقات المكوّن المشترك `ArchivedDocumentsList` (يغطي المنفذة/المشطوبة/المحال)، صفوف `PortalFiles` ورأس `PortalFileDetail`، صفوف `Rotation`، وصفوف `StrikeOffRemindersPage` |
| 7 | `pages/DocumentsList.tsx` | فلتر «مرمم» (§2.1) + تمرير البارامتر في استدعاء `list` |
| 8 | `components/ArchivedDocumentsList.tsx` | علم `restorationFilter` + حالة الفلتر + تمرير البارامتر + `queryKey` — مفعَّل في الصفحات الثلاث (§2.1) |
| 8ب | `pages/PortalFiles.tsx` + `pages/Rotation.tsx` + `pages/StrikeOffRemindersPage.tsx` | فلتر «مرمم» (§2.1) + شارة «مرمم» في الصفوف — و`PortalFileDetail.tsx` شارة في الرأس (البيانات جاهزة من `generalEntitySide` القائم) |
| 9 | `utils/documentStatus.ts` | لا تغيير: `canDelegateSource` و`allowedTargetsOf` تعطيان الترميم السلوك الكامل — يُثبَّت باختبارات |
| 10 | `documentFormPayload.ts` / `documentFormValidation.ts` / `appealOptions.ts` / `StatusChangeModal` / `RenewalModal` | لا تغيير (المسار العام) — يُثبَّت باختبار أن payload الترميم مطابق للطالبة + `generalEntitySide='restoration'` |
| 11 | `pages/documentForm/documentFormValidation.ts:103-109` | رسالة الربط السجلي تَتكيّف مع الصفة (تصحيح المراجعة النقدية C1): الترميم ⇒ «يجب اختيار جميع الجهات العامة الطالبة للترميم من السجل المرجعي قبل الحفظ»، والبقية تبقى «…الطالبة للتنفيذ…» |

- قواعد الجوال/الوصولية: الشارة والفلتر يتبعان أنماط `FilterSelect` والشارات القائمة
  (`min-h-11`، `aria-label` للفلتر، `focus-visible:ring-*`). فحص بصري 375px للنموذج والقائمة
  والشارة (تجاوز أفقي/كسر تنقّل).

---

## 4) الهجرة (إلزامي قبل النشر)

**هجرة واحدة جديدة** — `AddPublicEntityRestoration` (اسم EF الزمني عند التوليد):

1. `DropCheckConstraint` لـ `CK_Documents_GeneralEntitySide` ثم `AddCheckConstraint` بالقيم الخمس
   بالترتيب الحتمي من `OrderedSides` (`applicant, executed, deposit, intervener, restoration`) —
   **نفس تقنية هجرة التدخل حرفيًا** (`20261205180913_AddPublicEntityIntervener`).
2. صفر جداول/أعمدة/بيانات. إعادة بناء القيد تقتضي قفلًا لحظيًا (`ACCESS EXCLUSIVE`) على `Documents`
   ⇒ **نافذة نشر** مخططة + نسخة احتياطية مُتحقَّقة قبل التطبيق.
3. `migration-safety-allowlist.json`: قواعد الحارس (`drop-table/column/schema`، `rename`،
   `alter-column`، `delete-data`) لا تشمل إعادة بناء قيد — يُشغَّل الحارس للتحقق، وإن أمسك شيئًا
   يُضاف استثناء موثّق **في نفس التغيير**.
4. التسجيل في **نفس التغيير**: `RUN_GUIDE.md` §9 + قائمة `AGENTS.md` watchlist (سطر الهجرة الجديدة
   بحالة «معلّقة»).
5. **تنبيه التقرير النهائي** (إلزامي): اسم الهجرة وعددها (1) + أمر التطبيق:
   `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**، قبل نشر النسخة
   (`Database:AutoMigrate=false` ⇒ الإقلاع يرفض بلا تطبيق).

---

## 5) العقود (تدقيق المسار الكامل — إلزامي بعد التنفيذ)

- تتبع تدفق واحد من النهاية للنهاية: واجهة (خيار الصفة + أقسام الطالبة) → `DocumentUpsertRequest`
  (بلا حقول جديدة) → `ValidateSide/PartiesPresent/…` → `ApplyRequest` (الموضعان 1 و2) →
  `FillDerivedFields` → القاعدة (`generalEntitySide='restoration'` + `ApplicantPublicEntities`
  القائمة) → عرض/إحصاء/بوابة/قوائم.
- التواريخ: كل حقول التواريخ في الترميم تمر بقاعدة التواريخ الخمس (نص حر → `ParseDateTime`/
  `FreeDateParser`) — لا `type="date"` ولا صيغ جديدة.
- بحث شامل (`rg`) عن بقايا معرّفات قديمة بعد التنفيذ؛ وفحص أن `restoration` لا تظهر إلا في مواضعها
  المقصودة (كتالوج/هجرة/اختبارات/واجهة).

---

## 6) الاختبارات (كل ادعاء بوَسْم، وطفرة قاتلة لكل اختبار جديد/حاسم)

### 6.1 خلفية
- **كتالوج**: `ValidSides` تشمل `restoration`؛ `ToLabel`؛ `IsRestoration`؛ `IsApplicantLike` تشملها
  ولا تشمل `executed/deposit`.
- **تحقق**: إنشاء ترميم كامل الحقول يُقبل؛ مقترض فارغ يُرفض؛ تاريخ قيد إلزامي عند القيد؛ الصفة
  ثابتة عند التعديل؛ غياب الصفة في تعديل ملف ترميم = 400 (قرار §2.4).
- **مطبع (حرج — طفرة واجبة)**: حفظ ترميم يُبقي `ApplicantPublicEntities` و`FileArrival*` (عكس
  الموضعين 1/2 = سقوط اختبارات).
- **إنابة**: تسطير إنابة على ملف ترميم متداول يُقبل؛ رسالة الممنوعين لا تتغير لغيرها.
- **حالة**: أهداف الانتقال لملف ترميم = أهداف `applicant` حرفيًا.
- **قوائم**: الترميم يظهر في المنفذة/المشطوبة/المحال/تذكيرات الشطب، ويُستبعد من القائمة الرئيسية
  عند كونه منفذًا (عكس §2.5–9 = سقوط اختبارات).
- **فلتر (7 نقاط)**: كل نقطة من §2.1 تعيد الترميم فقط عند `generalEntitySide=restoration`؛ قيمة غير
  صالحة = 400؛ الفارغ = كل شيء (خلفية تكامل لكل نقطة، ومنها `PortalRepository` والتدوير وتذكيرات
  الشطب).
- **عقود العرض الجديدة**: `RotationDocumentDto.generalEntitySide` و`PortalFileListItemDto.
  generalEntitySide` مسقطتان وصولاً من القاعدة إلى الأنواع (وتدخلان لقطة OpenAPI المجددة)،
  واختبار حارس حجب البوابة يبقى أخضر بلا تعديل.
- **توليد**: §2.3 (400 برسالة «قيد الإعداد»).
- **إحصاء**: مرساة الفترة = `RegistrationDate` للترميم (اختبار بالتواريخ) والمبالغ كالطالبة.
- **بوابة**: الترميم يدخل `ScopePredicate`/المفاتيح/العد عبر جهاته العامة.
- **استئناف/تصدير/مزامنة أسماء**: أطراف الطالبة تنطبق على ملف ترميم (إعادة تسمية الجهة تنتشر إلى
  `ApplicantPublicEntities` لملف ترميم).
- **[PostgresFact]** مع `DOCGEN_TEST_POSTGRES=1` + `DOCGEN_REQUIRE_POSTGRES=1` للهجرة والقيد
  (قبول `'restoration'` ورفض قيمة سادسة وهمية على مستوى القاعدة).

### 6.2 واجهة (`vitest`)
- `DocumentForm`: خيار «الجهة العامة طالبة ترميم»؛ اختياره يعرض أقسام الطالبة مع تسمية القسم
  «طالب التنفيذ (طالب الترميم)»؛ الحفظ يرسل `generalEntitySide='restoration'` مع
  `applicantPublicEntities`؛ ورسالة الربط السجلي للترميم «…الطالبة للترميم…» (لا «…للتنفيذ…»).
- الشارة «مرمم» تظهر في القائمة الرئيسية وصفحة العرض والصفحات الثلاث الأرشيفية والبوابة
  (القائمة والتفاصيل) والتدوير وتذكيرات الشطب، ولا تظهر لغيرها.
- فلتر «مرمم»: في الصفحات السبع (لا في المحذوفة)، يرسل البارامتر ويصفّر عند التغيير ويدخل في
  `queryKey`، وقيمته المستعادة من الجلسة تُعقَّم (قيمة بائدة ⇒ بلا فلتر) حيثما تُصرَّر الفلاتر.
- `documentStatus`: `canDelegateSource=true` لترميم متداول؛ `allowedTargetsOf` كاملة.
- فحص جوال 375px (بصري/آلي إن توفر).

### 6.3 طفرات
طفرة قاتلة فعلية لكل اختبار جديد/حاسم (worktree معزول + استرجاع + تحقق `SHA256` + إعادة بناء كاملة
`-t:Rebuild` تجنّبًا لفخ ختم الوقت)، مع توثيق النتيجة (قاتلة/أجوف ⇒ تقوية الاختبار).

---

## 7) البوابات والمراجعة (الترتيب الإلزامي)

1. `dotnet build` (0 تحذير/0 خطأ) · `dotnet format --verify-no-changes` · `dotnet test` **صنفًا صنفًا**
   (لا الحل كله بالتوازي محليًا) · `npx oxlint src` · `npx tsc -b` · `npx vitest run` · `npm run build`
   · الحرّاس (dead-code/determinism/subhead/module-size/a11y/merge-marker/secrets/migration-watchlist/
   migration-safety/cancellable/use-effect-fetch).
2. **مراجعة ذاتية نقدية** (الكاتب) على `git diff` كاملًا.
3. **مراجعتان مستقلتان** (جلسة/وكيل منفصل، قراءة فقط + طفرات + جدول «ادعاء/وسم/دليل») بحكم
   `BLOCK`/`APPROVE WITH FOLLOW-UP`/`APPROVE` — الكاتب لا يكون المراجع، ولا دمج مع `BLOCK`،
   والتوابع تُغلق باختبارات دائمة لا بوعود.
4. `PR` على `master` + البوابات الست + `e2e` + `CodeQL` ثم الدمج.
5. توثيق `docs/audit/465-public-entity-restoration-20261206.md` (لقطة مؤرخة، والتصحيح بملحق لا تحرير)
   + `docs/REVIEW_DEBT.md` إن وُجد نطاق بأثر رجعي.
6. **تقرير الإنجاز النهائي** يذكر الهجرة باسمها وعددها (1) وتنبيه النشر (§4.5) صراحةً.

---

## 8) خارج النطاق

- إعادة هيكلة/صيغة توليد `Word` (مؤجَّل — القرار 13 يمنع التوليد لملفات الترميم مؤقتًا فقط).
- أي تغيير على `intervener`/`executed`/`deposit` أو «عرض وايداع» أو المتدخلين.
- هجرة بيانات أو جداول/أعمدة جديدة.
- شارة/فلتر «مرمم» في صفحة «المحذوفة» و«بانتظار إعادة القيد» وصفحات الإحصاءات المجمَّعة
  (الترميم يدخل إحصائيًا في خانات الطالبة بلا تمييز — قرار نطاق صريح).
- بقاء عناوين بطاقات العرض (`PartiesCard` ونحوها) على نصوصها القائمة («طالب التنفيذ» إلخ) —
  التمييز البصري للترميم بالشارة حصرًا وفق «الباقي كما هو تمامًا» (قرار واعٍ موثّق).
- تصحيح الملاحظة الوثائقية القائمة (سطرا `RemoveExecutedHeirsTable`/`AddPublicEntityIntervener`
  في `RUN_GUIDE §9`/`AGENTS.md`) — يُفصل بتغيير وثائقي مستقل بموافقة المالك.

---

## 9) المراجعة النقدية للخطة (عين المنتقد — 2026-12-06)

أُعيد فحص كل ادعاء «يعمل تلقائيًا» بقراءة الكود الفعلي (لا وصف اليدوي):

**ما صمد (مُتحقَّق سطرًا سطرًا):** `EnsureSupportedSide` قائمة سوداء (deposit فقط) ⇒ الترميم
يدخل تلقائيًا؛ `PortalBucketClassifier` وفلترات حالة البوابة (نفي executed/deposit) تمرّر
الترميم؛ أطراف الاستئناف و`AppealSnapshotSerializer` (else = الطالبة) ومزامنة الأسماء
(`KindApplicantEntity`) تصطف مع الترميم؛ `FillDerivedFields` (نص الطالب و`ApplicantRegistryId`)
غير مقيّد بالصفة؛ مرساة الإحصاء ternary ⇒ الترميم إلى `RegistrationDate.DateParsed`؛ حارس
`ValidateExecutedTransitionOnEdit` مقيّد بـexecuted-like فلا يمس الترميم؛ `DocumentChangeTracker`
يتتبع نص `Applicant` (قائمة الجهات لا تُهشَّر صفًّا — سلوك قائم للطالبة يُورَّث كما هو)؛ وتفاصيل
البوابة تحمل `generalEntitySide` أصلًا (حجب `GeneralEntitySideLabel` وحده).

**ما أمسكه المنتقد وصُحّح في الخطة (C1–C4):**
- **C1**: رسالة التحقق الواجهي للربط السجلي كانت ستقول «الطالبة للتنفيذ» لملف الترميم — تُكيَّف
  حسب الصفة (§3.11 + اختبار).
- **C2**: ادعاء «لا إعادة توليد OpenAPI» كان خاطئًا — إضافة بارامتر الاستعلام للنقاط السبع
  تُغيّر اللقطة فيفشل `OpenApiContractTests` — التوليد إلزامي (§2.2).
- **C3**: فلتر «مرمم» الجديد كان بلا إصرار/تعقيم جلسة (فئة علّة «فلتر عالق» المعروفة) — يتبع
  نمط `isStatusOption` (§2.1 + اختبار).
- **C4** (أضيف مع التوسعة): `RotationDocumentDto` و`PortalFileListItemDto` بلا `generalEntitySide`
  — لا شارة ولا فلتر في التدوير/البوابة بدونهما — أُضيف الحقلان للعقدين (§2.1) ضمن توليد OpenAPI
  الإلزامي نفسه.

**قرارات نطاق واعية (موثّقة لا مُغفَلة):** الشارة/الفلتر خارج «المحذوفة» و«بانتظار إعادة القيد»
وصفحات الإحصاءات المجمَّعة؛ وعناوين بطاقات العرض تبقى قائمة (التمييز بالشارة).

