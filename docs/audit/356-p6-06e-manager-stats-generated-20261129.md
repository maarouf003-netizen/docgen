# `P6-06e` — إحالة `ManagerStatsDto` وفرض إلزامية مبالغ التنفيذ — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-4` فوق `master@fc5d958f`. **لا تغيير خلفي ولا هجرة.**

## 1. التغيير

- `frontend/src/types/management.ts`:
  - حُذف تعريف `ManagerStatsDto` اليدوي (56 حقلًا) واستُبدل بـ
    `components['schemas']['ManagerStatsDto']` من `api/generated.ts`.
  - النتيجة العقدية: `executedAgainstAmounts` و`depositExecutedAmounts` و
    `referredToStartCount` **مطلوبة** (تطابق `List<CurrencyAmountDto>` و`int` غير
    القابلين للفراغ في `StatsDtos.cs`)، بدل `?` في التعريف اليدوي السابق.
  - حُذف `import AppealsStatsDto` غير المستخدم (النوع المولَّد يحمل `appeals`).
- `StatsCards.tsx`: أُزيل `?.` عن المصفوفتين المطلوبتين في العرض والتحذير
  («تتضمن عملات غير معروفة»)، فأصبح أي غياب حقل خطأ أنواع لا عرضًا صامتًا.
- حُدّثت 5 بذور اختبار (`StatsCards`/`ManagerStatsSection`/`LawyerStats`/
  `Dashboard`/`StatsPage`) بإضافة الحقول المطلوبة.
- `management.contract.test.ts` جديد: `expectTypeOf` يثبت أن كلا الحقلين
  `CurrencyAmountDto[]` غير `undefined`؛ أي رجوع إلى `?` يُفشل `tsc -b`.

## 2. التحقق

| الادعاء | الوسم | الدليل |
|---|---|---|
| النوع المولَّد يطابق الخلفية حقلًا بحقل | مثبت | `generate:api` + `git diff --exit-code` ⇒ لا انحراف |
| `tsc -b` بلا أخطاء | مثبت | نجح بعد تحديث البذور |
| اختبارات العرض/الإحصاءات | مثبت | 7 ملفات ⇒ **66/66** |
| كامل `vitest` | مثبت | **2001/2001** (191 ملفًا) |
| طفرة إلزامية الحقل | مثبت | جعل `depositExecutedAmounts?:` في المولَّد ⇒ `tsc` فشل في `StatsCards` + حارس العقد، ثم أُعيد |

## 3. الحكم

**APPROVE** — إحالة كاملة بلا `as`/`any`، والحقلان صارا مطلوبين ومثبتين بحارس نوعي.
`DocumentResponse` يبقى خارج النطاق (قرار nullability مستقل)، والأنواع بلا مخططات تبقى يدوية.
