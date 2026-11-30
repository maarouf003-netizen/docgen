# مراجعة نقدية مستقلة — الدفعة 19 `P6-01g/20` — 2026-11-30

> **الفرع:** `refactor/roadmap-batch-19` (الدفعة 19، `PR #431`).
> **الأساس:** `master` = `6745c1c1` (بعد `#426`).
> **النطاق المراجَع:** `git diff 6745c1c1..HEAD` كاملًا (47 ملفًا، `frontend/` + `docs/` فقط، بلا `API`/`DTO`/هجرة).
> **الطبيعة:** مراجع مستقل — لم أعدّل التزامات الفرع، وكل طفرة أُعيدت من `%TEMP` وتحقّقت بصمة `SHA256` وبقاء `git status` نظيفًا.
> **التسميات:** **مثبت** = أُمر/اختبار/تشغيل فعلي؛ **تحليل ثابت** = قراءة كود فقط؛ **غير مثبت** = لا يقبله الدليل.

---

## 1. الحكم

**`BLOCK`** — لا يُدمج الفرع بصيغته الحالية. توجد ثلاث علل عالية (سجل تصحيح في الإنتاج + سطحان يعرضان فشل جلب كفراغ صامت)، وعلّة متوسطة في مسار 403 اجتُرّت اختباراتها بدل إصلاحها، وادعاء عددي في الوثيقة لا يطابق الكود. كلها إصلاحات صغيرة لكنها مانعة للدمج وفق `AGENTS.md` (لا حلول مختصرة/لا صمت على مسار الخطأ/الوثيقة هي السجل).

---

## 2. النتائج

