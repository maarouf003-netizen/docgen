# PLAN — عرض صفة «الجهة العامة متدخلة» + تحسينات واجهة وسلوك

> **التاريخ:** 2026-12-07 · **الحالة:** خطة نهائية (لا تنفيذ قبل موافقة المالك).
> **النطاق:** عرض القائمة + بطاقة «بيانات الملف» + بطاقة «الأموال» + نوع الحق + تنقّل ما بعد الحفظ.
> **لا هجرة.** **تغيير عقد `OpenAPI` واحد** (إضافة حقل إلى `DocumentListItemDto`).

---

## 0) قرارات حاسمة (بعد المراجعة النقدية)

1. **أثر `fullName` عالمي ومتعمّد**: نعدّل `utils/documentDisplay.ts` (مصدر واحد) فينعكس الاسم
   الجديد تلقائيًا على قوائم الأرشيف (المشطوبة/المحالة/المنفذة/المحذوفة) و`StrikeOffRemindersPage`
   — وهذا متّسق (عمودها هو «المنفذ عليه»). **لا** ننشئ دالة قائمة مكرّرة.
2. **بلا هجرة للبيانات**: البيانات الحالية تجريبية بلا قيمة (قرار المالك) ⇒ تغيير الافتراضي فقط
   دون تحويل «حق رقبة» التاريخية.
3. **«تمام الملكية»** خيار جديد في «نوع الحق» للعقار والمركبة فقط، وتصبح الافتراضية.
4. **ما بعد الحفظ**: العودة لتفاصيل الملف في **التعديل والإنشاء معًا**، مع سقوط دفاعي إلى
   `/documents` إن تعذّر قراءة المعرّف من رد الإنشاء.
5. **عبارة حجز المنظومة**: تظهر فقط لصفتي `applicant`/`restoration`، وتُخفى تمامًا لـ`intervener`.

---

## 1) التعديل 1 — عرض المتدخلة في عمود «طالب التنفيذ» والأصلي في «المنفذ عليه»

**الوضع الحالي:** `fullName(d)` لصفة `intervener` يعيد `intervenerEntityName` (المتدخلة) في عمود
«المنفذ عليه»، و`applicantName(d)` يعيد `d.applicant ?? ''` والخلفية تصفّر `Applicant` لصفة المتدخلة
(`DocumentUpsertMapper.cs` سطر 287) ⇒ العمود فارغ. وعنصر القائمة `DocumentListItemDto` لا يحمل
الأطراف الأصلية، فلا يمكن عرض «المنفذ عليه الأصلي» اليوم.

### 1.1 خلفية
- `backend/src/DocGenerator.Application/DTOs/DocumentListDtos.cs`:
  - `DocumentListRow`: إضافة `public List<IntervenerParty> IntervenerParties { get; set; } = new();`
    وضبطه في `ToDocumentStub()` (`IntervenerParties = IntervenerParties`).
  - `DocumentListItemDto`: إضافة `public string? IntervenerExecutedName { get; set; }`.
  - `FromRow`: حساب `IntervenerExecutedName` = اسم أول طرف أصلي `Role == Executed`
    (طبيعي = الاسم الثلاثي، اعتباري/جهة = `Name`) — نفس منطق `DocumentDisplayName.BuildIntervener`.
- `backend/src/DocGenerator.Infrastructure/Persistence/DocumentListRowProjection.cs`:
  - `LoadChildrenAsync`: تحميل `db.IntervenerParties` دفعةً واحدة للمعرّفات (بنمط باقي الأطراف)
    وتعبئة `item.IntervenerParties`.

### 1.2 عقد `OpenAPI`
- إعادة توليد اللقطة: `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiContractTests`
  (تتطلب PostgreSQL محلية — `[PostgresFact]`) ثم `npm run generate:api`.

### 1.3 واجهة
- `frontend/src/types/document.ts`: إضافة `intervenerExecutedName?: string | null;` إلى
  `DocumentListItemDto`.
- `frontend/src/utils/documentDisplay.ts`:
  - `fullName(d)`: لصفة `intervener` → `d.intervenerExecutedName ?? ''`.
  - `applicantName(d)`: لصفة `intervener` → `d.intervenerEntityName ?? ''` (قبل فرع
    `isExecutedLike`).

