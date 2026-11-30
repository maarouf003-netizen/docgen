# مراجعة مستقلة (جلسة منفصلة) — الدفعة 18، إصلاحات المراجعة النقدية `F1`–`F4` — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-18` · **الرأس:** `36a80803` · **الأساس:** `master` @ `8725932e` (`#425`) · **الـ`PR`:** `#426`.
> **المراجع:** جلسة/وكيل مستقل عن جلسة الكاتب — لا تعديل على ملفات المشروع، ولا `commit`/`push`.
> **الاستثناء الوحيد المضاف:** هذا التقرير (`docs/audit/421-batch-18-independent-review-20261129.md`).
> **الطفرات:** نسخ احتياطية في `%TEMP%\b18-mut`، واستُرجعت كلها مع مقابلة `SHA256` (جدول §4) و`git status` نظيف.
> **المنهج:** قراءة `git diff 8725932e..HEAD` والملفات المتغيّرة كاملة، تشغيل كل البوابات بأرقام فعلية،
> ٧ طفرات سلوكية (٣ من المراجعة السابقة + ٤ جديدة)، ومجسّان مستقلان في `Chromium` (شجرة الوصولية · `Event Timing`)
> لفحص الادعاءات التي لا يغطيها اختبار.
>
> **وسم الادعاءات:** `مثبت` = أمر/قياس نُفِّذ ومخرجه مذكور · `تحليل ثابت` = قراءة كود فقط ·
> `غير مثبت` = لا دليل أو الدليل يناقضه.

---

## 1. الحكم

**`BLOCK`** — لا دمج بعد.

`F1` و`F2` و`F3` **أُصلحت وتحققت بقياس فعلي**، و`F4` أُصلح على السطحين المسمّيين تحديدًا (`CorrespondencesList`،
`ExecutionCircuitsPage`) واختبارُ عدم الطلب قبل اختيار المحافظة أصبح حقيقيًا (طفرة `M1` تُسقطه). لكن **عبارة
إغلاق `P6-01g` ما زالت غير صحيحة كما هي مكتوبة**: تنصّ على أن «كل أسطح البيانات (صفحات، بطاقات، نوافذ أفعال،
شارات، تغذية keyset…) على `TanStack Query`»، بينما القياس يجد **١٢ ملفًا** ما زال يجلب بيانات الخادم بـ`useEffect`
+ `api.get` + `useState` بلا استعلام، ومنها **صفحات** (`PendingRegistrationsPage`، `EntityRegistryReview`) و
**نوافذ أفعال** (`CircuitPickerModal`، `BaseNumbersModal`، `AppealRotationModal`، `DelegationFormModal`) وتبويبات
(`ParentSuggestionsTab`، `EditEntityTab`). هذه هي بالضبط ذات عيب `F4` الذي حُجب لأجله، ولم يُغلق.

المطلوب للحجب: تعديل واحد في `docs/PERFECTION_ROADMAP.md` **ونصوص الإغلاق** (تضييق العبارة إلى الأسطح
المُرحَّلة فعلًا، أو تسجيل الأسطح المتبقية كبند صريح)، أو ترحيلها. لا عيب سلوكي حاجب في الكود المرحَّل.

---

## 2. البوابات (أرقام من هذه الجلسة)

