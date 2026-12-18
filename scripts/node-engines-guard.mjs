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
 *   node scripts/node-engines-guard.mjs --self-test
 */
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(import.meta.dirname, '..');
const PACKAGE_JSON = join(ROOT, 'frontend', 'package.json');
const PACKAGE_LOCK = join(ROOT, 'frontend', 'package-lock.json');
const INSTALLED_JSDOM = join(ROOT, 'frontend', 'node_modules', 'jsdom', 'package.json');

/**
 * @param {{ engines?: { node?: unknown } } | null} pkg
 * @param {{ packages?: Record<string, { version?: string, engines?: { node?: unknown } }> }} lock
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
    const jsdomEngines = jsdomLock.engines?.node;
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

function selfTest() {
  const makeBase = () => ({
    pkg: { engines: { node: '^22.22.2 || ^24.15.0 || >=26.0.0' } },
    lock: {
      packages: {
        '': { engines: { node: '^22.22.2 || ^24.15.0 || >=26.0.0' } },
        'node_modules/jsdom': {
          version: '31.3.0',
          engines: { node: '^22.22.2 || ^24.15.0 || >=26.0.0' },
        },
      },
    },
    installed: { engines: { node: '^22.22.2 || ^24.15.0 || >=26.0.0' } },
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
  ];

  let failed = 0;
  for (const testCase of cases) {
    const { pkg, lock, installed } = testCase.arrange();
    const got = validateEngines(pkg, lock, installed).length;
    if (got !== testCase.expect) {
      console.error(`  [FAIL] ${testCase.name}: متوقع ${testCase.expect}، وُجد ${got}`);
      failed += 1;
    } else {
      console.log(`  [ok] ${testCase.name}`);
    }
  }

  if (failed > 0) {
    console.error('node-engines-guard: self-test فشل.');
    process.exit(1);
  }
  console.log(`node-engines-guard: self-test نظيف (${cases.length} حالات).`);
}

function readJson(file, label) {
  try {
    return JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  } catch (error) {
    console.error(`node-engines-guard: تعذّر قراءة/تحليل ${label}: ${error.message}`);
    process.exit(1);
  }
}

function runGuard() {
  const pkg = readJson(PACKAGE_JSON, 'frontend/package.json');
  const lock = readJson(PACKAGE_LOCK, 'frontend/package-lock.json');
  const installed = existsSync(INSTALLED_JSDOM)
    ? readJson(INSTALLED_JSDOM, 'frontend/node_modules/jsdom/package.json')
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
  runGuard();
}
