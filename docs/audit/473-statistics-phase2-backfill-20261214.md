# المرحلة 2 — التعبئة الرجعية والتحقق (تقرير إنجاز)

> **التاريخ:** 2026-12-14
> **الفرع:** `refactor/statistics-phase2`
> **الوثيقة الأم:** `docs/PLAN-statistics-end-of-period.md` §3.5 و§8 (المرحلة 2).
> **الطبيعة:** تقرير الكاتب — ليس المراجعة المستقلة (انظر `474-*`).
> **لا أسرار** في هذه الوثيقة.

## 1) ما نُفِّذ

### 1.1 المخطط (Application — نقي وقابل للاختبار وحدةً)

`DocumentStatusHistoryBackfillPlanner`:
- يبني صف البداية (مسودة عند `CreatedAt` أو متداول عند تاريخ الدخول §1.4؛ المناب عند `CreatedAt`).
- يقرأ الوقوعات ذات الصلة (`settled/forcible/deferred/referred-to-start/revert/struck-off/renewal/recovered`)
  ويستخرج التاريخ القانوني من `Details` (JSON) أولًا، ثم `EventDate` (بوسم `approximate` عند غيابه).
- يستخدم `DocumentFieldChange`+`AuditLog` لتغيّرات `ExecStatus/ExecSubStatus/ExecutedStatus`
  عند غياب الوقعة، مع dedupe بشرط **تطابق الهدف ونافذة يوم واحد** (لا عدّاد بلا تاريخ).
- يرتّب الأحداث زمنيًا، ويقصّ ما قبل تاريخ الدخول بوسم `approximate`، ويمنع تراجع التاريخ.
- يضمن إلحاق صف «مطابقة الحالة الحالية» عند اختلاف آخر حالة عن `Documents`؛ وإن غاب التاريخ
  القانوني يُستخدم آخر تاريخ معروف (لا اليوم) بوسم `approximate` حتى لا تُنشأ أحداث وهمية بعد التفعيل.
- يوسم الصف الأول `FromBucket = null` مطابقًا لكتّاب المرحلة 1.
- المنفذ جبريًا بلا `execSubStatus` لا يُفترض «منفذ كاملًا»: يُستنتج من الحالة الحالية إن كانت
  جبرية، وإلا يُوسم النوع الفرعي «غير معروف» وتُصنَّف السلّة `Unknown`.

### 1.2 الخدمة (Infrastructure)

`DocumentStatusHistoryBackfillService`:
- **BackfillAsync(batchSize, dryRun)**:
  - دفعات (افتراضي 500) داخل معاملة لكل دفعة.
  - يتجاوز أي ملف يملك صفًا بمصدر غير `backfill` (تجاوز ما له سجل) دون مسّه.
  - يحذف صفوف `backfill` للملفات بلا سجل حيّ ويعيد بناءها (idempotent). إعادة فحص
    `liveDocs` **داخل المعاملة** قبل الحذف/الإدراج (ضد سباق الكاتب الحيّ).
  - `dryRun` لا يكتب ولا يحذف.
- **VerifyAsync(activationDate)** — تحقق الفترة الجديدة (F9):
  - المرشّحون: كل ملف `entryDate >= activationDate` أو له **أي** صف تاريخي (بما فيه `backfill`)
    أو وقعة أو تغيير تدقيق بتاريخ محلي ≥ التفعيل — فيشمل الملفات القديمة التي تغيّرت بعد التفعيل.
  - آخر صف غير مُصحَّح و≤ اليوم المحلي بترتيب `(EffectiveDate, RecordedAt, Id)`.
  - **لا يُقبل صف `backfill` حاكمًا للفترة الجديدة**؛ يجب أن يكون `manual`/`system`.
  - يقارن السلّة والحالات الخام (`ExecStatus/ExecSubStatus/ExecutedStatus`).
  - يُعيد `CheckedDocuments/FailedDocuments/SkippedOldDocuments/Failures`.

### 1.3 الأداة والإعدادات والتشغيل

- `backend/tools/DocGenerator.StatisticsBackfill`: CLI (محاكاة جافة افتراضيًا، `--apply`،
  `--verify-only`، `--activation-date`، `--batch-size`، `--connection`؛ قراءة `DATABASE_URL`/
  `ConnectionStrings__DefaultConnection`؛ exit 1 عند فشل التحقق و2 عند خطأ مدخل).
- `StatisticsOptions` + قسم `Statistics` في `appsettings.json`:
  `HistoricalMode=false`, `ActivationDate=""`.
- دليل تشغيل كامل: `docs/runbooks/statistics-backfill.md` (نسخة احتياطية ← هجرة ← نشر الكاتب
  ← محاكاة جافة ← `--apply` ← تحقق ← تفعيل الوضع التاريخي ← تراجع).
- إشارة في `RUN_GUIDE.md §9`.

## 2) الاختبارات

- `DocumentStatusHistoryBackfillPlannerTests` (15 حالة وحدة، تعمل محليًا):
  التسوية من الحقل/التفاصيل، المنفذ عليه، الشطب+التجديد، المسودة، التدقيق، dedupe (قريب/بعيد)،
  المناب، الحالة الحالية، حالة غير معروفة، القصّ إلى تاريخ الدخول، الجبري بلا نوع فرعي،
  تغيير `ExecSubStatus`، والمسودة-ثم-القيد best-effort.
- `DocumentStatusHistoryBackfillServiceTests` (PostgresFact): idempotency، تخطي ذي السجل الحي،
  dry-run، فشل اختلاف الحالة، فشل السلّة فقط، تمرير الفترة الجديدة بسجل حيّ، فشل الفترة الجديدة
  بـ`backfill` فقط، فحص ملف قديم تغيّر بعد التفعيل، التدقيق، والمناب.

## 3) البوابات المحلية

| الأمر | النتيجة |
|---|---|
| `dotnet restore DocGenerator.sln --locked-mode` | نجاح (10 مشاريع، منها الأداة الجديدة) |
| `dotnet build DocGenerator.sln` | 0 Warning / 0 Error |
| `Application.Tests` | Passed 1083 / Failed 0 / Skipped 1737 |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Api.Tests` | Passed 956 / Failed 0 / Skipped 653 |
| حراس الهجرة الثلاثة | نظيفة (15 هجرة) |
| `dotnet format --verify-no-changes` | نظيف |

**غير مثبت محليًا:** اختبارات `PostgresFact` للخدمة (Skipped) — تُثبت في `backend-postgres`.

## 4) المتبقي

- المراجعة المستقلة للمرحلة 2 (`474-*`).
- تشغيل أداة التعبئة والتحقق على القاعدة المستهدفة (بنسخة احتياطية مُتحقَّقة) بعد تطبيق الهجرة
  ونشر الكاتب، ثم تفعيل `Statistics:HistoricalMode`.
- المرحلة 3: محرك as-of والحركة + DTO/OpenAPI.
