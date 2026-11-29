# دفعة خارطة المثالية الثامنة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-8` (فوق `master@c859cdb0`، بعد `#415`).
> **لا هجرة ولا تغيير إنتاجي/`API`.**

## 1. البند المغلق

| البند | اللقطة | الحكم |
|---|---|---|
| `P6-03f` — `axe`/375px لخمس شاشات إدارة | `375` | `APPROVE WITH FOLLOW-UP` (التنفيذ في `CI`) |

الاختبارات: سطح مكتب 5 شاشات + جوال 3 شاشات؛ `playwright --list` = **49**.

## 2. البوابات (محليًا)

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `playwright --list` ✅ (49).
لا تغيير إنتاجي ⇒ بقية البوابات تعيد التحقق العام في `CI` (بما فيها `e2e`).

## 3. المتبقي المعلن

- `P6-01g`: بقية الصفحات على `useCancellableRequest` (ليست `useEffect` خامًا).
- `P6-06e`: `DocumentResponse`.
- البنود المعطّلة على `staging`/قرار مالك كما في `359`.

## 4. تنبيه النشر

لا هجرات جديدة (10). التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**، ولا
`--idempotent` لهجرة `CONCURRENTLY`.
