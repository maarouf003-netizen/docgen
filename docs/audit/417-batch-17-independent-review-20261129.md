# مراجعة مستقلة — الدفعة 17 (`P6-01g/18`: إزالة `useCancellableRequest` وترحيل آخر المستهلكين) — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-17` — `HEAD` = `3a525918`، والقاعدة `master` = `af68720e`.
> **إصلاحات المراجعة النقدية `416`:** `e6136818` (F‑416‑1/2/4/6).
> **بيئة التنفيذ:** شجرة عمل منفصلة `%TEMP%\docgen-batch-17`، بلا `commit`/`push`.
> **الكود:** للقراءة فقط، عدا طفرات مؤقتة نُسخت إلى `%TEMP%\b17_rv417` واستُرجعت فورًا بمطابقة
> بصمة `SHA256`؛ **هذا الملف هو الوحيد المُنشأ**، و`git status --short` فارغ في نهايته.
> **حجم التغيير:** `33` ملفًا، `+1022/−660` (`git diff --shortstat af68720e..HEAD`).
> **المراجع:** جلسة منفصلة عن الكاتب. وقت التشغيل الفعلي: `2026-11-30 02:22–02:45` بتوقيت البيئة.
> لا هجرات ولا تغيير خلفي/`API`/`DTO` في هذه الدفعة.

## 1. البوابات (أُعيد تشغيلها كاملة من `frontend/`)

| # | الأمر | النتيجة | الوسم |
|---|---|---|---|
| 1 | `npx oxlint src scripts e2e` | `EXIT=0` بلا مخرجات | **مثبت** |
| 2 | `npx tsc -b` | `EXIT=0` بلا مخرجات | **مثبت** |
| 3 | `npx vitest run` (الحزمة كاملة) | **`198` ملفًا passed / `2126` اختبارًا passed**، المدة `275.26s` (بداية `02:22:40`) | **مثبت** |
| 4 | `npm run build` | `✓ 520 modules transformed` · `✓ built in 906ms` | **مثبت** |
| 5 | `npm run guard` (`csp-guard`) | `نظيف — 96 ملفًا متوافقًا مع سياسة CSP المفروضة` | **مثبت** |
| 6 | `npm run budget` | `JS=93 · إجمالي=1819.0kB · أكبر=assets/RichTextEditor-Dp_Eecqh.js 388.2kB · دخول=279.6kB` — «ضمن الميزانية» | **مثبت** |
| 7 | `node scripts/a11y-guard.mjs` | `نظيف — 310 ملفًا مصدريًا + index.css + index.html` | **مثبت** |
| 8 | `node scripts/module-size-guard.mjs` | `310 ملفًا مصدريًا، 0 ملفًا مجمّدًا فوق 600 سطرًا` | **مثبت** |

- الأعداد `2126/198` تطابق ما ادّعته `415`/`418` — **مثبت** بالتشغيل لا بالنقل.
- أثناء `vitest` ظهرت ثلاث رسائل `stderr` من `jsdom`: `Not implemented: navigation to another Document`
  (من اختبارات إعادة توجيه 401/الخروج) — **ليست فشلًا** ولا تُسقط أي اختبار.
- عدّ الاختبارات في الملفات المتغيرة يطابق ادعاء `418`: `DocumentsList=83`، `TransferDocumentModal=6`،
  `useBranchLawyers=4`، `AssignAppealModal=5`، `RecipientsModal=4`، `BranchesManagement=17`.

## 2. ما قرأته

- الفرق كاملًا `git diff af68720e..HEAD` (الواجهة + وثائق `415`/`416`/`418` + `PERFECTION_ROADMAP`).
- `hooks/useBranchLawyers.ts` (جديد): مفتاح `['users','lawyers','branch']`، `enabled` بيد المستدعي،
  `EMPTY_LAWYERS` ثابت، `error` نص جاهز، `refetch` مغلّف.
- `TransferDocumentModal.tsx`، `AssignAppealModal.tsx`، `TransferAllAppealsModal.tsx` (`useMutation` + إبطال)،
  و`AlertsPage.tsx` (المستهلك الرابع للخطّاف).
- `RecipientsModal.tsx` (`['alerts','recipients',id]` + `enabled`)، `AlertDetailsSheet.tsx`
  (`['alerts','detail',id]` مع إعادة تركيب بـ`key={alertId}`)، `DelegationActivityStrip.tsx`
  (`['alerts','by-delegation',id]` + إعادة ضبط `visibleCount`).
