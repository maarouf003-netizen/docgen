# 464 — «الجهة العامة متدخلة» (صفة رابعة) — لقطة تنفيذ

> **التاريخ:** 2026-12-05 · **الفرع:** `feature/public-entity-intervener` · **الحالة:** منفَّذ محليًا، بانتظار المراجعة المستقلة على الفرق والبوابات.
> **الخطة:** `docs/PLAN-public-entity-intervener.md` · **المرجع السابق:** `docs/audit/463-w13-executed-parties-heir-first-20261205.md`.
> لا يحتوي هذا الملف أي أسرار.

## 1) القرارات المنفَّذة

- **صفة رابعة `intervener`** في `GeneralEntitySideCatalog` (ملف تنفيذي مستقل: رقم/سنة/دائرة/تدوير).
- **بنية أطراف جديدة**: `IntervenerPublicEntity` (الجهة العامة طالبة التدخل، صف واحد مرتبط بالسجل) +
  `IntervenerParty` (الأطراف الأصلية الموحّد بعمودي `Role`/`PartyNature`، «الوارث أولًا»، ممثل اختياري).
- **حقول ملفية جديدة**: `InterventionDate` (تاريخ التدخل — مرساة الفترة الإحصائية بدل «تاريخ قيد الملف»)،
  `PublicEntityLetterNumber`/`Date`، `InterventionSubject`.
- **وراثة آلة/إحصاء/بحث/تصدير «الطالبة»**، مع **تقييد آلة الحالة**: بلا تريث/محال الى البداية/إنابة/استرداد.
- **منع الإنابة** صراحةً (قائمة بيضاء: `applicant` فقط). **بلا مسودة** (مقيد مباشرة).
- **المتدخل الطبيعي/الاعتباري/العام** يبقى عبر زر «إضافة متدخل» (`DocumentIntervention`).

## 2) ما نُفِّذ

### 2.1 الخلفية
- `Domain/Enums/GeneralEntitySideCatalog.cs`: `Intervener` + `OrderedSides` + `ToLabel` + `IsIntervener` + `IsApplicantLike`.
- `Domain/Enums/IntervenerPartyRoleCatalog.cs` (جديد) · `Domain/Enums/PartyNatureCatalog.cs` (`OrderedPartyNatures`).
- `Domain/Entities/IntervenerPublicEntity.cs` · `IntervenerParty.cs` (جديدان) · `Document.cs` (4 حقول + مجموعتان).
- التكوينات + الهجرة `20261205180913_AddPublicEntityIntervener`.
- `DocumentValidator`: `ValidateIntervenerRequest` + استثناء `ValidateRegistrationDate` + فرع `ValidatePartiesPresent` + `NormalizeCollections`.
- `DocumentUpsertMapper`: فرع `intervener` صريح (أطراف + حقول) وتصفير غير الصفة.
- `DocumentStatusCommands` + `ExecutionStatusCatalog.AllowedStatusChangesForIntervener`.
- الإحصاء: مرساة `InterventionDate` في 5 مواضع (`Manager` ×2، `Periods`، `Dashboard`، الأعلام).
- البوابة: `ScopePredicate`/`GetDocumentScopeKeysAsync`/`CountDocsPerEntryAsync`/جهات القائمة.
- القوائم: تحويل فحوص `== Applicant` إلى عائلة `applicant||intervener` (الأرشيف/البحث/تذكيرات الشطب).
- العرض/البحث/التدقيق: `DocumentDisplayName`/`DocumentText`/`DocumentSearchTextBuilder`/`DocumentChangeTracker`/`ExcelExportService`.
- الاستئناف: أطراف `intervener` + أنواع `Kind` جديدة + مزامنة اللقطات.
- مزامنة أسماء الجهات (W11-F3): امتداد `PublicEntityService.Sync` + `PublicEntityRepository` لكيانات التدخل.

### 2.2 الواجهة
- `types/document.ts`: `GeneralEntitySide` + `intervener`، أنواع `IntervenerPublicEntityDto`/`IntervenerPartyDto`، حقول الاستجابة/الطلب/القائمة.
- `DocumentForm` + `IntervenerSideSections` (المعلومات الخاصة + الجهة المتدخلة من السجل + الأطراف الأصلية + موضوع التدخل/المبالغ + الملاحظات) + خيار الصفة.
- `DocumentBasicsSection`: وضع `intervener` يخفي حقول الطالبة/المنفذ عليها الخاصة.
- الحمولة/التحقق/التحويل: `documentFormPayload`/`documentFormValidation`/`documentFormConstants`.
- `documentStatus.ts`: `allowedTargetsOf(..., isIntervener)` + `canDelegateSource` يستبعد `intervener`.
- `documentDisplay.ts` + `appealOptions.ts`: اسم العرض وأطراف الاستئناف.

## 3) التحقق المنفَّذ (مثبت — أوامر ونتائج)

| الأمر | النتيجة |
|---|---|
| `dotnet build` (الخلفية) | نجح · 0 تحذير · 0 خطأ |
| `dotnet test tests/DocGenerator.Application.Tests` | **874 نجح · 0 فشل** (1697 متخطًّى: بوابات Postgres) |
| `dotnet test --filter DocumentIntervenerValidationTests` | **13/13 نجح** |
| `npx tsc -b` (الواجهة) | نجح بلا أخطاء |
| `npx oxlint src` | بلا ملاحظات |
| `npm run build` | نجح |
| `npx vitest run` (كامل) | **205 ملفًا · 2172 اختبارًا نجحت** |
| `npx vitest run src/utils/documentStatus.test.ts` | 31/31 نجح (منها 3 جديدة للتدخل) |

## 4) الحالة الصادقة والنواقص

- **المراجعة المستقلة على فرق الكود (`git diff`) لم تُجرَ بعد** — مطلوبة قبل الدمج (جلسة منفصلة + طفرات).
- **الطفرات الفعلية** لكل اختبار جديد لم تُنفَّذ بعد (مطلوبة قبل الدمج).
- **التحقق البصري على الجوال (375px)** لنموذج التدخل لم يُجرَ.
- **توليد `Word`** خارج النطاق (مؤجَّل بقرار المالك).
- `generated.ts` **لم يُعَد توليده** من OpenAPI بعد؛ الأنواع الجديدة أُضيفت يدويًا في `types/document.ts` وتحتاج
  مطابقة عند إعادة التوليد القادمة.
- «التدوير/تذكيرات الشطب» لملفات التدخل تعمل عبر مسار «الطالبة» بعد تحويل فحوص `== Applicant`؛
  لم يُختبر سلوكها زمنيًا بقاعدة حية.

## 5) تنبيه النشر (إلزامي)

- **الهجرة:** `20261205180913_AddPublicEntityIntervener` (واحدة). تُطبَّق **قبل** النشر:
  `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**.
- إعادة بناء قيد `CK_Documents_GeneralEntitySide` تقتضي قفلًا لحظيًا (`ACCESS EXCLUSIVE`) على `Documents`.
- `Database:AutoMigrate=false` ⇒ التطبيق يرفض الإقلاع إن لم تُطبَّق الهجرة.
- سُجّلت في `RUN_GUIDE.md` §9 و`AGENTS.md` watchlist. لا تحتاج استثناء `allowlist` (إضافة/إنشاء فقط).
