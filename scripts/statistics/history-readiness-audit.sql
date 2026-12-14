-- ============================================================================
-- استطلاع جاهزية البيانات لسجل حالات الملف (DocumentStatusHistory)
-- المرحلة 0 من docs/PLAN-statistics-end-of-period.md — غير حاجب
--
-- قراءة فقط (SELECT) — لا يكتب شيئًا ولا يعدّل أي صف. شغّله على القاعدة
-- المستهدفة قبل التعبئة الرجعية (المرحلة 2)، وسجّل نتيجته في تقرير مؤرخ.
--
-- التشغيل:
--   psql "$DATABASE_URL" -f scripts/statistics/history-readiness-audit.sql
-- أو من Supabase/Render عبر SQL Editor (لصق الملف كاملًا).
--
-- البيانات القديمة تجريبية (قرار المالك 23): النتيجة للعلم فقط ولا توقف
-- التنفيذ؛ الدقة التاريخية مطلوبة من تاريخ التفعيل فصاعدًا.
-- ============================================================================

BEGIN READ ONLY;

WITH entry AS (
    SELECT
        d."Id"                                        AS document_id,
        d."GeneralEntitySide"                         AS side,
        d."IsDraft"                                   AS is_draft,
        d."ExecStatus"                                AS exec_status,
        d."ExecSubStatus"                             AS exec_sub_status,
        d."ExecutedStatus"                            AS executed_status,
        d."IsDeleted"                                 AS is_deleted,
        d."CreatedAt"                                 AS created_at,
        d."StruckOffDate"                             AS struck_off_date,
        d."ExecutedExecutionDate"                     AS executed_execution_date,
        d."ExecutedDepositDate"                       AS executed_deposit_date,
        d."WasDepositExecuted"                        AS was_deposit_executed,
        CASE WHEN d."GeneralEntitySide" IN ('executed', 'deposit')
             THEN d."FileReceiptDate" ELSE NULL END    AS file_receipt_date,
        CASE WHEN d."GeneralEntitySide" = 'intervener'
             THEN d."InterventionDate" ELSE NULL END   AS intervention_date,
        rd."DateParsed"                               AS registration_date,
        CASE
            WHEN d."GeneralEntitySide" IN ('executed', 'deposit')
                THEN COALESCE(d."FileReceiptDate", d."CreatedAt")
            WHEN d."GeneralEntitySide" = 'intervener'
                THEN COALESCE(d."InterventionDate", d."CreatedAt")
            ELSE COALESCE(rd."DateParsed", d."CreatedAt")
        END                                            AS entry_date
    FROM "Documents" d
    LEFT JOIN "DocumentRegistrationDates" rd ON rd."DocumentId" = d."Id"
)
SELECT
    1 AS check_no,
    'ملفات بحالة غير فارغة بلا أي وقعة (DocumentOccurrence)' AS check_name,
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND (NULLIF(BTRIM(e.exec_status), '') IS NOT NULL
               OR NULLIF(BTRIM(e.executed_status), '') IS NOT NULL)
          AND NOT EXISTS (
              SELECT 1 FROM "DocumentOccurrences" o WHERE o."DocumentId" = e.document_id
          )
    ) AS affected_rows,
    'يُعبَّأ من الحقول القانونية أو يُوسم تقديريًا؛ غير حاجب'::text AS note
FROM entry e
UNION ALL
SELECT
    2,
    'منفذ عليها/إيداع بحالة «منفذ» بلا تاريخ تنفيذ/إيداع',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND e.side IN ('executed', 'deposit')
          AND e.executed_status = 'منفذ'
          AND CASE
                  WHEN e.side = 'executed' THEN e.executed_execution_date IS NULL
                  ELSE e.executed_deposit_date IS NULL
              END
    ),
    'تاريخ فعّال مفقود ⇒ احتياط RecordedAt محوّلًا لتاريخ دمشق المحلي (approximate)'
FROM entry e
UNION ALL
SELECT
    3,
    'WasDepositExecuted = true بلا تاريخ إيداع',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND e.was_deposit_executed = true
          AND e.executed_deposit_date IS NULL
    ),
    'يُوسم تقديريًا؛ لا يوقف التنفيذ'
FROM entry e
UNION ALL
SELECT
    4,
    'مناب بحالة «منفذ إنابة» أو «مسترد» بلا ReturnDate',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND d."SourceDelegationId" IS NOT NULL
          AND e.exec_status IN ('منفذ إنابة', 'مسترد')
          AND dl."ReturnDate" IS NULL
    ),
    'تاريخ إتمام الإنابة مفقود ⇒ احتياط RecordedAt approximate'
