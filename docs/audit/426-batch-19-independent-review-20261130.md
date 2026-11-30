# مراجعة مستقلة — الدفعة 19 (`P6-01g/20` + إصلاحات F1–F6 وN1–N5) — 2026-11-30

> **الفرع:** `refactor/roadmap-batch-19` — **الرأس المراجَع:** `84af12bf` (`fix(roadmap): batch 19 critical follow-ups N1-N5`).
> **الأساس:** `master` = `6745c1c1` (بعد `#426`) — `PR #431`.
> **النطاق:** `git diff 6745c1c1..HEAD` كاملًا = **48 ملفًا**، كلها تحت `frontend/` أو `docs/` (لا `API`/`DTO`/هجرة/`backend`).
> **الطبيعة:** مراجع مستقل (جلسة منفصلة) — لا تعديل التزامات، ولا التزام/دفع. كل طفرة نُسخت من نسخة احتياطية في `%TEMP`، وتحققت بصمة `SHA256` للأصل قبل الطفرة وبعد الإرجاع، وبقي `git status` نظيفًا في كل مرة.
> **التسميات:** **مثبت** = أُمر/اختبار/تشغيل فعلي بنتيجة؛ **تحليل ثابت** = قراءة كود فقط؛ **غير مثبت** = لا يقبله الدليل.

---

## 1. الحكم

**`APPROVE WITH FOLLOW-UP`** — لا توجد مانعة سلوكية قائمة في `84af12bf`: العيوب الستة الحرجة (`F1`–`F4` و`F6`) مُعالَجة فعلًا، والمتابعات الخمس (`N1`–`N5`) مُغلقة بدليل تشغيل وطفرات قاتلة. يبقى **تصحيح وثائقي واحد** (ادعاء الطفرة `A` في `425b` لم يعد قابلًا للتكرار على الرأس الحالي) و**فجوتا حراسة** منخفضتان (إعلان خطأ الجلب في `ExecutionActionsModal`، وإخفاء إطار 403 في `DocumentCorrespondenceCard`) وثلاثة أسطح تُظهر فراغًا كاذبًا بجانب خطأ الجلب (قديمة، غير مُدّعاة في الدفعة). لا شيء منها يبرر `BLOCK`، وكلها مسجّلة أدناه كبنود متابعة قابلة للشطب.

---

## 2. البوابات المنفَّذة (أوامر ونتائج رقمية)

كل الأوامر نُفِّذت من `frontend/` على `84af12bf` بعد تنظيف `git status`.

| # | البوابة | الأمر | النتيجة | التسمية |
|---|---|---|---|---|
| G1 | الفحص | `npx oxlint src scripts e2e` | `exit 0`، بلا ملاحظات (يشمل مجلد `e2e`) | **مثبت** |
| G2 | الأنواع | `npx tsc -b` | `exit 0` | **مثبت** |
| G3 | الاختبارات الكاملة | `npx vitest run` | **`Test Files 200 passed (200)` · `Tests 2140 passed (2140)`** · `Duration 333.24s` | **مثبت** |
| G4 | البناء | `npm run build` | `exit 0` · `✓ built in 1.31s` | **مثبت** |
| G5 | حارس CSP | `node scripts/csp-guard.mjs` | `نظيف — 96 ملفًا` | **مثبت** |
| G6 | الميزانية | `node scripts/bundle-budget.mjs` | `JS=93 · إجمالي=1819.8kB · أكبر=assets/RichTextEditor-CR8XCkTu.js 388.2kB · دخول=271.6kB` — «ضمن الميزانية» | **مثبت** |
| G7 | إمكانية الوصول | `node scripts/a11y-guard.mjs` | `نظيف — 310 ملفًا مصدريًا + index.css + index.html` | **مثبت** |
| G8 | حجم الوحدات | `node scripts/module-size-guard.mjs` | `نظيف — 310 ملفًا، 0 فوق 600 سطرًا` | **مثبت** |
| G9 | قابلية الإلغاء | `node scripts/cancellable-guard.mjs` | `نظيف — لا عودة للخطّاف المهجور` | **مثبت** |
| G10 | علامات الدمج | `node scripts/merge-marker-guard.mjs` | `نظيف — لا آثار تعارض دمج` | **مثبت** |
| G11 | خط أساس الاختبارات المستهدفة | `npx vitest run` لستة ملفات (ReviewDetail، FileCorrespondence، PortalFileCorrespondence، AppealActionsModal، CircuitEmptyingWizard، ExecutionActionsModal) | **48/48** | **مثبت** |

