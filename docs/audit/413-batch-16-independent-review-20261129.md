# مراجعة مستقلة — الدفعة 16 (`P6-01g/17`: ترحيل ثلاثة خطّافات إلى `TanStack Query`) — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-16` — `HEAD` = `7c6647c1`، والقاعدة `master` = `3a6c82f5`.
> **إصلاحات المراجعة السابقة:** `3eaee21e` (F1–F4).
> **بيئة التنفيذ:** شجرة عمل منفصلة `%TEMP%\docgen-batch-16`، بلا `commit`/`push`.
> **الكود:** للقراءة فقط، عدا طفرات مؤقتة استُرجعت من نسخ `%TEMP%\batch16-review13` فورًا،
> وهذا الملف الوحيد المُنشأ.
> **حجم التغيير:** `14` ملفًا، `+863/−323` (`git diff --shortstat master..HEAD`).

## 1. البوابات (أُعيد تشغيلها كاملة من `frontend/`)

| # | الأمر | النتيجة | الوسم |
|---|---|---|---|
| 1 | `npx oxlint src scripts e2e` | `EXIT=0` بلا ملاحظات | **مثبت** |
| 2 | `npx tsc -b` | `EXIT=0` | **مثبت** |
| 3 | `npx vitest run` | **196 ملفًا passed / 2126 اختبارًا passed**، المدة `331.31s` (بداية `00:50:58`) | **مثبت** |
| 4 | `npm run build` | `✓ built in 960ms` (`tsc -b` + `vite build`) | **مثبت** |
| 5 | `npm run guard` (`csp-guard`) | `نظيف — 96 ملفًا` | **مثبت** |
| 6 | `npm run budget` | `JS=93 · إجمالي=1817.3kB · أكبر=assets/RichTextEditor-B0K6B0OS.js 388.2kB · دخول=279.6kB`، «ضمن الميزانية» | **مثبت** |
| 7 | `node scripts/a11y-guard.mjs` | `نظيف — 310 ملفًا + index.css + index.html` | **مثبت** |
| 8 | `node scripts/module-size-guard.mjs` | `310 ملفًا، 0 فوق 600 سطرًا` | **مثبت** |

لا فشل في أي بوابة. الأعداد أعلاه مأخوذة من مخرجات الأوامر نفسها لا من تقدير.

## 2. ما قرأته في التغيير

- `hooks/useAlertsFeed.ts`: `useInfiniteQuery` بمفتاح `['alerts','feed',scope,archived]`، المؤشر في
  `pageParam` (`initialPageParam=null`)، تراكم محلي `FeedState` عبر `applyPage`، وإعادة بناء من
  **كل** الصفحات (`buildFeedFromPages`) عند العودة لنطاق مخزَّن؛ `reload` = `cancelQueries` +
  `resetQueries`؛ `enabled=false` يُبطل الطلب عبر `cancelQueries`؛ `reloading` يُصفَّر عند وصول
  الصفحة الأولى أو عند الفشل/التعطيل.
- `hooks/useUnreadAlertCount.ts`: `useQuery` بمفتاح `['alerts','unread-count','user']`، `error` نص
  جاهز، و`AlertsPage` ينقص العدّاد عبر `queryClient.setQueryData` على المفتاح نفسه.
- `hooks/useBadgeCount.ts`: `useQuery` + `refetchInterval` + `refetchIntervalInBackground`،
  `active = enabled && !hidden` مع مستمع `visibilitychange`، والقيمة المعروضة `0` عند التعطيل،
  والرمي عند استجابة غير صالحة لإبقاء آخر قيمة ناجحة.
- المستهلكون: `pages/AlertsPage.tsx` (التغذية الوحيدة للخطّاف عبر `Select-String`)،
  `pages/Dashboard.tsx`، `pages/AccountPage.tsx`، `components/Layout.tsx`، و`SuggestionsPage`،
  مع تمرير `QueryClientProvider` في اختبارات `Layout`/`ForumNavBadge`/`Dashboard`.
- لا تغيير في `API`/`DTO`/الخلفية داخل هذه الدفعة.

## 3. الطفرات (نسخ احتياطية في `%TEMP%`، واسترجاع فوري)