FROM entry e
JOIN "Documents" d ON d."Id" = e.document_id
LEFT JOIN "DocumentDelegations" dl ON dl."Id" = d."SourceDelegationId"
UNION ALL
SELECT
    5,
    'وقوعات تغيير حالة بلا EventDate',
    COUNT(*),
    'النوع من OccurrenceTypeCatalog؛ التاريخ فارغ ⇒ لا يمكن ترتيبه زمنيًا'
FROM "DocumentOccurrences" o
WHERE o."OccurrenceType" IN ('deferred', 'settled', 'forcible', 'revert', 'referred-to-start', 'struck-off')
  AND o."EventDate" IS NULL
  AND NOT EXISTS (
      SELECT 1 FROM "Documents" d WHERE d."Id" = o."DocumentId" AND d."IsDeleted" = true
  )
UNION ALL
SELECT
    6,
    'تواريخ قانونية نصية غير قابلة للتحليل (الصيغ الخمس)',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND (
              (
                  NULLIF(BTRIM(d."BaraetDate"), '') IS NOT NULL
                  AND BTRIM(d."BaraetDate") !~ '^\s*(\d{1,2}/\d{1,2}/\d{4}|\d{1,2}-\d{1,2}-\d{4}|\d{4}-\d{2}-\d{2})\s*$'
              )
              OR (
                  NULLIF(BTRIM(d."ForcedExecutionDate"), '') IS NOT NULL
                  AND BTRIM(d."ForcedExecutionDate") !~ '^\s*(\d{1,2}/\d{1,2}/\d{4}|\d{1,2}-\d{1,2}-\d{4}|\d{4}-\d{2}-\d{2})\s*$'
              )
              OR (
                  NULLIF(BTRIM(d."TarithDate"), '') IS NOT NULL
                  AND BTRIM(d."TarithDate") !~ '^\s*(\d{1,2}/\d{1,2}/\d{4}|\d{1,2}-\d{1,2}-\d{4}|\d{4}-\d{2}-\d{2})\s*$'
              )
              OR (
                  NULLIF(BTRIM(d."SayerDate"), '') IS NOT NULL
                  AND BTRIM(d."SayerDate") !~ '^\s*(\d{1,2}/\d{1,2}/\d{4}|\d{1,2}-\d{1,2}-\d{4}|\d{4}-\d{2}-\d{2})\s*$'
              )
          )
    ),
    'يُمنع احتياطًا كتاريخ approximate؛ لا يُرفض الملف'
FROM entry e
JOIN "Documents" d ON d."Id" = e.document_id
UNION ALL
SELECT
    7,
    'تاريخ قانوني (DateTime) أقدم من تاريخ دخول الملف',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND (
              (e.executed_execution_date IS NOT NULL
                  AND (e.executed_execution_date AT TIME ZONE 'Asia/Damascus')::date
                      < (e.entry_date AT TIME ZONE 'Asia/Damascus')::date)
              OR (e.executed_deposit_date IS NOT NULL
                  AND (e.executed_deposit_date AT TIME ZONE 'Asia/Damascus')::date
                      < (e.entry_date AT TIME ZONE 'Asia/Damascus')::date)
              OR (e.struck_off_date IS NOT NULL
                  AND (e.struck_off_date AT TIME ZONE 'Asia/Damascus')::date
                      < (e.entry_date AT TIME ZONE 'Asia/Damascus')::date)
              OR (COALESCE(d."StartReferralDate", d."NoFundsDemandDate") IS NOT NULL
                  AND (COALESCE(d."StartReferralDate", d."NoFundsDemandDate") AT TIME ZONE 'Asia/Damascus')::date
                      < (e.entry_date AT TIME ZONE 'Asia/Damascus')::date)
              OR (d."ForcibleTransferDate" IS NOT NULL
                  AND (d."ForcibleTransferDate" AT TIME ZONE 'Asia/Damascus')::date
                      < (e.entry_date AT TIME ZONE 'Asia/Damascus')::date)
          )
    ),
    'شذوذ بيانات: يُقصّ التاريخ إلى تاريخ الدخول مع وسم approximate'
