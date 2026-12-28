# أثر التصميم — تنظيف تعليق قديم في `documentFormConstants.ts` — 2026-12-27

- **التاريخ:** 2026-12-27
- **الفرع:** `feature/word-template-seizure`
- **المرجع:** `docs/audit/492-seizure-template-restructure-20261227.md`
- **الحالة:** منفّذ — تعديل تعليق فقط دون أي أثر تخطيطي/بصري

## النطاق

- `frontend/src/components/form/documentFormConstants.ts`: إزالة عبارة «(وقد يستلزم تحديث قالب
  `Seizure.docx` إن تجاوز 50)» من تعليق `MAX_GUARANTORS` لأن قالب `004` أُعيد بناؤه ولم يعد يحوي
  صفوفًا مرقّمة حتى السقف؛ لا تغيير في أي قيمة أو منطق (`MAX_GUARANTORS = 49`,
  `MAX_TOTAL_DEBTORS = 50`).
- تعديل تعليقات مرافقة في الخلفية (`PartyLimitsCatalog.cs`, `DocumentContextBuilder.Context.cs`)
  وتحديث قالب `004` واختباراته ووثائقه وفق `docs/audit/492-seizure-template-restructure-20261227.md`.

## الشاشات

- لا تغيير على أي شاشة (سطح مكتب أو جوال): الملف المعدّل في الواجهة يحوي ثوابت وتعليقات فقط، ولم
  تتغير أي قيمة أو نص معروض أو تخطيط أو نمط.
- لا حاجة لنقاط كسر جديدة أو تعديل mobile-first؛ السلوك المرئي مطابق تمامًا لما قبل التغيير.

## التحقق والقياسات

- `git diff -- frontend/src/components/form/documentFormConstants.ts` — سطر تعليق واحد فقط.
- `npx oxlint src scripts` — رمز خروج `0` (تحذيرات قائمة سابقة فقط).
- `npx tsc -b` — رمز خروج `0`.
- `npx vitest run` — `227` ملف اختبار ناجح، `2528` اختبارًا ناجحًا.
- `npm run build` — نجح البناء (`built in 1.69s`).
- `node frontend/scripts/design-impact-guard.mjs` — أخضر بعد إضافة هذا الملف.
- `node frontend/scripts/design-guard.mjs` و`node frontend/scripts/module-size-guard.mjs` و
  `node frontend/scripts/a11y-guard.mjs` — تُشغَّل ضمن بوابة `guards` على CI.
- لا لقطات Playwright جديدة: لا تغيير بصري.

## التراجع

- إعادة عبارة التعليق القديمة في `frontend/src/components/form/documentFormConstants.ts` وحذف هذا
  الملف؛ لا أثر وظيفي على أي مسار.
