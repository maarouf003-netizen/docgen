# دفعة خارطة المثالية العاشرة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-10` (فوق `master@7b899dca`، بعد `#417`).
> **لا هجرة ولا تغيير `API`/خلفية.** عدد الهجرات يبقى **10**.

## 1. البنود المغلقة

| البند | اللقطة | الحكم |
|---|---|---|
| `P6-01g/10` — `PortalFileDetail` إلى أربعة استعلامات | `381` + `383` | `APPROVE` (22/22) |
| `P6-01g/11` — `SuggestionsPage` إلى `useQuery`/`useMutation` | `381` + `383` | `APPROVE` (9/9) |

المكسب: مفتاح الملف `['portal','file', id]` مشترك مع صفحة المراسلات (لا جلب مكرر عند
التنقل)، ومفاتيح الأقسام محمّلة بالمعرّف (لا خلط ملفين)، واستعلام الاقتراحات بمفتاح صفحة
مع `keepPreviousData`، والتعليم عبر `useMutation` + `setQueriesData` (تحديث فوري بلا
إعادة جلب الصفحة).

## 2. المراجعة المستقلة

`docs/audit/382-batch-10-independent-review-20261129.md` — **APPROVE WITH FOLLOW-UP**
بلا `BLOCK`، كشفت **انحدارين حقيقيين** أُغلقا في الملحق `383`:

| # | المتابعة | الحل | الحارس |
|---|---|---|---|
| `F1` | فشل إعادة الجلب الخلفية يُسقط آخر بيانات ناجحة (تفاصيل + مراسلات) | حجب عند غياب البيانات فقط + شريط غير حاجب | اختبارا `invalidateQueries` على الصفحتين |
| `F2` | نقر مزدوج على «التالي» يقفز لصفحة 3 | تعطيل الزرين أثناء `isFetching` | اختبار التعطيل وعدم طلب صفحة 3 |
| `F3` | تغطية مؤشر تحميل الإجراءات | `loading = isFetching` | اختبار إعادة جلب معلّقة |
| `F4` | عقد «كل صفحات المخزَّن» بلا تغطية | — | اختبار مخزَّن صفحة أخرى ينقلب `isRead` |
| `F5` | تصحيحات توثيقية/أعداد | 22 و9 و2043 | قياس فعلي |

## 3. البوابات (محليًا، مقيسة)

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `vitest` **2043/2043** (192 ملفًا) ✅ ·
`build` ✅ · `guard` (CSP، 96 ملفًا) ✅ · `budget` (1802.5kB ضمن الميزانية) ✅ ·
`a11y-guard` (310 ملفًا) ✅ · `module-size-guard` (0 فوق 600) ✅.

## 4. الطفرات (عشر قاتلة)

إسقاط `id` من مفتاح الملف · حذف شرط بقاء شريط الإعادة · حذف `isFetching` من حارس التركيز ·
`isPending` بدل `isFetching` لبطاقة الإجراءات · حذف `keepPreviousData` ·
إفراغ `onSuccess` من `setQueriesData` · `setQueriesData` ← `setQueryData` (صفحة واحدة) ·
حذف حارس تعطيل الترقيم · إعادة الحجب الكامل عند الخطأ (تفاصيل) · المثل (مراسلات).

## 5. المتبقي المعلن

- `P6-01g`: بقية صفحات `useCancellableRequest` (`AppealsList`/`AppealDetail`،
  `CalendarPage`، `Rotation`، `StatsPage`، `Dashboard`، `AccountPage`، `AlertsPage`…).
- `P6-06e`: `DocumentResponse` (يحتاج قرار nullability).
- البنود المعطّلة على `staging`/قرار المالك كما في `359`.

## 6. تنبيه النشر

لا هجرات جديدة (10). التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**؛ ولا
`--idempotent` لهجرة `CONCURRENTLY` (`W8b`).
