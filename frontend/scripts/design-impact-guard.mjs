#!/usr/bin/env node
/**
 * أداة أثر التصميم الإلزامية — `docs/design/plans/20261219-monochrome-icons.md`.
 *
 * أي تغيير في ملفات الواجهة (`frontend/src` بامتداد `.ts`/`.tsx`/`.css` غير الاختبارات،
 * و`frontend/index.html`) يجب أن يرافقه في **نفس التغيير** تحديث/إضافة ملف أثر
 * تحت `docs/design/impacts/` يحتوي الأقسام الإلزامية الأربعة:
 *   - `## النطاق`
 *   - `## الشاشات`
 *   - `## التحقق والقياسات`
 *   - `## التراجع`
 *
 * مقارنة التغيير تتم ضد `--base <ref>` (أو `DESIGN_IMPACT_BASE`)، وتشمل:
 * التغييرات الملتزمة على الفرع (`base...HEAD`) + فروقات سلة العمل + الملفات
 * غير المتعقَّبة. الاختبارات وحدها ليست تغيير واجهة.
 */
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const REQUIRED_SECTIONS = Object.freeze([
  '## النطاق',
  '## الشاشات',
  '## التحقق والقياسات',
  '## التراجع',
]);

/** هل الملف تغيير واجهة يستلزم ملف أثر؟ (ملفات الاختبار مستثناة) */
export function isUiFile(filePath) {
  const normalized = filePath.replace(/\\/g, '/').replace(/^\.\//, '');
  if (normalized === 'frontend/index.html') return true;
  if (!normalized.startsWith('frontend/src/')) return false;
  if (/\.(test|spec)\.(ts|tsx)$/.test(normalized)) return false;
  return /\.(ts|tsx|css)$/.test(normalized);
}

/** هل المسار ملف أثر تصميم معتمد؟ */
export function isImpactDoc(filePath) {
  return /^docs\/design\/impacts\/[^/]+\.md$/.test(filePath.replace(/\\/g, '/').replace(/^\.\//, ''));
}

/**
 * تقييم الأثر (دالة نقية للاختبار الذاتي).
 * @param {{ changedFiles: string[], impactDocs: Array<{path: string, text: string}> }} input
 * @returns {{ errors: string[], uiFiles: string[] }}
 */
export function evaluateImpact({ changedFiles, impactDocs }) {
  const normalized = [...new Set(changedFiles.map((file) => file.replace(/\\/g, '/').replace(/^\.\//, '')))];
  const uiFiles = normalized.filter(isUiFile);
  const errors = [];
  if (uiFiles.length === 0) return { errors, uiFiles };

  const changedDocs = impactDocs.filter((doc) => normalized.includes(doc.path));
  if (changedDocs.length === 0) {
    errors.push(
      `تغيير الواجهة (${uiFiles.length} ملفًا) يتطلب تحديث/إضافة ملف أثر تحت docs/design/impacts/ في نفس التغيير.`,
    );
    return { errors, uiFiles };
  }

  const complete = changedDocs.some((doc) =>
    REQUIRED_SECTIONS.every((section) =>
      new RegExp(`^${section.replace(/[.*+?^${}()|[\\]\\\\]/g, '\\\\$&')}(?:\\s|$)`, 'm').test(doc.text ?? ''),
    ),
  );
  if (!complete) {
    errors.push(
      `ملف أثر التصميم ناقص: يجب أن يحتوي الأقسام ${REQUIRED_SECTIONS.join(' / ')}.`,
    );
  }
  return { errors, uiFiles };
}

function git(args, cwd) {
  return execFileSync('git', args, { cwd, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] })
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
}

function tryGit(args, cwd) {
  try {
    return git(args, cwd);
  } catch {
    return null;
  }
}

function resolveBase(explicitBase, cwd) {
  const candidates = [explicitBase, process.env.DESIGN_IMPACT_BASE, 'origin/master', 'master'].filter(Boolean);
  for (const candidate of candidates) {
    const sha = tryGit(['rev-parse', '--verify', '--quiet', `${candidate}^{commit}`], cwd);
    if (sha && sha.length > 0) {
      const mergeBase = tryGit(['merge-base', 'HEAD', candidate], cwd);
      if (mergeBase && mergeBase.length > 0) return mergeBase[0];
      return sha[0];
    }
  }
  return null;
}

function collectChangedFiles(cwd, base) {
  const changed = new Set();
  if (base) {
    for (const file of tryGit(['diff', '--name-only', `${base}...HEAD`], cwd) ?? []) changed.add(file);
  }
  for (const file of tryGit(['diff', '--name-only', 'HEAD'], cwd) ?? []) changed.add(file);
  for (const file of tryGit(['ls-files', '--others', '--exclude-standard'], cwd) ?? []) changed.add(file);
  return [...changed];
}

function selfTest() {
  const fullDoc = `${REQUIRED_SECTIONS.join('\n')}\n`;
  const cases = [
    {
      name: 'تغيير اختبار فقط لا يستلزم ملف أثر',
      input: { changedFiles: ['frontend/src/pages/DocumentsList.test.tsx', 'docs/design/plans/x.md'], impactDocs: [] },
      expected: [],
    },
    {
      name: 'تغيير واجهة بلا ملف أثر مرفوض',
      input: { changedFiles: ['frontend/src/pages/Dashboard.tsx'], impactDocs: [] },
      expected: [
        'تغيير الواجهة (1 ملفًا) يتطلب تحديث/إضافة ملف أثر تحت docs/design/impacts/ في نفس التغيير.',
      ],
    },
    {
      name: 'تغيير index.css يستلزم ملف أثر',
      input: { changedFiles: ['frontend/src/index.css'], impactDocs: [] },
      expected: [
        'تغيير الواجهة (1 ملفًا) يتطلب تحديث/إضافة ملف أثر تحت docs/design/impacts/ في نفس التغيير.',
      ],
    },
    {
      name: 'تغيير واجهة مع ملف أثر كامل مقبول',
      input: {
        changedFiles: ['frontend/src/pages/Dashboard.tsx', 'docs/design/impacts/20261219-x.md'],
        impactDocs: [{ path: 'docs/design/impacts/20261219-x.md', text: fullDoc }],
      },
      expected: [],
    },
    {
      name: 'ملف أثر ناقص الأقسام مرفوض',
      input: {
        changedFiles: ['frontend/src/index.css', 'docs/design/impacts/20261219-x.md'],
        impactDocs: [{ path: 'docs/design/impacts/20261219-x.md', text: '## النطاق\n' }],
      },
      expected: [
        'ملف أثر التصميم ناقص: يجب أن يحتوي الأقسام ## النطاق / ## الشاشات / ## التحقق والقياسات / ## التراجع.',
      ],
    },
    {
      name: 'ملف أثر غير محدَّث في التغيير لا يُحتسب',
      input: {
        changedFiles: ['frontend/src/index.css'],
        impactDocs: [{ path: 'docs/design/impacts/20261219-old.md', text: fullDoc }],
      },
      expected: [
        'تغيير الواجهة (1 ملفًا) يتطلب تحديث/إضافة ملف أثر تحت docs/design/impacts/ في نفس التغيير.',
      ],
    },
  ];

  let failures = 0;
  for (const testCase of cases) {
    const { errors } = evaluateImpact(testCase.input);
    if (JSON.stringify(errors) === JSON.stringify(testCase.expected)) {
      console.log(`✓ ${testCase.name}`);
    } else {
      failures += 1;
      console.error(`✗ ${testCase.name}`);
      console.error(`  المتوقع: ${JSON.stringify(testCase.expected)}`);
      console.error(`  الفعلي:  ${JSON.stringify(errors)}`);
    }
  }
  if (failures > 0) {
    console.error(`design-impact-guard self-test: ${failures} فشل.`);
    process.exit(1);
  }
  console.log(`design-impact-guard self-test: ${cases.length} حالة ناجحة.`);
}

function main() {
  const cwd = resolve(fileURLToPath(new URL('../..', import.meta.url)));
  const baseArgIndex = process.argv.indexOf('--base');
  const explicitBase = baseArgIndex >= 0 ? process.argv[baseArgIndex + 1] : undefined;
  const base = resolveBase(explicitBase, cwd);
  if (!base) {
    console.error('design-impact-guard: تعذّر تحديد مرجع الأساس (مرّر --base <ref> أو اضبط DESIGN_IMPACT_BASE).');
    process.exit(1);
  }
  const changedFiles = collectChangedFiles(cwd, base);
  const impactDocs = changedFiles
    .filter(isImpactDoc)
    .map((path) => ({ path, text: existsSync(resolve(cwd, path)) ? readFileSync(resolve(cwd, path), 'utf8') : '' }));
  const { errors, uiFiles } = evaluateImpact({ changedFiles, impactDocs });
  if (errors.length > 0) {
    console.error('design-impact-guard: فشل.');
    for (const error of errors) console.error(`  - ${error}`);
    process.exit(1);
  }
  console.log(
    uiFiles.length === 0
      ? 'design-impact-guard: ناجح — لا تغيير واجهة في هذا الفرق.'
      : `design-impact-guard: ناجح — ${uiFiles.length} ملف واجهة معه ملف أثر تصميم محدَّث.`,
  );
}

if (process.argv[1] !== undefined && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  if (process.argv.includes('--self-test')) selfTest();
  else main();
}
