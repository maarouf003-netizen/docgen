import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const FRONTEND_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');

/**
 * `P6-01g/19` — حارس منع عودة `useCancellableRequest` بعد ترحيل كل مستهلكيها
 * إلى `TanStack Query` وحذف الخطّاف (الدفعة 17).
 *
 * القائمة الاستثنائية فارغة عمدًا. أي إعادة إدخال للخطّاف — ملفًا أو استيرادًا
 * أو نداءً — تُفشل الحارس؛ البديل المعتمد استعلام `TanStack Query` بمفتاح يحمل
 * الهوية (انظر `docs/audit/411` و`415`).
 */
const PATTERN = /useCancellableRequest/;
const ALLOWED = new Set([]);

function walk(dir, files = []) {
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) walk(full, files);
    else if (/\.(?:ts|tsx)$/.test(entry)) files.push(full);
  }
  return files;
}

/** يفحص مجلدًا ويعيد قائمة المخالفات (`file:line`). */
export function scan(directory) {
  const violations = [];
  for (const file of walk(directory)) {
    const name = relative(directory, file).replaceAll('\\', '/');
    if (ALLOWED.has(name)) continue;
    const lines = readFileSync(file, 'utf8').split(/\r?\n/);
    lines.forEach((line, index) => {
      if (PATTERN.test(line)) violations.push(`${name}:${index + 1}: ${line.trim()}`);
    });
  }
  return violations;
}

function selfTest() {
  const dir = mkdtempSync(join(tmpdir(), 'cancellable-guard-'));
  try {
    writeFileSync(join(dir, 'ok.ts'), 'export const value = 1;\n');
    if (scan(dir).length !== 0) throw new Error('الحارس رفض ملفًا نظيفًا');
    writeFileSync(
      join(dir, 'bad.tsx'),
      "import { useCancellableRequest } from './useCancellableRequest';\n",
    );
    if (scan(dir).length !== 1) throw new Error('الحارس لم يكشف الاستيراد المهجور');
    // بوابة الخروج نفسها: تشغيل الحارس كعملية على مجلد مخالف يجب أن يُرجع 1
    // (اختبار الدالة وحدها لا يثبت أن `process.exit(1)` يُنفَّذ).
    const child = spawnSync(process.execPath, [fileURLToPath(import.meta.url), dir], {
      encoding: 'utf8',
    });
    if (child.status !== 1) {
      throw new Error(`الحارس خرج بالرمز ${child.status} بدل 1 على مجلد مخالف`);
    }
    console.log('cancellable-guard: self-test نظيف (بما فيه بوابة الخروج)');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

if (process.argv.includes('--self-test')) selfTest();

const explicitTarget = process.argv.slice(2).find((arg) => !arg.startsWith('--'));
const target = explicitTarget ? resolve(explicitTarget) : join(FRONTEND_ROOT, 'src');
const violations = scan(target);
if (violations.length > 0) {
  console.error(`cancellable-guard: ${violations.length} مخالفة — useCancellableRequest مهجور:`);
  for (const violation of violations) console.error(`- ${violation}`);
  process.exit(1);
}
console.log('cancellable-guard: نظيف — لا عودة للخطّاف المهجور.');