| # | الطفرة | الملف | الاختبار | النتيجة | الاسترجاع |
|---|---|---|---|---|---|
| **R1** (تكرار `412-M3`) | `resetQueries({queryKey, exact:true})` ← `query.refetch()` في `reload` | `useAlertsFeed.ts:335` | `useAlertsFeed.test.tsx` | **قُتلت** — `3 failed / 22 passed` (25): «تنبيه جديد بين الجلبين…»، «reload لا يُفرغ…»، «فشل إعادة تحميل الصفحة الأولى…» | `SHA256 36277474…` |
| **R2** (تكرار `412-M4`) | إسقاط مجموعة الإسقاط في `appendUniqueRows` ← `return [...existing, ...incoming]` | `useAlertsFeed.ts:124-131` | `useAlertsFeed.test.tsx` | **قُتلت** — `2 failed / 23 passed`: «يُسقط أي تكرار بالمعرّف…»، «صفحة مؤشر بلا أي صف جديد…» | `SHA256 36277474…` |
| **N1** (جديدة) | حذف أثر `cancelQueries` عند `!enabled` | `useAlertsFeed.ts:277-279` | `useAlertsFeed.test.tsx` | **قُتلت** — `1 failed / 24 passed`: «تعطيل النطاق أثناء الجلب يُبطل الطلب…» `expected false to be true` (أي `signal.aborted=false`) | `SHA256 36277474…` |
| **N2** (جديدة) | مستمع الخفاء لا يعيد التفعيل: `sync = () => setHidden(true)` بدل قراءة `visibilityState` | `useBadgeCount.ts:51` | `useBadgeCount.test.tsx` | **قُتلت** — `1 failed / 11 passed` (12): «يجمد الاستطلاع بخفاء التبويب ويستأنف فور الظهور» `expected +0 to be 2` | `SHA256 0C21E330…` |

بعد كل استرجاع: بصمة الملف مطابقة للأصل، و`git status --short` فارغ. لم تُبقَ أي طفرة.

### 3.4 مسبار كشف ثغرة تغطية (اختبار مؤقت ثم استرجاع)

| # | المسبار | النتيجة | الاسترجاع |
|---|---|---|---|
| **P-413** | إضافة اختبار مؤقت: تحميل صفحتين في `archived=active` ← `updateItems(..., isRead:true)` ← التبديل إلى `/alerts/sent` (تحميله) ← العودة `active` (مخزَّن داخل `staleTime`) ← التحقق أن `isRead` بقي `true` | **فشل** عند السطر `useAlertsFeed.test.tsx:580`: `expected false to be true`؛ أي أن علامة القراءة عادت `false`. (`1 failed / 25 skipped`) | `SHA256 28F38380…` |

## 4. النتائج

الوسم: **مثبت** = بأمر/اختبار/تشغيل فعلي، **تحليل ثابت** = قراءة كود فقط، **غير مثبت** = بلا دليل.

