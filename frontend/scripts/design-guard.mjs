#!/usr/bin/env node
/**
 * حارس الهوية الأحادية (ratchet) — `20261219-monochrome-icons`.
 *
 * القرار المعتمد (وثيقة الخطة في `docs/design/plans/20261219-monochrome-icons.md`):
 *  - الأيقونات أحادية لا تحمل لونًا (ترث `currentColor`) والحاويات محايدة.
 *  - قنوات اللون المسموحة في كلاسات Tailwind: محايد (`gray`/`slate`/`white`/`black`)
 *    + توكنات الدلالة (`brand`/`danger`/`warning`) فقط.
 *  - لا ألوان ساكنة داخل `<svg>` (إلا `none`/`currentColor`) ولا ألوان اعتباطية `[#...]`.
 *  - لا إيموجي تصويرية في الواجهة (الرموز الطباعية الأحادية مثل `✓ ✗ ✕` مسموحة).
 *
 * خط الأساس الرقمي في `design-guard-baseline.json` يتناقص فقط: أي زيادة في عدد
 * المخالفات لملف/قاعدة تفشل الحارس، وتُحدَّث القيم بالنقصان عبر `--update-baseline`.
 * الاستثناءات الرسمية (شعار/مخططات/مطبوعات) تُسجَّل هنا بملفات محددة مع تعليل.
 */
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { stripComments } from './a11y-guard.mjs';

/** العائلات اللونية المعروفة في Tailwind + توكنات الدلالة الثلاثة. */
const KNOWN_HUES = [
  'slate', 'gray', 'zinc', 'neutral', 'stone',
  'red', 'orange', 'amber', 'yellow', 'lime', 'green', 'emerald', 'teal', 'cyan',
  'sky', 'blue', 'indigo', 'violet', 'purple', 'fuchsia', 'pink', 'rose',
  'brand', 'danger', 'warning',
  'official-hover', 'official', 'flag-green', 'flag-red',
];

/** العائلات المسموحة صراحةً: المحايد + توكنات الدلالة + التوكنات المؤسسية الموثقة. */
export const ALLOWED_HUES = new Set([
  'slate', 'gray', 'zinc', 'neutral', 'stone', 'white', 'black',
  'brand', 'danger', 'warning',
  'official', 'official-hover', 'flag-green', 'flag-red',
]);

/** بادئات أدوات اللون: العامة + الاتجاهية (`border-r-*`, `divide-x-*`...) لئلا تُفلت. */
const COLOR_UTILITY_PREFIXES = [
  'bg',
  'text',
  'border-t', 'border-b', 'border-l', 'border-r', 'border-s', 'border-e', 'border-x', 'border-y', 'border',
  'ring-offset', 'ring',
  'from', 'to', 'via', 'fill', 'stroke',
  'divide-x', 'divide-y', 'divide',
  'outline', 'accent', 'caret', 'decoration', 'placeholder', 'shadow',
];

const COLOR_UTILITY = new RegExp(
  '(?<![A-Za-z0-9_-])(?:[a-z0-9-]+:)*' +
    '(?:' + COLOR_UTILITY_PREFIXES.join('|') + ')-' +
    '(' + KNOWN_HUES.join('|') + ')' +
    '(?:-\\d{1,3})?(?:\\/\\d+)?(?![A-Za-z0-9_-])',
  'g',
);

const ARBITRARY_COLOR = new RegExp(
  '(?<![A-Za-z0-9_-])(?:[a-z0-9-]+:)*' +
    '(?:' + COLOR_UTILITY_PREFIXES.join('|') + ')-' +
    '\\[(?:[^\\]]*?)(?:#[0-9A-Fa-f]{3,8}|rgba?\\(|hsla?\\(|oklch\\(|color-mix\\()[^\\]]*\\]',
  'g',
);

const SVG_BLOCK = /<svg\b[\s\S]*?<\/svg>/g;
const SVG_STATIC_COLOR = /\b(?:fill|stroke)\s*=\s*["']([^"']+)["']/g;
const SVG_ALLOWED_VALUES = new Set(['none', 'currentColor']);

