# دفعة خارطة المثالية الخامسة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-5` (فوق `master@dbe9a2f0`، بعد `#412`).
> **الالتزامات:** commit لكل بند + وثائق. **لا هجرة جديدة** (تبقى **10**).

## 1. البنود المغلقة

| البند | اللقطة | الحكم | الدليل |
|---|---|---|---|
| `P6-01g/2` — `BranchLawyers` إلى `TanStack Query` | `362` | `APPROVE` | 18/18 وطفرة إبطال قاتلة |
| `P6-01g/4` — إبطال `ReviewsList` بعد تعليم الرد | `363` | `APPROVE` | اختبار جديد + طفرة قاتلة |
| إصلاح استقرار اختبار سقف `DocumentForm` | `365` | `APPROVE` | الحزمة **2006/2006** |

## 2. البوابات (محليًا)

| البوابة | النتيجة |
|---|---|
| `oxlint src scripts e2e` | ✅ |
| `tsc -b` | ✅ |
| `vitest run` | ✅ **2006/2006** (192 ملفًا) |
| `npm run build` | ✅ |
| `generate:api` + لا انحراف | ✅ (لا تغيير `API`) |
| `guard` + `budget` + حراس `guards` | ✅ |
| `backend`/`backend-postgres`/`e2e` | ⏳ تُحسم في `CI` (لا تغيير خلفي) |

## 3. المتبقي المعلن

- `P6-01g`: `ForumPage` (تيار + استطلاع + قراء) شريحة لاحقة كبيرة، ثم
  `EntityDelegates`/بقية `useEffect` اليدوي.
- `P6-06e`: `DocumentResponse` (قرار nullability) وأنواع بلا مخططات.
- البنود المعطّلة على `staging`/قرار مالك كما في `359` (لم تبدأ).

## 4. تنبيه النشر

**لا هجرات جديدة.** تبقى القائمة التراكمية 10، وآخرها
`20261128201441_W8b_DocumentsCreatedAtIdIndex` معلّقة على الإنتاج. التطبيق المعتمد
`dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**، ولا
`--idempotent` لهجرة `CONCURRENTLY`.
