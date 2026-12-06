# 465 — ملحق 1: المراجعتان المستقلتان وتصحيحاتهما (2026-12-06)

> **المرجع:** `docs/audit/465-public-entity-restoration-20261206.md` (لقطة مجمّدة — لا تُحرَّر).
> **الفرع:** `feature/public-entity-restoration` · **الحالة بعد التصحيح:** المراجعتان أعادتا `BLOCK`،
> وأُغلقت بنودهما أدناه، ثم أُعيد التحقق (ونُقل الطلب إلى المراجعتين لجولة تأكيد).
> لا يحتوي هذا الملف أي أسرار.

## 1) حكم المراجعتين (جلسة/وكيل منفصل، قراءة فقط)

- **مراجعة الواجهة:** `BLOCK` — شارة صفحة العرض غائبة عن `HEAD` رغم ادعاء اللقطة، واختبارا الشارة
  في القائمة/البوابة **أجوفان** (يطابقان نص خيار الفلتر «مرمم» لا الشارة)، واختبار آلة الحالة
  مكرر/أجوف، ونقص تغطية (تعقيم الجلسة/تفاصيل البوابة/المحذوفة).
- **مراجعة الخلفية/العقود:** `BLOCK` — **اختباران قائمان في `PB002StatusCheckTests` يثبّتان 4 قيم
  للقيد** فيسقطان حتمًا في بوابة `backend-postgres`، وشارة صفحة العرض غير موجودة في `HEAD`،
  وصفر اختبارات خلفية للفلتر/القوائم/حارس التوليد/إلزام الصفة، واختبار آلة الحالة أجوف،
  وخريطة `DocumentChangeTracker` تنقصها `restoration`، وتكرار منطق الفلتر في مستودعين.

## 2) التصحيحات المطبَّقة (C1–C10)

| # | التصحيح | الملفات |
|---|---|---|
| C1 | **`PB002StatusCheckTests`**: توقعات القيد صارت مشتقة من `GeneralEntitySideCatalog.OrderedSides`، والترتيب المثبَّت 5 قيم — يمنع كسر بوابة `backend-postgres` | `backend/tests/.../PB002StatusCheckTests.cs` |
| C2 | **شارة صفحة العرض**: `RestorationBadge` في `DocumentViewHeader` + اختباران (ظهور للترميم/غياب لغيره) | `frontend/src/pages/documentView/DocumentViewHeader.tsx`, `DocumentView.test.tsx` |
| C3 | **إصلاح الاختبارات الأجوفة**: حصر التحقق داخل الجدول/القائمة بعد انتظارها (لا خيار الفلتر)، وإضافة اختبارَي شارة لتفاصيل البوابة واختبارَي آلة الحالة في نافذة تغيير الحالة (ترميم = كاملة، تدخل = مقيدة) | `DocumentsList.test.tsx`, `PortalFiles.test.tsx`, `PortalFileDetail.test.tsx`, `StatusChangeModal.test.tsx` |
| C4 | **نقطة اختيار آلة الحالة** استُخرجت إلى `ExecutionStatusCatalog.AllowedStatusChangesForSide` واستُخدمت في الأمر، مع اختبار حقيقي (يرسب لو انقلب الشرط) — بدل الاختبار المكرر | `ExecutionStatusCatalog.cs`, `DocumentStatusCommands.cs`, `DocumentRestorationValidationTests.cs` |
| C5 | **اختبارات PostgreSQL جديدة**: مستودع (الرئيسية/المشطوبة/المنفذة/المحال/تذكيرات الشطب/التدوير + رفض الصفة غير الصالحة) وتكامل HTTP (إنشاء يحفظ الصفة/الجهات/ورود الملف، فلتر القائمة، حارس التوليد، منع غياب الصفة/تغييرها) | `RestorationFilterPostgresTests.cs`, `DocumentsRestorationIntegrationTests.cs` (جديدان) |
| C6 | **`DocumentChangeTracker`**: خريطة عرض `restoration`، وتصحيح تعليق `IsApplicantLike` (مساعد دلالي؛ تعبيرات EF صريحة) | `DocumentChangeTracker.cs`, `GeneralEntitySideCatalog.cs` |
| C7 | **مصدر واحد للفلتر**: `GeneralEntitySideCatalog.NormalizeFilter` يستخدمه مستودعا الملفات والبوابة (لا تكرار رسالة/تحقق) | `GeneralEntitySideCatalog.cs`, `DocumentRepository.Search.cs`, `PortalRepository.cs` |
| C8 | **نطاق الشارة في «المحذوفة»**: قيدتها بعلم `restorationBadge` (مفعَّل للثلاث فقط) وفق خطة §8 | `ArchivedDocumentsList.tsx`, صفحات الأرشيف الثلاث |
| C9 | **اتساق النموذج/الوصولية**: `name`/`id` لمنتقي الأرشيف، وتوحيد تسمية `aria-label` على «فلترة مرمم» | `ArchivedDocumentsList.tsx`, `PortalFiles.tsx`, `Rotation.tsx`, `StrikeOffRemindersPage.tsx` + اختباراتها |
| C10 | **تعقيم جلسة الفلتر**: اختبار يثبت إهمال القيمة البائدة وإرسال `restoration` المستعادة | `DocumentsList.test.tsx` |

