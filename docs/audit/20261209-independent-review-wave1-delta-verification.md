# تحقق فرق (delta) — مراجعة مستقلة للموجة 1 بعد إغلاق `F-1..F-3`

> **التاريخ:** 2026-12-09 · **المراجع:** جلسة منفصلة عن جلسة الكاتب (READ-ONLY على الملفات
> القائمة؛ لم أعدّل ملفًا قائمًا ولم أدفع/ألتزم). الملف الوحيد المُنشأ هو هذا التقرير.
> **الفرع:** `feature/production-remediation-wave1` · **الرأس:** `63faff23` ·
> **القاعدة للمقارنة:** `a678e5c5` (رأس الحزمة وقت المراجعة الأصلية).
> **المرجعان:** `docs/audit/20261209-independent-review-wave1.md` (الحكم `APPROVE WITH
> FOLLOW-UP`، 14/17 طفرة) و`docs/audit/20261209-independent-review-wave1-addendum.md` (ادعاء
> إغلاق `F-1..F-3` وتسجيل `F-4` وقرارات المالك). **لا أسرار في هذا التقرير.**

---

## 1) النطاق المقيس

`git diff a678e5c5..63faff23 --stat` = **7 ملفات، +467/−2**، وهي بالكامل:

| النوع | الملفات | ملاحظة |
|---|---|---|
| اختبارات (3) | `frontend/src/pages/CircuitStatsPage.test.tsx` · `frontend/src/pages/DocumentsList.test.tsx` · `frontend/src/components/view/DocumentGenerationSection.test.tsx` (جديد) | `F-1`/`F-2`/`F-3` |
| وثائق (4) | `docs/PLAN-production-remediation-20261209.md` · `docs/REVIEW_DEBT.md` · تقرير المراجعة الأصل · الملحق | `§12.1`/`§10.1`/`F-4`/قرارات المالك |

**نتيجة مهمة (مثبتة):** الفرق **لا يمسّ أي كود إنتاج** ولا أي هجرة. لذا ادعاء الملحق «لا تغيير
سلوكي» صحيح بنيويًا: `CircuitStatsPage.tsx` و`DocumentsList.tsx` و`DocumentGenerationSection.tsx`
بلا تغيير منذ `a678e5c5`. `git diff a678e5c5..63faff23 --name-only` يعطي الملفات السبعة أعلاه
فقط، و`git diff master...HEAD -- backend/src/DocGenerator.Infrastructure/Persistence` = **فارغ**،
وعدد ملفات الهجرات (بلا `Designer`/`Snapshot`) = **14**.

**PR #479:** `gh pr view 479 --json headRefOid` ⇒ `headRefOid = 63faff23947bf065025021fec41fbcb7f6765c5a`
(نفس الرأس)، و`gh pr checks 479` ⇒ `backend`, `backend-postgres`, `frontend`, `guards`, `audit`,
`migration-guard`, `e2e`, `CodeQL`, `Dependency review` **كلها `pass`**. من سجل مهمة `frontend`:
`Test Files 217 passed (217)` و`Tests 2354 passed (2354)` — أي أن ادعاء الملحق (217 ملفًا /
2354 اختبارًا) **مثبت من سجل CI**، لا منقولًا.

---

## 2) `F-1..F-3` — تحقق الادعاءات

