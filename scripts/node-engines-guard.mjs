/**
 * 481-F2 — حارس اتساق `engines.node` مع متطلب `jsdom` الفعلي.
 *
 * يضمن أن:
 *   1) `frontend/package.json` يعرّف `engines.node` نصًا غير فارغ.
 *   2) جذر `frontend/package-lock.json` (`packages[""].engines.node`) يطابقه
 *      (حتى لا ينحرف القفل عند تعديل `package.json` دون تحديثه).
 *   3) مدخل `node_modules/jsdom` في القفل يعلن نفس المتطلب (متطلب `jsdom` الحقيقي).
 *   4) عند توفّر `frontend/node_modules/jsdom/package.json` (بعد `npm ci` في CI)
 *      يطابق `engines.node` المثبّت أيضًا.
 *
 * الخلفية: `jsdom 31.3.0` يتطلب `^22.22.2 || ^24.15.0 || >=26.0.0`، وكان
 * `engines.node = ">=22"` أوسع ويسمح بإصدارات Node لا يدعمها `jsdom`.
 *
 * التشغيل:
 *   node scripts/node-engines-guard.mjs
 *   node scripts/node-engines-guard.mjs --root <path>
 *   node scripts/node-engines-guard.mjs --self-test
 */
import { spawnSync } from 'node:child_process';
import {
  existsSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = join(import.meta.dirname, '..');
const VALID_ENGINES = '^22.22.2 || ^24.15.0 || >=26.0.0';

/**
 * @param {{ engines?: { node?: unknown } } | null} pkg
 * @param {{ packages?: Record<string, { version?: string, engines?: { node?: unknown } }> } | null} lock
 * @param {{ engines?: { node?: unknown } } | null} installed
 * @returns {string[]}
 */
export function validateEngines(pkg, lock, installed = null) {
  const problems = [];
  const expected = pkg?.engines?.node;
  if (typeof expected !== 'string' || expected.trim() === '') {
    return ['frontend/package.json: engines.node مفقود أو ليس نصًا غير فارغ.'];
  }

  const lockRoot = lock?.packages?.['']?.engines?.node;
  if (typeof lockRoot !== 'string' || lockRoot.trim() === '') {
    problems.push('frontend/package-lock.json: packages[""].engines.node مفقود.');
  } else if (lockRoot !== expected) {
    problems.push(
      `frontend/package-lock.json: جذر القفل engines.node="${lockRoot}" لا يطابق package.json "${expected}".`,
    );
  }

  const jsdomLock = lock?.packages?.['node_modules/jsdom'];
  if (!jsdomLock) {
    problems.push('frontend/package-lock.json: مدخل node_modules/jsdom مفقود.');
  } else {
    const jsdomEngines = jsdomLock?.engines?.node;
    if (typeof jsdomEngines !== 'string' || jsdomEngines.trim() === '') {
      problems.push('frontend/package-lock.json: node_modules/jsdom بلا engines.node.');
    } else if (jsdomEngines !== expected) {
      problems.push(
        `frontend/package.json: engines.node="${expected}" لا يطابق متطلب jsdom ${jsdomLock.version ?? ''} في القفل "${jsdomEngines}".`,
      );
    }
  }

  if (installed !== null) {
    const installedEngines = installed?.engines?.node;
    if (typeof installedEngines !== 'string' || installedEngines.trim() === '') {
      problems.push('frontend/node_modules/jsdom/package.json: engines.node مفقود.');
    } else if (installedEngines !== expected) {
      problems.push(
        `frontend/package.json: engines.node="${expected}" لا يطابق متطلب jsdom المثبّت "${installedEngines}".`,
      );
    }
  }

  return problems;
}

function pathsFor(root) {
  return {
    pkg: join(root, 'frontend', 'package.json'),
    lock: join(root, 'frontend', 'package-lock.json'),
    installed: join(root, 'frontend', 'node_modules', 'jsdom', 'package.json'),
  };
}

function writeFixture(root, overrides = {}) {
  mkdirSync(join(root, 'frontend', 'node_modules', 'jsdom'), { recursive: true });
  const pkg = {
    name: 'frontend',
    engines: { node: overrides.pkgEngines ?? VALID_ENGINES },
  };
  const lock = {
    name: 'frontend',
    packages: {
      '': { engines: { node: overrides.lockRootEngines ?? VALID_ENGINES } },
      'node_modules/jsdom': {
        version: '31.3.0',
        engines: { node: overrides.jsdomLockEngines ?? VALID_ENGINES },
      },
    },
  };
  writeFileSync(join(root, 'frontend', 'package.json'), JSON.stringify(pkg), 'utf8');
  writeFileSync(join(root, 'frontend', 'package-lock.json'), JSON.stringify(lock), 'utf8');
  if (overrides.includeInstalled !== false) {
    writeFileSync(
      join(root, 'frontend', 'node_modules', 'jsdom', 'package.json'),
      JSON.stringify({
        name: 'jsdom',
        version: '31.3.0',
        engines: { node: overrides.installedEngines ?? VALID_ENGINES },
      }),
      'utf8',
    );
  }
}

function selfTest() {
  const makeBase = () => ({
    pkg: { engines: { node: VALID_ENGINES } },
    lock: {
      packages: {
        '': { engines: { node: VALID_ENGINES } },
        'node_modules/jsdom': {
          version: '31.3.0',
          engines: { node: VALID_ENGINES },
        },
      },
    },
    installed: { engines: { node: VALID_ENGINES } },
  });

  const cases = [
    {
      name: 'كل المصادر متطابقة',
      arrange: () => makeBase(),
      expect: 0,
    },
    {
      name: 'engines في package.json أوسع (>=22)',
      arrange: () => {
        const data = makeBase();
        data.pkg.engines.node = '>=22';
        return data;
      },
      expect: 3,
    },
    {
      name: 'جذر القفل منحرف',
      arrange: () => {
        const data = makeBase();
        data.lock.packages[''].engines.node = '>=22';
        return data;
      },
      expect: 1,
    },
    {
      name: 'مدخل jsdom مفقود من القفل',
      arrange: () => {
        const data = makeBase();
        delete data.lock.packages['node_modules/jsdom'];
        return data;
      },
      expect: 1,
    },
    {
      name: 'متطلب jsdom في القفل منحرف',
      arrange: () => {
        const data = makeBase();
        data.lock.packages['node_modules/jsdom'].engines.node = '>=22';
        return data;
      },
      expect: 1,
    },
    {
      name: 'متطلب jsdom المثبّت منحرف',
      arrange: () => {
        const data = makeBase();
        data.installed.engines.node = '>=22';
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines في package.json مفقود',
      arrange: () => {
        const data = makeBase();
        delete data.pkg.engines;
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines في package.json فراغ',
      arrange: () => {
        const data = makeBase();
        data.pkg.engines.node = '   ';
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node مفقود في جذر القفل',
      arrange: () => {
        const data = makeBase();
        delete data.lock.packages[''].engines;
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node فراغ في جذر القفل',
      arrange: () => {
        const data = makeBase();
        data.lock.packages[''].engines.node = '   ';
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node مفقود من مدخل jsdom في القفل',
      arrange: () => {
        const data = makeBase();
        delete data.lock.packages['node_modules/jsdom'].engines;
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node فراغ من مدخل jsdom في القفل',
      arrange: () => {
        const data = makeBase();
        data.lock.packages['node_modules/jsdom'].engines.node = '   ';
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node مفقود في المثبّت',
      arrange: () => {
        const data = makeBase();
        delete data.installed.engines;
        return data;
      },
      expect: 1,
    },
    {
      name: 'engines.node فراغ في المثبّت',
      arrange: () => {
        const data = makeBase();
        data.installed.engines.node = '   ';
        return data;
      },
      expect: 1,
    },
    {
      name: 'غياب المثبّت (node_modules) مع بقاء القفل متسقًا',
      arrange: () => {
        const data = makeBase();
        data.installed = null;
        return data;
      },
      expect: 0,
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

  for (const testCase of cases) {
    const { pkg, lock, installed } = testCase.arrange();
    record(testCase.name, validateEngines(pkg, lock, installed).length, testCase.expect);
  }

  const tmpDir = mkdtempSync(join(tmpdir(), 'node-engines-guard-'));
  try {
    const script = fileURLToPath(import.meta.url);
    const runCli = () => spawnSync(process.execPath, [script, '--root', tmpDir], { encoding: 'utf8' });

    writeFixture(tmpDir);
    let result = runCli();
    record('CLI: ملفات صحيحة تمرّ', result.status, 0, result.stderr.trim());

    writeFixture(tmpDir, { pkgEngines: '>=22' });
    result = runCli();
    record(
      'CLI: engines الأوسع في package.json يفشل',
      result.status === 1 && result.stderr.includes('engines.node') ? 1 : 0,
      1,
      result.stderr.trim(),
    );

    writeFixture(tmpDir, { lockRootEngines: '>=22' });
    result = runCli();
    record(
      'CLI: انحراف جذر القفل يفشل',
      result.status === 1 && result.stderr.includes('جذر القفل') ? 1 : 0,
      1,
      result.stderr.trim(),
    );

    writeFixture(tmpDir, { installedEngines: '>=22' });
    result = runCli();
    record(
      'CLI: انحراف المثبّت يفشل',
      result.status === 1 && result.stderr.includes('المثبّت') ? 1 : 0,
      1,
      result.stderr.trim(),
    );
  } finally {
    rmSync(tmpDir, { recursive: true, force: true });
  }

  if (failed > 0) {
    console.error('node-engines-guard: self-test فشل.');
    process.exit(1);
  }
  console.log(`node-engines-guard: self-test نظيف (${total} حالات).`);
}

function readJson(file, label) {
  try {
    return JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  } catch (error) {
    console.error(`node-engines-guard: تعذّر قراءة/تحليل ${label}: ${error.message}`);
    process.exit(1);
  }
}

function parseRootArg() {
  const index = process.argv.indexOf('--root');
  if (index === -1) return ROOT;
  const value = process.argv[index + 1];
  if (!value) {
    console.error('node-engines-guard: --root يحتاج مسارًا.');
    process.exit(1);
  }
  return resolve(value);
}

function runGuard(root) {
  const paths = pathsFor(root);
  const pkg = readJson(paths.pkg, 'frontend/package.json');
  const lock = readJson(paths.lock, 'frontend/package-lock.json');
  const installed = existsSync(paths.installed)
    ? readJson(paths.installed, 'frontend/node_modules/jsdom/package.json')
    : null;

  const problems = validateEngines(pkg, lock, installed);
  if (problems.length > 0) {
    console.error('node-engines-guard: فشل — انحراف engines.node:');
    for (const problem of problems) {
      console.error(`  - ${problem}`);
    }
    console.error('');
    console.error(
      'حدّث frontend/package.json (engines.node) وfrontend/package-lock.json ليطابقا متطلب jsdom الفعلي.',
    );
    process.exit(1);
  }

  const expected = pkg.engines.node;
  const jsdomVersion = lock.packages?.['node_modules/jsdom']?.version ?? 'unknown';
  console.log(
    `node-engines-guard: نظيف — engines.node="${expected}" يطابق jsdom ${jsdomVersion} والقفل` +
      `${installed ? ' والمثبّت' : ''}.`,
  );
}

if (process.argv.includes('--self-test')) {
  selfTest();
} else {
  runGuard(parseRootArg());
}