- `pages/branchesManagement/useBranchesManagement.ts` (`['branches']` + `invalidateBranches` ب`exact`)،
  `BranchSectionsPanel.tsx` (حالة تحميل بدل قائمة فارغة)، و`pages/BranchesManagement.tsx`.
- `pages/documentsList/useDocumentsList.ts` (`['documents','list',listKey]`، `keepPreviousData`،
  `refetchOnMount:'always'`، مرآة `lastGoodRef`، `isLoading = isFetching`، `loadMore` بمؤشر + حارس جيل).
- المستهلكون الخارجيون للمفاتيح: `DocumentView.tsx` (`['documents','detail', id]` و`id` من `useParams` نصًا)،
  `AppealDetail.tsx` (`['appeals','detail', id]` نصًا)، `FileCorrespondence.tsx`، `AppealsList.tsx`،
  `useAlertsFeed.ts` (`['alerts','feed',scope,archived]`)، `BranchLawyers.tsx`/`StatsPage.tsx`/
  `CircuitStatsPage.tsx`/`UsersManagement.tsx` (`['branches']`).
- البحث الشامل: `useCancellableRequest`/`CancellableRequest` في `frontend/` ⇒ **0 نتيجة**،
  و`m.load` في `pages/branchesManagement` ⇒ 0 مستهلك.

## 3. الطفرات (نسخ في `%TEMP%\b17_rv417`، استرجاع فوري)

| # | الطفرة | الملف | الاختبار | النتيجة | الاسترجاع (`SHA256`) |
|---|---|---|---|---|---|
| **R1** (تكرار `416-M3`) | `queryKey: ['documents','list',listKey]` ← `['documents','list']` | `useDocumentsList.ts:146` | `DocumentsList.test.tsx` | **قُتلت** — `5 failed / 78 passed` (83): «لا يستعيد سلسلة المؤشرات…»، «يُبقي الصفوف القديمة…»، «يزامن الفلتر عند تغيّر الـ URL…»، «استجابة تحميل المزيد القديمة…»، «يؤجّل البحث النصي…» | `8A3FA96C…` |
| **R2** (تكرار `416-M6`) | حذف `enabled` من استعلام محامي الفرع | `useBranchLawyers.ts:31` | `useBranchLawyers` + `AlertsPage` | **قُتلت** — `3 failed / 21 passed` (24): «لا يطلب شيئًا عند التعطيل»، «لا يطلب المحامين للمحامي…»، «رئيس بلا فرع لا يطلب محامين…» | `AF051A52…` |
| **R3** (تكرار `416-M4`) | `displayedData = rawListQuery.data` (إسقاط مرآة آخر صفحة ناجحة) | `useDocumentsList.ts:166-167` | `DocumentsList` («يُبقي الصفوف القديمة…») | **قُتلت** — `1 failed / 82 skipped` | `8A3FA96C…` |
| **N1** (جديدة) | حذف `refetchOnMount: 'always'` من استعلام القائمة | `useDocumentsList.ts:156` | `DocumentsList` («العودة للقائمة…») | **قُتلت** — `1 failed / 82 skipped` | `8A3FA96C…` |
| **N2** (جديدة) | إبطال التفاصيل عودةً إلى `{queryKey:['documents','detail',documentId], exact:true}` (رقمي) | `TransferDocumentModal.tsx:41` | `TransferDocumentModal.test.tsx` | **قُتلت** — `1 failed / 5 passed` (6): «النقل الناجح يُبطل تفاصيل الملف المخزَّنة بالمعرّف النصي» | `0F4A6D66…` |
| **N3** (مسبار تغطية، جديدة) | إبطال `['appeals','detail']` ← `{queryKey:['appeals','detail',appeal.id], exact:true}` | `AssignAppealModal.tsx:54` | `AssignAppealModal.test.tsx` | **نجت** — `5 passed` ⇒ إبطال تفاصيل الاستئناف **غير مغطّى** بأي اختبار | `A2E44166…` (بعد `git checkout --`) |
| **N4** (جديدة) | `isLoading: rawListQuery.isFetching` ← `rawListQuery.isLoading` | `useDocumentsList.ts:173` | `DocumentsList.test.tsx` | **نجت** — `83 passed` ⇒ التمييز `isFetching` مقابل `isLoading` **غير مغطّى** | `8A3FA96C…` |

