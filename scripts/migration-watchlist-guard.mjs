/**
 * P7-02a — حارس قائمة هجرات النشر (الجزء الثابت من P7-02).
 *
 * يفشل إذا وُجدت هجرة في
 * `backend/src/DocGenerator.Infrastructure/Persistence/MigrationsPostgres`
 * غير مذكورة بالاسم في **كلا** الموضعين الملزِمين:
 *   1) `RUN_GUIDE.md` §9 — «هجرات بانتظار التطبيق (قائمة تراكمية)».
 *   2) `AGENTS.md` — «تذكير الهجرات المعلّقة».
 *
 * كما يتحقق (481-F1) من أن `docs/DEPLOYMENT_HANDOFF.md` يعلن العدد الفعلي للهجرات
 * وآخر هجرة مطابقة لملفات `MigrationsPostgres`، فلا يبقى عدّاد التسليم قديمًا بعد
 * إضافة هجرة جديدة.
 *
 * السبب: `AGENTS.md` ينص أن كل هجرة جديدة تُضاف إلى القائمتين **في نفس التغيير**،
 * لأن نسيان التطبيق يؤدي إلى رفض إقلاع مقصود في الإنتاج (`AutoMigrate=false`).
 * الحارس يمنع هذا النسيان بدل الاعتماد على المراجعة اليدوية.
 *
 * ما لا يغطيه (يبقى في P7-02 الكامل): مقارنة الهجرات بـ`__EFMigrationsHistory`
 * على staging — تحتاج قاعدة حقيقية ولا تُنفَّذ في CI بلا بيئة.
 *
 * التشغيل:
 *   node scripts/migration-watchlist-guard.mjs
 *   node scripts/migration-watchlist-guard.mjs --self-test
 */
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(import.meta.dirname, '..');
const MIGRATIONS_DIR = join(
  ROOT,
  'backend',
  'src',
  'DocGenerator.Infrastructure',
  'Persistence',
  'MigrationsPostgres',
);
const DEPLOYMENT_HANDOFF_FILE = 'docs/DEPLOYMENT_HANDOFF.md';

const TARGETS = [
  { file: 'RUN_GUIDE.md', heading: 'هجرات بانتظار التطبيق', level: 3 },
  { file: 'AGENTS.md', heading: 'تذكير الهجرات المعلّقة', level: 2 },
];

const HANDOFF_EXPECTED_RE =
  /المتوقع:\s*\*\*(\d+)\s+هجرة\*\*\s+في\s+`__EFMigrationsHistory`\s+\(آخرها\s+`([A-Za-z0-9_]+)`\)/g;
const HANDOFF_CHECKBOX_RE = /\[ \]\s*`__EFMigrationsHistory`\s*=\s*\*\*(\d+)\*\*/g;

/**
 * يستخرج نص قسم Markdown بعنوان يحتوي `headingFragment`، حتى أول عنوان بمستوى
 * مساوٍ أو أعلى.
 *
 * @param {string} text
 * @param {string} headingFragment
 * @param {number} level
 * @returns {string | null}
 */