### 1.4 اختبارات
- `frontend/src/utils/documentDisplay.test.ts`: حالات `intervener` لـ`fullName`/`applicantName`.
- `frontend/src/pages/DocumentsList.test.tsx`: عمودي «طالب التنفيذ»/«المنفذ عليه» لصفة `intervener`
  على المكتبي وبطاقة الجوال.

---

## 2) التعديل 1ب — حقل «موضوع التدخل» بعرض كامل + منبثقة

- `frontend/src/components/view/FileDataCard.tsx` (الفرع `isIntervener`):
  - إبقاء الحقول القصيرة (تاريخ التدخل/رقم كتاب الجهة/تاريخ كتاب الجهة) في الشبكة، وإخراج
    «موضوع التدخل» إلى صف مستقل بعرض كامل (`col-span-full`) مع `break-words whitespace-pre-line`
    واقتطاع `line-clamp-3`.
  - زر «عرض كامل» يفتح منبثقة `role="dialog"` + `aria-modal` + `useFocusTrap` + إغلاق بـ
    Escape/خلفية — تعرض النص كاملًا (نمط `DocumentChangesModal`). لا يظهر الزر إن كان النص قصيرًا.
- اختبار: `DocumentView.test.tsx` (أو ملف `FileDataCard` إن وُجد) يتحقق من الامتداد وفتح المنبثقة.

---

## 3) التعديل 2 — عبارة «حجز المنظومة» أعلى بطاقة الأموال

- `frontend/src/components/view/AssetsSection.tsx`: شريط أعلى البطاقة **فقط** عند
  `doc.generalEntitySide === 'applicant' || doc.generalEntitySide === 'restoration'`:
  - `doc.seizureDate` مملوء → أخضر «تم القاء حجز المنظومة».
  - فارغ → أحمر «لم يتم القاء حجز المنظومة».
  - يُعرض دائمًا (حتى بلا أموال) للصفتين، ويُخفى كليًا لصفة `intervener`.
- اختبار: `frontend/src/components/view/AssetsSection.test.tsx` (حضور/غياب حسب الصفة والقيمة).

---

## 4) التعديل 3 — «تمام الملكية» افتراضية لنوع الحق

- `frontend/src/components/form/documentFormAssets.ts`:
  - `RIGHT_TYPE_OPTIONS = ['تمام الملكية', 'حق رقبة', 'حق انتفاع'] as const`.
  - `DEFAULT_RIGHT_TYPE = 'تمام الملكية'`.
- `backend/src/DocGenerator.Domain/Enums/RightTypeCatalog.cs`:
  - إضافة `FullOwnership = "تمام الملكية"`، وإدراجها في `ValidTypes`، وجعلها الافتراضي في
    `Normalize` (يبقى «حق رقبة» و«حق انتفاع» صالحين).
- توثيق متقادم يجب تحديثه (لأنه يذكر «حق رقبة» كافتراضي):
  - `RightTypeCatalog.cs` (تعليق الفئة و`Normalize`).
  - `Asset.cs` سطر 30، و`DocumentPartyDtos.cs` سطر 90.
  - `DocumentDelegationService.Mirror.Guard.cs` سطر 351 (تعليق المطابقة).
- اختبارات:
  - خلفية: `ServiceTests.cs` (افتراضي التطبيع)، `DocumentDelegationServiceTests.cs`
    (سطر 455-464)، ومراجعة `DocumentsIntegrationTests.cs` لأي افتراضي ضمني.
  - واجهة: `DocumentForm.heirsAndAssets.test.tsx` (سطر 346-378)، `AssetsSection.test.tsx`،
    وأي اختبار لـ`documentFormAssets`.
- تحقق: لا يوجد `CHECK` على عمود `RightType` (varchar(30)) — لا هجرة. بيانات «حق رقبة» القائمة
  تبقى صالحة (تجريبية بلا قيمة).

---

## 5) التعديل 4 — العودة لتفاصيل الملف بعد الحفظ

- `frontend/src/pages/documentForm/useDocumentSubmit.ts` (سطر 92):
  - تعديل: `navigate(\`/documents/${id}\`)`.
  - إنشاء: `const { data } = await api.post<DocumentResponse>(...)` ثم
    `navigate(\`/documents/${data.id}\`)` مع سقوط دفاعي `data?.id` غائب ⇒ `/documents`.
  - إبقاء `queryClient.invalidateQueries({ queryKey: ['documents', 'detail'] })` قبل التنقّل.
