import { spawnSync } from 'node:child_process';
import { mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, extname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
// TS 7 حزمة أصلية بلا واجهة JS للمحلل؛ الحراس وتوليد الأنواع يستخدمان TS 6 المعزول.
import ts from 'typescript-legacy';

/**
 * `P6-01g/20-21` — يمنع عودة جلب البيانات عبر `useEffect + api.get`.
 *
 * الفحص بنيوي (`TypeScript AST`) ويكشف:
 * - النداء المباشر `api.get` / `api['get']` / `api.request` في جسم التأثير.
 * - الاستيراد المستعار (`import { api as client }`) وتفكيك الدالة (`const { get } = api`).
 * - `React.useEffect` / `useLayoutEffect`، وجسم التأثير التعبيري.
 * - الدالة المحلية المستدعاة فورًا في التأثير (`const load = () => api.get(...); load();`)
 *   و`IIFE` — مع قبول المعالجات التي تُمرَّر كأحداث (لا تُستدعى في الجسم).
 * - الدوال المعرّفة خارج جسم التأثير (ملف/مكوّن/`useCallback`/`useMemo`) مع تتبّع سلسلة
 *   الاستدعاء؛ تُفحص **كل** التعريفات التي تحمل الاسم نفسه (لا سلبية كاذبة)، ما قد ينتج
 *   إيجابية كاذبة نادرة عند تصادم اسمين في نطاقين — الاتجاه الآمن (يمنع التجاوز).
 *
 * الاستثناءات الموثّقة:
 * - `auth/AuthContext.tsx` كاملًا: تمهيد الهوية قبل وجود مزوّدات الاستعلام.
 * - `pages/documentForm/useDocumentFormState.ts` سطر `useEffect` المحدد فقط:
 *   Hydration نموذج التعديل مرة واحدة لكل معرّف (نقله يستلزم إعادة بناء عقد النموذج).
 *
 * حدّ معلن: دالة في ملف آخر (`helpers.load()`) أو عبر `ref` لا يتتبّعها الفحص الساكن.
 */
const FRONTEND_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const ALLOWED = new Set([
  // تمهيد الهوية قبل وجود أي استعلام/مزود في الشجرة.
  'auth/AuthContext.tsx',
]);
/**
 * استثناءات أثر محددة (لا ملف كامل): تحميل مستند التعديل يهيّئ حالة النموذج مرة
 * واحدة لكل معرّف (Hydration لا عرض بيانات مشترك)؛ نقله يستلزم إعادة بناء عقد
 * النموذج — بند منفصل.
 * (2026-12-08: السطر 147 ← 148 بعد إضافة سطر `import` لـ`utils/contractType` في `F3-B`.)
 */
const ALLOWED_EFFECT_LINES = new Map([
  // (2026-12-24: السطر 152 ← 156 بعد إضافة `formEpoch` لحالة نموذج المستند.)
  ['pages/documentForm/useDocumentFormState.ts', new Set([156])],
]);
const EFFECT_NAMES = new Set(['useEffect', 'useLayoutEffect']);

function walk(dir, files = []) {
  for (const entry of readdirSync(dir)) {
    if (entry === 'node_modules' || entry === 'dist') continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) walk(full, files);
    else if (
      /\.(?:ts|tsx)$/.test(entry) &&
      !full.endsWith('.test.ts') &&
      !full.endsWith('.test.tsx')
    )
      files.push(full);
  }
  return files;
}

function isFunctionLike(node) {
  return (
    ts.isArrowFunction(node) ||
    ts.isFunctionExpression(node) ||
    ts.isFunctionDeclaration(node) ||
    ts.isMethodDeclaration(node)
  );
}

function isEffectCall(node) {
  if (!ts.isCallExpression(node)) return false;
  const callee = node.expression;
  if (ts.isIdentifier(callee)) return EFFECT_NAMES.has(callee.text);
  return (
    ts.isPropertyAccessExpression(callee) &&
    ts.isIdentifier(callee.expression) &&
    EFFECT_NAMES.has(callee.name.text)
  );
}

/** هل الاستدعاء دالةً منجزة فورًا (IIFE)؟ */
function isImmediatelyInvoked(fn) {
  const parent = fn.parent;
  if (ts.isParenthesizedExpression(parent)) {
    return ts.isCallExpression(parent.parent) && parent.parent.expression === parent;
  }
  return ts.isCallExpression(parent) && parent.expression === fn;
}

function isApiObject(node, apiNames) {
  return ts.isIdentifier(node) && apiNames.has(node.text);
}