> الأعداد أعلاه تطابق ادعاءات `424` (2140/2140، 200 ملفًا) و`425b` §3 (مع فرق أن `425b` سجّل 2139 قبل اختبارَي N3/N4 المضمَّنين الآن).

---

## 3. التحقق من `F1`–`F6` و`N1`–`N5` (بأدلة تشغيل)

| البند | الادعاء | ما تحققتُ منه | التسمية |
|---|---|---|---|
| **F1** لا سجل تصحيح إنتاجي | حُذف `console.log('CARDERR'…)`/`CALLDENY` من البطاقة | فحص `frontend/src` بـ`grep` لـ`console.*`: لا نتيجة في مكوّنات الإنتاج سوى `ErrorBoundary.tsx:200` (`console.error` موثّق وموجود في `6745c1c1`). الملف الوحيد الآخر `PortalFileCorrespondence.test.tsx:232` سجل **اختباري** موجود في الأساس (`git show 6745c1c1:…` يظهره) — من الدفعة 10 لا من 19. | **مثبت** (الغياب)، **مثبت** (قدم الآخر) |
| **F2** خطأ جلب `AppealActionsModal` يُعلن | `:359` صار `displayError` | الملف يُظهر `const displayError = error \|\| queryError` و`{displayError && <p role="alert">…}` و`!displayError` في شرط الفراغ. اختبار جديد دائم (7/7). طفرة `MUT12` (إرجاع `displayError`→`error`) ⇒ **فشل** «Unable to find role="alert"». طفرة `MUT3` (إرجاع شرط الفراغ إلى `!error`) ⇒ **فشل** «found `<p>` لا توجد إجراءات». | **مثبت** |
| **F3** خطأ عدّاد `TransferAllFilesModal` يُعلن | `:163` صار `displayError` + ملف اختبار مخصّص | الملف والاختبار موجودان (1/1). طفرة `MUT7` (إرجاع `displayError`→`error`) ⇒ **فشل** «Unable to find role="alert"». | **مثبت** |
| **F4** كتم تنبيه 403 الداخلي | `forbidden` مشتق قبل `error` واستُثني؛ البطاقة تُعاد `null` عند `forbidden \|\| hidden`؛ محرّرا الاختبار أُعيدا إلى `findByRole('alert')` | `git diff 6745c1c1..HEAD` للملفين يعيد **صفرًا** (أي أنهما مطابقان للأساس ⇒ الإرجاع تمّ فعلًا)، و`:181`/`:98` يستخدمان `findByRole('alert')`. تشغيل الملفات الثلاثة: **23/23**. طفرة `MUT11` (إرجاع السلوكين إلى `4e8aba52`: `hidden` فقط + بلا `!forbidden`) ⇒ **فشل 2/23** (البطاقة تُظهر تنبيهها الداخلي). | **مثبت** |
| **F6** «21 سطحًا» | الوثيقة والخريطة | عدّ آلي لصفوف §1 = **21 صفًا** (بالأسماء: من `PendingRegistrationsPage` إلى `EditEntityTab`)؛ `PERFECTION_ROADMAP.md:1811` = «**21 سطحًا**» و`:1815` = «**2140/2140**»؛ `useDocumentReferences` في §2 سطر 41 وفي `Remaining` بالخريطة `:1818`. | **مثبت** |
| **N1** العدد `13`→`12` | `CreateCorrespondenceModal.test.tsx` | عدّ `^\s*it\(` = **12**؛ وتشغيل الملف في `MUT6` أظهر `12 tests \| 1 failed`. الوثيقة `424` §3 صارت 12. | **مثبت** |
| **N2** وميض إطار 403 | `if (forbidden \|\| hidden) return null` | الكود موجود (`:82`). طفرة `MUT2` (إرجاع `hidden` فقط) ⇒ **نجت 23/23**: الإصلاح صحيح لكنه **غير محروس** (البند J1 أدناه). | **مثبت** (الكود)، **مثبت** (غياب الحراسة) |
| **N3** اختبار دائم لفشل جلب الاستئناف | `AppealActionsModal.test.tsx:42-49` | موجود ويؤكد التنبيه **وغياب** «لا توجد إجراءات»؛ `MUT12`/`MUT3` قتلتاه. | **مثبت** |
| **N4** حارس `seenForRef` محروس | `ReviewDetail.test.tsx:74-79` | الاختبار يبطل مفتاح التفاصيل بعد التعليم ويتحقق `api.get` مرتين و`api.post` مرة. طفرة `MUT1` (حذف `seenForRef.current === data.id`) ⇒ **فشل**: «expected vi.fn() to be called 1 times, but got 2 times». | **مثبت** |
| **N5** نتائج `EditEntityTab` لا تتكرر | استبعاد المختار من العرض + اختبار مشدَّد `getByText` | `EditEntityTab.tsx:50-52` يُصفّي المختار؛ الاختبار صار `getByText('وزارة التعليم')` (لا `getAllByText`). طفرة `MUT8` (حذف التصفية) ⇒ **فشل**: «Found multiple elements with the text: وزارة التعليم». | **مثبت** |

