# دفعة خارطة المثالية السادسة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-6` (فوق `master@57d7da20`، بعد `#413`).
> **لا هجرة ولا تغيير `API`.**

## 1. البنود المغلقة

| البند | اللقطة | الحكم |
|---|---|---|
| `P6-01g/5` — `EntityDelegates` إلى `TanStack Query` | `367` | `APPROVE` (8/8، طفرة إبطال قاتلة) |
| `P6-01g/6` — `PortalStats` إلى `TanStack Query` | `368` | `APPROVE` (فلتر لا يعرض بيانات قديمة + اختبار خطأ) |
| `P6-01g/7` — `EntityChangeLog` إلى `TanStack Query` | `369` | `APPROVE` (8 اختبارات قائمة + حارس المزوّد) |

## 2. البوابات (محليًا)

`oxlint` ✅ · `tsc` ✅ · `vitest` **2013/2013** (192 ملفًا) ✅ · `build` ✅ ·
`guard`/`budget`/`a11y`/`module-size` ✅. لا تغيير خلفي ⇒ `backend-postgres`/`e2e`
تعيدان فقط التحقق العام في `CI`.

## 3. المتبقي المعلن

- `P6-01g`: `ForumPage` (تيار + استطلاع + قراء + تمرير) — **بند كبير مستقل** يحتاج
  تصميمًا لدمج الاستطلاع/الترقيم مع مخزَّن الاستعلامات قبل التنفيذ.
- `P6-06e`: `DocumentResponse`، والبنود المعطّلة على `staging` كما في `359`.

## 4. تنبيه النشر

لا هجرات جديدة (تبقى 10). التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**، ولا
`--idempotent` لهجرة `CONCURRENTLY`.