- اختبارات:
  - تحديث محاكاة `api.post` لترجع `{ data: { id } }` في `DocumentForm.payloadAndFields.test.tsx`
    و`useDocumentSubmit.test.tsx`، وتغيير توقّعات التنقّل إلى `/documents/:id`.

---

## 6) خطة التحقق (إلزامية)

- خلفية: `dotnet test` (SQLite + PostgreSQL).
- واجهة: `npx oxlint src` · `npx tsc -b` · `npx vitest run` · `npm run build`.
- طفرة فعلية لكل اختبار جديد/معدّل.
- تدقيق العقد كامل المسار: `IntervenerExecutedName` من الخلفية ← OpenAPI ← `generated.ts` ←
  `document.ts` ← `documentDisplay.ts` ← العرض.
- فحص بقايا: `rg "حق رقبة|حق انتفاع|DEFAULT_RIGHT_TYPE|RIGHT_TYPE_OPTIONS|intervenerEntityName"`.

## 7) خارج النطاق (متابعة موثّقة لاحقًا)

- عمود «فرع الجهة العامة» يبقى فارغًا لصفة `intervener` (يقرأ من `applicantPublicEntities`).
- تصدير إكسل ومسار `Search` الكامل (`DocumentExportRow`) ما زالا يعرضان المتدخلة بأعمدة معينة —
  مواءمتها مع القائمة لاحقًا إن طُلبت.

## 8) حالة التنفيذ (2026-12-07)

- نُفِّذت التعديلات المطلوبة كاملة على فرع `feature/intervener-display-ui-fixes`.
- `npx vitest run`: **2239 اختبارًا ناجحًا** (208 ملفًا) قبل إصلاحات المراجعة، و`npx tsc -b`/`npx oxlint src`/`npm run build` خضراء.
- `dotnet test`: `Application.Tests` و`Api.Tests` ناجحة (اختبارات `PostgreSQL` مُتخطّاة محليًا لغياب `DOCGEN_TEST_POSTGRES`).
- طفرة فعلية لكل سلوك جديد: عُطّل السلوك ← فشل الاختبار ← أُعيد.
- **بند تحقق مؤجَّل للـCI**: لقطة `OpenAPI` عُدِّلت يدويًا (بنية `intervenerEntityName` نفسها) لأن
  `OpenApiContractTests` يتطلب `PostgreSQL`؛ تؤكّدها بوابة `backend-postgres` في الـCI (أخضرت لاحقًا).

### ملحق المراجعة المستقلة (2026-12-07)

مراجع مستقل (جلسة منفصلة) حكم `BLOCK` على ثلاث نقاط، عولجت جميعًا:

- **F1 (الاقتطاع لا يعمل)**: `line-clamp-3` كان ملغى بـ`block` (تعارض `display` في CSS المبنية). أُزيل
  `block` عن النص المقتطع، وأُضيف اختبار بنيوي يمنع اجتماعهما (أُثبت بطفرته).
- **F2 (بلا اختبار خلفي للسلوك الجديد)**: أُضيف `DocumentListItemDtoTests` (4 اختبارات نقية تُثبت
  `IntervenerExecutedName` وتغطي طبيعي/اعتباري/جهة/غياب/صفة أخرى) — تعمل ضمن بوابة `backend`؛ وطفرتها
  الخلفية تُفشلها (أُثبت).
- **F3 (استعلام زائد لكل القوائم)**: حُصِر تحميل `IntervenerParties` بالصفحات التي تحوي ملف متدخلة.
- **F4 (a11y)**: نُقل الحوار إلى مكوّن يُركَّب عند الفتح فتعمل حلقة حصر التركيز فعلًا، مع نقل التركيز إلى
  زر الإغلاق وإعادته عند الإغلاق، وإضافة اختبار تركيز.
- **متابعة (غير مانعة، موثّقة)**: (أ) إضافة اختبار ميزانية استعلام لصفحة تضم متدخلة (الاختبارات الحالية
  تنشئ ملفات عادية فقط؛ الأثر +1 استعلام داخل الهامش)، (ب) إضافة اختبارات لاستعادة التركيز وإغلاق
  الخلفية في منبثقة موضوع التدخل (أُثبتا بمسبار المراجع، لكن بلا اختبار مُودَع)، (ج) تكرار صغير لمنطق
  تسمية الطرف، (د) سقوط عرض رقم الملف عند غياب منفذ عليه (بيانات تالفة فقط).


