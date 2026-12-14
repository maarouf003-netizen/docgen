# ملحق 2 — تصحيحات الجولة الثانية للمرحلة 2 (إحصاءات نهاية الفترة)

> **التاريخ:** 2026-12-14
> **الفرع:** `refactor/statistics-phase2`
> **الوثائق المرجعية:** `docs/audit/474-statistics-phase2-independent-review-20261214.md`
> (لقطة الحكم — لا تُحرَّر) و`docs/audit/474-addendum1-phase2-corrections-20261214.md`.
> **الحالة:** التصحيحات منفَّذة ومختبرة محليًا، واعتمدتها المراجعة المستقلة الجديدة بحكم
> **`APPROVE`** (مع قيد خضار بوابات CI الست بما فيها `backend-postgres` قبل الدمج).
> **لا أسرار** في هذه الوثيقة.

## 1) إغلاق بنود الجولة الثانية

### B1 — dedupe في مخطط التعبئة (مُغلق)

- `DocumentStatusHistoryBackfillPlanner` يقارن الآن تاريخ التدقيق مع **`occurrence.EventDate`**
  (محوَّلًا إلى تاريخ دمشق المحلي)، **أو** مع التاريخ القانوني المخطط المستخرج من `Details`
  ضمن نافذة اليوم نفسه (`±1 يوم`) — فأي مطابقة تُسقط حدث التدقيق المكرر.
- أُضيفت مفاتيح الحالة الفارغة: `E:""` لمسح `ExecStatus` (التراجع/التجديد للطرف العادي)
  و`X:""` لمسح `ExecutedStatus` (التراجع/التجديد للطرف المنفذ عليه/الإيداع).
- اختبارات جديدة/مقوّاة تقتل طفرة تعطيل الـdedupe (بعد مراجعة مستقلة ثانية أعادت
  `BLOCK` لأن 3 اختبارات كانت مجوّفة؛ صُحّح ترتيب التدقيق/الوقعة في كل اختبار):
  - `AuditChange_MatchingOccurrenceTarget_IsDeduplicated` (وقت التدقيق قبل وقت الوقعة في اليوم نفسه).
  - `Dedupe_ComparesAuditDateWithOccurrenceEventDate_EvenWhenLegalDateDiffers`.
  - `Dedupe_MatchesOccurrenceLegalDateWithinWindow_WhenEventDateDiffers`.
  - `Dedupe_EmptyExecStatus_TargetKeyDeduplicatesRevertAudit`.
  - `Dedupe_EmptyExecutedStatus_TargetKeyDeduplicatesRenewalAudit`.
- طفرات فعلية بعد التصحيح (محليًا على اختبارات Planner، خط الأساس 19 ناجحًا):
  - تعطيل dedupe كليًا ⇒ فشل 5 اختبارات (منها `AuditChange_Matching...` و`Dedupe_Empty...` و`Dedupe_ComparesEventDate...`).
  - إزالة مقارنة `EventDate` ⇒ فشل `Dedupe_ComparesAuditDateWithOccurrenceEventDate...`.
  - إزالة مقارنة التاريخ القانوني ⇒ فشل `Dedupe_MatchesOccurrenceLegalDateWithinWindow...`.
  - إزالة مفتاح `E:""` ⇒ فشل `Dedupe_EmptyExecStatus...`.
  - أُعيدت الملفات بايتًا بايتًا بعد كل طفرة (0 تغييرات متبقية).

### B2 — مرشّحو التحقق وربط رفض backfill (مُغلق)

- مرشّحو `VerifyAsync` من الوقوعات أصبحوا **وقوعات تغيير الحالة فقط**:
  `struck-off`, `renewal`, `deferred`, `settled`, `forcible`, `revert`, `recovered`,
  `referred-to-start` — واستُبعد `intervention` و`entity-change` ووقوعات الدوائر ونقل
  الملفات التي لا تُنشئ انتقال حالة في السجل.
- رفض الصف الحاكم `Source = backfill` رُبط بكونه **ضمن الفترة الجديدة**
  (`row.EffectiveDate >= activationDate`)؛ الصف `backfill` الأقدم من التفعيل لا يُرفض
  بهذه الحجة وحدها.
