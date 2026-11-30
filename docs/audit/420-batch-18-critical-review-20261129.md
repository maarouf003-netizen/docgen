# مراجعة نقدية مستقلة — الدفعة 18 (`P6-01g/19`) — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-18` · **الأساس:** `master` @ `8725932e` (`#425`) · **PR:** `#426`.
> **المراجع:** جلسة منفصلة (لا تعديل ملفات المشروع؛ طفرات مؤقتة معاد استرجاعها من `%TEMP%`).
> **النطاق:** `frontend/` + `.github/workflows/ci.yml` + إغلاق `P6-01g` في `docs/PERFECTION_ROADMAP.md`.
> **المنهج:** قراءة `git diff 8725932e..HEAD` والملفات الجديدة كاملة، تشغيل كل البوابات بأرقام فعلية،
> 6 طفرات سلوكية متتالية، ومجسّات متصفح مستقلة (Chromium `159.0.8154.6` المرافق لـ`@playwright/test 1.65.1`)
> لفحص الادعاءات التي لا يغطيها أي اختبار.
>
> **وسم الادعاءات:** `مثبت` = أمر/قياس مُنفَّذ مع مخرجه · `تحليل ثابت` = قراءة كود فقط ·
> `غير مثبت` = لا دليل، أو دليل يناقضه.

---

## 1. الحكم

**`BLOCK`** — لا دمج.

الدفعة سليمة ميكانيكيًا (كل البوابات خضراء، 2134/2134، الطفرات الثلاث المعلنة تُقتل)، لكن ثلاثة ادعاءات
مركزية في وثيقة الإغلاق `419` وفي إغلاق الخريطة **غير مثبتة أو مناقضة بقياس فعلي**، وأحدها تغيير سلوكي
حقيقي على `a11y` نُفي صراحةً:

1. `content-visibility` على الصفوف **يُخفي الصفوف خارج الشاشة من شجرة الوصولية** في Chromium
   (مقيس)، خلافًا لسطر «لا تغيير DOM/a11y» — وهو تغيير سلوكي غير محروس باختبار على السطح الحقيقي.
2. مقياس `INP` في `perf-budget.mjs` **لا يمكن أن يفشل بنيويًا**: `performance.getEntriesByType('event')`
   يعيد `[]` حتى مع معالج تفاعل قيس بـ152ms، فـ`INP=0` دائمًا.
3. سكربت الأداء **يفتح البوابة عند فشل القياس** (طفرة M5: تعطيل مراقب `LCP` ⇒ `LCP=0` و«ضمن الميزانية» و`exit=0`).

وإغلاق `P6-01g` «كل أسطح البيانات … على `TanStack Query`» **غير صحيح** حاليًا (`CorrespondencesList` و
`ExecutionCircuitsPage` ما زالتا جلبًا يدويًا داخل `useEffect`).

---

## 2. النتائج

| # | الشدة | الموضع | الادعاء المنقوض | الوسم |
|---|---|---|---|---|
| **F1** | **عالية (حاجب)** | `frontend/src/index.css:76-79` · `AlertList.tsx:55-58` · `DocumentsList.tsx:253-256,394-398` | «لا تغيير DOM/a11y: كل الصفوف تبقى في الشجرة (بحث/قارئ شاشة/تركيز)» (`419:28-29`, `PERFECTION_ROADMAP.md:1795`) | **مثبت (منقوض بقياس)** |
| **F2** | **عالية (حاجب)** | `frontend/scripts/perf-budget.mjs:78-80,92-96,97` | «`INP < 16ms`» (`419:17`، `PERFECTION_ROADMAP.md:1794`) وميزانية `INP ≤ 200ms` | **مثبت (منقوض بقياس)** |
| **F3** | **عالية (حاجب)** | `perf-budget.mjs:56-60,97` | «`perf` ✅» بوصفه دليلًا؛ لا أرضية تحقق أن القياس وقع | **مثبت (طفرة M5)** |
| **F4** | **متوسطة** | `PERFECTION_ROADMAP.md:1800-1804` | «إغلاق `P6-01g`: مكتمل — كل أسطح البيانات … على `TanStack Query`» | **مثبت (منقوض بقراءة موضعية)** |
| **F5** | **متوسطة** | `index.css:71-79` | «`contain-intrinsic-size` يحجز ارتفاعًا تقديريًا يمنع قفز شريط التمرير» | **مثبت (منقوض بقياس)** |
| **F6** | **متوسطة** | `DocumentsList.tsx:397` + `pages/DocumentsList.test.tsx` | «اختبار يحرس الحدّ» (`419:29`) — الحارس على `AlertList` فقط | **مثبت (طفرة M6)** |
| **F7** | **متوسطة** | `frontend/scripts/cancellable-guard.mjs:42-56` مقابل `:63-67` | «`--self-test` يتحقق من القرارين» (`419:48`) | **مثبت (طفرة M3a)** |
| **F8** | **منخفضة** | `PERFECTION_ROADMAP.md:1759` | وثيقة الإغلاق نفسها تحمل أثر تعارض دمج غير محلول `<<<<<<< HEAD` | **مثبت** (سابق لـ`master`) |
| **F9** | **منخفضة** | `DocumentsList.tsx:255,397` | تكرار عتبة `50` ومنطق `data-virtualize` في مكوّنين بلا مصدر واحد | **تحليل ثابت** |