## 3) إعادة التحقق بعد التصحيح (أوامر ونتائج فعلية)

| الأمر | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | 0 تحذير / 0 خطأ |
| `dotnet test tests/DocGenerator.Application.Tests` | **903 نجح · 0 فشل** (1697 تخطّي Postgres) |
| `dotnet test tests/DocGenerator.Api.Tests` | **946 نجح · 0 فشل** (648 تخطّي Postgres — منها 7 اختبارات جديدة) |
| `dotnet format --verify-no-changes` | exit 0 |
| `npx tsc -b` / `npx oxlint src` | نظيفان |
| `npx vitest run` (الملفات المتأثرة 13) | **349 نجح · 0 فشل** |
| الحرّاس (migration-watchlist/migration-safety/secrets/a11y/module-size/merge-marker/cancellable/use-effect-fetch/dead-code/determinism) | خضراء |

> اختبارات PostgreSQL الجديدة (7) **لم تُشغَّل محليًا** لغياب قاعدة — بوابة `backend-postgres` في CI
> هي المُثبت (تشترط صفر متخطّى). اللقطة §3 صحّحت مسار الأمر: يُشغَّل من `backend/` بـ`tests/...`
> والمسار الكامل `backend/tests/...`، و«903» تعني نجاح المحلي لا أخضرية CI.

## 4) الطفرات

| # | الطفرة | النتيجة |
|---|---|---|
| M1–M3 | (السابقة) المطبع/قائمة الإنابة/استثناء تاريخ القيد | **قاتلة** — أُعيد التحقق سابقًا |
| M4 | قلب شرط `AllowedStatusChangesForSide` (`!IsIntervener`) | **قاتلة** — يسقط `StatusMachine_Selection_Is_Full_For_Restoration_And_Restricted_For_Intervener` |
| M5–M6 | حذف `|| Restoration` من استعلام المحال/حارس التوليد | **غير مثبت محليًا** — تغطيتها اختبارات Postgres الجديدة؛ تُثبَّت طفرتُها في CI (لا قاعدة محلية) |

## 5) بنود بقيت مفتوحة (خارج قدرة البيئة المحلية)

- تشغيل اختبارات PostgreSQL (الفلتر/القوائم/الحارس/الهجرة/لقطة OpenAPI) — **CI**.
- الفحص البصري على الجوال 375px — يتطلب تشغيل التطبيق بقاعدة (staging/e2e).
- جولة تأكيد المراجعتين على التصحيحات (طلب أُرسل بعد هذا الملحق).
