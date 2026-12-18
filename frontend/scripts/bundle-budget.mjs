/**
 * P6-05 — حارس ميزانية حزمة الواجهة.
 *
 * يقرأ `frontend/dist/bundle-report.json` (يُولّده `vite.config.ts` أثناء البناء)
 * ويفشل إذا تجاوزت الحزمة السقوف المعتمدة. الأرقام **بايت خام** قبل gzip (كما في
 * تقرير Vite)، ولا تُقاس أثناء `render` ولا تعتمد على الشبكة.
 *
 * التشغيل: `npm run budget` بعد `npm run build`.
 */
import { readFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(import.meta.dirname, '..');
const REPORT = join(ROOT, 'dist', 'bundle-report.json');

/** السقوف المعتمدة (بايت). تُرفع فقط بتغيير موثّق في `docs/audit/`. */
const BUDGETS = {
  totalBytes: 2_000_000,
  maxChunkBytes: 460_000,
  entryBytes: 300_000,
};

/**
 * تقييم تقرير الحزمة مقابل السقوف — مفصولة عن قراءة الملف كي تختبرها `--self-test`
 * بلا حاجة إلى `dist` مبني.
 */
function evaluateBudget(report, budgets = BUDGETS) {
  if (!report || !Array.isArray(report.files) || report.files.length === 0) {
    return { ok: false, summary: null, failures: ['تقرير الحزمة فارغ أو غير صالح.'] };
  }

  const invalid = report.files.filter((item) => {
    if (!item || typeof item.file !== 'string' || typeof item.bytes !== 'number') return true;
    return !Number.isFinite(item.bytes) || item.bytes < 0;
  });
  if (invalid.length > 0) {
    return {
      ok: false,
      summary: null,
      failures: [`تقرير الحزمة يحوي ${invalid.length} ملفًا بقيمة bytes غير صالحة.`],
    };
  }

  const jsFiles = report.files.filter((f) => f.file.endsWith('.js'));
  if (jsFiles.length === 0) {
    return { ok: false, summary: null, failures: ['لا ملفات JS في التقرير.'] };
  }

  const total = jsFiles.reduce((sum, f) => sum + f.bytes, 0);
  const largest = [...jsFiles].sort((a, b) => b.bytes - a.bytes)[0];
  const entry = jsFiles.find((f) => /^assets\/index-[^/]+\.js$/.test(f.file));

  const failures = [];
  if (!entry) {
    failures.push('حزمة الدخول assets/index-*.js غير موجودة في التقرير');
  }
  if (total > budgets.totalBytes) {
    failures.push(`الإجمالي ${total} > ${budgets.totalBytes} بايت`);
  }
  if (largest.bytes > budgets.maxChunkBytes) {
    failures.push(`أكبر حزمة ${largest.file} = ${largest.bytes} > ${budgets.maxChunkBytes} بايت`);
  }
  if (entry && entry.bytes > budgets.entryBytes) {
    failures.push(`حزمة الدخول ${entry.file} = ${entry.bytes} > ${budgets.entryBytes} بايت`);
  }

  const summary =
    `bundle-budget: JS=${jsFiles.length} · إجمالي=${(total / 1024).toFixed(1)}kB` +
    ` · أكبر=${largest.file} ${(largest.bytes / 1024).toFixed(1)}kB` +
    (entry ? ` · دخول=${(entry.bytes / 1024).toFixed(1)}kB` : '');

  return { ok: failures.length === 0, summary, failures };
}

function runSelfTest() {
  const file = (name, bytes) => ({ file: name, bytes, type: 'chunk' });
  const cases = [
    {
      name: 'تقرير سليم ضمن الميزانية',
      report: { files: [file('assets/index-a.js', 1000), file('assets/page-b.js', 2000)] },
      expectOk: true,
    },
    { name: 'تقرير فارغ', report: { files: [] }, expectOk: false, match: 'فارغ' },
    { name: 'تقرير null', report: null, expectOk: false, match: 'فارغ' },
    {
      name: 'غياب حزمة الدخول index-*.js',
      report: { files: [file('assets/app-a.js', 1000)] },
      expectOk: false,
      match: 'حزمة الدخول',
    },
    {
      name: 'قيمة bytes نصية',
      report: { files: [file('assets/index-a.js', '1000')] },
      expectOk: false,
      match: 'bytes',
    },
    {
      name: 'قيمة bytes سالبة',
      report: { files: [file('assets/index-a.js', -1)] },
      expectOk: false,
      match: 'bytes',
    },
    {
      name: 'قيمة bytes غير منتهية',
      report: { files: [file('assets/index-a.js', Number.POSITIVE_INFINITY)] },
      expectOk: false,
      match: 'bytes',
    },
    {
      name: 'لا ملفات JS',
      report: { files: [{ file: 'assets/index.css', bytes: 10, type: 'asset' }] },
      expectOk: false,
      match: 'لا ملفات JS',
    },
    {
      name: 'تجاوز حزمة الدخول',
      report: { files: [file('assets/index-a.js', 300_001)] },
      expectOk: false,
      match: 'حزمة الدخول',
    },
    {
      name: 'تجاوز أكبر حزمة',
      report: { files: [file('assets/index-a.js', 1000), file('assets/big.js', 460_001)] },
      expectOk: false,
      match: 'أكبر حزمة',
    },
    {
      name: 'تجاوز الإجمالي مع بقاء كل حزمة تحت سقفها',
      report: {
        files: [
          file('assets/index-a.js', 250_000),
          ...Array.from({ length: 8 }, (_, i) => file(`assets/chunk-${i}.js`, 220_000)),
        ],
      },
      expectOk: false,
      match: 'الإجمالي',
    },
  ];

  for (const testCase of cases) {
    const result = evaluateBudget(testCase.report);
    const matchedFailure =
      testCase.expectOk || result.failures.some((failure) => failure.includes(testCase.match));
    if (result.ok !== testCase.expectOk || !matchedFailure) {
      throw new Error(
        `bundle-budget self-test فشل: ${testCase.name} (ok=${result.ok}, failures=${result.failures.join(' | ')})`,
      );
    }
  }
  console.log(`bundle-budget self-test: نجح (${cases.length} حالات).`);
}

function run() {
  if (!existsSync(REPORT)) {
    console.error('bundle-budget: dist/bundle-report.json غير موجود — شغّل `npm run build` أولًا.');
    process.exit(1);
  }

  let report;
  try {
    report = JSON.parse(readFileSync(REPORT, 'utf8'));
  } catch {
    console.error('bundle-budget: تعذر قراءة dist/bundle-report.json (JSON غير صالح).');
    process.exit(1);
  }

  const result = evaluateBudget(report);
  if (result.summary) console.log(result.summary);
  if (!result.ok) {
    console.error(`bundle-budget: فشل الحارس:\n- ${result.failures.join('\n- ')}`);
    process.exit(1);
  }
  console.log('bundle-budget: ضمن الميزانية.');
}

if (process.argv.includes('--self-test')) {
  runSelfTest();
} else {
  run();
}
