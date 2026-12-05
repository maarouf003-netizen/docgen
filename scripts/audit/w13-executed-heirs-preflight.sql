-- W13 preflight: قياس كل صفوف ExecutedHeirs قبل هجرة الحذف (قراءة فقط — لا كتابة).
-- شغّله على البيئة الهدف قبل `dotnet ef database update --context DocGeneratorPostgresDbContext`.
-- الغرض: قياس الأثر الكامل (لا الصفوف المتناقضة فقط) قبل DROP TABLE، لأن الهجرة تحذف
-- صفوف الورثة الحقيقية وتنقلب دلالة صف «إضافة لتركة» الأب من «متوفى» إلى «وارث حيّ».

-- 1) الإجمالي وعدد الملفات المتأثرة
SELECT
    COUNT(*)                        AS total_heirs,
    COUNT(DISTINCT "DocumentId")    AS affected_documents
FROM "ExecutedHeirs";

-- 2) توزيع الورثة حسب صفة طالب التنفيذ الأب ونوع تمثيله
SELECT
    a."RepresentationType"          AS applicant_representation,
    COUNT(h."Id")                   AS heirs,
    COUNT(DISTINCT h."DocumentId")  AS documents
FROM "ExecutedHeirs" h
JOIN "ExecutionApplicants" a ON a."Id" = h."ExecutionApplicantId"
GROUP BY a."RepresentationType"
ORDER BY heirs DESC;

-- 3) توزيع الورثة حسب صفة الشخص الطبيعي المنفذ عليه الأب
SELECT
    p."RepresentationType"          AS person_representation,
    COUNT(h."Id")                   AS heirs,
    COUNT(DISTINCT h."DocumentId")  AS documents
FROM "ExecutedHeirs" h
JOIN "ExecutedNaturalPersons" p ON p."Id" = h."ExecutedNaturalPersonId"
GROUP BY p."RepresentationType"
ORDER BY heirs DESC;

-- 4) صفوف «إضافة لتركة/أصالة وإضافة» + ورثة: هي التي تُحذف صفوفها وتنقلب دلالة صفها الأب.
SELECT
    COUNT(h."Id")                   AS estate_heirs,
    COUNT(DISTINCT h."DocumentId")  AS documents
FROM "ExecutedHeirs" h
LEFT JOIN "ExecutionApplicants" a ON a."Id" = h."ExecutionApplicantId"
LEFT JOIN "ExecutedNaturalPersons" p ON p."Id" = h."ExecutedNaturalPersonId"
WHERE COALESCE(a."RepresentationType", p."RepresentationType")
      IN ('إضافة لتركة', 'أصالة وإضافة');

-- 5) عيّنة للمراجعة اليدوية (أول 20 صفًا)
SELECT
    h."Id",
    h."DocumentId",
    h."HeirName",
    h."HeirFather",
    h."HeirFamily",
    COALESCE(a."Name", p."Name")        AS parent_party,
    a."RepresentationType"              AS applicant_rep,
    p."RepresentationType"              AS person_rep,
    COALESCE(a."DeceasedName", p."DeceasedName") AS deceased_name
FROM "ExecutedHeirs" h
LEFT JOIN "ExecutionApplicants" a ON a."Id" = h."ExecutionApplicantId"
LEFT JOIN "ExecutedNaturalPersons" p ON p."Id" = h."ExecutedNaturalPersonId"
ORDER BY h."Id"
LIMIT 20;
