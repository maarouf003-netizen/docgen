# المرحلة 1 — سجل حالات الملف + الكاتب المركزي + الهجرة (تقرير إنجاز)

> **التاريخ:** 2026-12-14
> **الفرع:** `refactor/statistics-end-of-period`
> **الوثيقة الأم:** `docs/PLAN-statistics-end-of-period.md` §3 و§8 (المرحلة 1) وملحق أ.
> **الطبيعة:** تقرير الكاتب — **ليس** المراجعة المستقلة المطلوبة قبل الدمج (`AGENTS.md`).
> **لا أسرار:** لا سلاسل اتصال ولا رموز في هذه الوثيقة.

## 1) ما نُفِّذ

### 1.1 الجدول والكيانات

- `backend/src/DocGenerator.Domain/Entities/DocumentStatusHistory.cs` — سجل إلحاقي بتاريخ
  فعّال `DateOnly` (محلي بلا وقت)، `RecordedAt` UTC، سلّة قبل/بعد، حالات خام، الصفة،
  `SourceDelegationId`، `Source`/`Confidence`، `OccurrenceId`، `SupersedesId`، `Details`.
- `backend/src/DocGenerator.Domain/Enums/DocumentStatsBucket.cs` — السلّات السبع
  (`Draft/Circulating/Deferred/Executed/ReferredToStart/StruckOff/Unknown`).
- `backend/src/DocGenerator.Domain/Enums/DocumentStatusHistoryCatalogs.cs` — مصدر/دقة.
- `backend/src/DocGenerator.Domain/Entities/Document.cs` — `StatusHistory` navigation.
- `backend/src/DocGenerator.Infrastructure/Persistence/Configurations/DocumentStatusHistoryConfiguration.cs`
  — جدول `DocumentStatusHistory`، فلتر الحذف المنطقي، ثلاث فهارس:
  `(DocumentId, EffectiveDate, Id)` و`(EffectiveDate, ToBucket)` و`(SourceDelegationId)`،
  وعلاقات Document/Occurrence/Supersedes.
- `DocGeneratorDbContext` — `DbSet<DocumentStatusHistories>`.

### 1.2 المصنّف الواحد والزمن

- `backend/src/DocGenerator.Application/Common/DocumentStatsBucketClassifier.cs` — مصفوفة
  §1.3 كاملة (المشطوب ← المناب ← منفذ عليه/إيداع ← عائلة الطالبة)، مع
  `DocumentStatsClassification(CountsInMainStats, Delegation, IsAnomaly)` ومنع السقوط
  الصامت إلى «متداول».
- `PortalBucketClassifier` أصبح مفوّضًا للمصنّف (`ClassifyPortalDisplay`) مع إبقاء سلوك
  عرض البوابة القائم للحالات الشاذة (خارج نطاق الخطة §9).
- `DocumentTemporal` / `DocumentStatsEntryDate` / `DocumentStatusEffectiveDates` — تحويل
  UTC→دمشق المحلي، تاريخ الدخول (1.4)، والتاريخ الفعّال القانوني لكل انتقال (3.3).

### 1.3 الكاتب المركزي

- `IDocumentStatusHistoryWriter` + `DocumentStatusHistoryWriter`:
  - `RecordTransitionAsync` يكتب صفًا عند تغيّر أي حقل حالة، ويقصّ التاريخ الشاذ إلى تاريخ
    الدخول مع `approximate`، ولقطة مبالغ مبسطة في `Details` (§2.8).
  - `RecordInitialTimelineAsync` يولّد الخط الزمني الابتدائي (ملحق أ): مسودة/دخول ثم
    الانتقالات القانونية المدفوعة بالحقول، فلا يظهر ملف أُنشئ منفذًا في آب كأنه منفذ منذ حزيران.
- التسجيل: `AddScoped<IDocumentStatusHistoryWriter, DocumentStatusHistoryWriter>()` في
  `Infrastructure/DependencyInjection.cs`.

### 1.4 مسارات الكتابة المغطاة (داخل معاملة العملية)