/**
 * الإيموجي التصويرية: الكتل التصويرية + نطاق Dingbats كاملًا (`2700–27BF`)
 * + محدِّد العرض `U+FE0F`، مع استثناء الرموز الطباعية الأحادية المسموحة صراحةً
 * (`✓ ✔ ✕ ✖ ✗ ✘`) داخل النص.
 */
const EMOJI_CANDIDATE =
  /[\u{1F000}-\u{1FAFF}\u{2600}-\u{26FF}\u{2B00}-\u{2BFF}\u{2700}-\u{27BF}\u{FE0F}]/gu;
export const ALLOWED_TEXT_SYMBOLS = new Set(['✓', '✔', '✕', '✖', '✗', '✘']);

/**
 * الاستثناءات الرسمية: ملف محدد + قاعدة محددة + تعليل مكتوب (لا مجلدات).
 * تُستخدم للشعار/المخططات/المطبوعات فقط.
 */
export const EXEMPTIONS = Object.freeze([]);

/** ملفات المصدر الواجهية المقيسة (بلا اختبارات ولا الملف المولَّد). */
export function isMeasuredSource(relativePath) {
  const normalized = relativePath.split(sep).join('/');
  if (normalized.endsWith('.d.ts')) return false;
  if (/\.(test|spec)\.(ts|tsx)$/.test(normalized)) return false;
  if (normalized === 'src/api/generated.ts') return false;
  return /\.(ts|tsx)$/.test(normalized);
}

function lineOf(text, index) {
  return text.slice(0, index).split('\n').length;
}

/**
 * تقييم نصوص الملفات (دالة نقية للاختبار الذاتي).
 * @param {{ files: Array<{path: string, text: string}>, baseline?: Record<string, number>, exemptions?: ReadonlyArray<{file: string, rule: string, reason: string}> }} input
 * @returns {{ errors: string[], counts: Record<string, number>, samples: string[], remaining: number }}
 */
export function evaluate({ files, baseline = {}, exemptions = EXEMPTIONS }) {
  const errors = [];
  const counts = {};
  const samples = [];

  for (const file of files) {
    const path = file.path.split(sep).join('/');
    const exemptRules = new Set(
      exemptions.filter((item) => item.file === path).map((item) => item.rule),
    );
    const text = stripComments(file.text);
    const perRule = { 'color-hue': [], 'color-arbitrary': [], 'svg-color': [], emoji: [] };

    let match;
    COLOR_UTILITY.lastIndex = 0;
    while ((match = COLOR_UTILITY.exec(text)) !== null) {
      if (!ALLOWED_HUES.has(match[1])) perRule['color-hue'].push({ at: match.index, text: match[0] });
    }
    ARBITRARY_COLOR.lastIndex = 0;
    while ((match = ARBITRARY_COLOR.exec(text)) !== null) {
      perRule['color-arbitrary'].push({ at: match.index, text: match[0] });
    }
    SVG_BLOCK.lastIndex = 0;
    while ((match = SVG_BLOCK.exec(text)) !== null) {
      const blockStart = match.index;
      SVG_STATIC_COLOR.lastIndex = 0;
      let attr;
      while ((attr = SVG_STATIC_COLOR.exec(match[0])) !== null) {
        if (!SVG_ALLOWED_VALUES.has(attr[1].trim())) {
          perRule['svg-color'].push({ at: blockStart + attr.index, text: attr[0] });
        }
      }
    }
    EMOJI_CANDIDATE.lastIndex = 0;
    while ((match = EMOJI_CANDIDATE.exec(text)) !== null) {
      if (ALLOWED_TEXT_SYMBOLS.has(match[0])) continue;
      perRule.emoji.push({ at: match.index, text: match[0] });
    }

    for (const rule of Object.keys(perRule)) {
      if (exemptRules.has(rule) || exemptRules.has('*')) continue;
      const found = perRule[rule];
      if (found.length === 0) continue;
      const key = `${path}|${rule}`;
      counts[key] = found.length;
      const allowed = baseline[key] ?? 0;
      if (found.length > allowed) {
        const first = found[0];
        errors.push(
          `${path}:${lineOf(text, first.at)} — ${rule}: ${found.length} > خط الأساس ${allowed} (${first.text.trim()})`,
        );
      }
      for (const item of found.slice(0, 3)) {
        samples.push(`${path}:${lineOf(text, item.at)} [${rule}] ${item.text.trim()}`);
      }
    }
  }

  const remaining = Object.values(counts).reduce((sum, value) => sum + value, 0);
  return { errors, counts, samples, remaining };
}