بعد كل استرجاع: البصمة مطابقة للأصل، و`git status --short` فارغ. لم تُبقَ أي طفرة.
(بصمات الأساس: `useDocumentsList.ts=8A3FA96C…`، `useBranchLawyers.ts=AF051A52…`،
`TransferDocumentModal.tsx=0F4A6D66…`، `AssignAppealModal.tsx=A2E44166…`.)

## 4. النتائج

الوسم: **مثبت** = بأمر/اختبار/تشغيل فعلي، **تحليل ثابت** = قراءة كود فقط، **غير مثبت** = بلا دليل.

| # | الخطورة | الموضع | الادعاء | الدليل / الوسم |
|---|---|---|---|---|
| **F-417-1** | منخفضة (تغطية) | `useDocumentsList.ts:171-173` | تعليق «`isFetching` لا `isLoading`… الصفحة تعتمد ذلك لإظهار «جارِ البحث…»» غير محروس: إرجاعه إلى `isLoading` يُبقي **83/83** خضراء. عند التراجع يختفي مؤشر البحث أثناء إعادة الجلب مع بيانات معروضة، ويصبح حارس `loadMore`/انتظار استعادة المؤشرات أضعف (أثر محدود لأن حارس الجيل والمفتاح يبقى). | **مثبت** بالطفرة N4 (نجت). |
| **F-417-2** | منخفضة (دقة ادعاء + تغطية) | `AssignAppealModal.tsx:54` مقابل `418` §1 | عبارة `418` «إبطال التفاصيل مُثبت باختبار» صحيحة لتفاصيل **الملف** فقط؛ إبطال `['appeals','detail']` (ونهج المعرّف النصي نفسه) بلا اختبار: الطفرة N3 (رجوع إلى `exact` بالمعرّف الرقمي) نجت `5/5`. | **مثبت** بالطفرة N3 + البحث (اختبار إبطال واحد فقط: `TransferDocumentModal`). |
| **F-417-3** | منخفضة/موروثة | `TransferDocumentModal.tsx:83-85` مع `107-120` | عند **فشل** جلب المحامين تظهر رسالة «لا يوجد محامون مفعّلون آخرون في فرعك للنقل إليهم» **مع** الخطأ وزر «إعادة المحاولة»؛ الشرط `!loading && eligible.length === 0` لا يستثني حالة الخطأ. ليست جديدة (السلوك نفسه في `master`)، لكن الدفعة عدّلت كتلة الخطأ وأعلنت `F‑416‑5` «مقبولًا» دون ذكر هذه الحالة. | **تحليل ثابت** (قراءة الشروط؛ لم أكتب اختبار إعادة إنتاج لأن الملف الوحيد المسموح إنشاؤه هو هذا التقرير). |
| **F-417-4** | معلوماتية (انحراف `415`) | `BranchSectionsPanel.tsx:23-40` مقابل `415` §2 | ادعاء «فشل قائمة الفروع لم يعد يعرض قائمة اختيار فارغة» غير دقيق: الإصلاح يغطي **حالة التحميل** فقط؛ عند الفشل (`loading=false`) تُصيَّر القائمة بخيار واحد «اختر الفرع...» ويظهر الخطأ أعلى الصفحة. الملصق a11y سليم في الحالتين (داخل فرع ما بعد التحميل). | **تحليل ثابت**. |
| **F-417-5** | منخفضة (طزاجة كامنة) | `DelegationActivityStrip.tsx:42-48` | المفتاح `['alerts','by-delegation',id]` مخزَّن `staleTime=30s`، ولا موضع في الكود يُبطله (البحث في `frontend/src` عن `by-delegation` لا يُظهر أي `invalidateQueries`). تنبيه إنابة جديد لنفس الإنابة لا يظهر حتى انتهاء المهلة أو تغيير المفتاح؛ سابقًا كان كل تركيب يجلب. لا فقدان بيانات. | **مثبت** بعدم وجود إبطال (بحث) + **تحليل ثابت** للأثر. |
| **F-417-6** | — (حدّ مقبول) | `useBranchLawyers.ts:17` | المفتاح المشترك `['users','lawyers','branch']` بلا هوية فاعل آمن حاليًا: الخروج و`401` يعيدان تحميل الصفحة كاملة (`AuthContext.tsx:41`، `api/client.ts:364`) فيُدمَّر `QueryClient`، والخلفية تقيّد `mode=branch` بفرع الفاعل. | **تحليل ثابت** (قراءة الموضعين) — يطابق تحقق `416`. |

