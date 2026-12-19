/**
 * 208 — جسر توافق مؤقت: `openapi-typescript 7.13.0` يستورد `typescript` لواجهة
 * المحلل/الطابعة، بينما `typescript 7.x` حزمة أصلية (Native) لا تصدّر واجهة JS هذه
 * (`createSourceFile`/`createPrinter`/`factory`).
 *
 * يوجّه الاستيراد المجرّد `typescript` إلى `typescript-legacy` (6.x) في عملية توليد
 * الأنواع فقط؛ يبقى `tsc` والمشروع على TypeScript 7. يُزال الجسر عند دعم
 * `openapi-typescript` لـ TypeScript 7.
 *
 * التشغيل: ضمن `npm run generate:api` عبر
 *   node --import ./scripts/typescript-legacy-hook.mjs ./node_modules/openapi-typescript/bin/cli.js ...
 */
import { createRequire, registerHooks } from 'node:module';
import { pathToFileURL } from 'node:url';

const require = createRequire(import.meta.url);
const legacyEntry = pathToFileURL(require.resolve('typescript-legacy')).href;

registerHooks({
  resolve(specifier, context, nextResolve) {
    if (specifier === 'typescript') {
      return { url: legacyEntry, shortCircuit: true };
    }
    return nextResolve(specifier, context);
  },
});