function collectFiles(srcDir) {
  const files = [];
  const walk = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const full = join(dir, entry.name);
      if (entry.isDirectory()) {
        walk(full);
        continue;
      }
      const rel = relative(join(srcDir, '..'), full);
      if (!isMeasuredSource(rel)) continue;
      files.push({ path: rel.split(sep).join('/'), text: readFileSync(full, 'utf8') });
    }
  };
  walk(srcDir);
  return files;
}

function selfTest() {
  // تُبنى أسماء أصناف CSS في زمن التشغيل كي لا يلتقطها ماسح Tailwind من نصوص
  // الاختبار الذاتي فيولّد CSS لعائلات محظورة (اكتشاف المراجعة المستقلة).
  const k = (...parts) => parts.join('-');
  const cls = (...tokens) => tokens.join(' ');
  const div = (className) => `<div className="${className}" />`;
  const cases = [
    {
      name: 'محايد مقبول',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(cls(k('bg', 'gray', '100'), k('text', 'gray', '600'), k('border', 'slate', '200'))),
          },
        ],
      },
      expected: [],
    },
    {
      name: 'توكنات الدلالة مقبولة',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(
              cls(k('text', 'brand', '700'), k('bg', 'danger', '50'), k('ring', 'warning', '200')),
            ),
          },
        ],
      },
      expected: [],
    },
    {
      name: 'عائلة خامة مرفوضة',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(cls(k('bg', 'emerald', '600'), k('text', 'red', '700'))),
          },
        ],
      },
      expected: [`src/a.tsx:1 — color-hue: 2 > خط الأساس 0 (${k('bg', 'emerald', '600')})`],
    },
    {
      name: 'لون اتجاهي (border-r) مرفوض',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(cls(k('border-r', '4'), k('border-r', 'emerald', '600'))),
          },
        ],
      },
      expected: [`src/a.tsx:1 — color-hue: 1 > خط الأساس 0 (${k('border-r', 'emerald', '600')})`],
    },
    {
      name: 'لون اعتباطي مرفوض',
      input: {
        files: [{ path: 'src/a.tsx', text: div(k('bg', '[#fff]')) }],
      },
      expected: [`src/a.tsx:1 — color-arbitrary: 1 > خط الأساس 0 (${k('bg', '[#fff]')})`],
    },
    {
      name: 'svg ترث currentColor مقبول',
      input: { files: [{ path: 'src/a.tsx', text: '<svg fill="none" stroke="currentColor" />' }] },
      expected: [],
    },
    {
      name: 'svg بلون ساكن مرفوض',
      input: { files: [{ path: 'src/a.tsx', text: '<svg fill="#059669"><path stroke="white" /></svg>' }] },
      expected: ['src/a.tsx:1 — svg-color: 2 > خط الأساس 0 (fill="#059669")'],
    },
    {
      name: 'إيموجي تصويري مرفوض',
      input: { files: [{ path: 'src/a.tsx', text: '<button>🏡 إضافة</button>' }] },
      expected: ['src/a.tsx:1 — emoji: 1 > خط الأساس 0 (🏡)'],
    },
    {
      name: 'رمز Dingbat زخرفي مرفوض',
      input: { files: [{ path: 'src/a.tsx', text: '<span>أحب هذا ❤</span>' }] },
      expected: ['src/a.tsx:1 — emoji: 1 > خط الأساس 0 (❤)'],
    },
    {
      name: 'رموز طباعية أحادية مقبولة',
      input: { files: [{ path: 'src/a.tsx', text: '<span>✓ تم ✖ حذف ✕</span>' }] },
      expected: [],
    },
    {
      name: 'إيموجي داخل تعليق مقبول',
      input: { files: [{ path: 'src/a.tsx', text: '// ⚠️ ملاحظة توثيقية\nconst x = 1;' }] },
      expected: [],
    },
    {
      name: 'خط الأساس يسمح بالمخالفة القائمة ويمنع الزيادة',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(cls(k('bg', 'red', '100'), k('text', 'red', '700'))),
          },
        ],
        baseline: { 'src/a.tsx|color-hue': 2 },
      },
      expected: [],
    },
    {
      name: 'خط الأساس يمنع المخالفة الإضافية',
      input: {
        files: [
          {
            path: 'src/a.tsx',
            text: div(
              cls(k('bg', 'red', '100'), k('text', 'red', '700'), k('border', 'red', '200')),
            ),
          },
        ],
        baseline: { 'src/a.tsx|color-hue': 2 },
      },
      expected: [`src/a.tsx:1 — color-hue: 3 > خط الأساس 2 (${k('bg', 'red', '100')})`],
    },
    {
      name: 'الاستثناء يشمل الملف والقاعدة المحددين فقط',
      input: {
        files: [
          {
            path: 'src/chart.tsx',
            text: `<svg><path fill="#000" /></svg>${div(k('bg', 'sky', '100'))}`,
          },
        ],
        exemptions: [{ file: 'src/chart.tsx', rule: 'svg-color', reason: 'مخطط' }],
      },
      expected: [`src/chart.tsx:1 — color-hue: 1 > خط الأساس 0 (${k('bg', 'sky', '100')})`],
    },
  ];

  let failures = 0;
  for (const testCase of cases) {
    const { errors } = evaluate(testCase.input);
    const ok = JSON.stringify(errors) === JSON.stringify(testCase.expected);
    if (ok) {
      console.log(`✓ ${testCase.name}`);
    } else {
      failures += 1;
      console.error(`✗ ${testCase.name}`);
      console.error(`  المتوقع: ${JSON.stringify(testCase.expected)}`);
      console.error(`  الفعلي:  ${JSON.stringify(errors)}`);
    }
  }
  if (failures > 0) {
    console.error(`design-guard self-test: ${failures} فشل.`);
    process.exit(1);
  }
  console.log(`design-guard self-test: ${cases.length} حالة ناجحة.`);
}

