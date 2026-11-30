# مراجعة نقدية مستقلة — الدفعة `21` (`P6-01g/21`) — 2026-11-30

> **الفرع:** `refactor/roadmap-batch-21` · **الأساس:** `master` = `2545234b` · **الرأس:** `ecaa1904` · **`PR`:** `#433`.
> **النطاق المراجَع:** `git diff 2545234b..HEAD` (12 ملفًا، `+490/-106`) + `frontend/scripts/use-effect-fetch-guard.mjs` بتمامه + الاختبارات الأربعة + وثيقة `431` + بند الخريطة.
> **المنهج:** قراءة الفرق كاملًا، تشغيل البوابات محليًا، 14 هجومًا بنيويًا على الحارس، 10 طفرات (نسخ/استرجاع بـ`SHA256`)، ومسبار سلوكي مؤقت حُذف بعد التشغيل (`git status` نظيف في النهاية).
> **حدود المراجعة:** لا `dotnet` ولا قاعدة بيانات (لا تغيير خلفي في الدفعة)، ولا فحص متصفح حقيقي (لا تغيير تخطيط). ما لم أُشغّله بنفسي مُوسَّم صراحةً كـ«غير مثبت».

## 1. الحكم

**`BLOCK`** — سببان حاجبان مستقلان:

1. **بوابة `CI/guards` حمراء**: الحارس الجديد يستورد `typescript` بينما مهمة `guards` لا تُثبّت أي اعتماديات.
2. **الحارس لا يحمي الادعاء المعلن**: 11 من 13 نمطًا غير مقصود تتجاوز الفحص، وأخطرها النمط الشائع لكتابة الجلب داخل `useEffect` (دالة `async` داخلية تُستدعى فورًا).

يضاف إليهما انحدار سلوكي مثبت في `useDocumentsList` (اختفاء كل قوائم الفلاتر عند كل تغيير فلتر) وفقدان إزالة التكرار في مسار `stats`.

## 2. النتائج

### `R-1` — حاجب: `typescript` غير متاح في مهمة `guards` ⇒ `CI` أحمر

**الادعاء (431 §5):** «`use-effect-fetch-guard` ✅» مضافًا إلى `CI/guards`.
**الواقع:** الخطوتان الجديدتان في:

- `.github/workflows/ci.yml:130-133`

داخل مهمة `guards` (`ci.yml:89`) التي خطواتها `actions/checkout` + `actions/setup-node` فقط، **بلا `npm ci`** — بخلاف `frontend:62` و`audit:200` و`:394`. والحارس يستورد حزمة خارجية:

```js
import ts from 'typescript';   // frontend/scripts/use-effect-fetch-guard.mjs:6
```

كل حراس `frontend/scripts/*.mjs` الآخرين لا يستوردون أي حزمة خارجية (فحص الاستيرادات: `a11y-guard`, `module-size-guard`, `merge-marker-guard`, `cancellable-guard`, `bundle-budget` → `node:` فقط). إعادة إنتاج الفشل في بيئة بلا `node_modules`:

```
Copy-Item frontend/scripts/use-effect-fetch-guard.mjs %TEMP%\guard-nodeps-21\
node use-effect-fetch-guard.mjs --self-test
→ Error [ERR_MODULE_NOT_FOUND]: Cannot find package 'typescript' imported from ...\use-effect-fetch-guard.mjs
→ exit=1
```

`setup-node` لا يجعل الحزم العامة قابلة للحل عبر `ESM`، ولا يوجد `node_modules` في جذر المستودع (`Test-Path node_modules` ← `False`).

**الأثر:** كل `PR` سيسقط في بوابة `guards` قبل أن يصل الحارس إلى أول ملف؛ والحماية المعلنة غير موجودة عمليًا في `CI`.
**الوسم:** مثبت (تشغيل فعلي).
**الإصلاح:** إضافة `npm ci --legacy-peer-deps` مع `working-directory: frontend` في مهمة `guards`، أو نقل الخطوتين إلى مهمة `frontend` (التي تُثبّت الاعتماديات أصلًا) وتوثيق ذلك في `431`.

