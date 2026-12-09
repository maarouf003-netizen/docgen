# وثائق جاهزية إنتاج ملغاة — مرجع نشر واحد

> **التاريخ:** 2026-12-09 · **النوع:** ملاحظة تدقيق جديدة (لا تعديل على لقطات مجمّدة).
> **السبب:** منع تسليم مهندس النشر وثائق تحتوي خيارات أُزيلت أو قيمًا تمنع الإقلاع.

## 1) الوثائق الملغاة

| الوثيقة | لماذا لا تُستخدم |
|---|---|
| `docs/audit/production-readiness/DEPLOY-CHECKLIST-final.md` | سطر 28 يطلب `dotnet ef database update --context DocGeneratorDbContext` (سياق SQLite لا هجرات له)، وسطر 55 يطلب `CspReportOnly=true` في الإطلاق — بينما `SecurityProductionPosture` **يرفض الإقلاع** في `Production` بهذه القيمة. |
| `docs/audit/production-readiness/ENV-VARIABLES.md` و`ENV-VARIABLES-final.md` | تطلب `Database__UsePostgres=true` (سطر 21 وما بعده) وهو خيار غير موجود بعد `ADR-0001`، وتذكر `Database__AllowSqliteInProduction` الملغى. |
| `docs/audit/production-readiness/READINESS-REPORT-final.md` | لقطة 2026-10-17؛ نتائجها/مخاطرها تغيّرت (CSP مفروض، الخطوط ذاتية الاستضافة، هجرات 14). تُقرأ كتاريخ فقط. |

## 2) المرجع الحالي الوحيد

- `RUN_GUIDE.md` §9 (تطبيق الهجرات، الأمان الإنتاجي، النسخ/الاستعادة).
- `DEPLOYMENT_HANDOFF.md` (حزمة التسليم الحالية، 14 هجرة، تصحيح ادعاء «لا حذف»).
- `docs/RELEASE_CHECKLIST.md` (بوابات وتوقيع النشر).

## 3) قواعد ملزمة

- **لا** تشغيل `--context DocGeneratorDbContext` على أي بيئة.
- **لا** `CspReportOnly=true` في `Production`؛ اضبط `false`.
- **لا** `Database__UsePostgres`؛ اضبط `DATABASE_URL` أو `ConnectionStrings__DefaultConnection`.
- **قبل النشر:** نسخة احتياطية متحقَّقة، ثم
  `dotnet ef database update --context DocGeneratorPostgresDbContext`، ثم تحقق
  `__EFMigrationsHistory` = 14 (أو العدد الحالي بعد أي هجرة جديدة)، ثم انشر.

> اللقطات المجمّدة لا تُحرَّر (سياسة `docs/audit`)؛ هذا الملف هو مؤشر الإلغاء الرسمي.