function isApiGetCall(node, apiNames, getAliases) {
  if (!ts.isCallExpression(node)) return false;
  const callee = node.expression;
  if (ts.isIdentifier(callee) && getAliases.has(callee.text)) return true;
  if (
    ts.isPropertyAccessExpression(callee) &&
    isApiObject(callee.expression, apiNames) &&
    ['get', 'request'].includes(callee.name.text)
  )
    return true;
  if (
    ts.isElementAccessExpression(callee) &&
    isApiObject(callee.expression, apiNames) &&
    ts.isStringLiteralLike(callee.argumentExpression) &&
    ['get', 'request'].includes(callee.argumentExpression.text)
  )
    return true;
  return false;
}

/** يجمع أسماء `api` من الاستيرادات، وأسماء `get` المفككة، وأسماء الدوال المحلية. */
function collectNames(source) {
  const apiNames = new Set(['api']);
  for (const statement of source.statements) {
    if (!ts.isImportDeclaration(statement) || !statement.importClause) continue;
    const bindings = statement.importClause.namedBindings;
    if (!bindings || !ts.isNamedImports(bindings)) continue;
    for (const element of bindings.elements) {
      if ((element.propertyName ?? element.name).text === 'api') apiNames.add(element.name.text);
    }
  }
  return apiNames;
}

/** دوال الملف/المكوّن (بما فيها `useCallback`) لفحص الدوال المستدعاة من التأثير. */
function collectFunctions(source) {
  /** الاسم ← كل التعريفات به (قد يتكرر الاسم في نطاقات مختلفة). */
  const functions = new Map();
  const push = (name, fn) => {
    const list = functions.get(name) ?? [];
    list.push(fn);
    functions.set(name, list);
  };
  const visit = (node) => {
    if (ts.isFunctionDeclaration(node) && node.name && node.body) {
      push(node.name.text, node);
    }
    if (ts.isVariableDeclaration(node) && ts.isIdentifier(node.name) && node.initializer) {
      const init = node.initializer;
      if (isFunctionLike(init)) {
        push(node.name.text, init);
      } else if (
        ts.isCallExpression(init) &&
        ts.isIdentifier(init.expression) &&
        ['useCallback', 'useMemo'].includes(init.expression.text) &&
        init.arguments[0] &&
        isFunctionLike(init.arguments[0])
      ) {
        push(node.name.text, init.arguments[0]);
      }
    }
    ts.forEachChild(node, visit);
  };
  visit(source);
  return functions;
}

function inspectEffectBody(body, apiNames, globalFns, report) {
  const getAliases = new Set();
  const localFns = new Map();

  const collect = (node, depth) => {
    if (ts.isVariableDeclaration(node) && node.initializer) {
      if (ts.isObjectBindingPattern(node.name) && isApiObject(node.initializer, apiNames)) {
        for (const element of node.name.elements) {
          const prop = (element.propertyName ?? element.name).getText();
          if (['get', 'request'].includes(prop) && ts.isIdentifier(element.name))
            getAliases.add(element.name.text);
        }
      }
      if (ts.isFunctionLike(node.initializer) && ts.isIdentifier(node.name)) {
        localFns.set(node.name.text, node.initializer);
      }
    }
    if (ts.isFunctionDeclaration(node) && node.name) localFns.set(node.name.text, node);
    const nextDepth = isFunctionLike(node) ? depth + 1 : depth;
    ts.forEachChild(node, (child) => collect(child, nextDepth));
  };
  collect(body, 0);

  const calledAtTop = new Set();
  const visit = (node, depth) => {
    if (isApiGetCall(node, apiNames, getAliases) && depth === 0) report(node);
    if (ts.isCallExpression(node) && depth === 0 && ts.isIdentifier(node.expression)) {
      calledAtTop.add(node.expression.text);
    }
    // الدالة المنجزة فورًا (IIFE) ليست «معالجًا»: تُفحص كجسم التأثير نفسه.
    const nextDepth =
      isFunctionLike(node) && !isImmediatelyInvoked(node) ? depth + 1 : depth;
    ts.forEachChild(node, (child) => visit(child, nextDepth));
  };

  if (ts.isBlock(body)) {
    ts.forEachChild(body, (child) => visit(child, 0));
  } else {
    visit(body, 0);
  }

  // دوال مستدعاة في الجسم (محلية أو على مستوى الملف/المكوّن، ومنها `useCallback`):
  // تُفحص كأنها جسم التأثير. المعالجات التي تُمرَّر كأحداث لا تُستدعى هنا فلا تُفحص.
  const queue = [...calledAtTop];
  const seen = new Set();
  while (queue.length > 0) {
    const name = queue.shift();
    if (seen.has(name)) continue;
    seen.add(name);
    const candidates = localFns.has(name)
      ? [localFns.get(name)]
      : (globalFns.get(name) ?? []);
    for (const fn of candidates) {
      if (!fn || !fn.body) continue;
      const before = new Set(calledAtTop);
      if (ts.isBlock(fn.body)) ts.forEachChild(fn.body, (child) => visit(child, 0));
      else visit(fn.body, 0);
      for (const nested of calledAtTop) if (!before.has(nested)) queue.push(nested);
    }
  }
}