### F1 — `content-visibility` يُسقط الصفوف خارج الشاشة من شجرة الوصولية

الادعاء في `419:28-29`: «كل الصفوف تبقى في الشجرة (بحث/قارئ شاشة/تركيز)، والمستبعد هو التخطيط/الرسم فقط».

قياس فعلي على Chromium (`200` عنصر `<li>`، `content-visibility:auto; contain-intrinsic-size:auto 4rem`):

| القياس | بلا القاعدة | بالقاعدة المنشورة |
|---|---|---|
| عقد نصية بأسماء `row-N` في شجرة `AX` | **400** (كل الصفوف) | **42** (نافذة الشاشة فقط) |
| `row-200` في شجرة `AX` | موجود | **غائب** قبل التمرير، **يعود** بعد التمرير إلى الأسفل |
| `window.find('row-200')` (بحث) | `true` | `true` |
| عدد `<li>` في DOM · `textContent` | 200 · كامل | 200 · كامل |

الاستنتاج: DOM سليم (ادعاء DOM صحيح)، والبحث في الصفحة يعمل (ادعاء «بحث» صحيح في Chromium)، لكن
**قارئ الشاشة لا يصل إلى الصفوف خارج الشاشة حتى يمرّرها المستخدم** — أي تغيير `a11y` حقيقي على
`AlertList` (يصل إلى 100 عنصر: `useAlertsFeed` بـ`pageSize=100` مع التحميل التراكمي) وعلى بطاقات
`DocumentsList` في الجوال. لا اختبار يغطي هذا (اختبار `AlertList.test.tsx` يتحقق من السمة وعدد `<li>` عند 50 فقط).

> ملاحظة نطاق: الفرع المكتبي `<tbody data-virtualize>` **بلا أثر** لأن `content-visibility` غير فعّالة على
> `tr` (قياس: `li` = 64px مع التمكين، `tr` = 302px أي الارتفاع الحقيقي) — فادعاء `419:25-27` بتحسين
> «جدول المكتبي» **غير مثبت**؛ التحسين الفعلي محصور في بطاقات الجوال.

### F2 — مقياس `INP` ميت بنيويًا

`perf-budget.mjs:78` يقرأ `performance.getEntriesByType('event')`. قياس مستقل: معالج `click` يحجب
**150ms** ⇒ المراقبون (`PerformanceObserver({type:'event'})`) يستلمون 11 دخولًا بمدة `152ms`، بينما
`performance.getEntriesByType('event')` يعيد **0**. لذلك:

- `eventCount` دائمًا `0` ⇒ `inpMs` دائمًا `0` ⇒ شرط `inp <= 200` دائمًا صحيح.
- التعليق `perf-budget.mjs:92` والوثيقة `419:17` يقولان عتبة «~16ms»؛ عتبة `Event Timing` الافتراضية
  **104ms** أصلًا، فلا الصياغة صحيحة ولا المقياس موجود.
- تشغيل فعلي: `LCP=480ms · CLS=0 · INP=0ms` ⇒ `419` و`PERFECTION_ROADMAP` ينشران `INP<16ms` كدليل **غير مثبت**.

### F3 — البوابة تفشل مفتوحة عند فشل القياس

طفرة M5 (خطأ مطبعي في نوع المراقب `largest-contentful-paintX`): النتيجة
`LCP=0ms … ضمن الميزانية` و`exit=0` و`withinBudget=true` في `dist/perf-report.json`. لا تحقق من
`lcp > 0` ولا من وصول الصفحة إلى حالة مقيسة (التحقق الوحيد `locator('input').first().waitFor()`).
كذلك `--strictPort` مع خادم قديم قائم على `4173` يجعل السكربت يقيس بناءً قديمًا بصمت (`تحليل ثابت`).

