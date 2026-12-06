# 465 — «الجهة العامة طالبة ترميم» (صفة خامسة `restoration`) — لقطة تنفيذ

> **التاريخ:** 2026-12-06 · **الفرع:** `feature/public-entity-restoration` (من `origin/master` @ `eb0ff513`).
> **الحالة:** منفَّذ ومُتحقَّق آليًا محليًا؛ **المراجعتان المستقلتان والبوابات الست على الـPR معلّقتان**.
> **الخطة:** `docs/PLAN-public-entity-restoration.md` (النسخة المحكمة بعد المراجعة النقدية C1–C4).
> لا يحتوي هذا الملف أي أسرار.

## 1) القرارات المنفَّذة (مطابقة للخطة §0)

- **صفة خامسة `restoration`** = نسخة طبق الأصل من `applicant` في الحقول والحالات والمنطق.
- التسمية «الجهة العامة طالبة ترميم»؛ قسم الجهات الطالبة في ملفات الترميم:
  **«طالب التنفيذ (طالب الترميم)»** (والملفات العادية تبقى «طالب التنفيذ (الجهات العامة)»).
- آلة الحالة الكاملة، الإنابة مسموحة، المسودة مسموحة، المتدخلون مسموحون، الترقيم/التدوير نفس
  التسلسل، الإحصاء/البوابة نفس خانات «طالبة تنفيذ».
- **فلتر «مرمم»** في سبع صفحات + **شارة «مرمم»** في تسع مواضع عرض (توسعة المالك 2026-12-06).
- توليد `Word` مؤجَّل: منع صريح برسالة «قيد الإعداد».

## 2) ما نُفِّذ

### 2.1 الخلفية

- `Domain/Enums/GeneralEntitySideCatalog.cs`: `Restoration` + `OrderedSides` (آخرًا) + `ToLabel` +
  `IsRestoration` + توسعة `IsApplicantLike` (Applicant/Intervener/Restoration).
- `Application/Services/DocumentUpsertMapper.cs`: حقلا ورود الملف وقائمة `ApplicantPublicEntities`
  لـ`Applicant || Restoration` صراحةً (لا `IsApplicantLike` — تستثني التدخل عمدًا).
- `Application/Services/DocumentDelegationService.Helpers.cs`: القائمة البيضاء للإنابة تشمل
  `restoration` + نص الخطأ.
- `Application/UseCases/Documents/UpdateDocumentCommand.cs`: إلزام إرسال الصفة صراحةً في التعديل.
- `Infrastructure/Persistence/DocumentRepository.Archive.cs`: المشطوبة/تذكيرات الشطب/المنفذة
  (`Applicant || Intervener || Restoration`) والمحال (`Applicant || Restoration` — آلته كاملة).
- `Infrastructure/Persistence/DocumentRepository.Search.cs`: استبعاد المنفذ من القائمة الرئيسية.
- **فلتر `generalEntitySide`** (اختياري، غير الصالح = 400): `GET /documents/list`،
  `/documents/executed/list`، `/documents/struck-off/list`، `/documents/referred-to-start/list`،
  `/documents/rotate`، `/documents/strike-off-reminders/list`، `/portal/files` — مع **تماثل
  التصدير** (`/documents/export` و`/portal/export`) كي لا يصدّر فلتر الصفة بيانات غير مفلترة.
- `DocumentsController.Generate`: منع توليد ملفات الترميم (400 + `GenerationNotAllowed`).
- عقود عرض: `RotationDocumentDto.GeneralEntitySide` و`PortalFileListItemDto.GeneralEntitySide`.
- **الهجرة `20261206104946_AddPublicEntityRestoration`** (واحدة): إعادة بناء قيد
  `CK_Documents_GeneralEntitySide` فقط (5 قيم) — صفر جداول/أعمدة. مسجلة في `RUN_GUIDE §9`
  و`AGENTS.md` watchlist.

### 2.2 الواجهة

- `types/document.ts`: `GeneralEntitySide` + `restoration`؛ `RotationDocumentDto.generalEntitySide`؛
  `types/portal.ts`: `PortalFileListItemDto.generalEntitySide`.
- `utils/documentDisplay.ts`: `isRestoration`.
- `components/RestorationBadge.tsx`: شارة «مرمم» (لا شيء لغير الترميم).
- `DocumentForm.tsx`: خيار الصفة + `sideLabel` + `canManageInterventions`؛
  `DocumentBasicsSection.tsx`: تسمية القسم حسب الصفة؛ `documentFormValidation.ts`: رسالة الربط
  السجلي «الطالبة للترميم/للتنفيذ» حسب الصفة (بلا تكرار «ال»).
- فلتر «مرمم»: `DocumentsList` + `ArchivedDocumentsList` (المنفذة/المشطوبة/المحال فقط عبر
  `restorationFilter`) + `PortalFiles` + `Rotation` + `StrikeOffRemindersPage`؛
  وشارة «مرمم» في الصفوف/البطاقات والتفاصيل (`DocumentView`، `PortalFileDetail`).
- `utils/listSession.ts`: إصرار فلتر الصفة وتعقيمه (`['restoration']` فقط).
- `docs/openapi/docgen-v1.json` + `frontend/src/api/generated.ts`: بارامتر `generalEntitySide` في
  9 عمليات (لقطة مُولَّدة يدويًا لغياب PostgreSQL محليًا — انظر §5).

## 3) التحقق المنفَّذ (أوامر ونتائج فعلية)