| البوابة | الأمر | النتيجة |
|---|---|---|
| `oxlint` | `npx oxlint src scripts e2e` | **`exit=0`** بلا أي تشخيص (الإصدار `1.76.0`) |
| `typecheck` | `npx tsc -b` | **`exit=0`** بلا مخرجات |
| الاختبارات (كامل) | `npx vitest run --maxWorkers=4 --pool=forks` | **2132/2132** في **199** ملفًا — **320.84s** (مطابق لادعاء `419:57`) |
| البناء | `npm run build` | **`exit=0`** — `built in 1.51s` · `index-DiQMbP5l.js` 290.91kB · أكبر قطعة `RichTextEditor` 397.53kB |
| `CSP` | `npm run guard` | نظيف — **96** ملفًا |
| الحزمة | `npm run budget` | `JS=93` · إجمالي **1819.4kB** · أكبر 388.2kB · دخول 279.6kB — ضمن الميزانية |
| `a11y` | `node scripts/a11y-guard.mjs --self-test` ثم الفحص | **46** حالة ذاتية · نظيف — **310** ملفًا + `index.css` + `index.html` |
| حجم الوحدات | `node scripts/module-size-guard.mjs` | **310** ملفًا · **0** فوق 600 سطرًا |
| حارس الخطّاف | `cancellable-guard.mjs --self-test` ثم الفحص | نظيف (بما فيه بوابة الخروج) · `exit=0` |
| `npm run guard:hooks` | `node scripts/cancellable-guard.mjs` | نظيف · `exit=0` |
| الأداء | `npm run perf` | **LCP=612ms · CLS=0 · INP=16ms** ← `exit=0` «ضمن الميزانية» (`LCP=2500/CLS=0.1/INP=200`) |

- تشغيل `perf` ثانٍ داخل الطفرات: `LCP=488ms` و`LCP=612ms` — تقلّب طبيعي، والادعاء الجوهري (داخل الميزانية) قائم.
- `2132/2132` و`199` ملفًا يطابقان نصّ `PERFECTION_ROADMAP.md:1799` و`419:57` (`مثبت`).
- الأرقام الحرفية في الوثيقة (`LCP=920ms`, `INP=56ms`) **لا يمكن التحقق منها عبر الزمن**؛ قياسي المستقل أعطى
  `612ms` و`16ms`. لا تناقض (كلها داخل الميزانية)، لكن نشر قيمة قياس واحدة كرقم ثابت غير قابل لإعادة الإنتاج (`تحليل ثابت`).

---

## 3. تحقق `F1`–`F4`

| # | الادعاء في `36a80803` | الدليل | الوسم |
|---|---|---|---|
| **F1** | `content-visibility` أُزيل كليًا، ولا `data-virtualize`، والقوائم تحتفظ بكامل `DOM` | `grep` على `frontend/src`: **0** مطابقة لـ`content-visibility`/`data-virtualize`/`contain-intrinsic` في أسطح هذه الدفعة؛ `AlertList.tsx` و`DocumentsList.tsx` **بلا تغيير صافٍ** عن الأساس (`git log --name-status` يظهر `M` ثم إعادة كاملة في `36a80803`) | **مثبت (للنطاق)** + انظر `N1`: القاعدة ما زالت في `DelegationActivityStrip.tsx:118` |
| **F2** | `INP` عبر `PerformanceObserver({type:'event',durationThreshold:16})`، و`null` بلا تفاعل >16ms | `perf-budget.mjs:74-80,99-100,125-128`. تشغيل فعلي: `INP=16ms` مع **22** دخولًا. مجسّ مستقل: حجب `click` **150ms** ⇒ المراقب استلم **١٩** دخولًا أقصاها **160ms**، بينما `performance.getEntriesByType('event')` أعاد **0** | **مثبت** |
| **F3** | البوابة تفشل مغلقة عند غياب قياس `LCP` | طفرة `M2a`: نوع المراقب `largest-contentful-paintX` ⇒ `exit=1` ورسالة «لم يُقس LCP (0 مدخلات)». طفرة `M2b`: نفس الخطأ **مع تعطيل الحارس** ⇒ `LCP=0` و`withinBudget=false` و`exit=1` (طبقة `lcp > 0` في `:130` وحدها كافية) | **مثبت** |
| **F4** | نُقل `CorrespondencesList` و`ExecutionCircuitsPage` إلى `useQuery` بمفاتيح `['correspondence','filter-options']` و`['correspondence','list',base,q,importance,page,governorate]` و`['execution-circuits','mine']` | المفاتيح موجودة حرفيًا (`CorrespondencesList.tsx:50,66` · `ExecutionCircuitsPage.tsx:30`)؛ طفرة `M1` (`enabled:true` بدل `listEnabled`) ⇒ **`1 failed | 8 passed`** في اختبار «لا يطلب القائمة قبل المحافظة» | **مثبت (السطحان)** / **غير مثبت (عبارة الإغلاق)** — انظر `N2` |

