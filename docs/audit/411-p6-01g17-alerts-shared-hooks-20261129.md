# `P6-01g/17` — ترحيل خطّافات التنبيهات المشتركة إلى `TanStack Query` — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-16` (الدفعة 16).
> **الأساس:** `master` = `3a6c82f5` (بعد `#423`).
> **النطاق:** `frontend/` فقط. لا `API`/`DTO`/هجرة، ولا سلوك خلفي.

## 1. الشرائح والالتزامات

| # | الشريحة | الالتزام | الملفات |
|---|---|---|---|
| 1 | تغذية التنبيهات (keyset) إلى `useInfiniteQuery` | `d28f82e3` | `hooks/useAlertsFeed.ts` + اختباره |
| 2 | عدّاد غير المقروء إلى `useQuery` + `setQueryData` في الصفحة | `7a04233d` | `hooks/useUnreadAlertCount.ts` + اختباره + `pages/AlertsPage.tsx` |
| 3 | عدّادات الشارات إلى `useQuery` مع الإيقاع/الخفاء | `7fa5a9b7` | `hooks/useBadgeCount.ts` + اختباره + اختبارات `Dashboard`/`Layout`/`ForumNavBadge`/`Layout.errorBoundary` |

## 2. ما نُقل وكيف حُفظت الدلالات

### 2.1 `useAlertsFeed` (`useInfiniteQuery`)

- المفتاح `['alerts','feed', scope, archived]` — يُشتق من الرابط (`/alerts` = `received`،
  `/alerts/sent` = `sent`، `?archived=`)، فلا يتشارك تبويبان مخزَّنًا ولا يُجلب نطاق
  بفلاتر نطاق آخر.
- المؤشر في `pageParam` (صفحة أولى `null`)، و`getNextPageParam` يطبّق **البوابة الوحيدة**
  (امتلاء الصفحة) + حارس التقدّم (صفحة بلا صف جديد تُنهي السلسلة).
- التراكم المعروض بقي في `FeedState` محلي مربوط بالرابط حرفيًا: الصفحة الأولى تستبدل،
  والتالية تُلحق مع إسقاط التكرار بالمعرّف، و`hasMore`/`stuck`/`scopeDrift` كما كانت.
- `reload` يُسقط الصفحات المخزَّنة (`resetQueries` دقيق) ثم يعيد الصفحة الأولى فقط؛
  القائمة القديمة **لا تُفرَّغ** أثناء الجلب (اختبار «reload لا يُفرغ» قائم).
- تعطيل النطاق أثناء الجلب يُبطل الطلب فعليًا عبر `cancelQueries` (لأن `enabled=false`
  وحده لا يوقف طلبًا جاريًا في `TanStack`).
- `updateItems` يبقى تعديلًا محليًا للتراكم (تعليم المقروء بلا إعادة جلب) كما كان.

### 2.2 `useUnreadAlertCount`

- مفتاح ثابت `['alerts','unread-count','user']` مشترك بين اللوحة والحساب وصفحة التنبيهات.
- `error` يبقى **نصًا** جاهزًا للعرض حتى لا تتغير عقود `AccountPage`/`Dashboard`.
- `AlertsPage` ينقص العدّاد عبر `queryClient.setQueryData` على المفتاح نفسه بدل `setData`.

### 2.3 `useBadgeCount`

- `useQuery` بمفتاح `['badge-count', endpoint, shape]` واستطلاع `refetchInterval`
  و`refetchIntervalInBackground: true` (السلوك القديم: يستطلع حتى بخفاء التبويب).
- `pauseWhenHidden`: حالة `hidden` مربوطة بـ`visibilitychange`؛ تكون الاستعلامات
  معطّلة أثناء الخفاء (بلا طلب ولا تصفير)، وتُفعّل فور الظهور فتجلب مباشرة.
- بقاء آخر قيمة ناجحة عند فشل التحديث، وتجاهل `count` السالب/الجسم غير المصفوفة،
  والتصفير عند تبديل المصدر أو التعطيل — كلها كما كانت.

## 3. الاختبارات

| الملف | قبل | بعد |
|---|---|---|
| `useAlertsFeed.test.tsx` | 23 | **25** |
| `useUnreadAlertCount.test.tsx` | 4 | **5** |
| `useBadgeCount.test.tsx` | 9 | **12** |
| الحزمة | 2120 | **2126** (196 ملفًا) |

اختبارات جديدة تحرس: مفتاح النطاق/الفلتر وعدم تكرار الطلب عند العودة لنطاق مخزَّن،
**وإعادة بناء السلسلة كاملة عند العودة لنطاق فيه عدة صفحات**، وبقاء الخطأ نصًا وبقاء
آخر قيمة، وإنهاء التحميل عند فشل إعادة التحميل، والتصفير عند التعطيل، ومفتاح
الشارة/الخفاء. واختبارات الصفحات القائمة (`AlertsPage`/`Dashboard`) بقيت خضراء بعد
تمرير مزوّد الاستعلامات وأخذ `signal` في الحساب.

## 4. الطفرات (نسخ احتياطية في `%TEMP%`، استرجاع فوري)

| # | الطفرة | الاختبار | النتيجة |
|---|---|---|---|
| 1 | حذف بوابة امتلاء الصفحة من `getNextPageParam` | `useAlertsFeed.test.tsx` | **نجت** — البوابة مكررة دفاعيًا؛ القرار الفعلي في `FeedState` (موثَّق) |
| 2 | `reload` يستدعي `refetch` بدل `resetQueries` | `useAlertsFeed.test.tsx` | **قُتلت** — 3 اختبارات (إعادة التحميل/الاستبدال/الفشل) |
| 3 | إرجاع `error: null` دائمًا في عدّاد غير المقروء | `useUnreadAlertCount` + `AlertsPage` | **قُتلت** — اختباران (خطأ الخطّاف + «لا صفر صامت») |
| 4 | تجاهل `hidden` في `useBadgeCount` (`active = enabled`) | `useBadgeCount.test.tsx` | **قُتلت** — اختبار تجميد الاستطلاع |
| 5 | إسقاط إعادة البناء من كل الصفحات عند العودة لنطاق مخزَّن | `useAlertsFeed.test.tsx` | **قُتلت** — اختبار السلسلة ذات الصفحتين |
| 6 | حذف تصفير `reloading` عند فشل إعادة التحميل | `useAlertsFeed.test.tsx` | **قُتلت** — `isLoading=false` بعد الفشل |
| 7 | إرجاع المخزَّن عند التعطيل بدل الصفر | `useBadgeCount.test.tsx` | **قُتلت** — اختبار التعطيل بعد تفعيل |
| 8 | إرجاع `null` للاستجابة غير الصالحة بدل الرمي | `useBadgeCount.test.tsx` | **قُتلت** — اختبار بقاء آخر عدّاد ناجح |

بعد كل استرجاع: `git status --short` نظيف، وبصمات الملفات مطابقة لنسخ `%TEMP%`.

## 5. البوابات

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `vitest` **2126/2126** ✅ · `build` ✅ ·
`guard` (96 ملفًا) ✅ · `budget` (1817.0kB ضمن الميزانية) ✅ ·
`a11y-guard` (310 ملفًا) ✅ · `module-size-guard` (0 فوق 600) ✅.

## 6. المتبقي من `useCancellableRequest`

نوافذ الأفعال وصفحتا `useBranchesManagement`/`useDocumentsList` — دفعة 17. لا حذف
للخطّاف قبل ترحيل آخر مستهلك (الاختبارات الخاصة به ما زالت مرجع العقد).