| # | ادعاء الملحق | ما تحققت منه | الوسم |
|---|---|---|---|
| `F-1` | اختبار «تبديل الفرع مع بيانات معروضة يبقي الجدول» يغلق شرط `loading`؛ طفرة حذف `&& !data` تُسقطه | الاختبار موجود في `CircuitStatsPage.test.tsx` (وهمي جلب `/branches`، وجلب الفرع `branchId=1` **لا يُحسم أبدًا**، وبيانات «دائرة الكل» معروضة). الكود يبقى `isPending \|\| (isFetching && !data)`. الطفرة أسقطت الاختبار (القسم 3). | **مثبت** |
| `F-2` | اختبار منتقي الجوال بقيمة مطبقة وخيارات فارغة + إزالة؛ طفرة `applicants.length > 0` تُسقطه | الاختبار في `DocumentsList.test.tsx` يستدعي `stubMobile(true)`، يعيد `filter-options` بكل القوائم فارغة، يستعيد `applicant='مستأجر قديم'` من `sessionStorage`، يتحقق من `toHaveValue`، ثم `selectOptions('')` ويتحقق من غياب `applicant` من آخر طلب `/documents/list` واختفاء الـ`combobox`. الطفرة أسقطته برسالة `Unable to find role="combobox"`. | **مثبت** |
| `F-3` | اختبار جديد يثبت `api.post(url, null, {params…, responseType:'blob'})` و`api.get` لم يُستدعَ | الملف الجديد `DocumentGenerationSection.test.tsx` يُموّه `utils/documentGeneration` بـ`DOCUMENT_GENERATION_ENABLED: true` و`api` كاملًا، ويؤكد `toHaveBeenCalledWith('/documents/1/generate', null, objectContaining({params:{template:'001',recipient:0}, responseType:'blob'}))` ثم `api.get` لم يُستدعَ. ليس اختبارًا أجوف: `api.post` بلا `mockResolvedValue` كان سيرمي، و`beforeEach` يعطي نجاحًا صريحًا فقط لـ`post`. الطفرة (`api.get` بدل `api.post`) أسقطته على توكيد `api.post`. | **مثبت** |

**حالة الاختبارات الجديدة:** لا `.only`/`.skip` فيها (فحص نصي)، وكلها داخل نمط `include` في
`vitest.config.ts` (`src/**/*.test.{ts,tsx}`)، و`srcTestFiles=215 + scriptsTestFiles=2 = 217`.

---

## 3) الطفرات — تنفيذ فعلي على نسخة معزولة

النسخة: `%TEMP%\opencode\review-wave1b\frontend` (587 ملفًا، `frontend/node_modules` كـjunction
إلى الأصل). **كل الطفرات نُفِّذت هناك فقط.** خط الأساس في النسخة: `3 ملفات / 110 اختبارًا — كلها
مرّت`. بعد كل طفرة: استرجاع من الأصل + مقارنة تجزئة، وفي النهاية مقارنة شاملة
`compared=587 diffs=0`، و`git status --short` في المستودع الحقيقي **فارغ**.

| # | الطفرة | الملف | قبل | بعد | الحكم |
|---|---|---|---|---|---|
| `F1-M` | `loading = isPending \|\| isFetching` (حذف `&& !statsQuery.data`) | `CircuitStatsPage.tsx` | `9 passed` | **`1 failed / 8 passed`** (الاختبار الجديد) | **قُتلت** |
| `F2-M` | `(applicants.length > 0)` بدل `(applicants.length > 0 \|\| applicant !== '')` | `DocumentsList.tsx` | `100 passed` | **`1 failed / 99 passed`** — `TestingLibraryElementError: Unable to find role="combobox" and name "فلترة طالب التنفيذ"` | **قُتلت** |
| `F3-M` | `api.get(url, {params…, responseType})` بدل `api.post(url, null, {params…, responseType})` | `DocumentGenerationSection.tsx` | `1 passed` | **`1 failed`** — `expected "vi.fn()" to be called with ['/documents/1/generate', null, …]` | **قُتلت** |

**تجزئات الاسترجاع (تطابق تام):**
`CircuitStatsPage.tsx` = `B7A800BE…EB6678` · `DocumentsList.tsx` = `32BE1BA4…11A5B0F` ·
`DocumentGenerationSection.tsx` = `0F96AF68…89AFC8F`. لا طفرة متروكة.

**الحصيلة:** 3/3 طفرات جديدة قُتلت ⇒ التراكم مع الجولة الأصلية **17/17** (14 قُتلت سابقًا).

---

## 4) البوابات — إعادة قياس