function main() {
  const scriptDir = fileURLToPath(new URL('.', import.meta.url));
  const frontendDir = resolve(scriptDir, '..');
  const baselinePath = join(scriptDir, 'design-guard-baseline.json');
  const files = collectFiles(join(frontendDir, 'src'));

  if (process.argv.includes('--update-baseline')) {
    const { counts } = evaluate({ files, baseline: {}, exemptions: EXEMPTIONS });
    const sorted = Object.fromEntries(
      Object.entries(counts)
        .filter(([, count]) => count > 0)
        .sort(([a], [b]) => a.localeCompare(b)),
    );
    writeFileSync(baselinePath, `${JSON.stringify(sorted, null, 2)}\n`);
    const total = Object.values(sorted).reduce((sum, value) => sum + value, 0);
    console.log(`design-guard: حُدِّث خط الأساس (${Object.keys(sorted).length} مدخلًا، ${total} مخالفة متبقية).`);
    return;
  }

  const baseline = existsSync(baselinePath)
    ? JSON.parse(readFileSync(baselinePath, 'utf8'))
    : {};
  const { errors, samples, remaining } = evaluate({
    files,
    baseline,
    exemptions: EXEMPTIONS,
  });

  if (errors.length > 0) {
    console.error('design-guard: فشل.');
    for (const error of errors) console.error(`  - ${error}`);
    process.exit(1);
  }
  console.log(`design-guard: ناجح — ${remaining} مخالفة متبقية ضمن خط الأساس (تناقص فقط).`);
  if (remaining > 0 && process.argv.includes('--verbose')) {
    for (const sample of samples) console.log(`  · ${sample}`);
  }
}

if (process.argv.includes('--self-test')) selfTest();
else if (process.argv[1] !== undefined && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main();
}