### F1 — تفصيل القياس المستقل (شجرة الوصولية)

مجسّ مستقل (`%TEMP%\b18-mut\ax-probe.mjs`) على `Chromium` المرافق: `200` عنصر `<li>` بارتفاع `18px`، وقراءة
`Accessibility.getFullAXTree` عبر `CDP`:

| الحالة | عُقد `AX` بأسماء `row-N` | صفوف مميّزة | `row-200` | `<li>` في `DOM` |
|---|---|---|---|---|
| بلا القاعدة | **400** | **200** | موجود | 200 |
| `content-visibility:auto; contain-intrinsic-size: auto 4rem` | **222** | **111** | **غائب** | 200 |

أي أن القرار **برفض** `content-visibility` صحيح ومبرَّر بقياس قابل للتكرار (يؤكد قياس `420:F1`)، وكامل `DOM`
محفوظ. لكن **قاعدة مطابقة ما زالت مشحونة** في `DelegationActivityStrip.tsx:118` مع تعليق (`:95-96`) يقول إنها
تُخرج الصفوف من «التخطيط/الرسم» فقط — وهو ما يناقضه القياس أعلاه (`N1`).

### F2 — تفصيل المجسّ

| القياس | القيمة |
|---|---|
| دخولات `Event Timing` مع حجب `click` 150ms | **19** دخولًا (منها `click` و`pointerup` و`mousedown`) |
| أقصى `duration` مرصود | **160ms** |
| `performance.getEntriesByType('event').length` | **0** (سبب `F2` الأصلي — الطريق الجديد لازم) |
| `observerError` (عدم دعم `durationThreshold`) | `null` |

فالمقياس **حقيقي ويستطيع تجاوز العتبة**، والحالة `null` لا تُقرأ صفرًا (`inpMs === null` و`inpNote` يوضحان ذلك).

---

## 4. الطفرات (واحدة في كل مرة، ثم استرجاع فوري)

| # | الطفرة | الأمر | النتيجة | الحكم |
|---|---|---|---|---|
| **M1** (مكرَّرة من `420`) | `enabled: listEnabled` ← `enabled: true` في `CorrespondencesList.tsx:67` | `npx vitest run src/pages/CorrespondencesList.test.tsx` | `1 failed | 8 passed (9)` — «لا يعرض… ولا يطلب القائمة» | **قُتلت** |
| **M2a** (مكرَّرة) | نوع مراقب `LCP` ← `largest-contentful-paintX` | `node scripts/perf-budget.mjs` | `exit=1` — «لم يُقس LCP (0 مدخلات)» | **قُتلت** |
| **M2b** (جديدة، لتحديد طبقة الحماية) | `M2a` + `if (lcpEntries === 0 || lcp <= 0)` ← `if (false)` | `node scripts/perf-budget.mjs` | `LCP=0` · `withinBudget=false` · `exit=1` (طبقة `lcp > 0`) | **قُتلت** |
| **M3** (جديدة) | حذف التفاعل (`click` + `press('a')`) من `perf-budget.mjs:87-88` | `node scripts/perf-budget.mjs` | `INP=<16ms` · **`0` تفاعلًا مرصودًا** · `withinBudget=true` · `exit=0` | **عاشت** → `N3` |
| **M4** (جديدة) | تعطيل بوابة الخروج `if (violations.length > 0)` ← `if (false && …)` في `cancellable-guard.mjs:72` | `node scripts/cancellable-guard.mjs --self-test` | `exit=1` (الاختبار الذاتي كشف أن الطفل خرج `0`) | **قُتلت** — يثبت إصلاح `F7` السابق |
| **M5** (جديدة) | حذف `await refetch();` من `load` في `ExecutionCircuitsPage.tsx:43` | `npx vitest run src/pages/ExecutionCircuitsPage.test.tsx` | **`7 passed (7)`** | **عاشت** → `N4` |
| **M6** (جديدة) | تعطيل فرع خطأ خيارات المحافظات `{canSeeGovernorate && governoratesQuery.isError && …}` | `npx vitest run src/pages/CorrespondencesList.test.tsx` | **`9 passed (9)`** | **عاشت** → `N4` |
| **M7** (مكرَّرة) | حذف `void queryClient.invalidateQueries({queryKey:['documents','detail']})` من `useDocumentSubmit.ts:89` | `npx vitest run src/pages/documentForm/useDocumentSubmit.test.tsx` | `2 failed | 1 passed (3)` | **قُتلت** (يطابق `419:62`) |

