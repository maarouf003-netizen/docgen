# مراجعة نقدية مستقلة — الدفعة 17 (`P6-01g/18`: إزالة `useCancellableRequest` وترحيل آخر المستهلكين) — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-17` — `HEAD` = `2dbe982e`، والقاعدة `master` = `af68720e`.
> **بيئة التنفيذ:** شجرة عمل منفصلة `%TEMP%\docgen-batch-17`، بلا `commit`/`push`.
> **الكود:** للقراءة فقط. كل طفرة نُسخت إلى `%TEMP%\b17_mut` أولًا ثم استُرجعت فورًا بمطابقة بصمة
> `SHA256`؛ هذا الملف هو الملف الوحيد المُنشأ، و`git status --short` فارغ في نهايته.
> **حجم التغيير:** `31` ملفًا، `+826/−657` (`git diff --stat af68720e..HEAD`).
> **المراجع:** جلسة منفصلة عن الكاتب (لا تعديل على ملفات الإنتاج بشكل دائم).

## 1. البوابات (من `frontend/`)

| # | الأمر | النتيجة | الوسم |
|---|---|---|---|
| 1 | `npx tsc -b` | `EXIT=0` | **مثبت** |
| 2 | `npx oxlint src scripts e2e` | `EXIT=0` بلا مخرجات | **مثبت** |
| 3 | `npx vitest run` (الحزمة كاملة) | **198 ملفًا passed / 2124 اختبارًا passed**، المدة `374.35s` | **مثبت** |
| 4 | `npx vitest run` على الملفات المتأثرة العشرة (أدناه) | **10 ملفات / 161 اختبارًا passed**، `16.64s` | **مثبت** |
| 5 | `npm run build` | `✓ built in 924ms` | **مثبت** |

الملفات المتأثرة المشغّلة: `useBranchLawyers`، `AssignAppealModal`، `RecipientsModal`،
`AlertDetailsSheet`، `DelegationActivityStrip`، `TransferDocumentModal`،
`TransferAllAppealsModal`، `BranchesManagement`، `DocumentsList`، `AlertsPage`.
لم تُشغَّل في هذه المراجعة بوابات `guard`/`a11y-guard`/`budget`/`module-size-guard`، فلا ادعاء عليها هنا.
الأرقام `2124/198` تطابق ما ادّعته `docs/audit/415` — **مثبت** بالتشغيل لا بالنقل.

## 2. ما قرأته

- `hooks/useBranchLawyers.ts` (جديد): مفتاح `['users','lawyers','branch']`، `enabled` بيد المستدعي،
  `params: { mode: 'branch' }`، `EMPTY_LAWYERS` ثابت، `error` نص جاهز، `refetch` مغلّف.
- `components/TransferDocumentModal.tsx`، `components/appeal/AssignAppealModal.tsx`،
  `components/appeal/TransferAllAppealsModal.tsx`: `useBranchLawyers` + `useMutation` + إبطال.
- `components/dashboard/RecipientsModal.tsx` (`['alerts','recipients',id]` + `enabled`)،
  `AlertDetailsSheet.tsx` (`['alerts','detail',id]` مع إعادة تركيب بـ`key`)،
  `DelegationActivityStrip.tsx` (`['alerts','by-delegation',id]` + إعادة ضبط `visibleCount`).
- `pages/branchesManagement/useBranchesManagement.ts` (`['branches']` + `invalidateBranches` ب`exact`)،
  `BranchSectionsPanel.tsx` (حالة تحميل بدل قائمة فارغة)، و`pages/BranchesManagement.tsx`.
- `pages/documentsList/useDocumentsList.ts` (`['documents','list',listKey]`، `keepPreviousData`،
  مرآة `lastGoodRef`، `isLoading = isFetching`، `loadMore` بمؤشر + حارس جيل).
- `pages/AlertsPage.tsx` (المستهلك الرابع للخطّاف)، `test/queryClient.tsx` (`withQueryClient`)،
  وحذف `useCancellableRequest.ts/.test.tsx`.