---

## 4. الطفرات (كلها على `84af12bf` ثم أُعيدت فورًا)

نسخة احتياطية لكل ملف في `%TEMP%\b19-mut\`، وبصمة `SHA256` للأصل قبل الطفرة وبعد الإرجاع متطابقة، و`git status` نظيف بعد كل جولة.

| # | الطفرة | الملف (سطر) | الاختبار | النتيجة | الدلالة |
|---|---|---|---|---|---|
| **MUT1** | حذف `seenForRef.current === data.id` (يُعاد `if (!data) return;`) | `pages/ReviewDetail.tsx:92` | `ReviewDetail.test.tsx` | **قُتلت** (1 فشل/1) | N4 مغلق بحق. |
| **MUT2** | `if (forbidden \|\| hidden)` → `if (hidden)` | `correspondence/DocumentCorrespondenceCard.tsx:82` | `FileCorrespondence` + `PortalFileCorrespondence` + `DocumentCorrespondenceCard` | **نجت** (23/23) | إطار «لا مراسلات» عند 403 غير محروس (J1). |
| **MUT3** | شرط الفراغ `!displayError` → `!error` | `appeal/AppealActionsModal.tsx:362` | `AppealActionsModal.test.tsx` | **قُتلت** (1 فشل/7) | «لا فراغ بجانب خطأ» محروس (F2). |
| **MUT4** | حذف `load()` بعد `DELETE …/actions/:id` | `ExecutionActionsModal.tsx:181` | `ExecutionActionsModal.test.tsx` | **قُتلت** (1 فشل/17): «expected 1 to be greater than or equal to 2» | إعادة الجلب بعد الحذف محروسة (كانت نجت في `425`/M1). |
| **MUT5** | حذف `enabled: delegation.isExternal` | `delegation/RegisterDelegationModal.tsx:46` | `RegisterDelegationModal.test.tsx` | **قُتلت** (1 فشل/6) | `enabled` محروس (كانت نجت في `425`/M3). |
| **MUT6** | حذف `documentId ?? null` من مفتاح المرشحين | `correspondence/CreateCorrespondenceModal.tsx:55` | `CreateCorrespondenceModal.test.tsx` | **قُتلت** (1 فشل/12) | هوية الملف في المفتاح محروسة (كانت نجت في `425`/M2). |
| **MUT7** | شرط تنبيه العدّاد `displayError` → `error` | `TransferAllFilesModal.tsx:163` | `TransferAllFilesModal.test.tsx` | **قُتلت** (1 فشل/1) | F3 محروس. |
| **MUT8** | حذف تصفية المختار من `searchResults` | `entityRegistryReviewManagement/EditEntityTab.tsx:50-52` | `EntityRegistryReviewManagement.test.tsx` | **قُتلت** (1 فشل/13) | N5 محروس. |
| **MUT9** | شرط إعلان خطأ الأفعال `displayError` → `error` | `ExecutionActionsModal.tsx:348` | `ExecutionActionsModal.test.tsx` | **نجت** (17/17) | فشل جلب إجراءات الملف **غير مُعلَن** عند إرجاع السطر، وبلا اختبار (J2). |
| **MUT10** | `error = listQuery.isError && !forbidden` → `listQuery.isError` | `DocumentCorrespondenceCard.tsx:70` | الملفات الثلاثة | **نجت** (23/23) | **طفرة مكافئة** على HEAD بعد N2: البطاقة تُعاد `null` عند `forbidden` فلا يصل `error` للعرض. (ادعاء `425b` بأنها «قُتلت» كان صحيحًا على `4e8aba52` فقط — J1). |
| **MUT11** | إرجاع `4e8aba52`: `hidden` فقط **و**`error` بلا `!forbidden` | `DocumentCorrespondenceCard.tsx:70,82` | الملفات الثلاثة | **قُتلت** (2 فشل/23) | الرجوع الكامل عن إصلاح F4 مكشوف بالاختبارات. |
| **MUT12** | شرط تنبيه الاستئناف `displayError` → `error` | `AppealActionsModal.tsx:359` | `AppealActionsModal.test.tsx` | **قُتلت** (1 فشل/7) | سطر F2 الأساسي محروس. |

**بصمات الملفات المطفرّة (تحقق الإرجاع):** `ReviewDetail.tsx` `4C0A7C3F…B808CA6E` · `DocumentCorrespondenceCard.tsx` `45D844DA…743A7D3` · `AppealActionsModal.tsx` `D10DA7F3…5BD15BD8` · `ExecutionActionsModal.tsx` `BED3D5C7…FCA5CC4B2` · `RegisterDelegationModal.tsx` `D69DF5F6…633E987` · `CreateCorrespondenceModal.tsx` `BF5228EE…63221EF` · `TransferAllFilesModal.tsx` `602607FC…B29BE9C9` · `EditEntityTab.tsx` `599D8451…5B32F64E` — كلها طابقت الأصل بعد الإرجاع، و`git status` نظيف.

---

## 5. نتائج جديدة (مصنَّفة)

| # | الخطورة | الموضع | الوصف | الدليل | التسمية |
|---|---|---|---|---|---|
| **J1** | متوسطة/منخفضة — **تصحيح وثائقي مطلوب** | `425b-…md` §2 (طفرة A) + `DocumentCorrespondenceCard.tsx:70,82` | ادعاء `425b` «طفرة A: `error = listQuery.isError` ⇒ قُتلت (2 فشل/23)» **لم يعد قابلًا للتكرار على `84af12bf`**: بعد إضافة N2 صار السطر مكافئًا (`MUT10` نجت 23/23)، والسطر الحامل للسلوك هو `forbidden` في الإرجاع، وهو بدوره **غير محروس** (`MUT2` نجت 23/23). الخلاصة: الحماية من الرجوع عن إصلاح 403 تتحقق فقط عند الرجوع عن **السلوكين معًا** (`MUT11`). الوثيقة `425b` لا تُحرَّر؛ هذا الملحق يسجّل التصحيح. | طفرات MUT2/MUT10/MUT11 بتشغيل فعلي | **مثبت** |
| **J2** | متوسطة/منخفضة | `ExecutionActionsModal.tsx:348` (وأسطح أخرى) | نفس صنف F2: فشل جلب الإجراءات لا يُعلن إن أُعيد الشرط إلى `error`، ولا اختبار فشل جلب دائم لهذا السطح (الاختبار الدائم أُضيف لـ`AppealActionsModal` و`TransferAllFilesModal` فقط). لا عيب حالي (الكود يستخدم `displayError`)، لكن الحارس غائب. | `MUT9` نجت (17/17) | **مثبت** (للطفرة)، **تحليل ثابت** (لسائر الأسطح: `BaseNumbersModal`، `DocumentChangesModal`، `CorrespondenceDetail`، `ReviewDetail`) |
| **J3** | منخفضة | `PendingRegistrationsPage.tsx:150`، `DocumentChangesModal.tsx:86`، `AppealRotationModal.tsx:186` | عند فشل الجلب تُعرض رسالة خطأ **و**رسالة فراغ («لا توجد…») معًا لأن شرط الفراغ لا يعتمد على الخطأ. الدفعة أضافت `!displayError` في `BaseNumbersModal:72-75` و`AppealActionsModal:362` لكن ليس هنا ⇒ تفاوت في النمط. السلوك قديم (قبل الدفعة) ولم تدّعِ الدفعة عكسه. | قراءة الكود (الحالة `isError` ⇒ `data` غير معرّف ⇒ شرط الطول 0 يتحقق) | **تحليل ثابت** |
| **J4** | منخفضة | `CircuitEmptyingWizard.tsx:63-64` | F5 كما وردت في `425`: خطأ جلب ملفات الدائرة يُكتب في `error` المشترك ولا يُمسح عند نجاح `filesQuery.refetch()` بعد الإفراغ (`setError('')` موجود فقط في مساري الإرسال `:96`/`:134`)، فيبقى «تعذّر تحميل ملفات الدائرة» معروضًا فوق قائمة محدَّثة. لا يعطّل الأزرار (عرض فقط). | قراءة الكود | **تحليل ثابت** |
| **J5** | منخفضة | `ReviewDetail.tsx:95` | `seenForRef.current = data.id` يُضبط **قبل** نجاح `POST mark-replies-seen`؛ فشل الـPOST لا يُعاد (الحارس يمنع)، فتبقى شارة «رد جديد» حتى إعادة التركيب. بند قائم من `425` §8 لم يُغلق في `84af12bf`. | قراءة الكود (`:95` قبل `.post` في `:97`) | **تحليل ثابت** |
| **J6** | منخفضة | `AssignDelegationModal.tsx:22-23` | F9 قائمة: `lawyersQuery.error` غير مستخدم ⇒ فشل جلب محامي الفرع = منسدل فارغ صامت (السلوك القديم نفسه). | قراءة الكود (لا ذكر لـ`error`) | **تحليل ثابت** |
| **J7** | تجميلية | `EditEntityTab.tsx:74`؛ `DocumentCorrespondenceCard.tsx:68`؛ `PortalFileCorrespondence.test.tsx:232` | (أ) سطر بمسافات فقط بقي مكان `setSearchResults([])` المحذوف. (ب) خطأ مطبعي في تعليق: «بتنبيہ» بحرف هاء أعجمية بدل «تنبيه». (ج) `console.log('STATE', …)` في اختبار قديم (الدفعة 10) مع `eslint-disable` — اختباري لا إنتاجي، يُستحسن حذفه. | قراءة الكود/`grep` | **مثبت** (ج: موجود في `6745c1c1`) |

---

## 6. ما لم أجده (لتجنّب الاتهام الكاذب)

- **لا تسرّب بيانات بين الهويات**: صفحات التفاصيل ملفوفة بـ`KeyedById` (`App.tsx`)، والمفاتيح الجديدة تحمل `id`/`base`/`endpoint`/`documentId`/`page`، فلا نتائج هوية سابقة. — **تحليل ثابت**.
- **لا حلقات إعادة محاولة**: `frontend/src/queryClient.ts` يضبط `retry: false` (وكذلك مساعد الاختبار `src/test/queryClient.tsx`)، فمسار 403 لا يتكرر. — **تحليل ثابت**.
- **لا كسر عقود**: الفرق لا يمس `backend/` ولا `types` ولا `openapi`؛ كل التغييرات في `frontend/src` + `docs/`. — **مثبت** (`git diff --name-only` = 48 ملفًا، 0 خارج `frontend/`/`docs/`).
- **لا تصادم مفاتيح** بين `['entity-registry','groups',q]` (3 عناصر) و`['entity-registry','groups',debounced,excluded,perPage]` (5) و`['entity-registry','groups','unify',…]` (6) — أطوال/عناصر مختلفة. — **تحليل ثابت**.
- **إبقاء آخر بيانات ناجحة** عند فشل إعادة الجلب يعمل في `BaseNumbersModal` و`ExecutionActionsModal` و`DocumentChangesModal` و`DocumentCorrespondenceCard` (البيانات تبقى مع عرض الخطأ). — **تحليل ثابت**.
- **الاختبارات الجديدة ليست شكلية**: من أصل 12 طفرة، **قُتلت 9** (`MUT1`، `MUT3`، `MUT4`، `MUT5`، `MUT6`، `MUT7`، `MUT8`، `MUT11`، `MUT12`)، ونجت ثلاث إحداها **مكافئة** (`MUT10`) واثنتان تكشفان فجوتَي حراسة (`MUT2`، `MUT9`). — **مثبت**.

---

## 7. شرط إغلاق المتابعة (قابل للشطب)

1. **J1 (وثائقي)**: تُغلق بإضافة سطر إلى الملحق القادم يوضح أن طفرة `A` في `425b` مكافئة على HEAD بعد N2، وأن الحراسة الحقيقية هي `MUT11` (الرجوع الكامل). *(ملحق `426` هذا يسجّل التصحيح، فلا حاجة لتحرير لقطة مجمّدة.)*
2. **J1/J2 (حراسة)**: اختبار فشل جلب دائم لـ`ExecutionActionsModal` (تنبيه + غياب «لا توجد إجراءات»)، واختبار يثبت **عدم** ظهور «لا توجد مراسلات» في إطار 403 (مثل `expect(screen.queryByText(/لا توجد مراسلات/)).not.toBeInTheDocument()` داخل اختبار 403 القائم، وهو ما يقتل `MUT2`).
3. **J3**: إضافة `!displayError` (أو `!error`) إلى شروط الفراغ في `PendingRegistrationsPage`/`DocumentChangesModal`/`AppealRotationModal` + اختبار واحد على الأقل.
4. **J4**: مسح خطأ استعلام الملفات في `CircuitEmptyingWizard` عند نجاح `filesQuery`، وفصل خطأ الاستعلام عن `error` المشترك.
5. **J5/J6**: ضبط `seenForRef` بعد نجاح الـPOST؛ عرض `lawyersQuery.error` أسفل منسدل الإنابة.
6. **J7**: حذف السطر الأبيض بمسافات، تصحيح «تنبيه»، وحذف `console.log` الاختباري القديم.

---

## 8. خلاصة

الدفعة أنجزت ما ادّعته: 21 سطحًا منقولًا، أعداد الاختبارات مطابقة (2140/2140 في 200 ملفًا)، والبوابات العشر خضراء، والمانعات الستة السابقة مُغلقة بأدلة تشغيل وطفرات، والمتابعات N1–N5 مغلقة فعليًا (لا لفظيًا). الفجوات المتبقية حراسةٌ ناقصة على مسارين (إعلان خطأ الجلب في `ExecutionActionsModal`، وإطار 403)، وتفاوتٌ في «الفراغ بجانب الخطأ» على ثلاثة أسطح قديمة السلوك، وتصحيح وثائقي واحد. لا شيء منها عيب سلوكي قائم في الرأس الحالي.

**الحكم النهائي: `APPROVE WITH FOLLOW-UP` — لا مانع دمج، بشرط تدوين البنود J1–J7 أعلاه في `docs/REVIEW_DEBT.md` قبل إغلاق بند المراجعة.**