في المقابل، المساران الصحيحان يعملان: تجاوز الميزانية ⇒ `exit=1` (M4)، وفشل الاستيراد/القياس لا يسرّب
خادمًا (بعد M4: `Get-NetTCPConnection -LocalPort 4173` = 0، و`finally` يغلق المتصفح ويقتل الخادم).

### F4 — إغلاق `P6-01g` يناقض الواقع

الخريطة (`1800-1804`): «كل أسطح البيانات (صفحات، بطاقات، نوافذ أفعال، شارات، تغذية keyset) على
`TanStack Query`». بينما:

- `frontend/src/pages/CorrespondencesList.tsx:53-66` (خيارات الفلترة) و`:69-105` (القائمة الرئيسية):
  `useEffect` + `api.get` + `setItems/setTotalCount/setLoading/setError` بلا استعلام.
- `frontend/src/pages/ExecutionCircuitsPage.tsx:28-43`: `load()` داخل `useEffect` يجلب
  `/execution-circuits/mine` إلى حالة محلية.

أما الجزء الصحيح من الإغلاق — «لا مستهلك لـ`useCancellableRequest` والخطّاف واختباره محذوفان» — فهو
**مثبت** (`grep` لا يجد المعرّف إلا في `docs/` و`ci.yml:119`؛ لا وجود لـ`src/hooks/useCancellableRequest.ts`).

### F5 — `contain-intrinsic-size: auto 4rem` يُغيّر هندسة التمرير

قياس (`200` صفًا بارتفاع 18px، قاعدة القائمة الطويلة نفسها):

| الحالة | `scrollHeight` عند الإقلاع | بعد التمرير للأسفل |
|---|---|---|
| بلا `content-visibility` | 3616 | 3616 |
| `content-visibility:auto` فقط | 3616 | 3616 |
| **القاعدة المنشورة (`auto 4rem`)** | **10884** (×3) | **8952** |

أي أن الارتفاع الافتراضي `4rem` لا يطابق ارتفاع الصف الفعلي (18px هنا، وبطاقات الجوال في
`DocumentsList` أعلى بكثير من 64px)، فينكمش المستند أثناء التمرير — عكس ما يعلّقه `index.css:73-74`.

### F6 — عتبة `DocumentsList` بلا حارس

طفرة M6: تغيير `items.length > 50` إلى `items.length > 0` في الفرعين ⇒
`npx vitest run src/pages/DocumentsList.test.tsx` = **84/84 ناجح**. الاختبار الوحيد للعتبة على `AlertList`.

### F7 — `--self-test` لا يفحص بوابة الخروج

`selfTest()` يستدعي `scan()` مباشرة (`cancellable-guard.mjs:46,51`) ولا يمرّ على منطق `exit(1)`
(`:63-67`). طفرة M3a: تعطيل الشرط (`if (false && …)`) + إعادة إدخال خطّاف فعلي ⇒ `--self-test` **أخضر**
و`node scripts/cancellable-guard.mjs` **`exit=0`** رغم وجود المخالفة. الحارس الأصلي يكتشفها فعلًا
(M3b: `exit=1` مع `hooks/useCancellableRequest.ts:2`)، فالعيب في الاختبار الذاتي لا في الفحص.
ثانويًا: الفحص محصور في `*.ts|*.tsx` تحت `frontend/src` فقط (`:14-16,61`).

### F8 — أثر تعارض دمج في وثيقة الإغلاق

`docs/PERFECTION_ROADMAP.md:1759` يحوي `<<<<<<< HEAD` **مُودَعًا** (أُدخل في `3a6c82f5`، موجود في
`8725932e` قبل هذه الدفعة). الدفعة 18 تحرّر الكتلة نفسها (`1793-1804`) وتتركه، ولا حارس في `guards`
يكشف آثار التعارض. ليس سببًا لحجب هذه الدفعة وحدها، لكنه يمنع اعتبار الخريطة مرجع إغلاق موثوق.

---

## 3. البوابات (أرقام فعلية من هذا العمل)