- المستهلكون الخارجيون للمفاتيح: `DocumentView.tsx`، `AppealDetail.tsx`، `AppealsList.tsx`،
  `useAlertsFeed.ts`، `BranchLawyers.tsx`، `StatsPage.tsx`، `CircuitStatsPage.tsx`،
  `UsersManagement.tsx`، `queryClient.ts`.

## 3. الطفرات (نسخ في `%TEMP%\b17_mut`، استرجاع فوري)

| # | الطفرة | الملف | الاختبار | النتيجة | الاسترجاع (`SHA256`) |
|---|---|---|---|---|---|
| **M1** | حذف `enabled: alertId != null` | `RecipientsModal.tsx:30` | `RecipientsModal.test.tsx` | **قُتلت** — `1 failed / 3 passed`: «لا يطلب شيئًا حين لا حوار» (`expected "vi.fn()" to not be called at all, but actually been called 1 times`) | `31AD5033…` |
| **M2** | حذف إبطالي `['documents','detail',documentId]` و`['documents','list']` من `onSuccess` | `TransferDocumentModal.tsx:39-40` | `TransferDocumentModal.test.tsx` | **نجت** — `5 passed` ⇒ الإبطال **غير مغطّى** بأي اختبار | `9739AEA7…` |
| **M3** | `queryKey: ['documents','list',listKey]` ← `['documents','list']` | `useDocumentsList.ts:146` | `DocumentsList.test.tsx` | **قُتلت** — `5 failed / 77 passed`: «لا يستعيد سلسلة المؤشرات…»، «يُبقي الصفوف القديمة…»، «يزامن الفلتر عند تغيّر الـ URL…»، «استجابة تحميل المزيد القديمة…»، «يؤجّل البحث النصي…» | `93AB37EF…` |
| **M4** | `displayedData = rawListQuery.data` (إسقاط مرآة آخر صفحة ناجحة) | `useDocumentsList.ts:163-164` | `DocumentsList.test.tsx` | **قُتلت** — `1 failed / 81 passed`: «يُبقي الصفوف القديمة ويعرض تنبيه تحديث عند فشل تحديث خلفي…» | `93AB37EF…` |
| **M5** | `invalidateBranches` ← `void 0` (تعطيل إبطال الفروع بعد إنشاء/تعديل/حذف) | `useBranchesManagement.ts:32-34` | `BranchesManagement.test.tsx` | **نجت** — `17 passed` ⇒ ادعاء «إبطال دقيق بعد الأفعال» **غير مغطّى** | `E722153F…` |
| **M6** | حذف `enabled` من `useBranchLawyers` | `useBranchLawyers.ts:31` | `useBranchLawyers` + `AlertsPage` | **قُتلت** — `3 failed / 21 passed`: «لا يطلب شيئًا عند التعطيل»، «لا يطلب المحامين للمحامي…»، «رئيس بلا فرع لا يطلب محامين…» | `AF051A52…` |
| **M7** | `BranchSectionsPanel`: تعطيل فرع «جارِ تحميل الفروع…» (`false && m.loading`) | `BranchSectionsPanel.tsx:24` | `BranchesManagement.test.tsx` | **قُتلت بشكل غير مباشر** — `7 failed`: الاختبارات تنتظر ظهور قائمة الاختيار قبل `selectOptions`، فلا يوجد اختبار يتحقق من نص حالة التحميل نفسه | `4F6A01D5…` |

بعد كل استرجاع: بصمة الملف مطابقة للنسخة الأصلية، و`git status --short` فارغ. لم تُبقَ أي طفرة.

## 4. النتائج

الوسم: **مثبت** = بأمر/تشغيل فعلي، **تحليل ثابت** = قراءة كود فقط، **غير مثبت** = بلا دليل.

