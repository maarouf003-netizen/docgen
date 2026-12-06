# 465 — ملحق 5: عيبان اكتشفتهما `backend-postgres` في CI وإصلاحهما (2026-12-06)

> **المرجع:** الملاحق 1–4 واللقطة `465-public-entity-restoration-20261206.md`.
> **الحالة:** بعد إصلاح حارس عقد البوابة (الملحق 4)، كشفت إعادة تشغيل `backend-postgres` عيبين
> إضافيين في الاختبارات (لا في السلوك) — أُصلحا وأُعيد الدفع. لا أسرار.

## 1) العيبان

| # | الاختبار الساقط | السبب | الإصلاح |
|---|---|---|---|
| 1 | `PostgresBaselineTests.Migrations_ApplyToEmptyDatabase_AndCreateFinalSchema` | يثبّت عدد الهجرات = 12؛ الهجرة الجديدة جعلته 13 (`Expected: 12, Actual: 13`) | `13` + سطر `AddPublicEntityRestoration` في قائمة الهجرات المتوقعة (وأُبقي فحص «لا تغييرات معلّقة» وباقي أعداد الجداول/القيود/المشغّلات كما هي — الهجرة قيد فقط) |
| 2 | `RestorationFilterPostgresTests.SideFilter_And_ArchiveLists_Include_Restoration` | زرع `DocumentBaseNumber` بلا `CreatedById` ⇒ خرق FK `FK_DocumentBaseNumbers_Users_CreatedById` | `CreatedById = user.Id` + `NumberKey` في صف رقم الأساس المزروع |

> العيب (2) في **اختبار جديد** كتبته — لم يظهر محليًا لأن Postgres غير متاح؛ ظهر فورًا في CI،
> وهو بالضبط ما وُسم به: «الادعاء الخلفي غير مثبت حتى بوابة Postgres».

## 2) التحقق المحلي بعد الإصلاح

| الأمر | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | 0 تحذير/0 خطأ |
| `dotnet test tests/DocGenerator.Api.Tests` | 947 نجح · 0 فشل · 650 تخطّي (Postgres) |

## 3) الحالة

- أُعيد تشغيل البوابات على رأس جديد؛ `backend-postgres` هو المُثبت النهائي (يشترط صفر متخطّى).
- بقية البوابات (backend/frontend/guards/audit/migration-guard/e2e/CodeQL/Dependency) كانت خضراء
  على الرأس السابق، وتُعاد تلقائيًا مع الدفع.