- **إثر مراجعة مستقلة ثانية أعادت `BLOCK`**: المرشّح الذي دخل أو تغيّرت حالته ضمن الفترة
  الجديدة يتطلب الآن **صفًا حاكمًا حيًّا (`manual`/`system`) بتاريخ ≥ `activationDate`**؛
  صف `backfill` قديم قبل التفعيل لا يكفي ويُسجَّل فشل صريح «لا يوجد صف حاكم حيّ بتاريخ ≥
  التفعيل». يبقى تخطي الوقوعات غير الحالية (Intervention/الدوائر/EntityChange) كما هو.
- اختبارات `PostgresFact` جديدة:
  - `Verify_OldDocumentWithNonStatusOccurrenceAfterActivation_IsSkipped` (نظرية لـ3 أنواع:
    `Intervention` / `CircuitReferred` / `EntityChange`).
  - `Verify_OldBackfillRowBeforeActivation_WithNewPeriodStatusOccurrence_Fails`.
  - `Verify_OldLiveRowBeforeActivation_WithNewPeriodStatusOccurrence_Fails`.
  - `Verify_OldDocumentWithLiveNewPeriodRow_AndStatusOccurrence_Passes`.
  - `Verify_OldBackfillRowWithinNewPeriod_IsRejected`.

### M3 — سباق التزامن في التعبئة (مُغلق)

- داخل معاملة كل دفعة أصبحت تُقفل صفوف الملفات عبر
  `SELECT "Id" FROM "Documents" WHERE "Id" = ANY(@ids) ORDER BY "Id" FOR UPDATE`
  (نمط `DocumentRepository.GetByIdForUpdateAsync`، مع رفض أي مزوّد غير `Npgsql` بدل
  المسار بلا قفل).
- تحميل المستندات/الوقوعات/التدقيق/السجل الحيّ انتقل كله **داخل معاملة الدفعة بعد القفل**؛
  `dryRun` يبقى بلا معاملة ولا كتابة.

### إصلاحات CLI (مُغلقة)

- `PostgresConnectionString.Normalize` ملفوفة داخل `try` ⇒ سلسلة اتصال URI غير صالحة
  تُطبع رسالة وتُخرج الرمز `2` بدل استثناء غير مُلتقط.
- `--activation-date` العارية (أو `--activation-date=`) تُرفض برسالة ورمز `2`؛ الغياب فقط
  هو ما يستخدم اليوم المحلي.
- إخراج `--verify-only` أصبح يحمل `mode = "verify-only"` و`dryRun = null`
  و`backfill = null` بدل الإيهام بأنه dry-run. حُدِّث `docs/runbooks/statistics-backfill.md`.

## 2) البوابات المحلية

| الأمر | النتيجة |
|---|---|
| `dotnet restore backend/DocGenerator.sln --locked-mode` | نجاح |
| `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` | نجاح — 0 Warning / 0 Error |
| `Application.Tests` | Passed 1087 / Failed 0 / Skipped 1742 (Total 2829) |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Api.Tests` | Passed 956 / Failed 0 / Skipped 653 |
| `dotnet format --verify-no-changes --no-restore` | نظيف |
| `migration-watchlist-guard.mjs` | نظيف (15 هجرة) |
| `migration-safety-guard.mjs` | نظيف (15 هجرة) |
| `determinism-guard.mjs` / `secrets-guard.mjs` / `subhead-guards.mjs` | نظيفة |
| `migrations has-pending-model-changes` + فحص `datetime2` | نظيف — «No changes have been made to the model» و`pg.sql` بلا `datetime2` (15 هجرة) |

**غير مثبت محليًا:** اختبارات `PostgresFact` للخدمة (Skipped محليًا لعدم توفر PostgreSQL)
— تُثبت في بوابة `backend-postgres` عبر CI، ويشمل ذلك اختبار قفل `FOR UPDATE` واختبارات
`VerifyAsync` الجديدة. لا هجرات جديدة في هذا التصحيح (العدد يبقى 15).

**ملاحظة M3 ثانوية موثّقة:** قائمة معرفات الملفات تُلتقط قبل بدء الدفعات؛ الملفات المنشأة
أثناء التشغيل لا تدخل الجولة الحالية وتُلتقط في جولة لاحقة (الأداة idempotent).

## 3) ما زال مطلوبًا

- مراجعة مستقلة جديدة (جلسة/وكيل منفصل) مع طفرات فعلية ووسم كل ادعاء.
- خضار البوابات الست + `backend-postgres` قبل الدمج.
