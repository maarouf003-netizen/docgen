# دليل تشغيل تعبئة سجل حالات الملف والتحقق (المرحلة 2)

> **المرجع:** `docs/PLAN-statistics-end-of-period.md` §3.5 و§7 و§8 (المرحلة 2).
> **الأداة:** `backend/tools/DocGenerator.StatisticsBackfill`.
> **لا أسرار:** لا تضع سلاسل اتصال في هذا الملف؛ استخدم متغيرات البيئة.

## 1) الترتيب الآمن (إلزامي)

1. **نسخة احتياطية مُتحقَّقة** + استعادة مجرَّبة (`docs/runbooks/backup-restore.md`).
2. تطبيق الهجرة (إن لم تُطبَّق بعد):
   ```powershell
   dotnet ef database update --context DocGeneratorPostgresDbContext
   ```
   **فقط** هذا السياق. تحقق: `__EFMigrationsHistory` = **15 صفًّا** (آخرها `AddDocumentStatusHistory`).
3. **نشر الكاتب** (نسخة المرحلة 1 على الأقل) — لا تُشغّل التعبئة على نسخة قديمة لا تكتب السجل.
4. **محاكاة جافة** للتعبئة + التحقق (لا تكتب شيئًا):
   ```powershell
   $env:DATABASE_URL = "postgres://..."
   dotnet run -c Release --project backend/tools/DocGenerator.StatisticsBackfill -- `
     --activation-date=1/8/2026 --batch-size=500
   ```
   راجع `backfill.documentsBackfilled/rowsPlanned/approximateRows` و`verification.failedDocuments`.
5. **تنفيذ التعبئة فعليًا** (idempotent — تُحذف صفوف `backfill` للملف بلا سجل حي وتُعاد):
   ```powershell
   dotnet run -c Release --project backend/tools/DocGenerator.StatisticsBackfill -- `
     --activation-date=1/8/2026 --apply --batch-size=500
   ```
   - الملفات التي تملك أي صف `Source != backfill` **تُتخطى** (`skippedWithLiveHistory`).
   - كل دفعة داخل معاملة واحدة؛ فشل دفعة يُرجعها ولا يمسّ غيرها.
   - رمز الخروج `1` إن كان `verification.failedDocuments > 0`.
6. **تحقق فقط** (بعد التعبئة أو عند الشك):
   ```powershell
   dotnet run -c Release --project backend/tools/DocGenerator.StatisticsBackfill -- `
     --activation-date=1/8/2026 --verify-only
   ```
   **شرط القبول:** `failedDocuments = 0` للفترة من تاريخ التفعيل فصاعدًا. أي فشل = تحقيق
   قبل المتابعة (لا تفعيل للوضع التاريخي). إخراج هذا الوضع يحمل `mode = "verify-only"`
   و`dryRun = null` و`backfill = null` (لا يُوصف كمحاكاة جافة).
   > **مهم:** `ActivationDate` يجب أن يساوي **تاريخ نشر الكاتب أو بعده**؛ أي ملف تغيّر
   > بعد هذا التاريخ يجب أن يكون صفّه الحاكم `manual`/`system` لا `backfill`، وإلا فشل التحقق
   > عمدًا (لأنه لا إثبات أن الكاتب الحيّ يسجّل الفترة الجديدة).
7. **تفعيل الوضع التاريخي** (بعد نجاح التحقق):
   اضبط في بيئة النشر:
   ```text
   Statistics__HistoricalMode=true
   Statistics__ActivationDate=1/8/2026
   ```
   ثم أعد تشغيل النسخة (أو انشر الإعداد). التراجع: أعِد `HistoricalMode=false`.

## 2) ما تقرؤه الأداة

- `DocumentOccurrences` (تسوية/جبري/تريث/إحالة/تراجع/شطب/تجديد/استرداد) وتفاصيل `Details`.
- حقول التواريخ القانونية على `Documents`.
- `DocumentFieldChanges` + `AuditLogs` لتغيّرات `ExecStatus/ExecSubStatus/ExecutedStatus`
  عند غياب الوقعة.
- `DocumentDelegations.ReturnDate` لإتمام الإنابة.

## 3) الدقة والوسوم

- `Confidence = exact`: تاريخ قانوني صريح (حقل/تفاصيل وقعة).
- `Confidence = approximate`: احتياطي (وقت الوقعة/التدقيق UTC→دمشق، أو الحالة الحالية بلا تاريخ).
- `Source = backfill` لكل ما تولّده الأداة. الفترات القديمة تُقبل تقديرية؛ الدقة مطلوبة من
  `Statistics:ActivationDate` فصاعدًا.

## 4) ملاحظات تشغيلية

- **Idempotency:** إعادة التنفيذ آمنة؛ صفوف `backfill` لملف بلا سجل حي تُحذف وتُعاد.
- **لا تمسّ** صفوف الكتاب الحيّ (`manual`/`system`).
- **الأداء:** دفعات 500 افتراضيًا؛ زد/أنقص `--batch-size` حسب حجم القاعدة.
- **التراجع:** إيقاف النسخة الجديدة آمن (الجدول غير مستخدم من القديمة)؛ إيقاف الوضع
  التاريخي بالإعداد. لا حذف للجدول إلا بقرار منفصل.
- **Runtime:** قبل النشر تأكد من runtime المضيف 10.0.16+ (بند `GHSA-jhxf-6qff-p2jg`).