| # | الخطورة | الموضع | الادعاء/السلوك | الدليل | التسمية |
|---|---|---|---|---|---|
| F1 | **عالية — مانعة** | `frontend/src/components/correspondence/DocumentCorrespondenceCard.tsx:66,73` | أُضيف `console.log('CARDERR', …, JSON.stringify(listQuery.error))` و`console.log('CALLDENY', …)` داخل مكوّن الإنتاج؛ الأول يطبع كائن خطأ الشبكة كاملًا (قد يحمل تفاصيل استجابة الخادم) عند كل 403/404 وكل تغيّر حالة. | قراءة الملف + `git diff -U0` يُظهر السطرين مضافَين في هذه الدفعة؛ لا يوجد `console.log` إنتاجي آخر في `frontend/src` (فحص `Get-ChildItem -Recurse`). | **مثبت** (وجود السطور)، **تحليل ثابت** (احتمال كشف تفاصيل الاستجابة) |
| F2 | **عالية — مانعة** | `frontend/src/components/appeal/AppealActionsModal.tsx:359,361` | فشل جلب الإجراءات (`queryError`) لا يُعرض: شرط التنبيه يستخدم `error` (خطأ الأفعال) لا `displayError`، بينما شرط «لا توجد إجراءات» يستخدم `displayError` ⇒ عند فشل الجلب لا تنبيه ولا نص فراغ: جسم نافذة صامت. | فحص سلوكي مؤقت (P1): اختبار ينتظر `role="alert"` عند `api.get` مرفوض **فشل** (لا عنصر تنبيه في DOM). السلوك القديم كان يعرض الخطأ. | **مثبت** |
| F3 | **عالية — مانعة** | `frontend/src/components/TransferAllFilesModal.tsx:163` (+`39-43`) | فشل عدّاد ملفات المالك لا يُعرض: الشرط `{error && … {displayError}}` يقتضي `error` (خطأ النقل) فقط؛ وعند الفشل `fileCount` يبقى `null` فيُخفى صندوق العدد وقائمة الهدف معًا ⇒ نافذة بلا عدد ولا خطأ ولا زر متابعة. | فحص سلوكي مؤقت (P2): اختبار ينتظر تنبيهًا عند فشل `GET /documents/owner/:id/count` **فشل**. لا يوجد ملف اختبار مخصّص لهذا المكوّن (`Get-ChildItem -Filter "*TransferAll*"` أعاد المكوّن فقط)؛ التغطية غير المباشرة في `BranchLawyers.test.tsx` لا تعزل فشل العدّاد. | **مثبت** |
| F4 | **متوسطة** | `DocumentCorrespondenceCard.tsx:56,63-64,71-74` + `pages/FileCorrespondence.test.tsx:181` + `pages/PortalFileCorrespondence.test.tsx:98` | مسار 403/404: يُشتق `error` في التصيير قبل أن يُضبط `hidden` في `useEffect`، فيظهر تنبيه داخلي عام «خطأ من الخادم» (`<p role="alert">`) فوق/قبل تنبيه الأب. الاختباران غُيّرا من `findByRole('alert')` إلى البحث النصي + `.closest('[role="alert"]')` بدل إصلاح السلوك. | طفرة M6: إعادة المحرّرين السابقين ⇒ فشل الاختبارين، وDOM يُظهر `<p class="text-red-600 text-sm" role="alert">خطأ من الخادم</p>`. | **مثبت** |
| F5 | **متوسطة** | `frontend/src/components/circuit/CircuitEmptyingWizard.tsx:62-64,111` | خطأ جلب ملفات الدائرة يُكتب في `error` عبر `useEffect` ولا يُمسح عند نجاح `filesQuery.refetch()` بعد الإفراغ ⇒ قد يبقى «تعذّر تحميل ملفات الدائرة» معروضًا مع قائمة محدّثة، ويختلط خطأ الاستعلام بأخطاء الأفعال في الحالة نفسها. | قراءة الكود: لا يوجد `setError('')` مرتبط بنجاح الاستعلام (المسح الحالي في مسار الإرسال فقط `:96`). | **تحليل ثابت** |
| F6 | **متوسطة** | `docs/audit/424-p6-01g20-manual-fetch-migration-20261130.md:7` والجدول، `docs/PERFECTION_ROADMAP.md:1811,1816-1820` | ادعاء «**18 سطحًا**» لا يطابق الوثيقة نفسها: جدول §1 يحوي **20 صفًا** (قِيس بالعدّ)، ويُضاف `EditEntityTab.tsx` الذي نُقل في الدفعة نفسها ولا يظهر في الجدول ⇒ **21 سطحًا** فعليًا. كذلك قائمة «Remaining» محصورة بستة بنود ولا تذكر `useDocumentReferences` الذي ما زال يجلب يدويًا. | عدّ صفوف الجدول آليًا = 20؛ `git diff --stat …/EditEntityTab.tsx` = 26+/41−؛ `useDocumentReferences.ts:31-44,50-73,86-105` فيه ثلاثة `useEffect + api.get` (`/execution-circuits/for-lawyer`، `/documents/:id/delegations`، `/documents/:id/appeals`). | **مثبت** (الأعداد والمواضع)، **تحليل ثابت** (لزوم التصحيح) |
| F7 | **متوسطة/منخفضة** | `frontend/src/pages/entityRegistryReviewManagement/EditEntityTab.tsx:71` + `pages/EntityRegistryReviewManagement.test.tsx:102-103` | حُذف `setSearchResults([])` بعد اختيار هوية، فتبقى نتائج البحث القديمة ظاهرة حتى انتهاء مهلة `useDebouncedValue` (300ms) وتبدّل المفتاح؛ نتيجة الاختيار الحالية تظهر مرتين (نتيجة + بطاقة). الاختبار غُيّر من `getByText` إلى `getAllByText(...).length >= 1` بدل إصلاح الوميض. | فرق الاختبار نفسه يوثّق السلوك («تظهر … وربما في نتيجة البحث حتى يتجدّد مفتاح الاستعلام»)؛ قراءة `addPick` تُظهر سطرًا فارغًا مكان المسح. | **تحليل ثابت** (+ دليل من فرق الاختبار) |
| F8 | **متوسطة** | اختبارات الدفعة | فجوات تغطية أثبتتها الطفرات (الجدول §4): إسقاط `refetch` بعد حذف إجراء، وإسقاط `documentId` من مفتاح بحث المرشحين، وإسقاط `enabled` في `RegisterDelegationModal`، وإسقاط حارس «رُدَّ جديد» في `ReviewDetail` — **كلها بقيت خضراء** (نجت). | طفرات M1/M2/M3/M5 أدناه. | **مثبت** |
| F9 | **منخفضة** | `frontend/src/components/delegation/AssignDelegationModal.tsx:22-23` + `hooks/useBranchLawyers.ts` | المهاجرة لا تحقق وعد الخطأ في الـhook: المكوّن يأخذ `.lawyers` فقط ويتجاهل `lawyersQuery.error` ⇒ فشل الجلب = منسدل فارغ صامت (السلوك القديم نفسه، لكنه يخالف تعليق الـhook «لا صمت عند فشل الجلب»). | قراءة الكود؛ `error` غير مستخدم في المكوّن. | **تحليل ثابت** |
| F10 | **منخفضة** | عدة أسطح (`ExecutionActionsModal.tsx:67`، `AppealActionsModal.tsx:64`، `DocumentChangesModal.tsx:52`، `TransferAllFilesModal.tsx:41`، `UnifyNamesModal.tsx:58`) | استخدام `isFetching` بوصفه `loading` يجعل مؤشر «جارِ التحميل» يظهر فوق بيانات موجودة عند كل إعادة جلب (بعد كل فعل)، ويُخفي ترقيم `DocumentChangesModal` مؤقتًا (`totalCount` يصير 0 لمفتاح صفحة جديد ⇒ `totalPages=1`). | قراءة الكود؛ لا ينتج عنه فراغ كاذب في هذه المواضع لأن البيانات السابقة تبقى معروضة. | **تحليل ثابت** |
| F11 | **منخفضة** | `components/review/CreateReviewLetterModal.tsx:104` مقابل بقية الأسطح | مؤشر التحميل الجديد وحده أُعطي `role="status"`؛ بقية مؤشرات «جارِ التحميل…» في الأسطح المنقولة بلا إعلان قارئ شاشة (`aria-live`/`role="status"`)، وبعضها يستخدم `...` بدل `…` (إرشادات الواجهة). | قراءة الكود (فروق الدفعة). | **تحليل ثابت** |

