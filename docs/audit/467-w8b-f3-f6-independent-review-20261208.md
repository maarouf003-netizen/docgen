# `W8b` — المراجعة المستقلة لبقايا `F3`/`F6` وإغلاق المتابعة — 2026-12-08

> **النطاق:** `PR #472` (`fix/w8b-f6-idempotent-guard`، `31d3ba93`) و`PR #473`
> (`fix/w8b-f3-contract-type-normalize`، `f0fde78` + `a85f9c72`) مقابل `master` (`18645334`).
> **المرجع:** `docs/PLAN-w8b-f3-f6-remediation.md`. اللقطتان `347`/`348` **مجمّدتان** —
> لا تُحرّران؛ هذا **ملحق مؤرخ** جديد.
> **المراجع:** جلسة وكيل مستقلة (قراءة فقط + طفرات مؤقتة أُعيدت فورًا)، لم تعدّل الملفات.

## 1. الحكم

- `PR #472` (`F6`): **`APPROVE WITH FOLLOW-UP`**.
- `PR #473` (`F3`): **`APPROVE WITH FOLLOW-UP`**.

لا `BLOCK`. بنود المتابعة أُغلقت أو وُثّقت أدناه. **(المراجعة النهائية بعد إصلاح المتابعة:
كلا الـPRين `APPROVE WITH FOLLOW-UP` بلا `BLOCK`؛ البقايا المنخفضة في §4.)**

## 2. `F6` — ما أُثبت وأُصلح

**أُثبت (مثبت):** الحارس `scripts/migration-concurrency-guard.mjs` يمسك `CREATE INDEX
CONCURRENTLY` داخل `DO $EF$` لهجرة غير مُدرجة على **الأثر المولَّد الحقيقي**، ويمرّ على `W8b`
المُدرجة؛ `--self-test` = 5/5؛ **طفرة** قائمة سماح فارغة تُفشله على `W8b`؛ `ci.yml` YAML صالح
والترتيب (توليد ← حارس ← وسم `REVIEW-ONLY` ← رفع) صحيح؛ لا مساس بـ`backend/`.

**بنود المتابعة (أُغلقت):**
- `F6-1`: أُضيف فحص `suppressTransaction: true` للحارس المصدري في `migration-safety-guard.mjs`.
- `F6-4`: أُضيف `-v ON_ERROR_STOP=1` لكل أوامر `psql` الموثّقة في `RUN_GUIDE.md`.
- `--self-test` رُبط ببوابة `guards` في `ci.yml`.
- التوثيق: هذا الملحق + سطر `docs/REVIEW_DEBT.md` + تحديث `docs/CODE_HEALTH_REVIEW.md`.

## 3. `F3` — ما أُثبت وأُصلح

**أُثبت (مثبت):** `Normalize` يحفظ `null` ويشذّب Unicode؛ الطفرتان (حذف `Trim` من `Normalize`
ثم من `IsOrdinary`) قتلتا **6** و**12** اختبارًا؛ `ValidateContractType` في Create/Update قبل
المابر؛ تطبيع المابر دفاعي؛ لا تغيير لقيم قانونية («عادي»/«مصرفي»).

**بنود المتابعة (أُغلقت):**
- تطبيع نسخ الإنابة: `DocumentDelegationService.Helpers.CopyBond` يطبّع (فلا تتسرّب قيمة قديمة
  غير مطبَّعة إلى مستند مناب جديد)، مع **اختبار قاتل** في `DocumentDelegationBondNormalizationTests`
  (طفرة إزالة `Normalize` تُفشله). أُزيل تطبيع `Mirror.Sync.MirrorBondInto` لأنه **زائد** (`CopyField`
  يستخدم `DocumentText.Trimmed` أصلًا).
- توسيع نظرية `Normalize` بالأصناف الخمسة (`NBSP`/`U+2000`/`U+2028`/`\v`/`\f`).
- تصحيح تعليق `IsOrdinary` (الواجهة تُوحَّد في `F3-B`، لا «مصدر الحقيقة في الخلفية والواجهة»).
- `determinism-guard`: استخدام `TestClock` بدل `TimeProvider.System` في اختبار `PostgresFact`.

## 4. ما يبقى مؤجَّلًا صراحةً (بند مالك)

- **`F3-B`:** توحيد `DocumentContextBuilder`/الواجهة، + **استعلام تدقيق البيانات** على `Supabase`
  (صفر صفوف ⇒ آمن ومباشر؛ غير صفر ⇒ قرار مالك بتطبيع لمرة واحدة بلقطة قبل/بعد). **لا تُغلق
  خانة `W8b` نهائيًا في `REVIEW_DEBT` قبل هذا**، ولا تُطبَّع بيانات قبل القرار.

## 5. الطفرات

| الطفرة | النتيجة |
|---|---|
| قائمة سماح فارغة (`F6`) | الحارسان (`concurrency` + `safety`) يفشلان على `W8b` (`exit 1`) |
| حذف `Trim` من `Normalize` (`F3`) | 6 اختبارات تفشل |
| حذف `Trim` من `IsOrdinary` (`F3`) | 12 اختبارًا تفشل |

## 6. المراجع

- `scripts/migration-concurrency-guard.mjs` · `scripts/migration-safety-guard.mjs` ·
  `.github/workflows/ci.yml` · `RUN_GUIDE.md` · `docs/DEPLOYMENT_HANDOFF.md`.
- `backend/src/DocGenerator.Domain/Enums/ContractTypeCatalog.cs` · `DocumentValidator.cs` ·
  `DocumentUpsertMapper.cs` · `DocumentDelegationService.Helpers.cs` ·
  `DocumentDelegationService.Mirror.Sync.cs` · واختباراتها.
