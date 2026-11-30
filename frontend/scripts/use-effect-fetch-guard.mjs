import { spawnSync } from 'node:child_process';
import { mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, extname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';

/**
 * `P6-01g/20` — يمنع عودة جلب البيانات عبر `useEffect + api.get` بعد إغلاق البند.
 *
 * الفحص **بنيوي** (`TypeScript AST`) لا نصي: يُقبل `api.get` داخل مستمع حدث أو
 * دالة متداخلة (معالج)، ويُرفض فقط عندما يكون النداء في **جسم `useEffect` نفسه**
 * (المستوى الأعلى)، وهو نمط «جلب عند التركيب» الذي استُبدل بـ`TanStack Query`.
 *
 * الاستثناءات الموثقة: `auth/AuthContext.tsx` (تمهيد الهوية قبل وجود أي استعلام).
 */
const FRONTEND_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const ALLOWED = new Set(['auth/AuthContext.tsx']);

function walk(dir, files = []) {
  for (const entry of readdirSync(dir)) {
    if (entry === 'node_modules' || entry === 'dist') continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) walk(full, files);
    else if (/\.(?:ts|tsx)$/.test(entry) && !full.endsWith('.test.ts') && !full.endsWith('.test.tsx'))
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

/** يفحص جسم تأثير واحد: يرفض `api.get` على العمق 0 فقط. */
function inspectEffectBody(body, report) {
  const visit = (node, depth) => {
    if (ts.isCallExpression(node)) {
      const callee = node.expression;
      if (
        depth === 0 &&
        ts.isPropertyAccessExpression(callee) &&
        ts.isIdentifier(callee.expression) &&
        callee.expression.text === 'api' &&
        (callee.name.text === 'get' || callee.name.text === 'request')
      ) {
        report(node);
      }
    }
    const nextDepth = isFunctionLike(node) ? depth + 1 : depth;
    ts.forEachChild(node, (child) => visit(child, nextDepth));
  };
  // لا نعدّ دالة التأثير نفسها دالة متداخلة.
  if (body && isFunctionLike(body.parent)) {
    ts.forEachChild(body, (child) => visit(child, 0));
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
  const violations = [];
  const visit = (node) => {
    if (ts.isCallExpression(node) && ts.isIdentifier(node.expression) && node.expression.text === 'useEffect') {
      const callback = node.arguments[0];
      if (callback && isFunctionLike(callback) && callback.body) {
        const line = source.getLineAndCharacterOfPosition(node.getStart(source)).line + 1;
        inspectEffectBody(callback.body, () =>
          violations.push(`${displayPath}:${line}: api.get داخل useEffect`),
        );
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
    writeFileSync(
      join(dir, 'ok.tsx'),
      [
        "import { useEffect } from 'react';",
        "import { api } from './api';",
        'export function Ok() {',
        '  useEffect(() => {',
        "    const on = () => { void api.get('/ok'); };",
        "    window.addEventListener('x', on);",
        '  }, []);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    writeFileSync(
      join(dir, 'bad.tsx'),
      [
        "import { useEffect } from 'react';",
        "import { api } from './api';",
        'export function Bad() {',
        '  useEffect(() => {',
        "    void api.get('/bad');",
        '  }, []);',
        '  return null;',
        '}',
      ].join('\n'),
    );
    const found = scan(dir);
    if (found.length !== 1 || !found[0].startsWith('bad.tsx')) {
      throw new Error(`الحارس لم يميّز الجيد من السيئ: ${JSON.stringify(found)}`);
    }
    const child = spawnSync(process.execPath, [fileURLToPath(import.meta.url), dir], {
      encoding: 'utf8',
    });
    if (child.status !== 1) throw new Error(`بوابة الخروج خرجت ${child.status} بدل 1`);
    console.log('use-effect-fetch-guard: self-test نظيف (يميّز المعالج من الجلب)');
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