| البوابة | الأمر/المصدر | النتيجة | الوسم |
|---|---|---|---|
| اختبارات الفرق | `npx vitest run src/pages/CircuitStatsPage.test.tsx src/pages/DocumentsList.test.tsx src/components/view/DocumentGenerationSection.test.tsx` (من `frontend/`) | **3 ملفات / 110 اختبارًا `passed`** (`CircuitStats`=9، `DocumentsList`=100، `DocumentGeneration`=1) | **مثبت** |
| TypeScript | `npx tsc -b` | `EXIT=0` | **مثبت** |
| Lint | `npx oxlint src scripts` | `EXIT=0` | **مثبت** |
| الحزمة الكاملة | سجل CI لمهمة `frontend` على `63faff23` | `Test Files 217 passed (217)` · `Tests 2354 passed (2354)` + `Build` ناجح | **مثبت (CI)** |
| بوابات أخرى | `gh pr checks 479` | `backend`, `backend-postgres`, `guards`, `audit`, `migration-guard`, `e2e` كلها `pass` | **مثبت (CI)** |
| محليًا: حزمة `vitest` كاملة / خلفي / `build`/`budget`/`guard` | لم تُعَد محليًا | غير مطلوبة للفرق (لا كود إنتاج تغيّر)، ومغطاة بـCI أعلاه | **غير مثبت محليًا** (حدود §6) |

---

## 5) `F-4` — دقة استعلام النشر مقابل `PasswordHasher`

**ما هو صحيح (تحليل ثابت + اختبارات موجودة):**

- الصيغة المعيارية فعلًا `$docgen$v1$<iterations>$<saltBase64>$<hashBase64>`:
  `PasswordHasher.V1Prefix = "$docgen$v1$"` (سطر 18)، و`Hash` يبني
  `V1Prefix + iterations + "$" + saltB64 + "$" + keyB64` (سطر 29–30)، ويؤكده
  `PasswordHasherV1Tests.Hash_ProducesSelfDescribingV1Format_AndRoundTrips`.
- الصيغ المملّحة القديمة **تبقى مقبولة وتُرقّى**: `werkzeug` (سطر 63–85) و`saltHex:hashHex`
  (سطر 87–97) تُقبل في `Verify`، و`NeedsUpgrade` يعيد `true` لأي هاش لا يبدأ بـ`v1` (سطر 104–106)،
  و`LoginCommand` يعيد التجزئة إلى `v1` بعد نجاح الدخول (سطر 204–219). مغطّى بـ
  `PasswordHasherLegacyTests` و`SecurityTests`.
- `SHA-256` غير المملّح (64 hex) **مرفوض** نهائيًا (`Verify` ينتهي `return false`، سطر 99–101)،
  ومغطّى بـ`Verify_UnsaltedSha256Hash_IsRejected`/تكامل CI.
- العمود `Users.PasswordHash` **غير قابل لـNULL** (`UserConfiguration` سطر 31، وهجرة الأساس
  `nullable: false`)، فلا خطأ عدّ من `NULL` مع `NOT LIKE`؛ والسلسلة الفارغة تُعدّ (صحيح لأنها
  حساب غير قابل للدخول).

**الانحراف (جديد):**

- **`D-1` (متوسطة، تشغيلية/وثائقية):** الاستعلام `PasswordHash NOT LIKE '$docgen$v1$%'` يقيس
  **«غير المعياري»** لا **«ما سيفشل دخوله»**. فهو يعُدّ أيضًا صفوف `werkzeug` و`saltHex` القديمة
  التي **تبقى مقبولة وتُرقّى تلقائيًا**، فتعليمات الملحق/الخطة «إن كانت النتيجة >0 ⇒ إعادة
  تعيين/تعطيل **تلك الحسابات**» **أوسع من اللازم وتناقض** الجملة نفسها «المملّحة القديمة ما زالت
  مقبولة وتُرقّى بعد الدخول». النتيجة العملية: نافذة نشر بعدّاد >0 قد تُعطّل حسابات سليمة بلا داعٍ،
  أو تُخفي العدد الحقيقي للحسابات المعطوبة (غير المملّحة). **الإغلاق:** استخدم استعلام تفصيلي
  (أدناه) وسجّل النتيجة المؤرخة؛ وأبقِ `NOT LIKE` كجرد عام فقط لا كمعيار تعطيل.
  ```sql
  SELECT
    COUNT(*) FILTER (WHERE "PasswordHash" LIKE 'pbkdf2:sha256:%')                AS werkzeug_salted,
    COUNT(*) FILTER (WHERE "PasswordHash" ~* '^[0-9a-f]{32}:[0-9a-f]{64}$')      AS legacy_salt_hex,
    COUNT(*) FILTER (WHERE "PasswordHash" ~* '^[0-9a-f]{64}$')                   AS unsalted_sha256,
    COUNT(*) FILTER (WHERE "PasswordHash" NOT LIKE '$docgen$v1$%')                AS non_canonical_total
  FROM "Users";
  ```
  (الإجراء الحاسم يقتصر على `unsalted_sha256` + أي قيم مشوّهة/فارغة؛ أما `werkzeug`/`legacy_salt_hex`
  فتُرقّى عند أول دخول.)