| الأمر | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | نجح — 0 تحذير/0 خطأ |
| `dotnet format backend/DocGenerator.sln --verify-no-changes` | exit 0 |
| `dotnet test tests/DocGenerator.Application.Tests` | **903 نجح · 0 فشل** (1697 متخطًّى: بوابات Postgres) |
| `dotnet test tests/DocGenerator.Architecture.Tests` | 41/41 |
| `dotnet test tests/DocGenerator.Api.Tests` | **944 نجح · 0 فشل** (643 متخطًّى: Postgres) |
| `npx oxlint src` / `npx tsc -b` / `npm run build` | نجحت جميعها |
| `npx vitest run` (كامل) | **208 ملفًا · 2202 اختبارًا نجحت** |
| الحرّاس (dead-code/determinism/migration-watchlist/migration-safety/secrets/a11y/merge-marker/cancellable/use-effect-fetch/module-size) | نجحت جميعها |
| `migration-watchlist-guard` | 13 هجرة مسجلة — نظيف |

## 4) الطفرات القاتلة (worktree/استرجاع + `SHA256` مطابق بعد الاسترجاع)

| # | الطفرة | الملف | النتيجة |
|---|---|---|---|
| M1 | حذف `|| Restoration` من تعبئة `ApplicantPublicEntities` | `DocumentUpsertMapper.cs` | **قاتلة** — سقط `Mapper_Preserves_ApplicantEntities_And_FileArrival` |
| M2 | إعادة القائمة البيضاء للإنابة إلى `applicant` فقط | `DocumentDelegationService.Helpers.cs` | **قاتلة** — سقط `Delegation_Whitelist_Allows_Restoration_And_Rejects_Executed` |
| M3 | إضافة `restoration` إلى استثناءات `ValidateRegistrationDate` | `DocumentValidator.cs` | **قاتلة** — سقط `Registered_File_Requires_RegistrationDate` |
| F1 | تثبيت رسالة الربط على «للتنفيذ» | `documentFormValidation.ts` | **قاتلة** — سقط اختبار رسالة الترميم |
| F2 | `setSide('applicant')` في راديو الترميم | `DocumentForm.tsx` | **قاتلة** — سقطت 3 اختبارات نموذج |
| F3 | إظهار الشارة لكل الصفات | `RestorationBadge.tsx` | **قاتلة** — سقط اختبار الشارة |
| F4 | إرسال `generalEntitySideX` بدل الصفة | `useDocumentsList.ts` | **قاتلة** — سقط اختبار فلتر القائمة |

> استُرجعت الملفات السبعة وتحققت `SHA256` مطابقة للأصل، ثم أُعيد التشغيل أخضر
> (`DocumentRestorationValidationTests` 12/12 · الواجهة 100/100 للملفات المعنية).

## 5) الحالة الصادقة والنواقص

- **بوابات Postgres محليًا:** اختبارات القوائم/الفلتر/الهجرة/لقطة OpenAPI كلها `[PostgresFact]`
  وتُتخطّى صامتة بلا `DOCGEN_TEST_POSTGRES` — **لم تُشغَّل هنا**؛ CI (`backend-postgres` +
  `migration-guard`) هو المُثبت النهائي. الادعاءات المقابلة موسومة «تحليل ثابت» حتى ذلك.
- **لقطة OpenAPI** عُدّلت يدويًا (تعذّر تشغيل الخادم محليًا بلا قاعدة: `DatabaseInitializer` يفحص
  الهجرات عند الإقلاع): أُضيف بارامتر `generalEntitySide` في 9 عمليات بالترتيب المطابق لتوقيع
  الأفعال، وأُعيد توليد `generated.ts`. البنية تحققت برمجيًا (كل عملية وترتيب معاملاتها)؛
  اختبار العقد في CI يؤكد التطابق الحرفي.
- **التحقق البصري على الجوال (375px)** للفلتر/الشارة لم يُجرَ بعد.
- **المراجعتان المستقلتان** لم تُجرَيا بعد (ستُجرَيان على `git diff origin/master..HEAD` بجلسة/
  وكيل منفصل قبل الدمج).
- **ملاحظة نطاق:** شارة «مرمم» تظهر أيضًا في صفحة «المحذوفة» بحكم المكوّن المشترك
  (`ArchivedDocumentsList`) — توسعة غير ضارة خارج فلتر الصفحات المعتمد؛ تُوثَّق ولا تُقيَّد.
- **مقارنة بعنوان الخطة §2.2:** «حقلا DTO الجديدان يدخلان لقطة OpenAPI» غير دقيق —
  `RotationDocumentDto`/`PortalFileListItemDto` لا مخطط لهما في اللقطة لأن نقطتيهما
  `IActionResult`؛ الفرق الفعلي هو بارامترات الاستعلام فقط.

## 6) تنبيه النشر (إلزامي)

- **الهجرة:** `20261206104946_AddPublicEntityRestoration` (واحدة). تُطبَّق **قبل** النشر:
  `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**.
- إعادة بناء `CK_Documents_GeneralEntitySide` تقتضي قفلًا لحظيًا (`ACCESS EXCLUSIVE`) على
  `Documents` ⇒ نافذة نشر + نسخة احتياطية مُتحقَّقة.
- `Database:AutoMigrate=false` ⇒ التطبيق يرفض الإقلاع إن لم تُطبَّق.

## 7) خارج النطاق (كما الخطة)

توليد `Word` (مؤجَّل، ومنع مؤقت لملف الترميم) · أي تغيير على الصفات القائمة · هجرة بيانات ·
فلتر/شارة في «بانتظار إعادة القيد» وصفحات الإحصاءات المجمَّعة · تصحيح الملاحظات الوثائقية القديمة.
