# `P6-01g/7` — `EntityChangeLog` إلى TanStack Query — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-6` فوق `master@57d7da20`. **لا تغيير `API`.**

## 1. التغيير

- `useCancellableRequest` → `useQuery` بمفتاح
  `['entity-change-events', page, governorate, actionKind, actorText, from, to]`
  (بعد تأجيل 300ms)، و`signal` للإلغاء.
- الفلاتر لا تُبقي صفوف فلتر سابق: تغيير المفتاح يعرض تحميلًا لا بيانات قديمة.
- رسالة الخطأ عبر `getApiErrorMessage` (بدل `error` الجاهزة من الخطاف القديم).
- التصدير (`exportExcel`) بقي كما هو (فعل مستقل، لا استعلام).

## 2. الاختبارات

- 8 اختبارات قائمة عبرت بعد `renderWithQueryClient` في `MemoryRouter`
  (الفلاتر، الملخص العربي، الترقيم، التصدير).
- `EntityRegistryReviewManagement` (تبويب السجل) لُفّ بمزوّد استعلامات في اختباره
  لأن `EntityChangeLog` صار يستهلك `QueryClient`.

## 3. التحقق

- `tsc`/`oxlint` نظيفان، والحزمة الكاملة **2013/2013** (192 ملفًا).

## 4. الحكم

**APPROVE** — سلوك الفلترة/الترقيم محفوظ، والاعتماد صار على مخزَّن الاستعلامات.
