# Runbook — نافذة نشر الهجرات المعلّقة (`P0-04` → `W8b`)

> **الحالة:** **مسودة تشغيلية — لا تُنفَّذ قبل موافقة المالك الصريحة وتأكيد النسخة الاحتياطية.**
> **المرجع الحاكم:** `RUN_GUIDE.md` §9 (القائمة التراكمية + أمان الهجرات) و`AGENTS.md`
> §«Deploy Reminder». **القاعدة الذهبية:** نسخة احتياطية مُتحقَّقة قبل كل شيء، ولا `Down`
> على قاعدة حيّة.

## 1. النطاق والعدد

- القاعدة: **PostgreSQL فقط** عبر `DocGeneratorPostgresDbContext`.
- المطبّق حاليًا: `20261114101737_InitialPostgresBaseline` (صف واحد متوقّع).
- **المعلّق: 9 ملفات هجرة في 8 مجموعات عمل** (تُطبَّق كلها بأمر واحد):

| # | الهجرة | البند | أثرها |
|---|---|---|---|
| 1 | `20261114140029_AddIdempotencyResponseMetadata` | `P0-04` | أعمدة استجابة في `IdempotencyKeys` (إضافي) |
| 2 | `20261114160957_P0_06_OptimisticConcurrency` | `P0-06` | عمود `Version` في 12 جدولًا (إضافي) |
| 3 | `20261114175636_P0_07_SafeConstraints` | `P0-07` | `CHECK ([Version] >= 0)` + فهرس `(BranchId, SectionId)` |
| 4 | `20261114211659_P0_07b_AmountConstraints` | `P0-07b` | 15 قيد `CHECK` على مبالغ `Documents` — **تعتمد على البيانات** |
| 5 | `20261121025258_P3_02_PortalSearchIndexes` | `P3-02` | تفعيل `pg_trgm` |
| 6 | `20261121034750_P3_02_PortalSearchIndex` | `P3-02` | فهرس `GIN trigram` على `Documents.SearchText` |
| 7 | `20261126111327_AddDataProtectionKeys` | `P6-01b` | جدول `DataProtectionKeys` |
| 8 | `20261127105840_W1_DepositExecutedBackfill` | `W1/B1` | هجرة بيانات: `WasDepositExecuted = TRUE` لصفوف الإيداع المنفذة |
| 9 | `20261128201441_W8b_DocumentsCreatedAtIdIndex` | `W8b` | فهرس `("CreatedAt", "Id")` بـ`CONCURRENTLY` |

- **النتيجة المتوقعة بعد التطبيق:** `__EFMigrationsHistory` = **10 صفوف** (Baseline + 9).

## 2. قائمة التحقق (بالترتيب الإلزامي)

### أ) قبل النافذة (T‑48h إلى T‑1h)

- [ ] **موافقة المالك المكتوبة** على التوقيت والتنفيذ (بدونها لا يُنفَّذ أي أمر).
- [ ] تجميد الدمج: لا PR جديد يمسّ `MigrationsPostgres` أو `ModelSnapshot` أثناء النافذة.
- [ ] تحديد نافذة انقطاع كتابة قصيرة (متوقّع 45–60 دقيقة إجمالًا؛ التطبيق نفسه 2–5 دقائق).
- [ ] تجهيز أدوات النسخ: `scripts/backup/pg-backup.ps1` و`verify-backup.ps1` و`pg-restore.ps1`
      (دليلها `docs/runbooks/backup-restore.md`).
- [ ] ضبط متغيّر الاتصال في جلسة النافذة فقط (`POSTGRES_CONNECTION` لـ`dotnet ef`)، **دون
      طبعه أو لصقه في أي سجل/وثيقة**.
- [ ] التأكد من توفّر `pg_trgm` على الخادم (`SELECT 1 FROM pg_available_extensions WHERE name='pg_trgm';`
      يجب أن يعيد صفًا). إن غاب: **أوقف النافذة**.
- [ ] التأكد من مساحة قرص كافية للنسخة + فهرس `Documents` (حجم الفهرس ≈ جزء من حجم الجدول).
- [ ] (مفضّل) بروفة على قاعدة `staging`/حاوية مؤقتة بعد `P5-04`؛ حتى ذلك الحين: بروفة على
      نسخة مستعادة من الإنتاج إلى قاعدة غير إنتاجية.

### ب) قبل التطبيق مباشرة (T‑0)

- [ ] **تسجيل سجل الهجرات الحالي:**
      `SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;` → صف واحد (Baseline).
- [ ] **فحص ما قبل قيد المبالغ (`P0-07b`)** — قراءة فقط، على القاعدة المستهدفة:
      `psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f scripts/p0-07b-preflight.sql`
      أي قيمة سالبة = **إيقاف** وإصلاح البيانات قبل المتابعة (لا تُعدّل يدويًا بلا قرار مالك).
- [ ] **نسخة احتياطية موثّقة:**
      `.\scripts\backup\pg-backup.ps1` (نسخة `custom` + بصمة `SHA-256` + بيانات وصفية بلا أسرار).
- [ ] **تحقق من النسخة:** `.\scripts\backup\verify-backup.ps1 -File <artifact> -ExpectedHead InitialPostgresBaseline`.
- [ ] **استعادة تجريبية واحدة** إلى قاعدة غير إنتاجية:
      `.\scripts\backup\pg-restore.ps1 -File <artifact> -TargetDb <drill_db> -Yes`، وتأكيد وجود
      `__EFMigrationsHistory` و`Documents` وجداول أساسية. **لا انتقال قبل نجاحها.**
- [ ] تسجيل اسم النسخة وبصمتها ووقت الاستعادة التجريبية في سجل النافذة (بلا أسرار).
- [ ] إيقاف النسخة القديمة أو تجهيزها للتراجع (حسب المضيف) — **لا تُشغّل النسخة الجديدة قبل
      نجاح التطبيق والتحقق**.