### `R-2` — حاجب: الحارس يُتجاوَز بأغلب أنماط الجلب الواقعية

**الادعاء (431 §2):** «يمنع عودة الجلب داخل `useEffect`»، ويُقدَّم قبول «`api.get` داخل دالة متداخلة (مستمع حدث/معالج)» كميزة تمنع الاتهام الخاطئ.

**الواقع (قراءة + 14 هجومًا):** الشرط `depth === 0` (`use-effect-fetch-guard.mjs:46`) مع `nextDepth = isFunctionLike(node) ? depth + 1 : depth` (`:55`) يعني أن **أي** دالة متداخلة تُعدّ «معالجًا» وتُستثنى. النتيجة: 11 نمطًا غير مقصود يمرّ نظيفًا (الجدول في §3)، أهمها:

```jsx
// النمط الأكثر شيوعًا لكتابة الجلب في effect (لا يمكن جعل الـcallback نفسه async):
useEffect(() => {
  const load = async () => {
    const { data } = await api.get('/x');   // ← لا يُكتشف
  };
  void load();
}, []);
```

وهو **نفس شكل الكود الذي رُحّل في هذه الدفعة نفسها** (`useDocumentsList`: `(async () => { ... })()`). كما أن الحارس لا يرى:

- `React.useEffect(...)` (`useLayoutEffect` كذلك) لأنه يفحص `ts.isIdentifier(...) && text === 'useEffect'` فقط (`:75`)؛
- `import { api as client }` / `api['get']` / `const { get } = api` / دالة مساعدة خارجية تُستدعى في الأثر؛
- `useEffect(() => api.get('/x'))` (جسم تعبير): `forEachChild` على جسم التعبير لا يزور `CallExpression` نفسه (`:59-62`)، فيمرّ نظيفًا.

