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
 *   node scripts/migration-watchlist-guard.mjs --root <path>
 *   node scripts/migration-watchlist-guard.mjs --self-test
 */
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = join(import.meta.dirname, '..');
const MIGRATIONS_SUBDIR = [
  'backend',
  'src',
  'DocGenerator.Infrastructure',
  'Persistence',
  'MigrationsPostgres',
];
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

/**
 * @param {string} root
 * @returns {{ file: string, className: string }[]}
 */
function listMigrations(root) {
  return readdirSync(join(root, ...MIGRATIONS_SUBDIR))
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

/**
 * يتحقق من تسجيل كل هجرة كبند في قسمي `RUN_GUIDE.md` و`AGENTS.md`.
 *
 * @param {Record<string, string | null>} fileTexts
 * @param {{ file: string, className: string }[]} migrations
 * @returns {{ problems: string[], sections: Map<string, string> }}
 */
function validateWatchlists(fileTexts, migrations) {
  const problems = [];
  const sections = new Map();

  for (const target of TARGETS) {
    const text = fileTexts[target.file];
    if (typeof text !== 'string') {
      problems.push(`${target.file}: تعذّر قراءة الملف أو غيابه.`);
      continue;
    }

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

  return { problems, sections };
}

function writeFixture(root, overrides = {}) {
  const migrationsDir = join(root, ...MIGRATIONS_SUBDIR);
  mkdirSync(migrationsDir, { recursive: true });
  writeFileSync(join(migrationsDir, '20260101000000_First.cs'), '// fixture\n', 'utf8');
  writeFileSync(join(migrationsDir, '20260102000000_Second.cs'), '// fixture\n', 'utf8');

  const runGuide =
    overrides.runGuide ??
    [
      '### هجرات بانتظار التطبيق (قائمة تراكمية)',
      '- [x] `20260101000000_First`',
      '- [x] `20260102000000_Second`',
    ].join('\n');
  const agents =
    overrides.agents ??
    [
      '## تذكير الهجرات المعلّقة',
      '- `20260101000000_First`',
      '- `20260102000000_Second`',
    ].join('\n');
  const handoff =
    overrides.handoff ??
    [
      '- المتوقع: **2 هجرة** في `__EFMigrationsHistory` (آخرها `Second`).',
      '- [ ] `__EFMigrationsHistory` = **2**، و`AutoMigrate=false` يُقلع بنجاح.',
    ].join('\n');

  writeFileSync(join(root, 'RUN_GUIDE.md'), runGuide, 'utf8');
  writeFileSync(join(root, 'AGENTS.md'), agents, 'utf8');
  mkdirSync(join(root, 'docs'), { recursive: true });
  writeFileSync(join(root, DEPLOYMENT_HANDOFF_FILE), handoff, 'utf8');
}

function selfTest() {
  const migrations = [
    { file: '20260101000000_First.cs', className: 'First' },
    { file: '20260102000000_Second.cs', className: 'Second' },
  ];
  const validRunGuide = [
    '### هجرات بانتظار التطبيق (قائمة تراكمية)',
    '- [x] `20260101000000_First`',
    '- [x] `20260102000000_Second`',
  ].join('\n');
  const validAgents = [
    '## تذكير الهجرات المعلّقة',
    '- `20260101000000_First`',
    '- `20260102000000_Second`',
  ].join('\n');
  const validHandoff = [
    '- المتوقع: **2 هجرة** في `__EFMigrationsHistory` (آخرها `Second`).',
    '- [ ] `__EFMigrationsHistory` = **2**، و`AutoMigrate=false` يُقلع بنجاح.',
  ].join('\n');

  const handoffCases = [
    { name: 'ملف تسليم مطابق', text: validHandoff, expect: 0 },
    {
      name: 'عدد الهجرات قديم (1 بدل 2)',
      text: validHandoff.replace('**2 هجرة**', '**1 هجرة**').replace('= **2**', '= **1**'),
      expect: 2,
    },
    {
      name: 'آخر هجرة معلنة قديمة',
      text: validHandoff.replace('(آخرها `Second`)', '(آخرها `First`)'),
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
  const watchlistCases = [
    {
      name: 'قائمتا RUN_GUIDE وAGENTS مكتملتان',
      runGuide: validRunGuide,
      agents: validAgents,
      expect: 0,
    },
    {
      name: 'هجرة ناقصة من بنود RUN_GUIDE',
      runGuide: '### هجرات بانتظار التطبيق\n- [x] `20260101000000_First`\n',
      agents: validAgents,
      expect: 1,
    },
    {
      name: 'هجرة ناقصة من بنود AGENTS',
      runGuide: validRunGuide,
      agents: '## تذكير الهجرات المعلّقة\n- `20260101000000_First`\n',
      expect: 1,
    },
    {
      name: 'ذكر الهجرة في نص حر لا يُعدّ تسجيلًا',
      runGuide:
        '### هجرات بانتظار التطبيق\n- [x] `20260101000000_First`\nنص يذكر 20260102000000_Second خارج البنود.\n',
      agents: validAgents,
      expect: 1,
    },
    {
      name: 'قسم RUN_GUIDE مفقود',
      runGuide: '# وثيقة بلا قسم الهجرات\n- [x] `20260101000000_First`\n- [x] `20260102000000_Second`\n',
      agents: validAgents,
      expect: 1,
    },
  ];

  let failed = 0;
  let total = 0;
  const record = (name, got, expect, detail = '') => {
    total += 1;
    if (got !== expect) {
      console.error(`  [FAIL] ${name}: ${detail || `متوقع ${expect}، وُجد ${got}`}`);
      failed += 1;
    } else {
      console.log(`  [ok] ${name}`);
    }
  };

  for (const testCase of handoffCases) {
    record(testCase.name, validateDeploymentHandoff(testCase.text, migrations).length, testCase.expect);
  }
  for (const testCase of watchlistCases) {
    const got = validateWatchlists(
      { 'RUN_GUIDE.md': testCase.runGuide, 'AGENTS.md': testCase.agents },
      migrations,
    ).problems.length;
    record(testCase.name, got, testCase.expect);
  }

  const tmpDir = mkdtempSync(join(tmpdir(), 'migration-watchlist-guard-'));
  try {
    const script = fileURLToPath(import.meta.url);
    const runCli = () => spawnSync(process.execPath, [script, '--root', tmpDir], { encoding: 'utf8' });

    writeFixture(tmpDir);
    let result = runCli();
    record('CLI: ملفات صحيحة تمرّ', result.status, 0, result.stderr.trim());

    writeFixture(tmpDir, {
      handoff:
        '- المتوقع: **1 هجرة** في `__EFMigrationsHistory` (آخرها `First`).\n' +
        '- [ ] `__EFMigrationsHistory` = **1**، و`AutoMigrate=false` يُقلع بنجاح.',
    });
    result = runCli();
    record(
      'CLI: انحراف ملف التسليم يفشل',
      result.status === 1 && result.stderr.includes(DEPLOYMENT_HANDOFF_FILE) ? 1 : 0,
      1,
      result.stderr.trim(),
    );

    writeFixture(tmpDir, {
      runGuide: '### هجرات بانتظار التطبيق\n- [x] `20260101000000_First`\n',
    });
    result = runCli();
    record(
      'CLI: هجرة ناقصة من RUN_GUIDE تفشل',
      result.status === 1 && result.stderr.includes('Second') ? 1 : 0,
      1,
      result.stderr.trim(),
    );
  } finally {
    rmSync(tmpDir, { recursive: true, force: true });
  }

  if (failed > 0) {
    console.error('migration-watchlist-guard: self-test فشل.');
    process.exit(1);
  }
  console.log(`migration-watchlist-guard: self-test نظيف (${total} حالات).`);
}

function parseRootArg() {
  const index = process.argv.indexOf('--root');
  if (index === -1) return ROOT;
  const value = process.argv[index + 1];
  if (!value) {
    console.error('migration-watchlist-guard: --root يحتاج مسارًا.');
    process.exit(1);
  }
  return resolve(value);
}

function runGuard(root) {
  let migrations;
  try {
    migrations = listMigrations(root);
  } catch {
    console.error(`migration-watchlist-guard: تعذّر قراءة مجلد الهجرات في ${root}`);
    process.exit(1);
  }
  if (migrations.length === 0) {
    console.error(`migration-watchlist-guard: لم يُعثر على أي هجرة في ${join(root, ...MIGRATIONS_SUBDIR)}`);
    process.exit(1);
  }

  const problems = [];
  const fileTexts = {};
  for (const target of TARGETS) {
    try {
      fileTexts[target.file] = readFileSync(join(root, target.file), 'utf8');
    } catch {
      fileTexts[target.file] = null;
    }
  }
  const { problems: watchProblems, sections } = validateWatchlists(fileTexts, migrations);
  problems.push(...watchProblems);

  try {
    const handoffText = readFileSync(join(root, DEPLOYMENT_HANDOFF_FILE), 'utf8');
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
  runGuard(parseRootArg());
}