---

## 3. البوابات المنفَّذة

| البوابة | الأمر | النتيجة |
|---|---|---|
| كتابة الأنواع | `npx tsc -b` (داخل `frontend/`) | نجح (`exit 0`) — **مثبت** |
| الفحص | `npx oxlint src scripts e2e` | نجح (`exit 0`) — **مثبت** |
| الاختبارات الكاملة | `npx vitest run` | **2136/2136** في **199** ملفًا — **مثبت** |
| البناء | `npm run build` | نجح (`exit 0`, `built in 963ms`) — **مثبت** |
| اختبارات الملفات المتأثرة بعد الإرجاع | `npx vitest run` لثمانية ملفات (ExecutionActions, CreateCorrespondence, RegisterDelegation, DocumentCorrespondenceCard, ReviewDetail, CircuitEmptyingWizard, FileCorrespondence, PortalFileCorrespondence) | **63/63** — **مثبت** |

> ملاحظة: نجاح البوابات لا ينفي F1–F3؛ لا اختبار يغطيها (وهذا جوهر المراجعة).

---

## 4. الطفرات (كلها على نسخة HEAD ثم أُعيدت فورًا)

| # | الطفرة | الملف | الاختبار | النتيجة | الدلالة |
|---|---|---|---|---|---|
| M1 | حذف `load()` بعد `DELETE /documents/:id/actions/:id` | `ExecutionActionsModal.tsx:180-181` | `ExecutionActionsModal.test.tsx` | **نجت** (17/17) | الاختبار يتحقق من `api.delete` و`onChanged` فقط؛ لا يثبت إعادة الجلب. هذا هو الدين المعروف في §4 من وثيقة الدفعة — مؤكَّد. **مثبت** |
| M2 | حذف `documentId ?? null` من مفتاح `['correspondence','targets',…]` | `CreateCorrespondenceModal.tsx:55` | `CreateCorrespondenceModal.test.tsx` | **نجت** (11/11) | هوية الملف في المفتاح غير محمية باختبار؛ إسقاطها مستقبلًا يعني إعادة استخدام نتائج ملف آخر ضمن `staleTime=30s` (مرشحون غير مؤهلين). **مثبت** |
| M3 | حذف `enabled: delegation.isExternal` | `RegisterDelegationModal.tsx:46` | `RegisterDelegationModal.test.tsx` | **نجت** (5/5) | ادعاء «لا طلب لغير الخارجية» غير مختبَر؛ الطفرة تُحدث طلبًا زائدًا. **مثبت** |
| M4 | إبطال تطبيع 403/404 (`throw cause` بدل `Object.assign(…,{status})`) | `DocumentCorrespondenceCard.tsx:56` | `DocumentCorrespondenceCard.test.tsx` | **قُتلت** (2 فشل/6) | اختبارات إخفاء 403 حقيقية. **مثبت** |
| M5 | حذف حارس `seenForRef.current === data.id` | `ReviewDetail.tsx:92` | `ReviewDetail.test.tsx` | **نجت** (1/1) | الحارس غير مختبَر. **مثبت** |
| M6 | إرجاع محرّر التنبيه القديم `findByRole('alert')` في اختبارَي 403 | `FileCorrespondence.test.tsx:181`, `PortalFileCorrespondence.test.tsx:98` | الملفان | **فشلا** (2/2) والـDOM يُظهر تنبيه البطاقة الداخلي «خطأ من الخادم» | يثبت F4: التنبيه العام يظهر فعلًا، وتغيير الاختبار كان إخفاءً للعلّة. **مثبت** |
| M7 | حذف `await filesQuery.refetch()` بعد الإفراغ | `CircuitEmptyingWizard.tsx:111` | `CircuitEmptyingWizard.test.tsx` | **قُتلت** (1 فشل/6) | ادعاء وثيقة الدفعة «قُتل» لهذه الطفرة **صحيح**. **مثبت** |