| # | الخطورة | الموضع | الادعاء | الدليل / الوسم |
|---|---|---|---|---|
| **F-413-1** | متوسطة/منخفضة (متابعة إلزامية، غير حاجبة) | `useAlertsFeed.ts:287-297` مع `AlertsPage.tsx:126-144` | **علامة «مقروء» المحلية تُفقد عند العودة إلى نطاق مخزَّن**: `updateItems` يعدّل `feedState` فقط ولا يعدّل صفحات `query.data.pages`؛ وعند مغادرة التبويب والعودة (داخل `staleTime=30s`) يُعاد البناء من الصفحات المخزَّنة **قبل** `PATCH /alerts/{id}/read`، فيعود الصف غير مقروء (وعدّاد الصف يرتد) بينما شارة غير المقروء تبقى منقوصة عبر `setQueryData` ⇒ تعارض عرض. | **مثبت** بمسبار P-413 (فشل السطر 580). **تحليل ثابت** لكون السلوك السابق مختلفًا: في `master` كان `useCancellableRequest` يعيد الجلب على تغيّر `deps=[url,cursor]`، فيعود الصف من الخادم بـ`isRead=true`. لا فقدان بيانات في القاعدة (`PATCH` نجح)، والخلل يزول بإعادة الجلب/`reload`. |
| **F-413-2** | منخفضة (كامنة، متابعة قائمة من 412/F5) | `useAlertsFeed.ts:59-62` | مفتاح الاستعلام `['alerts','feed',scope,archived]` لا يحمل `url` كاملًا بينما `queryFn` يستخدم `url`؛ أي مرشّح ثالث مستقبلًا سيشارك مخزَّن رابط آخر. اليوم `AlertsPage.tsx:78-79` يبني الرابطين فقط. | **مثبت** أن المستهلك الوحيد هو `AlertsPage` (`Select-String` على `useAlertsFeed(`)، و**تحليل ثابت** لخطر التوسعة. لم يتغيّر عن 412. |
| **F-413-3** | معلوماتية | `useUnreadAlertCount.ts:18,46-52` | المفتاح المشترك يعني أن صفحة بـ`enabled=false` تعرض بيانات جُلبت لصفحة أخرى (مثل `AccountPage` لرئيس فرع بلا شعبة)، بدل «—». القيمة صحيحة لكنها تغيّر عرض غير موثَّق سابقًا. | **تحليل ثابت** (شروط التفعيل المختلفة في `AlertsPage.tsx:86`، `Dashboard.tsx:116-118`، `AccountPage.tsx:64-66`). لم يتغيّر عن 412/F7. |
| **F-413-4** | — (تحقق إيجابي) | إصلاحا F1/F2 في `3eaee21e` | إعادة البناء من كل الصفحات عند العودة لنطاق مخزَّن تعمل، و`reloading` لا يبقى عالقًا بعد فشل/تعطيل. | **مثبت**: اختبار «العودة لنطاق مخزَّن بصفحتين…» و«فشل إعادة تحميل الصفحة الأولى… `isLoading=false`» يمرّان في التشغيل الكامل، وطفرة `reload` (R1) تُسقط ثلاثة اختبارات. |
| **F-413-5** | — (تحقق إيجابي) | `useAlertsFeed.ts:277-279`، `useBadgeCount.ts:46-55` | إلغاء الطلب عند التعطيل، واستئناف الاستطلاع بعد الظهور، يعملان فعلًا. | **مثبت** بطفرتين جديدتين: N1 (`signal.aborted=false`) وN2 (العدّاد بقي `0`). |

### ما تحقّق سليمًا (بلا انحدار)

- أولوية الخطأ `cursorError ?? queryError ?? stuck` كما هي (**تحليل ثابت** + اختبارات الرسائل).
- لا تفريغ للقائمة أثناء `reload` ولا عند فشل صفحة إضافية (**مثبت** باختبارين قائمين + R1).
- `hasMore` من امتلاء الصفحة وحده مع حارس التقدّم (`pageContributes`) — غطّته طفرات سابقة (`411`/`412`) ولم تتغير في `3eaee21e` (**تحليل ثابت**).
- المفتاح `['badge-count', endpoint, shape]` يفصل المصادر/الأشكال، والاستطلاع مستمر في الخلفية إلا مع `pauseWhenHidden` (**مثبت** باختبارات؛ وN2 تُسقط استئناف الظهور).
- `AlertsPage` ينقص العدّاد على المفتاح نفسه بلا طلب (**مثبت** باختبار `useUnreadAlertCount.test.tsx:95-116`).
- لا تغيير في ARIA/HTML خارج منطق العدّاد في `AlertsPage` (**تحليل ثابت** لفرق الملف + a11y-guard نظيف).

## 5. الحكم

**APPROVE WITH FOLLOW-UP**

- **لا حاجب (`BLOCK`)**: F1/F2 مُصلحتان ومُثبتتان، والبوابات الثماني خضراء، وكل الطفرات الأربع (مكررتان + جديدتان) قُتلت.
- **بند متابعة إلزامي واحد (F-413-1):** تحديث صفحات مخزَّن `TanStack` أيضًا عند تعديل محلي لعلامة القراءة (أو إبطال مفتاح التغذية بعد `PATCH`)، مع اختبار يعيد إنتاج مسار «تعليم مقروء ← تبديل تبويب ← عودة» ويؤكد بقاء `isRead`، وإلا فسيبقى تعارض «صف غير مقروء + شارة منقوصة» لمستخدمي رئيس/شعبة داخل نافذة `staleTime`.
- **بنود كامنة موروثة (F-413-2/F-413-3):** تُدرَج في `docs/REVIEW_DEBT.md` أو خطة الدفعة التالية؛ لا تُغلق هذه المراجعة بادعاء أنها ثُبِّتت.
- لا أسرار ولا سلاسل اتصال في هذا التقرير، ولم يُعدَّل أي ملف إنتاجي بشكل دائم.
