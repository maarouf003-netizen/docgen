# 478 — تطبيق هجرة `AddDocumentStatusHistory` على بيئة Supabase الحية

> **التاريخ:** 2026-12-15
> **السبب:** فشل نشر `Render` بسبب `Database:AutoMigrate=false` ووجود هجرة معلّقة واحدة
> (`20261214092444_AddDocumentStatusHistory`) على قاعدة `Supabase` (كانت على 14 صفًّا).
> **الوثائق المرجعية:** `AGENTS.md` (تذكير الهجرات المعلّقة)، `RUN_GUIDE.md` §9،
> `docs/runbooks/statistics-backfill.md`، `docs/audit/476-statistics-phase4-ui-20261215.md`.
> **لا أسرار** في هذه الوثيقة.

## 1) الحالة قبل التطبيق

قياس قراءة فقط عبر `Npgsql`/`pg8000` (بلا أسرار في المخرجات):

| المؤشر | قبل |
|---|---|
| `__EFMigrationsHistory` | 14 صفًّا |
| آخر هجرة | `20261207061248_AddRestorationSourceFields` |
| جدول `DocumentStatusHistory` | غير موجود |
| جداول `public` | 54 |
| صفوف `Documents` | 29 |
| `pg_database_size` | 20,338,355 بايت |
| `dotnet ef migrations list` | 14 مطبّقة + `20261214092444_AddDocumentStatusHistory (Pending)` |

## 2) النسخة الاحتياطية المُتحقَّقة (قبل التطبيق)

- **النوع:** `pg_dump --format=custom` لمخطط التطبيق `public` فقط (بلا `auth/storage/...`
  الداخلية في Supabase؛ وباستثناء بيانات `DataProtectionKeys` وفق سكربت المشروع).
- **الأداة:** `pg_dump`/`pg_restore` 17.11 (مطابقة للمخدم PostgreSQL 17.11 في Supabase) عبر
  `scripts/backup/pg-backup.ps1` خارج المستودع.
- **المسار:** `C:\Users\pc\AppData\Local\DocGenSecrets\backups\docgen-20261215T102354Z.dump`
  (.dump + .sha256 + .meta.json) مشفّرة بـ`EFS` (AES-256) ومقصورة على حساب Windows الحالي.
- **الحجم:** 351,325 بايت.
- **`SHA-256`:** `a1225cdfd3812dd5ee6621d334828080a6a5bd2b22cb8a93e8b5f806a15da6a8`.
- **التحقق (`scripts/backup/verify-backup.ps1`):**
  - `Checksum OK (sha256 a1225cdfd3812dd5ee6621d334828080a6a5bd2b22cb8a93e8b5f806a15da6a8)`.
  - `Archive readable: entries=669 dbname=postgres encryption=none`.
  - `Migrations in archive: count=14 head=20261207061248_AddRestorationSourceFields`.
  - `Backup verification passed (no restore performed)`.
- التحقق أُعيد بعد تشفير الملفات بـ`EFS` ونجح (الشفافية تعمل لحساب Windows الحالي).

> **ملاحظة تشغيلية:** `pg_dump` المحلي لم يكن متوفرًا؛ استُخدمت حزمة PostgreSQL 17.11
> المحمولة في `%TEMP%\pg17client` (خارج المستودع) بعد التحقق من الإصدار.

## 3) تطبيق الهجرة

الأمر المستخدم (بلا سلسلة اتصال في السجل؛ اتصال pooler عبر متغير البيئة):

```powershell
dotnet ef database update --context DocGeneratorPostgresDbContext `
  --project backend/src/DocGenerator.Infrastructure `
  --startup-project backend/src/DocGenerator.Api --no-build
```

المخرجات: `Applying migration '20261214092444_AddDocumentStatusHistory'` ثم `Done.`

## 4) الحالة بعد التطبيق والتحقق

| المؤشر | بعد |
|---|---|
| `__EFMigrationsHistory` | **15 صفًّا** |
| آخر هجرة | **`20261214092444_AddDocumentStatusHistory`** |
| `dotnet ef migrations list` | 15 مطبّقة، **0 `Pending`** |
| جدول `DocumentStatusHistory` | موجود، 0 صفوف |
| فهارس/قيود الجدول | `PK_DocumentStatusHistory` + 5 فهارس (`DocumentId_EffectiveDate_Id`, `EffectiveDate_ToBucket`, `OccurrenceId`, `SourceDelegationId`, `SupersedesId`) |
| جداول `public` | 55 (+1) |
| صفوف `Documents` | 29 (بلا تغيير) |
| `pg_database_size` | 20,403,891 بايت (+65,536) |

الهجرة إضافية وآمنة (جدول جديد فقط)؛ لا تعديل على بيانات قائمة. أُبقي ملف النسخة الاحتياطية
المشفّر خارج المستودع حتى استقرار النشر ثم يُحذف.

## 5) الخطوة التالية (النشر)

- سبب فشل `Render` (الهجرة المعلّقة مع `AutoMigrate=false`) أُزيل؛ إعادة النشر تتم تلقائيًا عند
  دفع/دمج تغيير على `master` أو يدويًا من لوحة `Render` (زر Manual Deploy).
- محاولة استخدام مفتاح `Render` المحلي أعادت `401 Unauthorized`؛ لذلك لم تُستخدم واجهة
  `Render API` من هذه الجلسة.
- تحقق ما بعد النشر: `GET /healthz` = 200، `GET /readyz` = 200، ثم دخان سريع لصفحة
  `/stats` و`/api/stats/manager`.

## 6) ملاحظة أمنية (إجراء مالك — عاجل، مكرر من 466)

الملف المحلي المشفّر `001.txt` يحتوي مفتاح `Render` وكلمة مرور قاعدة `Supabase` وسلسلتَي
اتصال. لم تُنسخ أي قيمة إلى هذا المستند أو المستودع. يوصي الملف نفسه بـ:
1. تغيير مفتاح `Render` وكلمة مرور قاعدة `Supabase` فورًا (البيانات اعتُبرت مكشوفة).
2. حذف النسخة المشفّرة بعد التغيير، وعدم وضع أي سرّ في مجلد المشروع أو سطح المكتب أو أي مجلد متزامن.