**الاسترجاع والتحقق** (`git status --short` نظيف، `git diff --stat` فارغ، `HEAD=36a80803`):

| الملف | `SHA256` بعد الاسترجاع |
|---|---|
| `src/pages/CorrespondencesList.tsx` | `E363DD74268CEEE5233129304D34D8EC8FED684718A9B4F7874252F949D646FD` |
| `src/pages/ExecutionCircuitsPage.tsx` | `83329DE0FAA8E8642C34A9962020DBBCA30B8CAD638CAB67E2007204E3064742` |
| `scripts/perf-budget.mjs` | `EA089B310FB372E207D12A2ABD7B3C506408836405296ACFB6EC15F716EA5E2F` |
| `scripts/cancellable-guard.mjs` | `D3AF4AB36278C126B57496099FC303EFF3D8C523890FFE4968C1342285AF408A` |
| `src/pages/documentForm/useDocumentSubmit.ts` | `EB0CA9F4E524FF049E7148759EFE627AE1CC0CBF7696D2D1AA5F5FED737AE15D` |

`dist/` مستبعَد بـ`.gitignore`، والملفان `ax-probe.mjs`/`f2-probe.mjs` في `%TEMP%` فقط. لا أثر متبقٍّ من الطفرات
(`git grep -E "^(<<<<<<<|>>>>>>>|=======$)"` بلا مطابقات في الملفات المتتبَّعة — `F8` أُزيل فعلًا).

---

## 5. النتائج

| # | الشدة | الموضع | الادعاء/العيب | الوسم |
|---|---|---|---|---|
| **N1** | متوسطة | `frontend/src/components/delegation/DelegationActivityStrip.tsx:95-96,118` · `docs/audit/419…md:25` | «أُزيل `content-visibility` بالكامل» + تعليق يزعم أنه لا يمسّ `a11y` — بينما القاعدة ما زالت مشحونة، والقياس يقول إنها تُسقط **89 من 200** صفًا من شجرة الوصولية | **مثبت** |
| **N2** | **عالية (حاجبة)** | `docs/PERFECTION_ROADMAP.md:1801-1805` | «كل أسطح البيانات (صفحات، بطاقات، نوافذ أفعال، شارات، تغذية keyset) على `TanStack Query`» — تناقضه **١٢** ملفًا بجلب يدوي (أدناه) | **مثبت** |
| **N3** | متوسطة | `scripts/perf-budget.mjs:129-133` | `withinBudget` يقبل `inpMs === null` بلا شرط أن يُرصد تفاعل واحد على الأقل ⇒ `M3` تخرج «ضمن الميزانية» بـ **0** تفاعل | **مثبت** |
| **N4** | متوسطة | `CorrespondencesList.tsx:110-114` · `ExecutionCircuitsPage.tsx:41-44` | المسارات الجديدة (فرع خطأ خيارات المحافظات · `refetch` بعد الأفعال) بلا اختبار: `M6` و`M5` تعيشان | **مثبت** |
| **N5** | متوسطة | `CorrespondencesList.tsx:185,193` · `ExecutionCircuitsPage.tsx:130,136` | عند فشل الجلب: يُعرض الخطأ **ومعه** «لا توجد مراسلات بعد»/«لا توجد دوائر مسجلة بعد» ⇒ فراغ كاذب بجوار خطأ (يخالف «مسار الخطأ أولًا» في `AGENTS.md`) | **تحليل ثابت** |
| **N6** | منخفضة | `frontend/src/index.css:70` | سطر فارغ زائد فقط في الفرق (`+1` بلا معنى) — ضجيج مراجعة | **مثبت** |
| **N7** | منخفضة | `docs/audit/419…md:64` | الوثيقة تحيل إلى الملاحق `420`–`422`؛ `421` هو هذا التقرير و`422` **غير موجود** في الرأس | **مثبت** |
| **N8** | منخفضة | `CorrespondencesList.tsx:66,73` | مفتاح الاستعلام يستخدم `q` الخام والطلب يستخدم `q.trim()` ⇒ مفتاحان مختلفان لطلب متطابق (`"abc"` و`"abc "`) | **تحليل ثابت** |
| **N9** | منخفضة | `.github/workflows/ci.yml` | لم يُضف حارس آثار تعارض الدمج (توصية `420:F8` البند `7`) — الآثار أُزيلت يدويًا فقط | **تحليل ثابت** |