export function scanFile(filePath, displayPath) {
  const text = readFileSync(filePath, 'utf8');
  const source = ts.createSourceFile(
    filePath,
    text,
    ts.ScriptTarget.Latest,
    true,
    extname(filePath) === '.tsx' ? ts.ScriptKind.TSX : ts.ScriptKind.TS,
  );
  const apiNames = collectNames(source);
  const functions = collectFunctions(source);
  const violations = [];
  const visit = (node) => {
    if (isEffectCall(node)) {
      const callback = node.arguments[0];
      const line = source.getLineAndCharacterOfPosition(node.getStart(source)).line + 1;
      const allowedLines = ALLOWED_EFFECT_LINES.get(displayPath);
      if (!allowedLines?.has(line)) {
        const resolvedList =
          callback && ts.isIdentifier(callback)
            ? (functions.get(callback.text) ?? [])
            : callback
              ? [callback]
              : [];
        for (const resolved of resolvedList) {
          if (!resolved || !isFunctionLike(resolved) || !resolved.body) continue;
          inspectEffectBody(resolved.body, apiNames, functions, () =>
            violations.push(`${displayPath}:${line}: جلب بيانات داخل useEffect`),
          );
        }
      }
    }
    ts.forEachChild(node, visit);
  };
  visit(source);
  return violations;
}

export function scan(directory) {
  const violations = [];
  for (const file of walk(directory)) {
    const rel = relative(directory, file).replaceAll('\\', '/');
    if (ALLOWED.has(rel)) continue;
    violations.push(...scanFile(file, rel));
  }
  return violations;
}

function selfTest() {
  const dir = mkdtempSync(join(tmpdir(), 'use-effect-fetch-guard-'));
  try {
    const header = [
      "import { useEffect } from 'react';",
      "import { api as client } from './api';",
    ].join('\n');
    writeFileSync(
      join(dir, 'ok.tsx'),
      [
        header,
        'export function Ok() {',
        '  useEffect(() => {',
        "    const on = () => { void client.get('/ok'); };",
        "    window.addEventListener('x', on);",
        '  }, []);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad.tsx'),
      [
        header,
        'export function Bad() {',
        '  useEffect(() => {',
        "    const load = async () => { await client.get('/bad'); };",
        '    void load();',
        '  }, []);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad-iife.tsx'),
      [
        header,
        'export function BadIife() {',
        "  useEffect(() => { void (async () => { await client['get']('/x'); })(); }, []);",
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad-react.tsx'),
      [
        "import React from 'react';",
        "import { api as client } from './api';",
        'export function BadReact() {',
        "  React.useLayoutEffect(() => { const { get } = client; void get('/x'); }, []);",
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad-file-level.tsx'),
      [
        header,
        "const load = async () => { await client.get('/x'); };",
        'export function BadFileLevel() {',
        '  useEffect(() => { void load(); }, []);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad-usecallback.tsx'),
      [
        "import { useCallback, useEffect } from 'react';",
        "import { api as client } from './api';",
        'export function BadCallback() {',
        "  const load = useCallback(async () => { await client.get('/x'); }, []);",
        '  useEffect(() => { void load(); }, [load]);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    const found = scan(dir);
    if (
      found.length !== 5 ||
      !found.every((v) => v.startsWith('bad'))
    ) {
      throw new Error(`الحارس لم يميّز الجيد من السيئ: ${JSON.stringify(found)}`);
    }
    const child = spawnSync(process.execPath, [fileURLToPath(import.meta.url), dir], {
      encoding: 'utf8',
    });
    if (child.status !== 1) throw new Error(`بوابة الخروج خرجت ${child.status} بدل 1`);
    console.log(
      'use-effect-fetch-guard: self-test نظيف (5 مخالفات: مباشر/دالة محلية/IIFE/دالة ملف/useCallback)',
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

if (process.argv.includes('--self-test')) selfTest();

const explicitTarget = process.argv.slice(2).find((arg) => !arg.startsWith('--'));
const target = explicitTarget ? resolve(explicitTarget) : join(FRONTEND_ROOT, 'src');
const violations = scan(target);
if (violations.length > 0) {
  console.error(`use-effect-fetch-guard: ${violations.length} مخالفة — جلب بيانات داخل useEffect:`);
  for (const violation of violations) console.error(`- ${violation}`);
  process.exit(1);
}
console.log('use-effect-fetch-guard: نظيف — لا جلب بيانات داخل useEffect.');