| المسار | الملف | الصف المكتوب |
|---|---|---|
| تغيير الحالة (تسوية/جبري/تريث/إحالة/شطب) | `DocumentStatusCommands.cs` | انتقال بتاريخ قانوني |
| التراجع إلى متداول | `DocumentStatusCommands.cs` | انتقال بتاريخ كتاب السير |
| العودة من «محال» | `DocumentStatusCommands.cs` | انتقال بتاريخ الجزئية/التجديد/الشطب |
| اعتبار الملف منفذًا كاملًا بهذا البيع | `DocumentStatusCommands.cs` | انتقال بتاريخ تحويل البدل |
| حالة «منفذ عليه/إيداع» (منفذ/مشطوب/إرجاع) | `DocumentStatusCommands.cs` | انتقال بتاريخ التنفيذ/الإيداع/الشطب/السير |
| إعادة ملف مشطوب (تجديد) | `DocumentStatusCommands.cs` | انتقال بتاريخ التجديد |
| توريث/استرداد المناب | `DocumentStatusRules.cs` | انتقال المناب بتاريخ المنيب |
| إتمام الإنابة | `DelegationLifecycleCommands.cs` | المناب «منفذ إنابة» + المنيب «منفذ جزئيًا» |
| الإنشاء | `CreateDocumentCommand.cs` | الخط الزمني الابتدائي (ملحق أ) |
| التعديل المباشر | `UpdateDocumentCommand.cs` | انتقال عند تغيّر الحالة (شطب/تجديد/منفذ/تقييد) |
| إحالة نقل دائرة (بانتظار إعادة القيد) | `ReferCircuitFilesCommand.cs` | انتقال Draft/Circulating |
| إعادة قيد المعلّقات | `CompletePendingRegistrationsCommand.cs` | انتقال إلى مقيد |
| اعتماد الإنابة (إنشاء الملف المناب) | `AssignDocumentDelegationCommand.cs` | خط ابتدائي (مسودة عند الإنشاء) + انتقال عند التسجيل في `DelegationLifecycleCommands.cs` |

### 1.5 الحارس المعماري

- `backend/tests/DocGenerator.Architecture.Tests/DocumentStatusWriteBoundaryTests.cs`:
  كل ملف في `Application` يُسند `ExecStatus/ExecSubStatus/ExecutedStatus` يجب أن يستدعي
  `RecordTransitionAsync`/`RecordInitialTimelineAsync`، والاستثناء الموثّق الوحيد
  `DocumentUpsertMapper.cs` (مخطّط حقول يستدعيه معالجان يسجّلان السجل).

## 2) الهجرة

- **`20261214092444_AddDocumentStatusHistory`** (PostgreSQL) — جدول جديد فقط + فهارسه.
  **إضافية وآمنة**: لا أعمدة/بيانات قائمة تُمَس، ولا `DROP/RENAME/ALTER`.
- تحقق النموذج: `dotnet ef migrations has-pending-model-changes` ⇒
  «No changes have been made to the model since the last migration».
- الحارسان: `migration-watchlist-guard` نظيف (15 هجرة مسجّلة في `RUN_GUIDE.md` و`AGENTS.md`)،
  و`migration-safety-guard` نظيف (لا عمليات هدم).
