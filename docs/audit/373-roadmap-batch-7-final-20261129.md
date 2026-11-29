# دفعة خارطة المثالية السابعة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-7` (فوق `master@e3342a7f`، بعد `#414`).
> **لا هجرة ولا تغيير `API`.**

## 1. البند المغلق

| البند | اللقطة | الحكم |
|---|---|---|
| `P6-01g/3` — `ForumPage` إلى `TanStack Query` + فصل `ForumStream` | `372` + `374` | `APPROVE` (19/19، خمس طفرات قاتلة بعد المراجعة) |

## 2. البوابات (محليًا)

`oxlint` ✅ · `tsc` ✅ · `vitest` **2024/2024** (192 ملفًا) ✅ · `build` ✅ ·
`guard`/`budget`/`a11y`/`module-size` ✅ (لا ملف >600). لا تغيير خلفي ⇒
`backend-postgres`/`e2e` تعيدان التحقق العام في `CI`.

## 3. المتبقي المعلن

- `P6-01g`: الصفحات التي ما زالت على خطّاف `useCancellableRequest` المخصص
  (`AlertsPage`/`AppealDetail`/`PortalFiles`/`StatsPage`…) — ليست `useEffect` خامًا،
  وتُرحَّل عند الحاجة بشرائح.
- `P6-06e`: `DocumentResponse`، والبنود المعطّلة على `staging` كما في `359`.

## 4. تنبيه النشر

لا هجرات جديدة (تبقى 10). التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**، ولا
`--idempotent` لهجرة `CONCURRENTLY`.
