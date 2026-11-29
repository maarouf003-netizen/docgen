# دفعة خارطة المثالية التاسعة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-9` (فوق `master@19f09cd3`، بعد `#416`).
> **لا هجرة ولا تغيير `API`/خلفية.** عدد الهجرات يبقى **10**.

## 1. البنود المغلقة

| البند | اللقطة | الحكم |
|---|---|---|
| `P6-01g/8` — `PortalFiles` إلى `useQuery` | `378` | `APPROVE` (19/19) |
| `P6-01g/9` — `PortalFileCorrespondence` إلى `useQuery` | `378` | `APPROVE` (7/7) |

المكسب: مفتاح النطاق `['portal','my-scope']` مشترك مع `PortalStats` (طلب واحد عبر
الصفحتين)، ومفتاح القائمة يحمل البحث المؤجَّل، و`keepPreviousData` يمنع وميض الصفوف
وادعاء «لا توجد» الكاذب، ومفتاح الهوية `['portal','file', id]` يمنع خلط ملفين.

## 2. المراجعة المستقلة

`docs/audit/379-batch-9-independent-review-20261129.md` — **APPROVE WITH FOLLOW-UP**
بلا `BLOCK`. المتابعات المغلقة:

| # | المتابعة | الاختبار المغلق | الطفرة |
|---|---|---|---|
| `F1` | `enabled` بلا تغطية | «بلا `:id` لا يُطلق طلب» | حذف `enabled` ⇒ **فشل** |
| `F2` | تعطيل الترقيم/التصدير أثناء الطلب بلا تغطية | «أثناء طلب الترقيم تُعطَّل الأزرار» | `isLoading` بدل `isFetching` ⇒ **فشل** |
| `F4` | مشاركة مفتاح النطاق بلا تغطية | «النطاق مشترك مع `PortalStats`» | تغيير المفتاح ⇒ **فشل** |

## 3. البوابات (محليًا، مقيسة)

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `vitest` **2032/2032** (192 ملفًا) ✅ ·
`build` ✅ · `guard` (CSP) ✅ · `budget` (1801.6kB، ضمن الميزانية) ✅ ·
`a11y-guard` (310 ملفًا) ✅ · `module-size-guard` (0 فوق 600) ✅.

## 4. الطفرات

سبع طفرات قاتلة: `staleTime: 0`، حذف `keepPreviousData`، مفتاح ببحث خام، إسقاط `id`،
حذف `enabled`، `isLoading` بدل `isFetching`، تغيير مفتاح النطاق.

## 5. المتبقي المعلن

- `P6-01g`: بقية صفحات `useCancellableRequest` (`PortalFileDetail`، `AppealsList`/
  `AppealDetail`، `CalendarPage`، `StatsPage`، `SuggestionsPage`/`Rotation`…).
- `P6-06e`: `DocumentResponse` (يحتاج قرار nullability).
- البنود المعطّلة على `staging`/قرار المالك كما في `359`.

## 6. تنبيه النشر

لا هجرات جديدة (10). التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**؛ ولا
`--idempotent` لهجرة `CONCURRENTLY` (`W8b`).
