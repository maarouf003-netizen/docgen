-- W11-F2b — تدقيق قراءة فقط: صفوف «أصالة» (أو فارغة/null) مع ورثة في الإنتاج.
--
-- المشكلة: الخلفية صارت ترفض «أصالة» + ورثة عند الكتابة (W11-F2)، لكن الصفوف المخزَّنة
-- سابقًا قد تكون متناقضة (شخص حيّ موسوم «أصالة» ومعه ورثة مورث). الاستعلامات أدناه
-- **قراءة فقط** وتُظهر العدد والعينات لتقرير التصنيف قبل أي تنظيف:
--   * متوفى وُسم خطأً       ⇒ «إضافة لتركة»
--   * حيّ يمثّل تركة        ⇒ «أصالة وإضافة»
--   * غير ذلك               ⇒ مراجعة يدوية
--
-- التشغيل (بعد نسخة احتياطية متحقَّقة، وبصلاحية قراءة):
--   psql "$DATABASE_URL" -f scripts/audit/w11f2b-original-heirs.sql
--
-- ملاحظة: الأسماء PascalCase لأن هجرات EF تنشئها مقتبسة.

SET default_transaction_read_only = on;
SET statement_timeout = '60s';

\echo '== 1) إجمالي الصفوف المتناقضة (أصالة/فارغ/null + ورثة) =='

WITH legacy_applicants AS (
    SELECT a."Id" AS "RowId", a."DocumentId"
    FROM "ExecutionApplicants" a
    JOIN "ExecutedHeirs" h ON h."ExecutionApplicantId" = a."Id"
    WHERE COALESCE(NULLIF(BTRIM(a."RepresentationType"), ''), 'أصالة')
          NOT IN ('إضافة لتركة', 'أصالة وإضافة')
    GROUP BY a."Id", a."DocumentId"
),
legacy_persons AS (
    SELECT p."Id" AS "RowId", p."DocumentId"
    FROM "ExecutedNaturalPersons" p
    JOIN "ExecutedHeirs" h ON h."ExecutedNaturalPersonId" = p."Id"
    WHERE COALESCE(NULLIF(BTRIM(p."RepresentationType"), ''), 'أصالة')
          NOT IN ('إضافة لتركة', 'أصالة وإضافة')
    GROUP BY p."Id", p."DocumentId"
)
SELECT 'execution-applicant' AS "Kind", COUNT(*) AS "Rows", COUNT(DISTINCT "DocumentId") AS "Documents"
FROM legacy_applicants
UNION ALL
SELECT 'executed-natural', COUNT(*), COUNT(DISTINCT "DocumentId")
FROM legacy_persons;

\echo '== 2) عينة طالبي التنفيذ (حتى 100 صف) =='

SELECT a."Id" AS "RowId", a."DocumentId", a."Name", a."Father", a."Family",
       a."RepresentationType", a."DeceasedName", COUNT(h."Id") AS "HeirsCount"
FROM "ExecutionApplicants" a
JOIN "ExecutedHeirs" h ON h."ExecutionApplicantId" = a."Id"
WHERE COALESCE(NULLIF(BTRIM(a."RepresentationType"), ''), 'أصالة')
      NOT IN ('إضافة لتركة', 'أصالة وإضافة')
GROUP BY a."Id", a."DocumentId", a."Name", a."Father", a."Family",
         a."RepresentationType", a."DeceasedName"
ORDER BY a."DocumentId", a."Id"
LIMIT 100;

\echo '== 3) عينة المنفذ عليهم الطبيعيين (حتى 100 صف) =='

SELECT p."Id" AS "RowId", p."DocumentId", p."Name", p."Father", p."Family",
       p."RepresentationType", p."DeceasedName", COUNT(h."Id") AS "HeirsCount"
FROM "ExecutedNaturalPersons" p
JOIN "ExecutedHeirs" h ON h."ExecutedNaturalPersonId" = p."Id"
WHERE COALESCE(NULLIF(BTRIM(p."RepresentationType"), ''), 'أصالة')
      NOT IN ('إضافة لتركة', 'أصالة وإضافة')
GROUP BY p."Id", p."DocumentId", p."Name", p."Father", p."Family",
         p."RepresentationType", p."DeceasedName"
ORDER BY p."DocumentId", p."Id"
LIMIT 100;

\echo '== 4) الملفات التي يظهر فيها الاسم نفسه طرفًا حيًّا ووريثًا (ازدواج محتمل) =='

WITH legacy AS (
    SELECT a."DocumentId", BTRIM(a."Name") AS "Name"
    FROM "ExecutionApplicants" a
    JOIN "ExecutedHeirs" h ON h."ExecutionApplicantId" = a."Id"
    WHERE COALESCE(NULLIF(BTRIM(a."RepresentationType"), ''), 'أصالة')
          NOT IN ('إضافة لتركة', 'أصالة وإضافة')
      AND NULLIF(BTRIM(a."Name"), '') IS NOT NULL
    UNION ALL
    SELECT p."DocumentId", BTRIM(p."Name")
    FROM "ExecutedNaturalPersons" p
    JOIN "ExecutedHeirs" h ON h."ExecutedNaturalPersonId" = p."Id"
    WHERE COALESCE(NULLIF(BTRIM(p."RepresentationType"), ''), 'أصالة')
          NOT IN ('إضافة لتركة', 'أصالة وإضافة')
      AND NULLIF(BTRIM(p."Name"), '') IS NOT NULL
)
SELECT l."DocumentId", l."Name", COUNT(*) AS "Occurrences"
FROM legacy l
GROUP BY l."DocumentId", l."Name"
HAVING COUNT(*) > 1
ORDER BY l."DocumentId", l."Name"
LIMIT 100;

\echo '== انتهى التدقيق (قراءة فقط). لا تُنفَّذ أي كتابة قبل قرار مالك موثّق. =='
