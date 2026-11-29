# `P6-06d` — أنواع إحصاءات مولَّدة — 2026-11-29

> **لقطة مؤرخة** — **الأساس:** `980ada12`. **الالتزام:** `2330fd33`.

## 1. التغيير

- `frontend/src/types/management.ts`: استُبدلت التعريفات اليدوية لـ:
  `MonthlyStatDto`، `BranchSummaryDto`، `CurrencyAmountDto` بأنواع مولَّدة
  `components['schemas'][…]` من `frontend/src/api/generated.ts`.
- الحقول والأنواع متطابقة (أعداد `int32`/`double`، نصوص غير قابلة للفراغ)؛ لا تغيير
  في `StatsPeriod` أو بقية الأنواع اليدوية.

## 2. التحقق

- `npm run generate:api` ثم `git diff --exit-code -- src/api/generated.ts`: لا انحراف.
- `tsc -b` نظيف، `oxlint` نظيف، `StatsPage`/`Dashboard` **30/30**.
- `M1` (إحالة `MonthlyStatDto` إلى `BranchSummaryDto`): **قُتلت** (`tsc` فشل بـ**36 خطأ
  في 6 ملفات**، منها 26 في `dashboardFormat`)، ثم استُعيد الملف وبصمته مطابقة.

## 3. نقد ذاتي (المراجعة النقدية الأولى)

- `BranchSummaryDto` بلا مستهلك حالي (كان ميتًا قبل الإحالة أيضًا)؛ `CurrencyAmountDto`
  مستهلك فعليًا. الإحالة تمنع الانحراف مستقبلًا لكنها لا تُثبت استهلاك `BranchSummaryDto`.
- الاعتماد على `generated.ts` يعني أن أي إعادة توليد تُغيّر النوع تحت `tsc` (وهذا مقصود،
  والحارس يفشل عند الانحراف).
- `ManagerStatsDto.executedAgainstAmounts?`/`depositExecutedAmounts?` اختياريتان في النوع
  اليدوي بينما العقد يفرضهما؛ انحراف قائم خارج نطاق هذه الشريحة.

## 4. المراجعة المستقلة

`APPROVE WITH FOLLOW-UP` (جلسة مستقلة، نسخة أرشيفية، مطابقة هاش):
- الحقول/الأنواع/الإلزامية الثلاثة مطابقة للعقد (كود الخلفية + لقطة `OpenAPI` + المولَّد).
- `tsc -b` و`vite build` و`oxlint` خضراء، و`StatsPage`/`Dashboard`/`dashboardFormat` **45/45**.
- `npm run generate:api` لا يُنتج فرقًا (blob مطابق).
- **متابعة:** حسم `BranchSummaryDto` الميت (استخدام أو حذف)، وإحالة `ManagerStatsDto`
  وتصحيح إلزامية حقلي المبالغ، وتحديث تعليق «أخرى» (نُفّذ هنا).

## 5. المتبقي

- `BranchSummaryDto` بلا مستهلك حالي (alias ميت) — يُحسم بحذف أو بربط `/api/branches/summary`
  بواجهة فعلية؛ `CurrencyAmountDto` **مستهلك** (8 مواضع + `CurrencyAmountList`).
- `DocumentResponse` الكبير ما زال يدويًا (قرار nullability، `P6-06`).