### N2 — الأسطح المتبقية بجلب يدوي (قياس: `api.get` بلا `useQuery`)

`12` ملفًا في `frontend/src` تطابق `api.get` بلا استيراد `useQuery`:

| الملف | التصنيف في عبارة الإغلاق | الموضع |
|---|---|---|
| `frontend/src/pages/PendingRegistrationsPage.tsx` | **صفحة** | `:33-61` (`load` + `useEffect`) |
| `frontend/src/pages/EntityRegistryReview.tsx` | **صفحة** | `:68,104,113` |
| `frontend/src/components/circuit/CircuitPickerModal.tsx` | **نافذة فعل** | `:31-48` |
| `frontend/src/components/BaseNumbersModal.tsx` | **نافذة فعل** | `:58,64` |
| `frontend/src/components/appeal/AppealRotationModal.tsx` | **نافذة فعل** | `:66-71` |
| `frontend/src/components/delegation/DelegationFormModal.tsx` | **نافذة فعل** | `:60-64` |
| `frontend/src/components/entity/ParentSuggestionsTab.tsx` | **تبويب** | `:73,85` |
| `frontend/src/pages/entityRegistryReviewManagement/EditEntityTab.tsx` | **تبويب** | `:48,67` |
| `frontend/src/components/circuit/CircuitEmptyingWizard.tsx` | فعل (قراءة ملفات الدائرة) | `:118` |
| `frontend/src/components/entity/branchManagement/useBranchManagement.ts` | خطّاف جلب | `:82-101` |
| `frontend/src/pages/documentForm/useDocumentReferences.ts` | خطّاف جلب مراجع | `:31-35` |
| `frontend/src/components/view/DocumentGenerationSection.tsx` | تنزيل ملف (ليس سطح بيانات) | `:70` |

ثلاثة أسطح على الأقل (`PendingRegistrationsPage`, `CircuitPickerModal`, `BaseNumbersModal`) تقع **حرفيًا** داخل
تصنيفَي «صفحات» و«نوافذ أفعال» المذكورين في جملة الإغلاق. لذلك العبارة غير صحيحة كما هي؛ الحلّ إمّا تضييقها
(«كل الأسطح التي شملتها الدفعات `P6-01g/1..19`») وإضافة بند متبقٍّ صريح، أو ترحيلها (خارج نطاق هذه الدفعة).

---

## 6. ملاحظات تنفيذية على الكود المرحَّل (لا تحجب)

- `CorrespondencesList`: الإبطال بعد الإنشاء يستخدم بادئة `['correspondence','list',base]` — مطابقة بادئة صحيحة
  في `TanStack Query` وتفصل البوابة عن المكتبي (`تحليل ثابت`). `staleTime: 0` يحفظ سلوك «جلب فوري لكل صفحة/فلتر»،
  وإسقاط الصفوف أثناء الجلب مطابق للسلوك السابق (شرط `loading` قبل القائمة لم يتغير) (`تحليل ثابت`).