- **`D-2` (منخفضة):** الاستعلام يفوت صفوفًا تبدأ بـ`$docgen$v1$` لكنها **مشوّهة** (مثل
  `$docgen$v1$` وحدها أو `segments != 3`). هذه يرفضها `Verify` و**لا** يرقّيها `NeedsUpgrade`
  (لأن البادئة موجودة) ⇒ حساب معطوب دائمًا وغير ظاهر في العدّاد. حدّي جدًا؛ يُذكر للاكتمال فقط.
- ملاحظة اصطلاحية: `LIKE` في PostgreSQL لا يعتبر `$` محرفًا خاصًا (الخاص `%`/`_` فقط) ⇒ نمط
  البادئة صحيح؛ و`NOT LIKE` مع عمود `NOT NULL` لا يفقد صفوفًا.

**حالة `F-4` في الوثائق:** مسجّل «⏳ إجراء نشر إلزامي» ولا يُغلق بكود في هذه الحزمة — مطابق للادعاء.
لكن صياغة الإجراء تحتاج تضييقًا (`D-1`) قبل اعتباره معيار إغلاق.

---

## 6) قرارات المالك الخمسة — مسجّلة وغير منفَّذة

| القرار | التسجيل في `PLAN §12.1` | التسجيل في `REVIEW_DEBT §10.1` | كود/هجرة في `master...HEAD` | الوسم |
|---|---|---|---|---|
| `M-6` إبقاء الحالي | ✅ | ✅ | لا: لا تغيير في `UseCases` غير `LoginCommand`، ولا نقاط `Http` مضافة (الفرق: فقط `POST generate` وإزالة `dashboard`) | **مثبت** |
| `M-10` إبقاء 240 دقيقة | ✅ | ✅ | لا: `appsettings.json` غير معدّل، `ExpiryMinutes = 240` كما هو | **مثبت** |
| `M-12` تأجيل Word | ✅ | ✅ | لا: `DOCUMENT_GENERATION_ENABLED = false` بلا تغيير؛ لا تعديل خدمات توليد (الفرق الخلفي: `PasswordHasher`/`LoginCommand` فقط + تغيير طريقة النقطة `M-11`) | **مثبت** |
| `M-14` `ContractDateParsed` موجة 2 | ✅ | ✅ | لا: `ContractDateParsed` يظهر في الوثائق فقط (4 مواضع في الخطة + سطر السجل)، صفر كود/هجرة، والهجرات 14 | **مثبت** |
| `F-11` حجب المحتوى (متابعة UI) | ✅ | ✅ | لا: `SessionExpiredGate` غير معدّل (الفرق: `SessionExpiredGate.test.tsx` أضاف `authError`/`retryAuth` لتوافق نوع `AuthContext` من `M-1` فقط) | **مثبت** |

---

## 7) عيوب/انحرافات (بالأولوية)