| # | الخطورة | الموضع | الادعاء | الدليل / الوسم |
|---|---|---|---|---|
| **F-416-1** | متوسطة (متابعة إلزامية، غير حاجبة) | `useDocumentsList.ts:145-154` + `queryClient.ts:18` + `TransferDocumentModal.tsx:40` | **العودة من صفحة الملف إلى القائمة خلال `staleTime` (30 ثانية) لا تُعيد جلب القائمة**، فتُعرض حالة/مالك قديمان بعد إجراء على الملف. قبل الدفعة كان `useCancellableRequest` يجلب الصفحة الأولى عند كل تركيب. | **مثبت للمقدمات**: `staleTime: 30_000` عام، ولا `staleTime`/`refetchOnMount` في استعلام القائمة، والبحث الشامل يُظهر أن **الموضع الوحيد** الذي يُبطل `['documents','list']` هو `TransferDocumentModal`؛ إجراءات الحالة/التنفيذ تُبطل `['documents','detail']` فقط (`useDocumentSubmit.ts:89`). **تحليل ثابت للنتيجة** (لم أكتب اختبار إعادة إنتاج لأن الملف الوحيد المسموح إنشاؤه هو هذا التقرير). |
| **F-416-2** | متوسطة/منخفضة (كامنة، متابعة) | `TransferDocumentModal.tsx:39` مع `DocumentView.tsx:50,72`؛ و`AssignAppealModal.tsx:52` مع `AppealDetail.tsx:24,36` | **إبطال «دقيق» لا يطابق شيئًا**: مفتاح المخزَّن مبني على `id` **نصيًا** من `useParams()`، والإبطال يُمرَّر بـ`documentId`/`appeal.id` **رقميًا**؛ فـ`invalidateQueries(..., exact:true)` عملية صامتة بلا أثر. | **مثبت**: `partialMatchKey(['documents','detail',5],['documents','detail','5']) === false` بتشغيل فعلي على `@tanstack/query-core` داخل `frontend/node_modules`. الأثر الحالي محجوب لأن `onTransferred={load}` و`AppealsList` يستدعيان `refresh()` — **تحليل ثابت**؛ أي إسقاط للرديفة مستقبلًا يُبقي الواجهة قديمة بلا إشارة. |
| **F-416-3** | متوسطة (دين مراجعة) | `TransferDocumentModal.tsx:36-44`، `useBranchesManagement.ts:32-34,287,334,349` | ادعاء `415` §2 «الأفعال عبر `useMutation` مع إبطال دقيق» — **جزء الإبطال غير مُثبت**: M2 وM5 نجتا، أي أن حذف الإبطال كليًا لا يُسقط اختبارًا واحدًا. | **مثبت** بالطفرتين M2/M5 (نتائج أعلاه). الاختبار الجديد في الدفعة يغطي الحالة/الخطأ/التعطيل فقط، ولا يتحقق من `queryClient.invalidateQueries` ولا من تحديث القائمة بعد النجاح. |
| **F-416-4** | منخفضة (a11y) | `BranchSectionsPanel.tsx:21-38` | أثناء حالة التحميل يبقى `<label htmlFor="sub-branch">` بلا عنصر مرتبط (القائمة لم تُصيَّر)، فيصبح الملصق معلّقًا — وهذا **جديد** في هذه الدفعة (كانت القائمة تُصيَّر دومًا). | **تحليل ثابت** لفرق الملف (حالة `m.loading` الجديدة)؛ `a11y-guard` لم يُشغَّل في هذه المراجعة. |
| **F-416-5** | منخفضة/معلوماتية | `TransferDocumentModal.tsx:105-118` مقابل `AssignAppealModal.tsx:119-138` و`TransferAllAppealsModal.tsx:119-129` | **عدم اتساق في عرض خطأ قائمة المحامين**: «نقل الملف» يُظهر الخطأ **مع** إبقاء القائمة صالحة، والنافذتان الأخريان **تستبدلان** القائمة بالخطأ حتى لو كان هناك بيانات مخزَّنة ناجحة (فشل `refetch` بعد نجاح). | **تحليل ثابت** لترتيب الشروط في الملفات الثلاثة. |
| **F-416-6** | معلوماتية | `useBranchesManagement.ts:29-31,362` | `load` ما زال مُصدَّرًا من الموديل بعد استبدال استخداماته بـ`invalidateBranches`، ولا مستهلك له (البحث في `pages/` و`branchesManagement/` لا يُظهر `m.load`). | **مثبت** بالبحث الشامل (لا نتائج لاستخدام) — سطح واجهة ميت لا يضرّ. |

### ما تحقّق سليمًا (بلا انحدار)