- `ExecutionCircuitsPage`: `loading = isFetching` مع `return` مبكر للصفحة كاملة بعد كل فعل — سلوك سابق غير متغير،
  لكنه يخفي رسالة خطأ الفعل لحظة إعادة الجلب (`تحليل ثابت`).
- `cancellable-guard.mjs`: الفحص محصور في `*.ts|*.tsx` تحت `frontend/src` (لا `docs/` ولا `e2e/`)، وقائمة الاستثناءات
  فارغة — مطابق للادعاء (`مثبت`: `grep` على `src` = 0 مطابقة).
- `419` §2 يذكر أن `contain-intrinsic-size` ضخّم `scrollHeight` (3616→10884)؛ مجسّي بصفوف `18px` أعطى `3628` في
  الحالتين — **لا تعارض** (الفرق في هندسة الصف)، لكن الرقم منشور بلا سياق القياس (`تحليل ثابت`).

---

## 7. خارج النطاق / غير مقيس

- `e2e` (Playwright + `axe` + 375px) لم يُشغَّل: يحتاج خلفية + `PostgreSQL` + بذور. لا حكم على `a11y` في متصفحات
  غير `Chromium` (قياسي على `Chromium` وحده).
- `PR #426` (وصف/فحوص GitHub) لم يُفحص من هذه الجلسة.
- `P6-06e` وموجات `docs/REVIEW_DEBT.md` خارج الدفعة.

---

## 8. المطلوب قبل الدمج

1. **(`N2` — حاجب):** تصحيح `PERFECTION_ROADMAP.md:1801-1805` ليطابق الواقع: إمّا تضييق «كل أسطح البيانات» إلى
   الأسطح المُرحَّلة فعلًا، وإمّا إضافة بند «متبقٍّ» صريح يسرد الأسطح الاثني عشر أعلاه (ويفضّل بمرجع لهذا التقرير).
2. **(`N1`):** إزالة `[content-visibility:auto] [contain-intrinsic-size:auto_2.5rem]` من
   `DelegationActivityStrip.tsx:118` وتصحيح تعليقه `:95-96` بقياس `AX` (أو توثيق موافقة مالك صريحة على استبعاد
   ما بعد الشاشة، وهو ما يخالف `a11y` المعتمد)، وتصحيح «أُزيل بالكامل» في `419:25`.
3. **(`N3`):** إضافة أرضية تفاعل: `withinBudget` يشترط `interactions > 0`، وإلا فليكن `exit=1` أو `withinBudget=false`
   مع نصّ «لم يُقس `INP`».
4. **(`N4`):** اختباران: فرع خطأ `filter-options` (ظهور `role="alert"` وعدم عرض القائمة)، وإعادة الجلب بعد فعل في
   `ExecutionCircuitsPage` (استدعاء `/execution-circuits/mine` مرة ثانية).
5. **(`N5`):** إخفاء نصّ الفراغ عند `isError` في السطحين (شرط `!error &&` على فرع «لا توجد…»).
6. **(`N6`–`N9`):** حذف السطر الفارغ من `index.css`، وتصحيح إحالة الملحق `422`، وتوحيد `q` في المفتاح (`q.trim()`)،
   وإضافة حارس بسيط لآثار تعارض الدمج في مهمة `guards`.

---

**الخلاصة:** الإصلاحات الميكانيكية للثلاثة الحاجبة السابقة (`F1`/`F2`/`F3`) **سليمة ومثبتة بقياس مستقل**، وحارس
الخطّاف أثبت قدرته على كشف فقدان بوابة الخروج (طفرة `M4`). الحجب الوحيد هو **صدق عبارة إغلاق `P6-01g`**
(`N2`) — وهي مسألة توثيق/نطاق قابلة للإصلاح في هذا الـ`PR` نفسه، مع أربع متابعات موثّقة (`N1`, `N3`, `N4`, `N5`).
