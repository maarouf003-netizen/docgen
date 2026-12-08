/**
 * W8b-F6 — حارس أثر الهجرات الـidempotent (Concurrency Safety).
 *
 * **السبب:** مولّد EF يلفّ كل هجرة داخل كتلة `DO $EF$ … $EF$;` في السكربت الـidempotent،
 * وPostgreSQL **يمنع** `CREATE [UNIQUE] INDEX CONCURRENTLY` داخل كتلة معاملة/`DO`. فأي هجرة
 * تُنشئ فهرسًا بهذه الطريقة يجعل أثرها الـidempotent **غير قابل للتطبيق** (لل مراجعة فقط)،
 * والنشر عبر `dotnet ef database update` حصرًا.
 *
 * **المبدأ:** يتفحص **الأثر المولَّد** (لا مصدر `.cs` التقريبي) ويفشل إن وُجد
 * `CREATE INDEX CONCURRENTLY` داخل `DO $EF$` لهجرة **غير** مدرجة في
 * `scripts/migration-concurrency-allowlist.json`. هذا يمنع إضافة هجرة CONCURRENTLY جديدة
 * بلا مراجعة واعية، ويُبقي `CI` أخضر اليوم (‏`W8b` مدرجة).
 *
 * التشغيل:
 *   node scripts/migration-concurrency-guard.mjs [path-to-idempotent.sql]
 *   node scripts/migration-concurrency-guard.mjs --self-test
 *
 * الافتراضي: `artifacts/migrations/pg-idempotent.sql` (مخرج `CI` قبل وسمه `REVIEW-ONLY`).
 */
import { readFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(import.meta.dirname, '..');
const DEFAULT_ARTIFACT = join(ROOT, 'artifacts', 'migrations', 'pg-idempotent.sql');
const ALLOWLIST_PATH = join(ROOT, 'scripts', 'migration-concurrency-allowlist.json');

const CONCURRENT_INDEX_RE =
  /CREATE\s+(?:UNIQUE\s+)?INDEX\s+CONCURRENTLY\s+(?:IF\s+NOT\s+EXISTS\s+)?"?([A-Za-z0-9_.]+)"?/gi;
// `i`: مولّد EF يكتب `DO $EF$` كبيرًا اليوم، لكن معرّفًا بحروف صغيرة يجب ألا يمرّر تجاوزًا.
const DO_BLOCK_RE = /DO\s+\$EF\$([\s\S]*?)\bEND\s+\$EF\$;/gi;
// حارس المولّد نفسه — أول ظهور له في الكتلة هو الهجرة صاحبة الكتلة (EF يولّد كتلة لكل هجرة).
const GUARD_ID_RE =
  /IF\s+NOT\s+EXISTS\s*\(\s*SELECT\s+1\s+FROM\s+"__EFMigrationsHistory"\s+WHERE\s+"MigrationId"\s*=\s*'([^']+)'/i;

/**
 * يعيد المخالفات: فهارس CONCURRENTLY داخل DO لهجرة غير مدرجة.
 *
 * المصدر هو **حارس المولّد** (`IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE
 * "MigrationId" = '…')`) وليس أي ذكر لمعرّف:
 * - «أول ذكر» قد يلتقط إشارة داخل جسم هجرة (استعلام إصلاح مشروط) فينسب العبارة خطأً.
 * - «آخر ذكر يسبق العبارة» يسمح بتجاوز: جسم هجرة يذكر معرّفًا مُدرجًا قبل `CONCURRENTLY`.
 *
 * @param {string} sql
 * @param {Set<string>} allowed
 * @returns {{ migrationId: string, index: string }[]}
 */
export function findViolations(sql, allowed) {
  const violations = [];
  for (const match of sql.matchAll(DO_BLOCK_RE)) {
    const block = match[1];
    const guardId = GUARD_ID_RE.exec(block)?.[1];
    // فشل مغلق: كتلة بلا حارس المولّد لا تُنسب إلى أي معرّف (كان الاحتياط «أول ذكر» يسمح
    // بتمرير كتلة تذكر معرّفًا مُدرجًا بلا حارس). `(unknown)` ليس في القائمة ⇒ مخالفة.
    const migrationId = guardId ?? '(unknown)';
    for (const indexMatch of block.matchAll(CONCURRENT_INDEX_RE)) {
      if (!allowed.has(migrationId)) {
        violations.push({ migrationId, index: indexMatch[1] });
      }
    }
  }
  return violations;
}

/** @returns {Set<string>} */
function readAllowlist() {
  if (!existsSync(ALLOWLIST_PATH)) return new Set();
  let parsed;
  try {
    // بعض المحررات تكتب BOM؛ نتحمّله بدل الانهيار.
    parsed = JSON.parse(readFileSync(ALLOWLIST_PATH, 'utf8').replace(/^\uFEFF/, ''));
  } catch {
    console.error(
      'migration-concurrency-guard: scripts/migration-concurrency-allowlist.json ليس JSON صالحًا.',
    );
    process.exit(1);
  }
  return new Set(
    (Array.isArray(parsed.entries) ? parsed.entries : []).map((entry) => entry.migration),
  );
}

