# `P6-01f` — `ReviewsList` إلى TanStack Query — 2026-11-29

> **لقطة مؤرخة** — **الأساس:** `02323b9b`. **الالتزام:** `66e98041`.

## 1. التغيير

- `filter-options` صار `useQuery` بمفتاح `['review-letters','filter-options']` ومفعّل
  للمدير/المشرف فقط.
- القائمة صارت `useQuery` بمفتاح `['review-letters','list',page,q,branch]`،
  `enabled: !branchRequired` (لا طلب قبل اختيار الفرع)، `placeholderData: keepPreviousData`،
  و`signal` للإلغاء.
- `CreateReviewLetterModal.onCreated` صار `invalidateQueries(['review-letters','list'])`
  + `setPage(1)` بدل `refreshKey`.
- مسار الخطأ لا يعرض «لا توجد كتب مطالعة» عند فشل الجلب (شرط `error ? null`).
- الاختبارات: 7 حالات (كانت 6) مع `renderWithQueryClient`، وانتظار خيار الفرع قبل اختياره،
  واختبار خطأ جديد.

## 2. الاختبارات والطفرات

- `ReviewsList.test.tsx`: **7/7**. `tsc -b`/`oxlint` نظيفان.
- `M1` (إزالة `enabled: !branchRequired`): **قُتلت** (اختبار «لا يطلب القائمة قبل الفرع» فشل 0 مقابل 1).
- `M2` (إزالة `error ? null`): مغطّى باختبار «لا يدّعي عدم وجود كتب» (تحليل ثابت + الاختبار).
- `keepPreviousData` يبقي الصفوف أثناء تبديل الصفحة/البحث (سلوك محفوظ من الشريحة السابقة).

## 3. نقد ذاتي (المراجعة النقدية الأولى)

- البحث ما زال بلا تأخير (طلب لكل ضغطة) كما كان؛ لم يُضف `useDebouncedValue` في هذه
  الشريحة حفاظًا على نطاق `P6-01f`.
- مفتاح الاستعلام يستخدم `q.trim()` لكن حقل الإدخال يحتفظ بالمسافات؛ سلوك الشبكة مطابق
  للسابق.
- فشل `filter-options` صامت (قائمة الفرع فارغة) كما كان؛ لم يُغيَّر في هذه الشريحة.

## 4. المراجعة المستقلة

… (تُملأ بعد تقرير المراجع المستقل).

## 4. المتبقي

- بقية الصفحات اليدوية (`UsersManagement`/`ForumPage`/`BranchLawyers`…).
- توحيد مؤشرات `isFetching`/الخطأ على مستوى الصفحات.
