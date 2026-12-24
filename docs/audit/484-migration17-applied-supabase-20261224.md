# تطبيق الهجرة السابعة عشرة `AddLawsuitBaseNumber` على Supabase الحية — 2026-12-24

- **الفرع/الطلب:** `feature/precautionary-seizure-tweaks` — PR #521.
- **الهجرة:** `20261224075634_AddLawsuitBaseNumber` (عمود `Documents.LawsuitBaseNumber`
  varchar(100) قابل للفراغ + قيد `CHECK` واحد `CK_Documents_LawsuitBaseNumber_RequiresPrecSel`
  يربطه بنوع السند «احتياطي»).
- **الأمر المستخدم:** `dotnet ef database update --context DocGeneratorPostgresDbContext`
  **فقط** (لا `--context DocGeneratorDbContext`)، بسلسلة الاتصال المقروءة من مدير الأسرار
  المحلي دون كتابتها في المستودع.

## نتيجة التطبيق

```text
Applying migration '20261224075634_AddLawsuitBaseNumber'.
Done.
```

## التحقق بعد التطبيق

```text
migration-history-check: نظيف — الملفات 17، المطبَّق 17، المعلّق 0.
history-check exit=0
```

- `__EFMigrationsHistory` = **17 صفًّا**، و**0 هجرة معلّقة**.
- لا أسرار أو سلاسل اتصال في هذا التقرير.
- بعد التطبيق حُدِّثت قوائم المراقبة في `AGENTS.md` و`RUN_GUIDE.md` §9 (وسجل قائمة التحقق)
  و`docs/DEPLOYMENT_HANDOFF.md` (المتوقع 17، آخرها `AddLawsuitBaseNumber`).
