import { spawnSync } from 'node:child_process';
import {
  existsSync,
  mkdtempSync,
  readFileSync,
  readdirSync,
  rmSync,
  statSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

/**
 * `P6-01g/19` — يمنع بقاء آثار تعارض دمج (`<<<<<<<` / `=======` / `>>>>>>>`)
 * في وثائق الخطة والكود. وُجد أثر فعلي في `PERFECTION_ROADMAP.md` من دمج سابق.
 */
const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const TARGETS = [
  join(ROOT, 'docs'),
  join(ROOT, 'frontend', 'src'),
  join(ROOT, 'frontend', 'scripts'),
  join(ROOT, '.github'),
  join(ROOT, 'backend', 'src'),
].filter((path) => existsSync(path));
const OPEN = /^<{7}(?: |$)/;
const CLOSE = /^>{7}(?: |$)/;
const SEPARATOR = /^={7}$/;

function walk(dir, files = []) {
  for (const entry of readdirSync(dir)) {
    if (entry === 'node_modules' || entry === 'dist') continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) walk(full, files);
    else if (/\.(?:md|ts|tsx|css|cs|yml|yaml|json)$/.test(entry)) files.push(full);
  }
  return files;
}

export function scan(paths) {
  const violations = [];
  for (const root of paths) {
    for (const file of walk(root)) {
      const lines = readFileSync(file, 'utf8').split(/\r?\n/);
      let inConflict = false;
      lines.forEach((line, index) => {
        const hit =
          OPEN.test(line) ||
          CLOSE.test(line) ||
          (inConflict && SEPARATOR.test(line));
        if (OPEN.test(line)) inConflict = true;
        if (CLOSE.test(line)) inConflict = false;
        if (hit) {
          violations.push(`${relative(ROOT, file).replaceAll('\\', '/')}:${index + 1}: ${line}`);
        }
      });
    }
  }
  return violations;
}

function selfTest() {
  const dir = mkdtempSync(join(tmpdir(), 'merge-marker-guard-'));
  try {
    // فاصل عنوان Markdown (`=======`) مشروع؛ الحارس يكشفه فقط داخل كتلة تعارض.
    writeFileSync(join(dir, 'ok.md'), '# عنوان\n=======\n', 'utf8');
    writeFileSync(join(dir, 'bad.md'), '<<<<<<< HEAD\nنص\n=======\nآخر\n>>>>>>> فرع\n', 'utf8');
    const found = scan([dir]);
    if (found.length !== 3) throw new Error('الحارس لم يكشف كتلة التعارض كاملة');
    const child = spawnSync(
      process.execPath,
      [fileURLToPath(import.meta.url), '--paths', dir],
      { encoding: 'utf8' },
    );
    if (child.status !== 1) throw new Error('بوابة الخروج لم تُرجع 1 على أثر تعارض');
    console.log('merge-marker-guard: self-test نظيف');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

if (process.argv.includes('--self-test')) selfTest();

const pathsIndex = process.argv.indexOf('--paths');
const targets = pathsIndex > -1 ? [resolve(process.argv[pathsIndex + 1])] : TARGETS;
const violations = scan(targets);
if (violations.length > 0) {
  console.error(`merge-marker-guard: ${violations.length} أثر تعارض:`);
  for (const violation of violations) console.error(`- ${violation}`);
  process.exit(1);
}
console.log('merge-marker-guard: نظيف — لا آثار تعارض دمج.');