**الأثر:** البند المعلن «حراسة عدم العودة» غير محقَّق؛ أي عودة مستقبلية بأي من هذه الصيغ تمرّ في `CI`. وتوصيف الوثيقة للاستثناء كأنه دقة بنيوية **مضلِّل** لأنه يفتح الباب لكل دالة داخلية.
**الوسم:** مثبت (طفرتان على ملف إنتاجي فعلي: `M4`/`M5`، ومصفوفة §3).
**الإصلاح المقترح:** معالجة الـ`IIFE` والدوال المستدعاة فورًا بعمق `0`؛ حصر الاستثناء في تسجيل معالج فعلي (`addEventListener`/`on*` prop)`؛ تتبّع أسماء الاستيراد المستعارة لـ`api` و`useEffect`؛ فحص `useLayoutEffect` و`React.useEffect`؛ فحص جسم التعبير؛ إضافة حالة اختبار ذاتي لكل نمط من §3.

### `R-3` — عالٍ: قوائم الفلاتر تُفرَّغ عند **كل** تغيير فلتر (انحدار سلوكي)

في `useDocumentsList.ts` صار المصدر:

```ts
const filterOptions = filterOptionsQuery.data;                 // :387
const applicants = filterOptions?.applicants ?? EMPTY_OPTIONS; // :388-393
```

بلا `placeholderData: keepPreviousData` وبلا `lastGoodRef` (المستخدم للقائمة نفسها في `:157-162`). مفتاح الاستعلام يحمل `filterQueryString` (`:336`)، فأي تغيير فلتر = مفتاح جديد = `data === undefined` = **كل** الخيارات تصبح `[]`. وواجهة `DocumentsList.tsx` تُخفي كل قائمة منسدلة عندما تكون الخيارات فارغة (`:143`, `:153`, `:163`, `:173`, `:183`, `:193`). أي أن المستخدم يرى **اختفاء كل قوائم الفلاتر** لحين وصول الرد، ويبقى مخفيًا عند فشل الطلب.

الكود السابق كان يُبقي آخر خيارات ناجحة (`setApplicants` داخل `.then` فقط، و`.catch(() => {})` بلا تصفير). هذا خرق صريح لقاعدة «مسار الخطأ أولًا: لا تُسقِط آخر بيانات ناجحة».

**الدليل (مسبار فعلي، حُذف بعد التشغيل):** `renderHook(useDocumentsList)` مع استجابة أولى `applicants: ['متقدم أول']` ثم استجابة ثانية معلّقة إلى الأبد بعد `setCourt('X')`:

```
Tests 1 passed
expect(result.current.applicants).toEqual([])   // ← بعد التغيير: فرغت رغم أن الطلب لم يفشل بعد
expect(result.current.courts).toEqual([])       // ← نفس السلوك
```

**الوسم:** مثبت (مسبار) + تحليل ثابت (الكود القديم في الفرق).
**الإصلاح:** `placeholderData: keepPreviousData` على `filterOptionsQuery` (أو الاحتفاظ بآخر خيارات ناجحة كما في `lastGoodRef`)، وعدم إفراغ الخيارات عند الخطأ.

### `R-4` — متوسط: فقدان إزالة التكرار في مسار `execution-circuits/stats`

الكود القديم (فرع `hasFullAccess`): `setCourts([...new Set(names)])`.
الجديد (`useDocumentsList.ts:350`): `circuitNames = (stats.data ?? []).map((c) => c.circuitName).filter(Boolean)` — بلا `Set`، ثم `:370-372` يعتمدها مباشرة. إن أعاد الخادم اسم دائرة مكرّرًا (صفّان لنفس الدائرة) ستظهر خيارات مكرّرة في القائمة المنسدلة. لا اختبار يثبّت هذا السلوك (`M6` نجا).
**الوسم:** مثبت (فرق) — الأثر النهائي يعتمد على بيانات الخادم.
**الإصلاح:** `Array.from(new Set(...))` في مساري `stats` و`for-lawyer`، وإضافة اختبار لمسار التفضيل (`circuits` تسبق `courts`).

### `R-5` — متوسط: تعليق `MessageComposer` «لا طلب بعد إغلاق القائمة» غير دقيق

`MessageComposer.tsx:110-111` يقول ذلك، والواقع أن `enabled: mentionActive` (`:114`) يمنع **بدء** طلبات جديدة فقط؛ الطلب الجاري عند الإغلاق **لا يُلغى** (TanStack Query يُلغي عند `cancelQueries`/إزالة الاستعلام فقط، لا عند `enabled=false`). السلوك القديم كان يُلغي عبر `controller.abort()` في دالة التنظيف. الفرق غير مؤثر على العرض (النتيجة تُخزَّن ولا تُعرض لأن `candidates` مشروطة بـ`mentionActive`)، لكن **الادعاء** في التعليق وفي الوثيقة مبالغ فيه.
**الوسم:** تحليل ثابت (قراءة الكود + دلالات `TanStack Query v5`).
**الإصلاح:** إما تصحيح التعليق، أو `queryClient.cancelQueries({ queryKey })` عند الإغلاق إن أُريد تكافؤ الإلغاء.

### `R-6` — متوسط: فجوات تغطية في الترجمات المحروسة (الطفرات الناجية)

الدفعة مسماة «حراسة عدم العودة»، لكن أربع طفرات سلوكية نجت (تفاصيلها في §4):

| الطفرة | ما تكشفه |
|---|---|
| `M6` عكس أسبقية `circuits`/`courts` | عقد `B24` غير محروس (84 اختبارًا تمر) |
| `M7` إسقاط `!focusVisible && focusName == null` من `enabled` | جلب `/documents/:id` زائد عن الحاجة غير محروس |
| `M9` إرجاع `null` دائمًا من `DocumentReviewLettersCard` | اختبار `403` يثبت الإخفاء فقط ولا يثبت العرض عند النجاح |
| `M10` تغيير `60_000` إلى `30_000` | «استطلاع 60 ثانية» يثبت وجود الاستطلاع لا قيمته |

**الوسم:** مثبت (طفرات).

### `R-7` — منخفض: جودة الحارس ذاته

- الوحدة **تنفّذ الفحص كاملًا عند الاستيراد** (لا `import.meta.main`/مقارنة `process.argv[1]`)، فلا يمكن استيراد `scanFile` في اختبار وحدة بلا آثار جانبية.
- رسالة المخالفة تقول «`api.get` داخل `useEffect`» حتى عند `api.request` (`:80`).
- `walk` يستثني `node_modules` و`dist` حرفيًا فقط (`:20-21`)؛ أي مجلد مخرجات آخر يُفحص.
- الاختبار الذاتي لا يغطي الاستثناء الموثّق (`ALLOWED`, `:18`) ولا سطح `api.request` (`M8` نجا: بعد حذف `|| callee.name.text === 'request'` بقي `--self-test` والفحص الكامل نظيفين).
- تكرار آلية `ALLOWED` بمسار نصّي هشّ (أي إعادة تسمية لـ`AuthContext` تُفشل البوابة بلا سبب واضح).

### `R-8` — ملاحظة خارج نطاق الدفعة (للسجل، لا تُحسب حاجزًا)

`DocumentReviewLettersCard.tsx`: الحالة `hidden` + أثرها (`useEffect(() => { if (forbidden) setHidden(true) }, [forbidden])`) زائدة عن `forbidden` ولا تُعاد إلى `false` أبدًا؛ فلو مُنحت الصلاحية بعد رفض سابق (إعادة جلب ناجحة) تبقى البطاقة مخفية. مصدرها الدفعة `20`، والاختبار الجديد يثبّت مسار `403` فقط.

## 3. مصفوفة هجمات الحارس (14 نمطًا، تشغيل فعلي)

الملفات في `%TEMP%\guard-attack-21-dirs\`، كل ملف في مجلد مستقل، وتشغيل `node scripts/use-effect-fetch-guard.mjs <dir>` مع قراءة `exit`:

| # | النمط | النتيجة | الحكم |
|---|---|---|---|
| 1 | `(async () => { await api.get('/x') })()` داخل الأثر | `exit=0` | **تجاوز** |
| 2 | `api['get']('/x')` | `exit=0` | **تجاوز** |
| 3 | `const { get } = api; get('/x')` | `exit=0` | **تجاوز** |
| 4 | دالة مساعدة خارج المكوّن تُستدعى في الأثر | `exit=0` | **تجاوز** |
| 5 | `api.get('/x').then(...)` | `exit=1` | يُكتشف |
| 6 | `import { api as client }` ثم `client.get` | `exit=0` | **تجاوز** |
| 7 | `useEffect(() => api.get('/x'))` (جسم تعبير) | `exit=0` | **تجاوز** |
| 8 | `React.useEffect(() => { api.get() })` | `exit=0` | **تجاوز** |
| 9 | `Promise.resolve().then(() => api.get('/x'))` | `exit=0` | **تجاوز** |
| 10 | `useLayoutEffect(() => { api.get() })` | `exit=0` | **تجاوز** |
| 11 | `const run = async () => { await api.get() }; useEffect(() => void run(), [])` | `exit=0` | **تجاوز** |
| 12 | `const on = () => api.get(); addEventListener('x', on)` | `exit=0` | مقبول **تصميميًا** |
| 13 | `(async function () { await api.get() })()` | `exit=0` | **تجاوز** |
| 14 | `api.request({ url: '/x' })` مباشرة في الأثر | `exit=1` | يُكتشف |

**11 تجاوزًا غير مقصود** من 13 نمطًا خارج الاستثناء التصميمي. والفحص الكامل على `src` نظيف (`exit=0`) — أي أن الحارس لا ينتج إيجابيات كاذبة اليوم، لكنه أيضًا لا يمنع شيئًا تقريبًا.

## 4. الطفرات (واحدة في كل مرة، نسخ/استرجاع من `%TEMP%\mut-21`)

| # | الطفرة | الأمر/الاختبار | النتيجة |
|---|---|---|---|
| `M1` | حذف `refetchInterval: 60_000` (`Layout.tsx:68`) | `vitest Layout.test.tsx` | **قُتلت** (`1 failed`) |
| `M2` | إسقاط `id` من مفتاح إنابات الملف | `vitest useDocumentReferences.test.tsx` | **قُتلت** (`AssertionError`) |
| `M3` | حذف `await reload()` بعد `renameCommit` | `vitest BranchManagementModal.test.tsx` | **قُتلت** (`expected 1 to be >= 2`) |
| `M4` | إدخال `void api.get('/probe-direct')` في `useEffect` داخل `MessageComposer.tsx` | `node scripts/use-effect-fetch-guard.mjs` | **قُتلت** (`exit=1`, `:124`) |
| `M5` | نفس الجلب داخل `const load = async () => {...}; void load();` | نفس الحارس | **نجت** (`exit=0`) — تجاوز حقيقي |
| `M6` | عكس أسبقية الدوائر: `data.courts` قبل `circuitNames` | `vitest DocumentsList.test.tsx` | **نجت** (84/84) |
| `M7` | `enabled: focusId != null` بدل الشرط الكامل | `vitest DocumentsList.test.tsx` | **نجت** (84/84) |
| `M8` | حذف `\|\| callee.name.text === 'request'` من الحارس | `--self-test` + الفحص الكامل | **نجت** (`0/0`) |
| `M9` | `if (forbidden \|\| hidden \|\| true) return null;` | `vitest DocumentReviewLettersCard.test.tsx` | **نجت** (1/1) |
| `M10` | `refetchInterval: 30_000` بدل `60_000` | `vitest Layout.test.tsx` | **نجت** (34/34) |

**الاسترجاع والتحقق (`SHA256` أول 16 خانة، مطابقة تامة قبل/بعد):**

```
77787FDF3EB88EA1  src/components/Layout.tsx
B2586D3AE1ABE080  src/pages/documentForm/useDocumentReferences.ts
8292FFE301AE1433  src/components/entity/branchManagement/useBranchManagement.ts
81ACFEF477CA7B9E  src/components/forum/MessageComposer.tsx
8DEB16458563144E  src/pages/documentsList/useDocumentsList.ts
98552B11AA64E7C7  scripts/use-effect-fetch-guard.mjs
```

`DocumentReviewLettersCard.tsx` أُعيد بـ`git checkout --` ثم `git status --porcelain` ← فارغ. المسبار المؤقت `__tmp_parity_432.test.tsx` حُذف. **`git status` نظيف في نهاية المراجعة.**

## 5. البوابات المقاسة (محليًا، هذا الجهاز)

| البوابة | النتيجة |
|---|---|
| `npx vitest run --maxWorkers=4 --pool=forks` | **202/202 ملفًا، 2148/2148 اختبارًا** (311s) |
| `npx tsc -b` | `exit=0` |
| `npx oxlint src scripts` | `exit=0` |
| `node scripts/use-effect-fetch-guard.mjs --self-test` | `exit=0` |
| `node scripts/use-effect-fetch-guard.mjs` | `exit=0` (نظيف على `src`) |
| `npm run build` | `✓ built in 1.25s` |
| `npm run guard` (CSP) | `96 ملفًا متوافقًا`، `exit=0` |
| بوابة `CI/guards` الفعلية | **حمراء** — `R-1` |
| `dotnet` / `backend-postgres` | لم تُشغَّل (لا تغيير خلفي) |

الاختبارات المستهدفة قبل الطفرات: `Layout` (34)، `BranchManagementModal` (13 من 13)، `MessageComposer` (5)، `DocumentReviewLettersCard` (1)، `useDocumentReferences` (1) — **54/54 ناجحة**.

## 6. تدقيق ادعاءات `docs/audit/431`

| الادعاء | الحكم |
|---|---|
| «`2148/2148` (202 ملفًا)» | **مثبت** (تشغيلي) |
| «طفرة حذف `refetchInterval` ⇒ فشل» | **مثبت** (`M1`) |
| «إسقاط `id` من مفتاح الإنابات ⇒ فشل» | **مثبت** (`M2`) |
| «حذف `reload` بعد أفعال الفروع ⇒ فشل» | **مثبت** (`M3`) |
| «إدخال `api.get` داخل `useEffect` (مسبار) ⇒ `exit=1`» | **مثبت لكن ناقص**: يصدق على الصيغة المباشرة فقط؛ `M5` (الصيغة الواقعية) نجت |
| «الحارس يقبل الدوال المتداخلة فلا يتهم أنماطًا مشروعة» | **مضلِّل**: القبول شامل فيُبطل الحماية (`R-2`) |
| «`MessageComposer`: لا طلب بعد إغلاق القائمة» | **غير مثبت/غير دقيق** (`R-5`) |
| «الحارس مضاف إلى `CI/guards` ✅» | **غير مثبت عمليًا** — تفشل الخطوة قبل تشغيلها (`R-1`) |
| «`ستطلع 60s` محروس» | **ناقص**: القيمة نفسها غير مثبّتة (`M10`) |
| «`guard` 96 / `a11y` 309 / `budget` …» | أُعيد قياس `guard`=96؛ البقية **غير مثبتة** (لم تُشغَّل) |

## 7. التوصيات (قبل إعادة الطلب)

1. **`CI`:** تثبيت اعتماديات `frontend` في مهمة `guards` (أو نقل الخطوتين إلى `frontend`)، والتحقق ببناء `PR` فعلي.
2. **الحارس:** إصلاح الثغرات في `R-2` (خصوصًا الـ`IIFE` والدالة الداخلية المستدعاة فورًا، واستيراد `api` المستعار، و`React.useEffect`/`useLayoutEffect`، وجسم التعبير)، وتوسيع `--self-test` بحالة لكل نمط من §3، وإضافة حارس رئيسي للوحدة (`import.meta`).
3. **`useDocumentsList`:** `placeholderData: keepPreviousData` لخيارات الفلاتر، وإعادة `new Set` للدوائر، واختبارات لـ: أسبقية الدوائر، بقاء الخيارات أثناء إعادة الجلب وعند الفشل، وبوابة `focus-name`.
4. **`MessageComposer`:** تصحيح التعليق أو إلغاء الاستعلام عند الإغلاق، واختبار لإعادة فتح المنتقي بنفس النص بعد إغلاقه (مسار المخزَّن).
5. **الاختبارات:** إضافة الحالات التي نجت طفراتها (`M6`, `M7`, `M9`, `M10`)؛ خصوصًا اختبار «العرض عند النجاح» لبطاقة المطالعات كي لا يكون اختبار `403` أحادي الاتجاه.
6. **الوثيقة `431`:** تسجيل قيود الحارس المعروفة (§3) بصراحة، وتصحيح ادعاءات `R-1`/`R-5`، وربط «حراسة عدم العودة» بحدودها الفعلية.

## 8. الخلاصة

العمل الجيد المحقَّق: اختبارات `A-1` الثلاثة الأولى حقيقية وقتلت طفراتها، والحزمة كاملة خضراء، والترحيلان إلى `useQuery` صحيحان في المسار السعيد عمومًا.
لكن **`A-2` غير قابل للدمج** بصيغته: حارس لا يعمل في `CI` أصلًا، وحتى لو عمل فـ11 صيغة تجاوز تمرّ منه — بما فيها الصيغة التي كُتب بها الكود المُرحَّل نفسه. ويُضاف انحدار `R-3` المثبت بالمسبار.

**الحكم: `BLOCK`** حتى إغلاق `R-1` و`R-2` و`R-3` (والحد الأدنى: `R-4` مع اختباراته).