فحوص سلوكية مؤقتة (ملفات اختبار أُنشئت ثم حُذفت، `git status` نظيف):
- **P1:** `AppealActionsModal` + `api.get` مرفوض ⇒ انتظار `role="alert"` **فشل** (F2).
- **P2:** `TransferAllFilesModal` + فشل عدّاد المالك ⇒ انتظار تنبيه **فشل** (F3).

---

## 5. مطابقة الادعاءات

| الادعاء | الواقع في الكود | الحكم |
|---|---|---|
| «نُقل **18** سطحًا» | جدول الوثيقة **20** صفًا + `EditEntityTab` (منقول، غير مذكور) = **21** | **لا يطابق** — F6 |
| «Remaining: UnifyNamesTab, ParentSuggestionsTab, MergeModal, CorrespondenceBell, useBranchManagement؛ وAuthContext خارجي» | البنود الستة صحيحة (تحليل ثابت وتحقّق وجود `api.get`)، لكن **ينقصها** `useDocumentReferences` (3 عمليات جلب يدوي) | **ناقص** — F6 |
| «403/404 تُخفي البطاقة وتُبلّغ الأب» | الإخفاء والإبلاغ يعملان (M4 يقتل الإخفاء)، لكن مع تنبيه داخلي عام عابر | **جزئي** — F4 |
| «`load` = `refetch`» في `ExecutionActions/AppealActions` | صحيح، وإعادة الجلب بعد الإنشاء/التعديل/الحذف/التذكير موجودة | **مثبت** (قراءة) |
| «`2136/2136` و`199` ملفًا» | مطابق تمامًا لتشغيل `npx vitest run` | **مثبت** |
| «إسقاط `refetch` بعد الإفراغ = قُتل» | M7 قُتلت فعلًا | **مثبت** |
| «إسقاط `refetch` بعد حذف الإجراء = نجت» | M1 نجت فعلًا | **مثبت** |

---

## 6. ما لم أجده (لتجنّب الاتهام الكاذب)