FROM entry e
JOIN "Documents" d ON d."Id" = e.document_id
UNION ALL
SELECT
    8,
    'ملفات منفذ/محال/مشطوب بلا سجل تاريخي قابل للبناء',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND (
              e.exec_status IN ('منفذ بالتسوية', 'منفذ جبريا', 'محال الى البداية', 'مشطوب')
              OR e.executed_status = 'مشطوب'
          )
          AND NOT EXISTS (
              SELECT 1 FROM "DocumentOccurrences" o
              WHERE o."DocumentId" = e.document_id
                AND o."OccurrenceType" IN ('settled', 'forcible', 'referred-to-start', 'struck-off')
          )
    ),
    'مقايضة: إما وقعة قديمة بلا تاريخ أو صف legacy — يُعبَّأ best-effort'
FROM entry e
UNION ALL
SELECT
    9,
    'صفة/حالة غير معروفة (Unknown)',
    COUNT(*) FILTER (
        WHERE e.is_deleted = false
          AND (
              -- الصفة الفارغة صفوف قديمة تُعامل «طالبة تنفيذ» مع وسم legacy (§1.3 بند 0)، لا Unknown.
              (e.side IS NOT NULL
                  AND e.side NOT IN ('applicant', 'executed', 'deposit', 'intervener', 'restoration'))
              OR COALESCE(e.exec_status, '') NOT IN
                 ('', 'منفذ جبريا', 'منفذ بالتسوية', 'تريث', 'منفذ إنابة', 'مسترد', 'محال الى البداية', 'مشطوب')
              OR COALESCE(e.executed_status, '') NOT IN ('', 'منفذ', 'مشطوب')
              OR COALESCE(e.exec_sub_status, '') NOT IN ('', 'منفذ جزئيا', 'منفذ كاملا')
          )
    ),
    'تُستبعد من الإجمالي وتُعرض UnknownStatusCount — لا سقوط صامت (الصفة الفارغة legacy لا Unknown)'
FROM entry e
UNION ALL
SELECT
    10,
    'ملفات محذوفة منطقيًا (IsDeleted = true)',
    COUNT(*) FILTER (WHERE e.is_deleted = true),
    'الافتراضي: مستبعدة من كل الفترات (قرار الخطة F13/F24)'
FROM entry e
UNION ALL
SELECT
    11,
    'إجمالي الملفات غير المحذوفة (للسياق)',
    COUNT(*) FILTER (WHERE e.is_deleted = false),
    'مقام النسب المئوية أعلاه'
FROM entry e;

-- ----------------------------------------------------------------------------
-- توزيع الصفات والحالات (قراءة سياقية للتقاط الصورة)
-- ----------------------------------------------------------------------------
SELECT
    COALESCE("GeneralEntitySide", '(NULL)') AS side,
    COUNT(*) AS total,
    COUNT(*) FILTER (WHERE "IsDeleted" = true) AS deleted,
    COUNT(*) FILTER (WHERE COALESCE("ExecStatus", '') <> '') AS applicant_status_rows,
    COUNT(*) FILTER (WHERE COALESCE("ExecutedStatus", '') <> '') AS executed_status_rows
FROM "Documents"
GROUP BY COALESCE("GeneralEntitySide", '(NULL)')
ORDER BY side;

-- ----------------------------------------------------------------------------
-- نطاق البيانات الزمني (أول/آخر حدث قابل للاستخدام في بناء الفترات)
-- ----------------------------------------------------------------------------
SELECT
    MIN(entry_date) AS first_entry_event,
    MAX(entry_date) AS last_entry_event,
    MIN(occurrence_event) AS first_occurrence_event,
    MAX(occurrence_event) AS last_occurrence_event
FROM (
    SELECT
        CASE
            WHEN d."GeneralEntitySide" IN ('executed', 'deposit')
                THEN COALESCE(d."FileReceiptDate", d."CreatedAt")
            WHEN d."GeneralEntitySide" = 'intervener'
                THEN COALESCE(d."InterventionDate", d."CreatedAt")
            ELSE COALESCE(rd."DateParsed", d."CreatedAt")
        END AS entry_date,
        NULL::timestamptz AS occurrence_event
    FROM "Documents" d
    LEFT JOIN "DocumentRegistrationDates" rd ON rd."DocumentId" = d."Id"
    WHERE d."IsDeleted" = false
    UNION ALL
    SELECT NULL, o."EventDate"
    FROM "DocumentOccurrences" o
    WHERE o."EventDate" IS NOT NULL
) events;

COMMIT;