| البوابة | الأمر | النتيجة |
|---|---|---|
| Lint | `npx oxlint src scripts e2e` | **0 warnings · 0 errors** — 529 ملفًا، 104 قاعدة |
| Typecheck | `npx tsc -b` | `exit=0` (بلا مخرجات) |
| الاختبارات | `npx vitest run --maxWorkers=4` | **2134/2134** في **200** ملفًا (266.51s) — يطابق ادعاء `419:57` |
| البناء | `npm run build` | ✅ `built in 949ms` · `index-*.js` 290.91kB |
| CSP | `node scripts/csp-guard.mjs` | نظيف — **96** ملفًا |
| الحزمة | `node scripts/bundle-budget.mjs` | JS=93 · إجمالي **1819.3kB** · أكبر `RichTextEditor` 388.2kB · دخول 279.6kB |
| a11y | `a11y-guard.mjs --self-test` ثم الفحص | **46** حالة ذاتية · نظيف — **310** ملفًا |
| حجم الوحدات | `module-size-guard.mjs` | **12** حالة ذاتية · 310 ملفًا · **0** فوق 600 |
| الحارس الجديد | `cancellable-guard.mjs --self-test` ثم الفحص | نظيف · `exit=0` · `npm run guard:hooks` نظيف |
| الأداء | `npm run perf` | `LCP=480ms · CLS=0 · INP=0ms` ⇒ `exit=0` (انظر F2/F3) |

**ضجيج سابق (ليس من هذه الدفعة):** تشغيل الحزمة الكامل يطبع 3 مرات `Not implemented: navigation to
another Document` من jsdom؛ تشغيل ملفَّي الدفعة وحدهما لا يطبعها.

**أسطر الاختبارات الجديدة:** `useDocumentSubmit.test.tsx` = 3، `AlertList.test.tsx` = 2 (المجموع 5 = فرق
2129→2134).

---

## 4. الطفرات (واحدة في كل مرة، نسخة احتياطية في `%TEMP%\batch18-mut`)

| # | الطفرة | الأمر المشغَّل | النتيجة | الحكم |
|---|---|---|---|---|
| **M1** | حذف `void queryClient.invalidateQueries({queryKey:['documents','detail']})` من `useDocumentSubmit.ts:89` | `npx vitest run src/pages/documentForm/useDocumentSubmit.test.tsx` | `2 failed | 1 passed (3)` | **قُتلت** |
| **M2** | `alerts.length > 50` ← `> 5000` في `AlertList.tsx:57` | `npx vitest run src/components/dashboard/AlertList.test.tsx` | `1 failed | 1 passed (2)` | **قُتلت** |
| **M3a** | `if (violations.length > 0)` ← `if (false && …)` + إعادة إدخال `src/hooks/useCancellableRequest.ts` | `node scripts/cancellable-guard.mjs` · `--self-test` | `exit=0` · الاختبار الذاتي أخضر | **عاشت** (F7) |
| **M3b** | الحارس الأصلي + الملف المُعاد إدخاله | `node scripts/cancellable-guard.mjs` | `exit=1` — `hooks/useCancellableRequest.ts:2` | **قُتلت** |
| **M4** | `BUDGET.lcpMs` 2500 ← 100 | `node scripts/perf-budget.mjs` | `LCP=480ms … تجاوز` · `exit=1` · `withinBudget=false` | **قُتلت** |
| **M5** | نوع مراقب LCP ← `'largest-contentful-paintX'` | `node scripts/perf-budget.mjs` | `LCP=0ms … ضمن الميزانية` · `exit=0` · `withinBudget=true` | **عاشت** (F3) |
| **M6** | عتبة `DocumentsList` 50 ← 0 (الفرعان) | `npx vitest run src/pages/DocumentsList.test.tsx` | `84 passed (84)` | **عاشت** (F6) |

**الاسترجاع والتحقق:** بعد كل طفرة أُعيد الملف من النسخة الاحتياطية وقُوبل `Get-FileHash -Algorithm SHA256`:

| الملف | SHA256 بعد الاسترجاع |
|---|---|
| `src/pages/documentForm/useDocumentSubmit.ts` | `EB0CA9F4E524FF049E7148759EFE627AE1CC0CBF7696D2D1AA5F5FED737AE15D` |
| `src/components/dashboard/AlertList.tsx` | `621D184418E7534CD7D5BD147F2224F82B71B2307BFBB5745547F8C8A64D1076` |
| `scripts/cancellable-guard.mjs` | `24AAC5B76F34B645E97362D8E8B25E0E6B9DCE22F0C8C108C2699D7D11FBA3B5` |
| `scripts/perf-budget.mjs` | `C8064B5AB7B74200775FE515FDABE8D8002CCD39DDBD390F3987B7DDAEC173C8` |
| `src/pages/DocumentsList.tsx` | `DFE3353E74DF5CDCCADA4E68B766E162BAF6193349855839BF78E1D2D8E2F347` |

