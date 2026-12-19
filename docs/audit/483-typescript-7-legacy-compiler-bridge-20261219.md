# 483 — ترقية TypeScript إلى `7.0.2` مع جسر محلل `6.x` لتوليد الأنواع والحراس

> **التاريخ:** 2026-12-19
> **الفرع:** `chore/typescript-7-legacy-compiler` (الأساس `c03fb789`؛ التنفيذ `ea3162b1`).
> **النطاق:** `frontend/package.json`، `frontend/package-lock.json`،
> `frontend/scripts/use-effect-fetch-guard.mjs`، `frontend/scripts/typescript-legacy-hook.mjs` (جديد)،
> `frontend/scripts/typescript-legacy-hook.test.mjs` (جديد) — بلا تغيير سلوكي في الواجهة، ولا عقود
> `API`/`DTO`، ولا هجرات.
> **المراجعة المستقلة:** جلسة منفصلة بلا تعديل ملفات؛ الحكم **`APPROVE`** بعد طفرات `M1–M4`
> الناجحة في نسخ معزولة.

## 1) الخلفية والسبب الجذري

- اعتماد Dependabot `#208` يرفع `typescript` من `~6.0.2` (المثبّت `6.0.3`) إلى `~7.0.2`.
- `typescript 7.0.2` صار الحزمة الأصلية (Native/Go): تصديرها الرئيسي `.` هو `lib/version.cjs` فقط
  ولا تصدّر `createSourceFile`/`createPrinter`/`factory` (واجهة المحلل/الطابعة JS).
- `openapi-typescript 7.13.0` (الأحدث) يستورد `typescript` ويستخدم `factory`/`createSourceFile`/
  `createPrinter`؛ لذلك فشل `npm run generate:api` بـ
  `TypeError: Cannot read properties of undefined (reading 'createKeywordTypeNode')`.
- `frontend/scripts/use-effect-fetch-guard.mjs` كان يستورد `typescript` لواجهة المحلل؛ فشل في
  وظيفة `guards` بـ`TypeError: Cannot read properties of undefined (reading 'Latest')`.
- بقية خطوات `frontend` (`oxlint`، `tsc -b`، `vitest`، `build`، `budget`) نجحت على `7.0.2`.

## 2) الحل المنفَّذ

1. **`frontend/package.json`:**
   - `"typescript": "~7.0.2"` (يبقى `tsc` والمشروع على TypeScript 7).
   - `"typescript-legacy": "npm:typescript@~6.0.3"` — نسخة 6.x معزولة لتوفير واجهة المحلل/الطابعة
     في أدوات البناء فقط (المثبّت: `typescript-legacy 6.0.3`).
   - `"generate:api": "node --import ./scripts/typescript-legacy-hook.mjs ./node_modules/openapi-typescript/bin/cli.js ../docs/openapi/docgen-v1.json -o src/api/generated.ts"`.
2. **`frontend/scripts/typescript-legacy-hook.mjs` (جديد):**
   - يستخدم `module.registerHooks` (`node:module`) ويوجّه الاستيراد المجرّد `specifier === 'typescript'`
     فقط إلى `typescript-legacy` (عبر `require.resolve('typescript-legacy')` و`pathToFileURL`) في
     عملية `generate:api` فقط؛ لا يوجّه `typescript-legacy` ولا المسارات الفرعية.
   - موثّق كجسر مؤقت يُزال عند دعم `openapi-typescript` لـ TypeScript 7.
3. **`frontend/scripts/use-effect-fetch-guard.mjs`:** الاستيراد `typescript-legacy` مباشرة مع تعليق
   يوضح سبب عزل محلل TS 6؛ منطق الحارس نفسه لم يتغيّر.
4. **`frontend/scripts/typescript-legacy-hook.test.mjs` (جديد):** حالتان:
   - `typescript` الجذري هو 7.x بلا `createSourceFile`.
   - تحت الخطاف يُحلّ `typescript` إلى 6.x مع `createSourceFile`/`createPrinter`/`factory`.
5. **`frontend/package-lock.json`:** تغيّر `node_modules/typescript` `6.0.3 → 7.0.2`، وأُضيف
   `node_modules/typescript-legacy 6.0.3` و20 حزمة `@typescript/typescript-* 7.0.2` الاختيارية
   (منها `linux-x64` و`win32-x64`)؛ **لم يتغيّر إصدار أي حزمة أخرى**.

## 3) القياسات والتحقق المحلي