function extractSection(text, headingFragment, level) {
  const lines = text.split(/\r?\n/);
  const marker = `${'#'.repeat(level)} `;
  const start = lines.findIndex((line) => line.startsWith(marker) && line.includes(headingFragment));
  if (start === -1) return null;

  let end = lines.length;
  for (let i = start + 1; i < lines.length; i += 1) {
    const heading = /^(#{1,6}) /.exec(lines[i]);
    if (heading && heading[1].length <= level) {
      end = i;
      break;
    }
  }

  return lines.slice(start, end).join('\n');
}

/** @returns {{ file: string, className: string }[]} */
function listMigrations() {
  return readdirSync(MIGRATIONS_DIR)
    .filter((name) => /^\d{14}_[A-Za-z0-9_]+\.cs$/.test(name))
    .map((name) => ({
      file: name,
      className: name.replace(/^\d{14}_/, '').replace(/\.cs$/, ''),
    }))
    .sort((left, right) => left.file.localeCompare(right.file));
}

/**
 * يتحقق من تطابق ما يعلنه `docs/DEPLOYMENT_HANDOFF.md` مع الهجرات الفعلية:
 * - سطر «المتوقع: **N هجرة** ... (آخرها `Name`)».
 * - بند القبول «[ ] `__EFMigrationsHistory` = **N**».
 *
 * @param {string} text
 * @param {{ file: string, className: string }[]} migrations
 * @returns {string[]}
 */
function validateDeploymentHandoff(text, migrations) {
  const problems = [];
  const expectedCount = migrations.length;
  const expectedLast = migrations[migrations.length - 1];

  const expectedMatches = [...text.matchAll(HANDOFF_EXPECTED_RE)];
  if (expectedMatches.length === 0) {
    problems.push(
      `${DEPLOYMENT_HANDOFF_FILE}: تعذّر العثور على سطر «المتوقع: **N هجرة** ... (آخرها \`Name\`)» — إن أُعيدت صياغته فحدّث الحارس.`,
    );
  }
  for (const match of expectedMatches) {
    const declaredCount = Number(match[1]);
    const declaredLast = match[2];
    if (declaredCount !== expectedCount) {
      problems.push(
        `${DEPLOYMENT_HANDOFF_FILE}: العدد المعلن (${declaredCount}) لا يطابق ${expectedCount} هجرة فعلية.`,
      );
    }
    if (declaredLast !== expectedLast.className) {
      problems.push(
        `${DEPLOYMENT_HANDOFF_FILE}: آخر هجرة معلنة \`${declaredLast}\` لا تطابق \`${expectedLast.className}\` (${expectedLast.file}).`,
      );
    }
  }

  const checkboxMatches = [...text.matchAll(HANDOFF_CHECKBOX_RE)];
  if (checkboxMatches.length === 0) {
    problems.push(
      `${DEPLOYMENT_HANDOFF_FILE}: تعذّر العثور على بند القبول «__EFMigrationsHistory = **N**» — إن أُعيدت صياغته فحدّث الحارس.`,
    );
  }
  for (const match of checkboxMatches) {
    const declaredCount = Number(match[1]);
    if (declaredCount !== expectedCount) {
      problems.push(
        `${DEPLOYMENT_HANDOFF_FILE}: بند القبول يعلن ${declaredCount} هجرة بينما الفعلي ${expectedCount}.`,
      );
    }
  }

  return problems;
}

function selfTest() {
  const migrations = [
    { file: '20260101000000_First.cs', className: 'First' },
    { file: '20260102000000_Second.cs', className: 'Second' },
  ];
  const valid = [
    '- المتوقع: **2 هجرة** في `__EFMigrationsHistory` (آخرها `Second`).',
    '- [ ] `__EFMigrationsHistory` = **2**، و`AutoMigrate=false` يُقلع بنجاح.',
  ].join('\n');
  const cases = [
    { name: 'ملف تسليم مطابق', text: valid, expect: 0 },
    {
      name: 'عدد الهجرات قديم (1 بدل 2)',
      text: valid.replace('**2 هجرة**', '**1 هجرة**').replace('= **2**', '= **1**'),
      expect: 2,
    },
    {
      name: 'آخر هجرة معلنة قديمة',
      text: valid.replace('(آخرها `Second`)', '(آخرها `First`)'),
      expect: 1,
    },
    {
      name: 'غياب سطر المتوقع',
      text: '- [ ] `__EFMigrationsHistory` = **2**، و`AutoMigrate=false` يُقلع بنجاح.',
      expect: 1,
    },
    {
      name: 'غياب بند القبول',
      text: '- المتوقع: **2 هجرة** في `__EFMigrationsHistory` (آخرها `Second`).',
      expect: 1,
    },
  ];

  let failed = 0;
  for (const testCase of cases) {
    const got = validateDeploymentHandoff(testCase.text, migrations).length;
    if (got !== testCase.expect) {
      console.error(`  [FAIL] ${testCase.name}: متوقع ${testCase.expect}، وُجد ${got}`);
      failed += 1;
    } else {
      console.log(`  [ok] ${testCase.name}`);
    }
  }

  if (failed > 0) {
    console.error('migration-watchlist-guard: self-test فشل.');
    process.exit(1);
  }
  console.log(`migration-watchlist-guard: self-test نظيف (${cases.length} حالات).`);
}

function runGuard() {
  const migrations = listMigrations();
  if (migrations.length === 0) {
    console.error(`migration-watchlist-guard: لم يُعثر على أي هجرة في ${MIGRATIONS_DIR}`);
    process.exit(1);
  }

  const problems = [];
  const sections = new Map();

  for (const target of TARGETS) {
    const text = readFileSync(join(ROOT, target.file), 'utf8');
    const section = extractSection(text, target.heading, target.level);

    if (section === null) {
      problems.push(
        `${target.file}: تعذّر العثور على قسم «${target.heading}» — إن أُعيدت تسمية القسم فحدّث الحارس.`,
      );
      continue;
    }

    sections.set(target.file, section);

    // المطابقة داخل بنود القائمة فقط (`- ...`)، لا في أي نص حر داخل القسم: ذكر الاسم
    // في شرح لا يُعدّ تسجيلًا للهجرة. البنود هي عقد القائمة في الملفين.
    const bulletLines = section.split(/\r?\n/).filter((line) => /^\s*[-*]\s/.test(line));

    for (const migration of migrations) {
      // الهجرة قد تُذكر باسم صنفها وحده (`P0_06_OptimisticConcurrency`) أو داخل
      // معرّفها الكامل (`20261114160957_P0_06_OptimisticConcurrency`)، فنسمح بشرطة
      // سفلية قبل الاسم ونمنع أي حرف آخر ملتصق به.
      const pattern = new RegExp(
        `(?<![A-Za-z0-9])${migration.className.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![A-Za-z0-9_])`,
      );
      if (!bulletLines.some((line) => pattern.test(line))) {
        problems.push(
          `${target.file}: الهجرة \`${migration.className}\` (${migration.file}) ليست بندًا في قسم «${target.heading}».`,
        );
      }
    }
  }

  try {
    const handoffText = readFileSync(join(ROOT, DEPLOYMENT_HANDOFF_FILE), 'utf8');
    problems.push(...validateDeploymentHandoff(handoffText, migrations));
  } catch {
    problems.push(`${DEPLOYMENT_HANDOFF_FILE}: تعذّر قراءة الملف.`);
  }

  if (problems.length > 0) {
    console.error('migration-watchlist-guard: فشل — انحراف في قوائم النشر أو ملف التسليم:');
    for (const problem of problems) {
      console.error(`  - ${problem}`);
    }
    console.error('');
    console.error(
      'أضف كل هجرة جديدة إلى RUN_GUIDE.md §9 وAGENTS.md في نفس التغيير، وحدّث عدّ الهجرات وآخرها في docs/DEPLOYMENT_HANDOFF.md.',
    );
    process.exit(1);
  }

  const pending = (sections.get('RUN_GUIDE.md') ?? '')
    .split(/\r?\n/)
    .filter((line) => /^- \[ \]/.test(line.trim())).length;
  const last = migrations[migrations.length - 1];

  console.log(
    `migration-watchlist-guard: نظيف — ${migrations.length} هجرة مسجّلة في RUN_GUIDE.md وAGENTS.md` +
      ` (${pending} سطرًا غير مُشطوب في قائمة RUN_GUIDE)، و${DEPLOYMENT_HANDOFF_FILE} مطابق (${migrations.length}، آخرها ${last.className}).`,
  );
}

if (process.argv.includes('--self-test')) {
  selfTest();
} else {
  runGuard();
}