function selfTest() {
  const cases = [
    { name: 'فارغ', sql: '', allowed: [], expect: 0 },
    { name: 'سكربت عادي (لا DO)', sql: 'CREATE INDEX "IX_x" ON "T" ("a");', allowed: [], expect: 0 },
    { name: 'DO بلا CONCURRENTLY', sql: 'DO $EF$ BEGIN SELECT 1; END $EF$;', allowed: [], expect: 0 },
    {
      name: 'CONCURRENTLY داخل DO لهجرة مُدرجة',
      sql:
        'DO $EF$\nBEGIN\n IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261128201441_W8b_DocumentsCreatedAtIdIndex\') THEN\n CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_a" ON "T" ("a");\n END IF;\nEND $EF$;',
      allowed: ['20261128201441_W8b_DocumentsCreatedAtIdIndex'],
      expect: 0,
    },
    {
      name: 'CONCURRENTLY داخل DO لهجرة غير مُدرجة',
      sql:
        'DO $EF$\nBEGIN\n IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261201000000_Bad\') THEN\n CREATE INDEX CONCURRENTLY "IX_b" ON "T" ("b");\n END IF;\nEND $EF$;',
      allowed: [],
      expect: 1,
    },
    {
      // F6-R1: معرّف كتلة بحروف صغيرة لا يمرّر تجاوزًا.
      name: 'DO $ef$ بحروف صغيرة يُفحص أيضًا',
      sql:
        'do $ef$\nBEGIN\n IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261201000000_Bad\') THEN\n CREATE INDEX CONCURRENTLY "IX_c" ON "T" ("c");\n END $ef$;',
      allowed: [],
      expect: 1,
    },
    {
      // F6-R2: جسم هجرة غير مُدرجة يذكر معرّف W8b المُدرج (استعلام إصلاح مشروط) قبل
      // `CREATE INDEX CONCURRENTLY` — النسبة إلى «آخر ذكر» كانت تُمرّره خطأً.
      name: 'جسم الهجرة يذكر معرّفًا مُدرجًا قبل CONCURRENTLY',
      sql:
        'DO $EF$\nBEGIN\n IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261201000000_BadRepair\') THEN\n IF EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261128201441_W8b_DocumentsCreatedAtIdIndex\') THEN NULL; END IF;\n CREATE INDEX CONCURRENTLY "IX_d" ON "T" ("d");\n END IF;\nEND $EF$;',
      allowed: ['20261128201441_W8b_DocumentsCreatedAtIdIndex'],
      expect: 1,
    },
    {
      // فشل مغلق: كتلة بلا حارس المولّد لا تُنسب إلى أي معرّف مُدرج (كان الاحتياط يسمح بتمريرها).
      name: 'كتلة بلا حارس المولّد ⇒ (unknown) مخالفة',
      sql:
        'DO $EF$\nBEGIN\n SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = \'20261128201441_W8b_DocumentsCreatedAtIdIndex\';\n CREATE INDEX CONCURRENTLY "IX_f" ON "T" ("f");\nEND $EF$;',
      allowed: ['20261128201441_W8b_DocumentsCreatedAtIdIndex'],
      expect: 1,
    },
  ];

  let failed = 0;
  for (const testCase of cases) {
    const got = findViolations(testCase.sql, new Set(testCase.allowed)).length;
    if (got !== testCase.expect) {
      console.error(`  [FAIL] ${testCase.name}: متوقع ${testCase.expect}، وُجد ${got}`);
      failed += 1;
    } else {
      console.log(`  [ok] ${testCase.name}`);
    }
  }

  if (failed > 0) {
    console.error('migration-concurrency-guard: self-test فشل.');
    process.exit(1);
  }
  console.log(`migration-concurrency-guard: self-test نظيف (${cases.length} حالات).`);
}

const arg = process.argv[2];
if (arg === '--self-test') {
  selfTest();
} else {
  const artifactPath = arg ? join(ROOT, arg) : DEFAULT_ARTIFACT;
  if (!existsSync(artifactPath)) {
    console.error(`migration-concurrency-guard: لم يُعثر على أثر الهجرات: ${artifactPath}`);
    console.error(
      'ولّد السكربت أولًا: dotnet ef migrations script --idempotent --context DocGeneratorPostgresDbContext --project backend/src/DocGenerator.Infrastructure --startup-project backend/src/DocGenerator.Api -o artifacts/migrations/pg-idempotent.sql',
    );
    process.exit(1);
  }

  const sql = readFileSync(artifactPath, 'utf8');
  const allowed = readAllowlist();
  const violations = findViolations(sql, allowed);

  if (violations.length > 0) {
    console.error(
      'migration-concurrency-guard: فشل — CREATE INDEX CONCURRENTLY داخل DO لهجرة غير مُدرجة في القائمة:',
    );
    for (const violation of violations) {
      console.error(`  - ${violation.migrationId}: INDEX ${violation.index}`);
    }
    console.error('');
    console.error(
      'السكربت الـidempotent لمثل هذه الهجرة غير قابل للتطبيق (CONCURRENTLY داخل DO)؛ النشر عبر dotnet ef database update.',
    );
    console.error(
      'إن كانت الهجرة معتمدة: أضفها إلى scripts/migration-concurrency-allowlist.json مع سبب موثّق.',
    );
    process.exit(1);
  }

  console.log(
    `migration-concurrency-guard: نظيف — لا CONCURRENTLY داخل DO لهجرة غير مُدرجة (${allowed.size} قيد سماح).`,
  );
}