| # | الوصف | الأولوية | الحكم |
|---|---|---|---|
| `D-1` | `F-4`: استعلام/إجراء النشر أوسع من اللازم (يخلط الصيغ المملّحة المقبولة بالمرفوضة) — §5 | متوسطة (تشغيلية، وثائقية) | متابعة إلزامية قبل الإطلاق |
| `D-2` | `F-4`: صفوف `$docgen$v1$…` المشوّهة تفوت العدّاد وتُعطّل الحساب بلا ترقية | منخفضة | متابعة اختيارية |
| `D-3` | صياغة `REVIEW_DEBT §10`/`PLAN §12.1` «طفرة إعادة الشرط القديم أسقطت اختبار الفشل» ملتبسة: الطفرة القاتلة تاريخيًا كانت **إزالة `error ? null`**، أما «`loading = isFetching`» فنجت وأُغلقت لاحقًا بـ`F-1`. النص ليس خطأً صريحًا لكنه يخلط بين الطفرتين | وثائقية منخفضة | اختياري |

لا عيوب في كود الإنتاج ناتجة عن هذا الفرق (الفرق اختبارات/وثائق فقط).

---

## 8) حدود صريحة

- لم أشغّل حزمة `vitest` الكاملة محليًا (2354 اختبارًا) ولا اختبارات الخلفية ولا
  `build`/`budget`/`guard`؛ اعتمدت على سجل CI الفعلي لـ`63faff23` (المذكور في §1/§4) + قياس
  الملفات الثلاثة محليًا. لا أدّعي نتيجة لم أشغّلها.
- لا PostgreSQL محليًا؛ لم أُجرِ استعلامات `F-4` على قاعدة حقيقية — التحليل في §5 **ثابت** من
  كود `PasswordHasher` + مخطط `Users` + دلالات `LIKE`.
- لا أستطيع إثبات هوية كاتب تقرير المراجعة الأصلي ولا أنه لم يُحرَّر قبل الالتزام (أُضيف في
  `63faff23` نفسه)؛ تحققت من **محتواه** واتساقه مع الفرق، لا من سلسلة الحفظ.
- لم أُعِد قياس أعداد الخلفية (`Application`/`Api`/`Architecture`) محليًا؛ لا تغيير خلفي في
  الفرق، وCI `backend`/`backend-postgres` أخضر.

---

## 9) الحكم

### `APPROVE WITH FOLLOW-UP` — لا `BLOCK`

**مبررات الإغلاق:** الطفرات الثلاث الجديدة **قُتلت فعليًا** (3/3، والتراكم 17/17)، والاختبارات
الجديدة تحرس السلوك المقصود لا مجرد مسار نجاح، والفرق **صفر كود إنتاج/صفر هجرات**، والبوابات
المحلية الثلاث (اختبارات الفرق، `tsc`، `oxlint`) خضراء، وسجل CI على الرأس نفسه يثبت 217/2354
وبوابات PR كلها `pass`. قرارات المالك مسجلة في الموضعين ولم يُنفَّذ لها كود/هجرة.

**بنود متابعة قابلة للإغلاق:**

| # | البند | الأولوية | معيار الإغلاق |
|---|---|---|---|
| `D-1` | تضييق إجراء `F-4` إلى الحسابات المعطوبة فعلًا (استعلام تفصيلي في §5) وتسجيل نتيجته المؤرخة | متوسطة | نتيجة عدّ مصنّفة (بلا أسرار) في سجل نافذة النشر + تحديث نص `PLAN §12.1`/`REVIEW_DEBT §10.1`/الملحق |
| `D-2` | معالجة/رصد صفوف `$docgen$v1$` المشوّهة (إصلاح يدوي أو استعلام كشف) | منخفضة | سطر في دليل النشر أو استعلام كشف مسجّل |
| `D-3` | تصحيح صياغة «الشرط القديم» في `§10`/`§12.1` لتمييز طفرة `error ? null` عن `loading` | وثائقية منخفضة | فرق نصي مؤرخ |

**تذكير نشر (لا هجرات في هذا الفرق):** `14` هجرة كما هي، **لا** حاجة إلى
`dotnet ef database update` لهذا الفرق. لكن تذكير `M-5` قائم: أي بيئة غير `Development` تحتاج
متغيرات `P2-03` كاملة قبل النشر وإلا ترفض الإقلاع (مقصود).