- **لا فقد بيانات عند تبديل الهوية**: صفحات التفاصيل (`ReviewDetail`/`CorrespondenceDetail`) ملفوفة بـ`KeyedById` (`App.tsx:64-67`) فتُعاد تركيبها وتُصفَّر حالتها عند تبديل `:id`؛ والمفاتيح الجديدة `['…','detail',id]` لا تعرض بيانات هوية سابقة.
- **لا حلقات إعادة محاولة**: `frontend/src/queryClient.ts` يضبط `retry: false` عالميًا، فمسار 403 لا يتكرر 3 مرات (تحليل ثابت + بناء البوابة).
- **لا تصادمات مفاتيح** بين المفاتيح الجديدة المفحوصة (`['users','lawyers','branch']`، `['branches']`، `['sections','branch',…]`، `['entity-registry','groups',…]`، `['review-letters','detail',id]`، `['correspondence','document',endpoint]`) — أطوال المفاتيح/أنواع عناصرها تفصل بينها؛ **تحليل ثابت**.
- **إبقاء آخر بيانات ناجحة عند فشل إعادة الجلب** يعمل في `BaseNumbersModal` و`ExecutionActionsModal` و`DocumentChangesModal` و`DocumentCorrespondenceCard` (احتفاظ `data` مع عرض الخطأ) — **تحليل ثابت** لعدا F2/F3 حيث لا يُعرض الخطأ أصلًا.

---

## 7. قائمة الحجب (قبل الدمج)

1. **حذف `console.log`** من `DocumentCorrespondenceCard.tsx:66,73` (وكذلك اختبار تشخيصي غير مبرَّر `PortalFileCorrespondence.test.tsx:234` إن أُقرّ أنه ليس جزءًا من سلوك مقصود — تحليل ثابت أنه قديم، لا يمنع وحده).
2. **إظهار خطأ استعلام `AppealActionsModal`**: استخدام `displayError` في شرط التنبيه (`:359`) وإضافة اختبار فشل الجلب.
3. **إظهار خطأ عدّاد `TransferAllFilesModal`**: شرط `displayError` (`:163`)، وإضافة ملف اختبار مخصّص (فشل + نجاح + صفر ملفات).
4. **إصلاح مسار 403**: عدم اشتقاق `error` المرئي لحالة 403/404 (إمّا `hidden` مشتق في التصيير أو `error=''` للحالتين)، وإعادة محرّري `FileCorrespondence`/`PortalFileCorrespondence` إلى `findByRole('alert')` (أو تأكيد وجود تنبيه واحد فقط).
5. **تصحيح الوثيقة**: «18» ← العدد الفعلي (20 صفًا + `EditEntityTab` = 21)، وإضافة `EditEntityTab` إلى جدول §1، وإضافة `useDocumentReferences` إلى §2 أو نقله ضمن الدفعة.

---

## 8. متابعات غير مانعة (مسجّلة كدين)

- `CircuitEmptyingWizard`: مسح خطأ الاستعلام عند النجاح وفصل خطأ الجلب عن `error` المشترك (F5).
- `AssignDelegationModal`: عرض `lawyersQuery.error` أسفل المنسدل (F9).
- `EditEntityTab`: إعادة مسح نتائج البحث فور الاختيار أو إخفاؤها عندما `query === ''`، وإعادة تشديد الاختبار إلى `getByText` (F7).
- تغطية الطفرات الناجية: `ExecutionActionsModal` (إعادة الجلب بعد الحذف)، `CreateCorrespondenceModal` (هوية `documentId` في المفتاح)، `RegisterDelegationModal` (`enabled`)، `ReviewDetail` (حارس التعليم مرة واحدة) — إضافة تأكيدات صريحة على عدد الطلبات/الرفض قبل الإغلاق (F8).
- `ReviewDetail`: `seenForRef.current` يُضبط **قبل** `POST mark-replies-seen`؛ فشل الـPOST لا يُعاد، فتبقى شارة «رد جديد» حتى إعادة التركيب — يُستحسن الضبط بعد النجاح فقط.
- توحيد دلالة التحميل (`isLoading` للفراغ الأولي مقابل `isFetching` للتحديث) وإعلان مؤشرات التحميل لقارئ الشاشة (F10/F11).

---

## 9. ملاحظة منهجية

الطفرات M1/M2/M3/M5 «نجت» لا تعني وجود عيب حالي في HEAD، بل تعني أن الإصلاح المستقبلي لهذه المواضع لن يكتشفه أي اختبار. أما F1–F4 فهي عيوب قائمة في HEAD أثبتها التشغيل أو إرجاع اختبار مُخفَّف، ولذلك الحكم `BLOCK` وليس `APPROVE WITH FOLLOW-UP`.