| البند | الأمر/المصدر | النتيجة |
|---|---|---|
| إصدار `tsc` | `node_modules/.bin/tsc --version` | `Version 7.0.2` |
| إصدارات الحزم | قراءة `package.json` للحزمتين | `typescript 7.0.2` · `typescript-legacy 6.0.3` |
| مطابقة القفل | مقارنة برمجية لكل `packages[*].version` مقابل `c03fb789` | `22` تغييرًا فقط: `2` (TS والنسخة العليا) + `20` حزم `@typescript/*` |
| القفل | `npm ci --dry-run --legacy-peer-deps` | خرج `0` |
| توليد الأنواع | `npm run generate:api` ثم `git diff --exit-code -- src/api/generated.ts` | خرج `0`؛ الحجم `299,117` بايت و`SHA-256 = B179CAE9AE9EF0C1455AACE35C89DD89D03BE608F9951173ACCC9A5BAB5F071E` (مطابق للملف المتتبَّع) |
| اختبار الخطاف | `npx vitest run scripts/typescript-legacy-hook.test.mjs` | `1` ملف / `2` اختبارًا ناجحة |
| اختبار الحارس الذاتي | `node scripts/use-effect-fetch-guard.mjs --self-test` | نظيف (`5` حالات: مباشر/دالة محلية/IIFE/دالة ملف/useCallback) |
| الحارس الفعلي | `node scripts/use-effect-fetch-guard.mjs` | نظيف — لا جلب بيانات داخل `useEffect` |
| `oxlint` | `npx oxlint src scripts` | خرج `0` (تحذيرات قائمة فقط) |
| `tsc` | `npx tsc -b` | خرج `0` |
| `vitest` كامل | `npx vitest run` | `222` ملفًا / `2404` اختبارًا ناجحة (`440.87s`) |
| البناء | `npm run build` | ناجح (`vite v8.4.4`, 541 module) |
| الميزانية | `npm run budget` | `JS=98 · إجمالي=1896.5kB · أكبر=RichTextEditor 402.7kB · دخول=59.1kB` — ضمن الميزانية |
| اختبار الميزانية الذاتي | `npm run budget:self-test` | `11` حالة ناجحة |
| حارس `CSP` | `npm run guard` | `نظيف — 101 ملفًا` |
| الحراس (subhead, determinism, migration-watchlist/safety، secrets، postgres-suite، dead-code، node-engines، module-size، a11y، cancellable، merge-marker، use-effect-fetch، migration-concurrency، observability-config، backup-scripts، e2e-safety) | الأوامر المكافئة لـ`CI` + اختباراتها الذاتية | كلها خضراء |
| تدقيق الاعتماديات | `dependency-audit.mjs --self-test` والفعلي + `npm-audit-guard.mjs --self-test` والفعلي | نظيف — لا `High`/`Critical` في `10` مشاريع؛ `0` ثغرة npm |
| سلامة الفرق | `git diff --check` | خرج `0` |

## 4) المراجعة المستقلة والطفرات

المراجع المستقل (جلسة منفصلة، قراءة فقط، ملفات/نسخ مؤقتة تحت `%TEMP%\opencode\review-ts7-*`)
تحقق من `c03fb789..ea3162b1` وأجرى الطفرات الفعلية:

| الطفرة | النتيجة الفعلية | الوسم |
|---|---|---|
| `M1` تشغيل `openapi-typescript` بدون الخطاف مع TS 7 إلى ملف مؤقت | `exit 1` — `TypeError: Cannot read properties of undefined (reading 'createKeywordTypeNode')` ولم يُنشأ الإخراج | **مثبت** |
| `M2` تغيير استيراد حارس `use-effect-fetch-guard.mjs` إلى `typescript` (TS 7) في نسخة معزولة | `exit 1` — `TypeError: Cannot read properties of undefined (reading 'Latest')` | **مثبت** |
| `M3` تعطيل توجيه الخطاف (`if (false && ...)`) | اختبار الخطاف فشل (`exit 1`، `expected '7.0.2' to match /^6\./`) وCLI فشل (`createKeywordTypeNode`) | **مثبت** |
| `M3b` `shortCircuit: false` في الخطاف | اختبار الخطاف فشل (`exit 1` — `ERR_INVALID_RETURN_PROPERTY_VALUE`) | **مثبت** |
| `M3c` إزالة `typescript-legacy` / تزييف إصدارها بـ`7.0.2` | اختبار الخطاف فشل (`exit 1` — `MODULE_NOT_FOUND` / `expected '7.0.2' to match /^6\./`) | **مثبت** |
| `M4` جعل `scanFile` يعيد `[]` / تمرير ملف مخالف مؤقت لـ`useEffect + api.get` | `--self-test` فشل (`exit 1`)، والحارس الأصلي رفض الملف (`bad.tsx:4: جلب بيانات داخل useEffect`) | **مثبت** |

- **مطابقة الإخراج:** أُنتج `299,117` بايت بتجزئة `B179CAE9…F071E` عبر CLI المربوط بالخطاف إلى ملف
  مؤقت، مطابقًا لملف `frontend/src/api/generated.ts` في الالتزام.
- **الحكم النهائي:** **`APPROVE`** بلا ملاحظات حاجزة.
- **ملاحظة مستقبلية غير حاجزة:** الجسر مؤقت بطبيعته ويُزال عند دعم `openapi-typescript` لـ TypeScript 7؛
  تعارض `peerDependencies.typescript ^5.x` قديم في `master` ولا يدخله هذا التغيير.

## 5) الهجرات

**لا هجرة جديدة.** لا تغيير على الخلفية أو قاعدة البيانات؛ عدد الهجرات المطبّقة على البيئة الحية يبقى
`15` وآخرها `AddDocumentStatusHistory`. لا يلزم تنفيذ أمر هجرة لنشر هذا التغيير.