### ما تحقّق سليمًا (بلا انحدار)

- **إغلاق `F‑416‑1` مثبت**: إعادة الجلب عند العودة تعمل، والطفرة N1 (حذف `refetchOnMount`) تُسقط
  الاختبار الجديد «العودة للقائمة تعيد جلب الصفحة الأولى حتى خلال `staleTime`» — **مثبت**.
- **إغلاق `F‑416‑2` مثبت**: مفتاح تفاصيل الملف يُبنى من `useParams` **نصًا**
  (`DocumentView.tsx:50,72`، و`AppealDetail.tsx:24,36`)، والإبطال بادئة `detail` يصيبه فعلًا؛
  الطفرة N2 (عودة `exact` الرقمي) تُسقط اختبار «المعرّف النصي» — **مثبت**.
- **إزالة الخطّاف كاملة**: `useCancellableRequest.ts/.test.tsx` محذوفان، والبحث في `frontend/` (بما فيه
  `scripts`/`e2e`) يعيد **0 نتيجة** — **مثبت**.
- **المفاتيح مطابقة للمستهلكين**: `['alerts','detail',id]` و`['alerts','recipients',id]` و
  `['alerts','by-delegation',id]` و`['users','lawyers','branch']` و`['branches']`؛ وإبطال
  `['alerts','feed']` بادئة مطابقة للمفتاح الفعلي `['alerts','feed',scope,archived]` — **مثبت** بالبحث.
- **لا «لا يوجد» كاذبة في مسارات الجلب الثلاثة** (`AssignAppealModal`/`TransferAllAppealsModal`/
  `RecipientsModal`): اختبارات الخطأ + «إعادة المحاولة» تمرّ في الحزمة، و`RecipientsModal` يخفي
  «لا مستلمين» عند الفشل — **مثبت** بالتشغيل.
- **`F‑416‑4`**: الملصق داخل فرع ما بعد التحميل فقط، والحارس `a11y-guard` نظيف (310) — **تحليل ثابت**
  + بوابة؛ الحارس لا يفحص ربط الملصق بالحقل، فالإغلاق مبني على الكود لا على اختبار مباشر.
- **`F‑416‑6`**: `load` أُزيل من موديل الفروع ولا مستهلك له — **مثبت** بالبحث.
- **تغطية ناقصة مُعلنة بصدق**: `418` §2 يعلن غياب اختبار مباشر لإبطال `['documents','list']`
  و`['branches']`؛ تشغيل `416-M5` سابقًا والطفرات هنا لا يناقضانه — **تحليل ثابت** (لم أعد تشغيل M5).

## 5. الحكم

**APPROVE WITH FOLLOW-UP**

- **لا حاجب (`BLOCK`)**: لا فقدان بيانات، لا كسر عقد، لا تسريب صلاحيات، والبوابات الثماني خضراء
  بالأرقام أعلاه، وبندا المتابعة الملزمان من `416` (`F‑416‑1`/`F‑416‑2`) أُغلقا باختبارين **قُتلا بطفرتين
  مستقلتين** (N1/N2).
- **بند متابعة إلزامي (منخفض، F‑417‑2):** تغطية إبطال `['appeals','detail']` في `AssignAppealModal`
  باختبار يزرع مفتاحًا نصيًا ويثبت `isInvalidated` بعد الإسناد/النقل (أو تصحيح صياغة `418` §1 بملحق)؛
  حتى ذلك الحين لا يجوز وصف «إبطال التفاصيل» عمومًا بأنه مُثبت.
- **بند متابعة إلزامي (منخفض، F‑417‑1):** اختبار يثبت ظهور «جارِ البحث…» أثناء إعادة جلب **مع بيانات
  معروضة** (تثبيت `isLoading = isFetching`)، وإلا فأي تبسيط لاحق يعيد وميض/سلوكًا مختلفًا بلا كشف.
- **بنود اختيارية:** إبطال `['alerts','by-delegation']` (أو توثيق قبول الطزاجة 30ث) — F‑417‑5؛
  استثناء حالة الخطأ من رسالة «لا يوجد محامون…» في `TransferDocumentModal` — F‑417‑3؛
  تصحيح ادعاء `415` §2 عن قائمة الفروع الفارغة عند الفشل — F‑417‑4.
- لا أسرار ولا سلاسل اتصال في هذا التقرير، ولم يُعدَّل أي ملف إنتاجي بشكل دائم
  (`git status --short` فارغ، والبصمات مطابقة).