`git status --short` نظيف، `git diff --stat` فارغ، ولا ملفات غير متتبَّعة (الملف الوحيد المضاف هو هذا
التقرير). المجسّات في `%TEMP%` فقط، و`frontend/dist` مستبعَد بـ`.gitignore:11`.

---

## 5. ربط CI ومسارات فشل سكربت الأداء

- **الحارس موصول فعلًا:** `.github/workflows/ci.yml:119-123` خطوتان في مهمة `guards` (`--self-test` ثم
  الفحص). `cancellable-guard.mjs` يستورد `node:fs/os/path/url` فقط، ومهمة `guards` لا تشغّل `npm ci` —
  فالتشغيل صحيح بلا تثبيت (`مثبت`: شُغّل السكربتان بنجاح). `npm run guard:hooks` موصول ويُخرج `exit=0`.
- **`perf` غير موصول بـCI** كما تقول الوثيقة (`419:19`) — لا خطوة `perf` في `ci.yml` (`مثبت`).
- **تسريب الخادم:** `finally` يغلق المتصفح ويقتل الخادم حتى عند `exitCode=1` (M4: المنفذ `4173` حرّ بعد
  التشغيل). لا مهلة قصوى للجلسة كلها (`تحليل ثابت`): تعليق `goto`/المتصفح يعلّق السكربت بلا سقف.
- **`dist` مفقود:** يُفشل صريحًا `exit=1` قبل تشغيل الخادم (`perf-budget.mjs:22-25`) — صحيح.
- **`dist/perf-report.json`** لا يُتتبَّع (`frontend/.gitignore:11`) — صحيح.

---

## 6. ما يجب قبل الدمج

1. **F1:** إمّا تضييق القاعدة على أسطح غير جدولية والتحقق من شجرة `AX` (اختبار لا يكتفي بالسمة)، أو
   إزالة `content-visibility` عن هذه القوائم، أو موافقة مالك صريحة موثّقة على استبعاد ما بعد الشاشة من
   `a11y` + تصحيح `419:28-29` بملحق مؤرخ.
2. **F2/F3:** قياس `INP` عبر `PerformanceObserver({type:'event', durationThreshold:16})` وجمع أعلى مدة،
   وإضافة أرضية تحقق (`lcp >= 1`، عدد تفاعلات مُرصود > 0) قبل إعلان «ضمن الميزانية»؛ وتصحيح رقم
   `INP` في `419:17` و`PERFECTION_ROADMAP:1794`.
3. **F4:** إمّا تضييق صياغة الإغلاق إلى «كل مستهلكي `useCancellableRequest`» أو إدراج
   `CorrespondencesList`/`ExecutionCircuitsPage` كبند متبقٍّ صريح.
4. **F5:** اختيار `contain-intrinsic-size` من ارتفاع الصف الحقيقي (أو إسقاطه) وتصحيح تعليق `index.css`.
5. **F6:** اختبار عتبة لـ`DocumentsList` (51/50) مثل `AlertList`.
6. **F7:** نقل قرار الخروج إلى دالة قابلة للاختبار (مثل `run(target) → exit code`) وتغطية `--self-test`
   للحالة «مخالفة ⇒ فشل».
7. **F8:** إزالة أثر `<<<<<<< HEAD` من `PERFECTION_ROADMAP.md:1759` (تعديل وثيقة حيّة مسموح) وإضافة حارس
   بسيط يرفض آثار التعارض في الملفات المتتبَّعة.

---

## 7. خارج النطاق / غير مقيس

- `e2e` (Playwright + axe + 375px) لم يُشغَّل: يحتاج خلفية + PostgreSQL 16 + بذور؛ لا حكم على تأثير
  `content-visibility` في جوال حقيقي أو في WebKit/Firefox (سلوك `a11y` مقيس على Chromium وحده).
- `P6-06e` وموجات `docs/REVIEW_DEBT.md` (25.8kB) لم تُراجَع — خارج الدفعة كما تعلن الخريطة.
- لم يُتحقَّق من `PR #426` (وصف/فحوص GitHub) لغياب الشبكة في هذه الجلسة.

---

**الخلاصة:** `BLOCK` — F1 وF2 وF3 تمنع الدمج؛ F4 تمنع إغلاق `P6-01g`؛ F5–F8 متابعة إلزامية موثّقة.
وضع البوابات والطفرات الميكانيكية (M1/M2/M4 وM3b) سليم ومطابق لادعاءات `419:63-65`.