### ج) التطبيق (أمر واحد فقط)

من مجلد `backend\`:

```powershell
dotnet ef database update --context DocGeneratorPostgresDbContext
```

- **ممنوع** `--context DocGeneratorDbContext` (لا هجرات له بعد `P0-02`).
- **ممنوع** تطبيق سكربت `--idempotent` لهذه المجموعة، وخاصة `W8b` (يلفّ `CONCURRENTLY` في `DO`
  وهو غير صالح داخلها). المسار المعتمد هو أمر `dotnet ef` أعلاه.
- سياسة «صفر تحذيرات» تسري على البناء وقت التصميم؛ أي تحذير = فشل مقصود، أصلحه قبل النافذة.
- إن فشل الأمر: **لا تُعد المحاولة عشوائيًا**. سجّل رسالة الخطأ، أوقف النافذة، وانتقل إلى §5.

### د) التحقق بعد التطبيق (قبل تشغيل النسخة الجديدة)

- [ ] `__EFMigrationsHistory` = **10 صفوف** وبالترتيب نفسه.
- [ ] عدد جداول `public` = **52**.
- [ ] المشغّلات الأربعة موجودة.
- [ ] الفهرس `IX_Documents_CreatedAt_Id` موجود **وصالح**:
      `SELECT indisvalid FROM pg_index WHERE indexrelid = 'public."IX_Documents_CreatedAt_Id"'::regclass;`
      يجب `t`. وإن وُجد فهرس غير صالح من `CREATE INDEX CONCURRENTLY` فاشل: أعد إنشاءه يدويًا
      (`REINDEX INDEX CONCURRENTLY` أو `DROP INDEX CONCURRENTLY` ثم `CREATE INDEX CONCURRENTLY`).
- [ ] الامتداد `pg_trgm` مفعّل وفهرس `GIN` على `Documents.SearchText` موجود.
- [ ] تحقق آلي من تاريخ الهجرات:
      `$env:DOCGEN_MIGRATION_CONNECTION="<connection>"; node scripts/migration-history-check.mjs`
      (يجب ألا يعيد أي `Pending`).
- [ ] تشغيل النسخة الجديدة، ثم `GET /readyz` = `200`، ودخان: دخول + بحث + فتح ملف + تصدير.

### هـ) بعد النافذة

- [ ] فحص دخاني وظيفي (قائمة/تفاصيل/إحصاءات/تنبيهات/بوابة).
- [ ] إزالة سطر كل هجرة من قائمة «المعلّقة» في `RUN_GUIDE.md` §9 و`AGENTS.md` **بنفس التغيير**
      بعد تأكيد النجاح (تُشطب لا تُحذف).
- [ ] توثيق النافذة في `docs/audit/` بتاريخها: النسخة، البصمة، مدة التطبيق، نتائج التحقق،
      وأي انحراف.

## 3. التراجع (Rollback)

- **القاعدة:** استعادة النسخة الاحتياطية حصرًا. **لا `Down` على القاعدة الحيّة**
  (راجع `RUN_GUIDE.md §9` — «سلامة التراجع»).
- استعادة كاملة إلى القاعدة: `pg-restore.ps1 -File <artifact> -TargetDb <db> -Yes`
  (مع `-AllowProduction` وموافقة مكتوبة فقط).
- بعد الاستعادة: تحقق من `__EFMigrationsHistory` (صف Baseline) و`/readyz`، وأعد تشغيل النسخة
  القديمة، ثم وثّق الحادثة عبر `docs/runbooks/postmortem-template.md`.

## 4. المخاطر ومقابلاتها

| الخطر | الاحتمال/الأثر | المقابل |
|---|---|---|
| قيمة سالبة في مبالغ `Documents` تُفشل `P0-07b` | متوسط / إيقاف النافذة | تشغيل `scripts/p0-07b-preflight.sql` مسبقًا، وإصلاح البيانات بقرار مالك قبلها |
| `pg_trgm` غير متاح على الخادم | منخفض / فشل `P3-02` | فحص `pg_available_extensions` قبل النافذة، وتأجيل `P3-02` إن لزم |
| قفل كتابة أثناء بناء فهرس `GIN` (داخل معاملة) | متوسط / توقف كتابة قصير | نافذة قصيرة + حجم جدول معروف؛ مراقبة `pg_stat_activity` |
| `CREATE INDEX CONCURRENTLY` يفشل جزئيًا (فهرس غير صالح) | منخفض / أداء | فحص `indisvalid` أعلاه وإعادة البناء بـ`CONCURRENTLY` |
| نسيان التطبيق ثم نشر النسخة (`AutoMigrate=false`) | مرتفع إن أُهمل / رفض إقلاع | هذا الـrunbook إلزامي؛ الترتيب: نسخة ← تطبيق ← تحقق ← تشغيل |
| نسخة احتياطية غير مجرَّبة | متوسط / فقدان تعافٍ | استعادة تجريبية إلزامية قبل التطبيق |
| تشغيل `--context` خاطئ أو `--idempotent` لـ`W8b` | منخفض / فشل | تحذير صريح في §2‑ج ومنع لصق الأوامر من مصادر أخرى |

## 5. التصعيد

- فشل التطبيق أو تحقق: **أوقف النافذة**، لا تشغّل النسخة الجديدة، وأبلغ المالك مع رسالة الخطأ
  (منقّحة من الأسرار).
- انحراف المخطط: قارن `__EFMigrationsHistory` بسجل الحزمة، واستعد النسخة إن لزم.
- أي قرار بيانات (قيم سالبة، صفوف متعارضة): **قرار مالك مكتوب** قبل التعديل.