- **لا تصادم مفاتيح**: `['branches']` مستخدمة في `useBranchesManagement` و`BranchLawyers` و`StatsPage`
  و`CircuitStatsPage` و`UsersManagement`، وكلها تطلب نفس النقطة `/branches` بنفس الشكل `BranchDto[]`
  (**مثبت** بقراءة `queryFn` الخمسة + `Select-String` على `queryKey: ['branches']`).
  و`['users','lawyers','branch']` لا تظهر إلا في `useBranchLawyers` واختباراتها (**مثبت** بالبحث).
- **إبطال `['alerts','feed']`** من `TransferAllAppealsModal` يطابق المفتاح الفعلي
  `['alerts','feed',scope,archived]` (`useAlertsFeed.ts:59-62`) — **مثبت** (بادئة مطابقة).
- **لا مستهلك متبقٍّ لـ`useCancellableRequest`** في `frontend/src` — **مثبت** بالبحث (0 نتيجة).
- **حالة الخطأ لا تعرض «لا يوجد» كاذبة**: `AssignAppealModal`/`TransferAllAppealsModal` خطأ + «إعادة محاولة»
  حقيقي (M6 أسقطت اختبارين في `AlertsPage`)، و`RecipientsModal` لا يعرض «لا مستلمين» عند الفشل
  (اختبار «فشل الجلب…» يمرّ) — **مثبت** بتشغيل المجموعة.
- **`keepPreviousData` + مرآة آخر صفحة ناجحة** يحفظان الصفوف القديمة عند فشل مفتاح جديد — **مثبت** بطفرة M4.
- **`listKey` في المفتاح** يمنع خلط الفلاتر/المؤشرات — **مثبت** بطفرة M3 (5 اختبارات).
- **لا مضاعفة طلبات محامي الفرع** بين الصفحات/النوافذ داخل `staleTime` — **مثبت** باختبار
  `useBranchLawyers` «يطلب… مرة واحدة ويشترك المفتاح بين مستهلكين».
- **لا تسريب مخزَّن بين جلسات**: `logout` و`401` يعيدان التحميل الكامل (`window.location.href`)،
  فيُدمَّر `QueryClient` — **مثبت** بقراءة `AuthContext.tsx:37-41` و`api/client.ts:362-364`.

## 5. الحكم

**APPROVE WITH FOLLOW-UP**

- **لا حاجب (`BLOCK`)**: لا فقدان بيانات، لا كسر عقد، لا تسريب صلاحيات، والبوابات الخمس المشغّلة خضراء،
  وكل الطفرات المتعلقة بالسلوك المُدّعى (M1/M3/M4/M6) قُتلت.
- **بند متابعة إلزامي (F-416-1):** بعد أي إجراء على ملف (حالة/تنفيذ/إنابة) يجب إبطال `['documents','list']`
  (أو `refetchOnMount: 'always'` على استعلام القائمة)، وإلا بقيت القائمة تعرض حالة قديمة حتى 30 ثانية
  بعد العودة من صفحة الملف — وهو أثر سلوكي جديد مقارنة بـ`master`.
- **بند متابعة إلزامي (F-416-2):** توحيد نوع المعرّف في مفاتيح التفاصيل (`String(id)`) في
  `TransferDocumentModal`/`AssignAppealModal`، مع اختبار يثبت أن الإبطال يطابق مفتاحًا موجودًا
  (وإلا فهو إبطال صوري).
- **بند متابعة (F-416-3):** تغطية إبطال `useMutation` باختبارات (مراقبة `invalidateQueries` أو تحديث واجهة
  القائمة بعد النجاح) في النوافذ الثلاثة وفي `useBranchesManagement`؛ حتى ذلك الحين لا يجوز وصف الإبطال
  في `415` §2 بأنه مُتحقَّق.
- **بنود منخفضة (F-416-4/F-416-5/F-416-6)** تُدرَج في `docs/REVIEW_DEBT.md` أو خطة الدفعة 18، ولا تُغلق
  بادعاء أنها ثُبِّتت.
- لا أسرار ولا سلاسل اتصال في هذا التقرير، ولم يُعدَّل أي ملف إنتاجي بشكل دائم (`git status --short` فارغ).
