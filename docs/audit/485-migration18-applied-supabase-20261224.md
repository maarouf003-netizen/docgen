# تطبيق الهجرة الثامنة عشرة `AddAssetMovableDescription` على Supabase الحية — 2026-12-24

- **الفرع:** `feature/new-file-identity-other-movables`.
- **الهجرة:** `20261224095817_AddAssetMovableDescription` (عمود
  `Assets.MovableDescription` `character varying(1000)` قابل للفراغ لنوع «منقولات أخرى»؛
  إضافية وآمنة — `ALTER TABLE ... ADD` بلا قيود/فهارس/إعادة كتابة جدول).
- **قبل التطبيق:** `dotnet ef migrations list` أظهر 17 مطبّقة و`AddAssetMovableDescription`
  بحالة `Pending`، وسكربت الهجرة تحقق أنه يتضمن `START TRANSACTION` + `ALTER TABLE` +
  إدراج صف في `__EFMigrationsHistory` + `COMMIT` فقط.
- **الأمر المستخدم:** `dotnet ef database update --context DocGeneratorPostgresDbContext`
  **فقط** (لا `--context DocGeneratorDbContext`)، بسلسلة الاتصال المقروءة من مدير الأسرار
  المحلي دون كتابتها في المستودع.

## نتيجة التطبيق

```text
Acquiring an exclusive lock for migration application.
Applying migration '20261224095817_AddAssetMovableDescription'.
Done.
```

## التحقق بعد التطبيق

```text
migration-history-check: نظيف — الملفات 18، المطبَّق 18، المعلّق 0.
```

- `dotnet ef migrations list` بلا أي `Pending`.
- `__EFMigrationsHistory` = **18 صفًّا**، و**0 هجرة معلّقة**.
- لا أسرار أو سلاسل اتصال في هذا التقرير.
- بعد التطبيق حُدِّثت قوائم المراقبة في `AGENTS.md` و`RUN_GUIDE.md` §9 (وسجل قائمة التحقق).