- **⚠️ تنبيه النشر:** الهجرة **غير مطبّقة على أي بيئة**. قبل نشر نسخة المرحلة 1:
  1. نسخة احتياطية مُتحقَّقة + استعادة مجرَّبة.
  2. `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**.
     لا تُشغّل `--context DocGeneratorDbContext` (لا هجرات له).
  3. تحقق `__EFMigrationsHistory` = **15 صفًّا، 0 معلّقة**.
  4. ثم شغّل النسخة (`Database:AutoMigrate=false` يرفض الإقلاع إن بقيت معلّقة).

## 3) التحقق المنفَّذ (ادعاءات موسومة)

| الادعاء | الوسم | الدليل |
|---|---|---|
| البناء الكامل بلا تحذيرات | **مثبت** | `dotnet build DocGenerator.sln` ⇒ 0 Warning / 0 Error |
| `Application.Tests` | **مثبت** | `dotnet test …Application.Tests` ⇒ Passed 1068، Failed 0، Skipped 1727 |
| `Api.Tests` | **مثبت** | `dotnet test …Api.Tests` ⇒ Passed 956، Failed 0، Skipped 653 |
| `Architecture.Tests` | **مثبت** | `dotnet test …Architecture.Tests` ⇒ Passed 44، Failed 0 |
| مصفوفة المصنّف | **مثبت** | 22 حالة في `DocumentStatsBucketClassifierTests` |
| الخط الزمني الابتدائي وعدم تسرّب التنفيذ لفترة أسبق | **مثبت** | `DocumentStatusHistoryWriterTests` |
| كتابة الصفوف داخل مسارات الأوامر على PostgreSQL | **غير مثبت محليًا** (`Skipped`: لا `DOCGEN_TEST_POSTGRES` ولا خدمة قاعدة) | `DocumentStatusHistoryPersistenceTests` — تُثبت في بوابة `backend-postgres` |
| التزامن/الارتداد مع المعاملة | **غير مثبت محليًا** | اختبار `Writer_InsertsInsideTransaction_AndRollsBackWithIt` (PostgresFact) |
| `dotnet test DocGenerator.sln` كاملًا | **غير مثبت** | مشروع `DocGenerator.TestSupport` ليس مشروع اختبار ويفشل عند تشغيل الحل كاملًا (`AngleSharp` في deps) — نُفِّذت المشاريع الثلاثة منفصلة |

### 3.1 الطفرات (كلها قُتلت ثم أُعيد الكود فورًا)

| الطفرة | الاختبار الذي فشل |
|---|---|
| تجاهل تاريخ التسوية القانوني في الخط الابتدائي | `InitialTimeline_RegisteredInJuneExecutedInAugust…` |
| تحويل حالة غير معروفة إلى «متداول» | `Applicant_UnknownStatus_IsUnknown…` |
| إدخال المناب المنفذ في الإحصاء الرئيسي | `Delegation_TerminalOrInheritedStates_DoNotEnterMainStats` |
| إدخال المشطوب في الإجمالي | `StruckOff_WinsOverEveryOtherField` |
| استبعاد المناب الجاري من «متداول» | `Delegation_Active_CountsAsCirculating…` |
| إغفال تاريخ إتمام الإنابة | `InitialTimeline_DelegationTargetExecuted…` |
| حذف السجل الابتدائي | `InitialTimeline_DraftOnly…` |
| إدخال «محال» في الإجمالي | `ApplicantFamily_FollowsTheMatrix` |
| استخدام `CreatedAt` بدل تاريخ الدخول (قيد/تدخل/ورود) | `DocumentStatsEntryDateTests` (3 من 4 حالات فشلت) |

## 4) معيار قبول المرحلة 1

> «كل مسار تغيير حالة يكتب سجلًا داخل المعاملة».

- **تحليل ثابت:** كل إسناد مباشر لحقول الحالة في `Application` يقع في ملف يستدعي الكاتب
  (حارس معماري أخضر)، وكل مسار يستدعي الكاتب داخل معاملة الأمر/المعاملة الحالية.
- **مثبت على PostgreSQL:** يبقى بندًا مفتوحًا حتى تشغيل `backend-postgres` (الاختبارات
  الثلاثة موجودة ومعلَّمة `PostgresFact`).

## 5) المتبقي

- المرحلة 2: تعبئة الفترة الجديدة + best-effort للقديم + تحقق as-of = current.
- المرحلة 3: محرك as-of والحركة + DTO/OpenAPI.
- **المراجعة المستقلة** على `git diff` قبل الدمج (ليست هذه الوثيقة).
- خطأ موجود مسبقًا: تشغيل `dotnet test` على الحل كاملًا يفشل في `DocGenerator.TestSupport`
  (`AngleSharp` غير موجود في deps) — خارج نطاق هذا التغيير ومُبلَّغ للمتابعة.
