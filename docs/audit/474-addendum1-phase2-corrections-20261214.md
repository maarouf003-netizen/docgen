# ملحق 1 — تصحيحات المرحلة 2 بعد المراجعة المستقلة (BLOCK)

> **التاريخ:** 2026-12-14
> **الوثيقة المصحَّحة:** `docs/audit/474-statistics-phase2-independent-review-20261214.md`
> (لقطة الحكم — لا تُحرَّر).
> **الحالة:** التصحيحات منفَّذة ومختبرة محليًا؛ بانتظار إعادة المراجعة المستقلة.

## 1) إغلاق الحواجز

### B1/B2 — تحقق الفترة الجديدة (مُغلق)

- **المرشّحون** في `VerifyAsync` أصبحوا: `entryDate >= activationDate` **أو** أي صف تاريخي
  (بما فيه `backfill`) بتاريخ ≥ التفعيل، **أو** أي وقعة/تغيير تدقيق بتاريخ محلي ≥ التفعيل.
- **لا يُقبل `backfill` صفًّا حاكمًا للفترة الجديدة**: إذا كان آخر صف ≤ اليوم مصدره `backfill`
  يُسجَّل فشل صريح «لا إثبات أن الكاتب الحيّ يسجّل هذه الفترة».
- مخطط التعبئة: عند غياب التاريخ القانوني للحالة الحالية يُستخدم **آخر تاريخ معروف**
  (لا اليوم) بوسم `approximate`، حتى لا تُنشأ أحداث وهمية بتاريخ التفعيل للملفات القديمة.
- اختبارات PostgresFact جديدة: `Verify_NewPeriod_PassesWithLiveHistory`،
  `Verify_NewPeriod_FailsWhenGoverningRowIsBackfillOnly`،
  `Verify_OldDocumentChangedAfterActivation_IsChecked` (حالتان)، و`Verify_FailsOnBucketOnlyMismatch`.

### M1 — dedupe بالتاريخ (مُغلق)

- `occurrenceTargets` أصبح خريطة `(TargetKey → List<DateOnly>)`، ولا يُسقط تغيير التدقيق إلا
  إذا طابق وقعة بنفس الهدف **خلال يوم واحد**؛ وإلا يُضاف كحدث مستقل.
- اختبار `Dedupe_SameTargetFarDate_KeepsAuditEvent` يثبت بقاء حدث التدقيق بعد انتقال وسيط،
  ويُقتل الطفرة القديمة (عدّاد بلا تاريخ).

### M2 — Forcible بلا نوع فرعي (مُغلق)

- لا افتراض صامت «منفذ كاملا»: إن غاب `execSubStatus` من التفاصيل تُستنتج من الحالة الحالية
  إن كانت جبرية (جزئي/كامل)، وإلا يُوسم `غير معروف` وتُصنَّف السلّة `Unknown`.
- اختبار `ForcibleWithoutSubStatus_DoesNotAssumeFullyExecuted` + `AuditExecSubStatus_IsApplied`.

### M3 — سباق التزامن (مُغلق)

- إعادة فحص `liveDocs` انتقلت **داخل معاملة الدفعة** قبل الحذف/الإدراج؛ التخطيط والكتابة
  في نفس المعاملة لكل دفعة (مع `dryRun` منفصل بلا كتابة).

### M4 — اختبارات إضافية (مُغلق محليًا)

- `UnknownStatus_IsClassifiedUnknown_NotCirculating`، `EventBeforeEntry_IsClampedToEntryApproximate`،
  `ForcibleWithoutSubStatus_DoesNotAssumeFullyExecuted`، `AuditExecSubStatus_IsApplied`،
  `Dedupe_SameTargetFarDate_KeepsAuditEvent`، `DelegationTarget_Executed_BaseAtCreation…`
  (بتاريخ قيد مختلف عن `CreatedAt`)، `NonDraftRegisteredLater_IsBestEffortSingleCirculatingAtEntry`.
- `Verify_FailsOnBucketOnlyMismatch` يفصل السلّة عن الحالات الخام.

### MINOR

- **CLI:** تاريخ التفعيل غير الصالح يُلتقط برسالة وexit 2؛ `--connection` الفارغة ترجع للبيئة؛
  الجمع بين `--apply` و`--verify-only` يُرفض بـexit 2.
- **صف Draft الأول:** `FromBucket = null` عبر `IsInitial` (مطابقة كاتب المرحلة 1).
- **المسودة-ثم-القيد:** موثّقة كـbest-effort (لا اثر لوجود مسودة سابقة بلا سجل).
- **`Resolved = Recovered`:** يبقى approximate (لا تاريخ قانوني متاح) — موثّق.
- **الأداء:** أداة صيانة بدفعات للتعبئة؛ التحقق يحمّل المستندات (موثّق كحد مقبول).

## 2) البوابات بعد التصحيح

| الأمر | النتيجة |
|---|---|
| `restore --locked-mode` / `build` | نجاح / 0 Warning |
| `Application.Tests` | Passed 1083 / Failed 0 / Skipped 1737 |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Api.Tests` | Passed 956 / Failed 0 / Skipped 653 |
| `format --verify-no-changes` | نظيف |
| حراس الهجرة | نظيفة (15 هجرة) |

**غير مثبت محليًا:** اختبارات `PostgresFact` للخدمة (تتطلب `backend-postgres`).
