# `W8b` — مراجعة نقدية بعد الدمج: نتائج وإصلاحات المتابعة — 2026-12-08

> **النطاق:** `master` @ `af6bf2a1` (`git diff 18645334..af6bf2a1` — 39 ملفًا، **بلا هجرة**).
> **المراجع:** جلسة وكيل مستقلة جديدة (عدائية بنّاءة، قراءة فقط؛ الطفرات في `git worktree`
> مؤقت خارج المستودع ثم حُذف).
> **السبب:** طلب المالك مراجعة نقدية أخيرة للتأكد من سلامة التنفيذ. الدمج كان قد تمّ، فالمراجعة
> **بأثر رجعي**؛ ما يُكتشف يُصلح في `PR` متابعة.

## 1. الحكم

**`APPROVE WITH FOLLOW-UP` — لا `BLOCK`.** التغييران يفيان بجوهرهما، لكن المراجعتين السابقتين
(`467`/`468`) أغفلتا خمس نقاط؛ عيوب حقيقية في مسارات المرآة وحارس، وتباعد `SQL` تاريخي.

## 2. النتائج

| # | الوصف | الشدة | الحالة في هذا الـ`PR` |
|---|---|---|---|
| `F3-B-R1` | إحصاءات اللوحة/الفروع تصنّف بـ`btrim(x, E' \t\n\r')` (4 محارف) بينما الكتالوج يشذّب كل فراغ Unicode + `U+FEFF`؛ صف قديم `"عادي\u00A0"` يُحتسب «عاديًا» في التفاصيل و«مصرفيًا» في اللوحة (مبلغان مختلفان) | Medium | **مؤجَّل بقرار مالك** (لا كتابات جديدة متأثرة) — مسجّل في `REVIEW_DEBT` §8 |
| `F3-R2` | `DocumentDelegationService.MirrorBondInto` ينسخ «نوع السند» بـ`DocumentText.Trimmed` (‏`Trim()` لا يزيل `U+FEFF`) ⇒ قيمة منيبة ملوَّثة تُنسخ إلى مناب نظيف فينقلب تصنيفه | Low | **أُصلح** |
| `F3-R3` | حارس المرآة `RequireSame` يقارن بقيمة غير مطبَّعة ⇒ رفض تعديل مشروع برسالة «مقفول» كاذبة على مناب قديم ذي `U+FEFF` | Low | **أُصلح** |
| `F3-R4` | سطر تطبيع الواجهة عند التعبئة بلا اختبار — طفرة إعادته إلى `?? 'مصرفي'` **نجت** (200/200) | Low | **أُصلح** (اختبارات `toUpsert`) |
| `F3-R5` | بطاقة السند تعرض `contractTypeSelector` خامًّا ⇒ محارف غير مرئية لصف قديم | Low/Info | **أُصلح** |
| `F3-R6` | تطبيع الكتابة صار يرفض `"\uFEFFمصرفي"` في «منفذ عليه» (تغيّر قبول `API` صحيح لكنه غير موثّق) | Info | **مُوثَّق + مُختبَر** |
| `F6-R1` | `DO_BLOCK_RE` بلا علم `i` ⇒ كتلة `do $ef$` بحروف صغيرة تمرّر تجاوزًا | Low | **أُصلح** (`i` + حالة self-test) |
| `F6-R2` | اختيار `MigrationId` بأول تطابق في الكتلة ⇒ جسم هجرة يذكر معرّفًا مُدرجًا قبل العبارة قد يُنسب خطأً | Low | **أُصلح** بنسبة العبارة إلى **حارس المولّد** (`IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" …)`) لا أي ذكر؛ + حالة self-test واقعية |
| `F6-R3` | فحص `suppressTransaction` نصّي: تعليق يحوي النص يرضيه | Low | **مُوثَّق كحدّ معلن** (دفاع بالعمق) |

## 3. الإصلاحات المطبَّقة

- **المرآة (R2/R3):** `DocumentDelegationService.NormalizedSelector` (تطبيع بمجموعة
  `ContractTypeCatalog` مع اعتبار الفارغ `null` كسائر حقول المرآة)، ويُستخدم في
  `MirrorBondInto` (نسخ/مقارنة) وفي `RequireSame` لحقل «نوع العقد (المفصل)».
- **الواجهة (R4/R5):** اختبارات `toUpsert` تغطي `"عادي\u00A0"`/`"\uFEFFعادي"`/الفارغ؛
  وبطاقة السند تعرض القيمة عبر `normalizeContractType`.
- **الحارس (F6-R1/R2):** علم `i`، ونسبة كل `CREATE INDEX CONCURRENTLY` إلى **حارس المولّد**
  (`IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '…')`) لا إلى «أول
  ذكر» ولا «آخر ذكر» — فذكر معرّف آخر داخل جسم الهجرة لا يُخفي مخالفة، ولا يُنسب الفهرس خطأً.
  ثلاث حالات self-test جديدة (8 حالات): `do $ef$`، والأثر الواقعي «جسم يذكر `W8b` قبل
  `CONCURRENTLY`»، وكتلة بلا حارس ⇒ `(unknown)` فشل مغلق.
- **R6:** نظرية `ValidateExecutedRequest_ExecutedSide_RejectsBankingContract` تشمل
  `"\uFEFFمصرفي"`، وتوثيق تغيّر القبول.

## 4. الطفرات (أُعيدت فورًا)

| الطفرة | النتيجة |
|---|---|
| `MirrorBondInto` بلا `NormalizedSelector` | **قُتلت** — فشل `MirrorBondInto_NormalizesBomInContractTypeSelector` |
| `ExecutoryDocumentCard` يعرض الخام | **قُتلت** — باختبار قاتل فعلًا (بعد تقويته بمُطبِّع هوية) |
| `toUpsert` يعود إلى `?? 'مصرفي'` | **قُتلت** — فشل متجهات `toUpsert` |
| حارس: إزالة علم `i` | **قُتلت** — فشل حالة `do $ef$` |
| حارس: نسبة إلى «آخر ذكر» (الانحدار المؤقت) | **قُتلت** — فشل حالة «جسم يذكر معرّفًا مُدرجًا قبل `CONCURRENTLY`» |
| `ValidateTargetEdit` بلا تطبيع | **قُتلت** — بعد نقل الاختبار إلى `[Fact]` نقي: فشل `ValidateTargetEdit_TreatsBom…` (والتحكم السلبي ما زال يرمي) |

### 4.1 تصحيحات ذاتية أثناء إعادة المراجعة

- **`F3-R5`:** الصياغة الأولى لاختبار البطاقة كانت **أجوف** (المُطبِّع الافتراضي في Testing
  Library يعتبر `U+FEFF` فراغًا فيزيله). قُوّي بمُطبِّع هوية + فحص `textContent`، وأُعيدت
  الطفرة فقُتلت.
- **`F6-R2`:** الصياغة الأولى («آخر معرّف يسبق العبارة») **أدخلت تجاوزًا** على أثر واقعي يذكر
  `W8b` داخل جسم هجرة أخرى. أُعيد الربط إلى **نمط حارس المولّد** نفسه.
- **مرآة الفارغ:** صار `CopyBond` يخزّن الفارغ `null` (توحيد مع `MirrorBondInto`)، ومقارنة
  الحارس تعتبر `""`/`null` ≡ «مصرفي» (دلالة القراءة) مع **تحكم سلبي** يثبت أن تغيير التصنيف
  الحقيقي يبقى مرفوضًا.
- **ملاحظة عرض:** بطاقة السند تعرض الآن «مصرفي» لقيمة `null`/`""` بدل إخفاء الخانة (سلوك
  `FieldCell` السابق للفارغ) — تغيّر مقصود لأن الفارغ يعني «مصرفي» دلاليًا.

## 5. الأدلة التشغيلية (مثبت)

| البوابة | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | `0 Warning(s) / 0 Error(s)` |
| اختبارات `Application` كاملة | `996` ناجح / `0` فاشل / `1718` متخطّى |
| اختبارات مستهدفة (كتالوج + مدقّق + تطبيع الإنابة) | `86/86` |
| `npx tsc -b` · `npx oxlint src` | `0` · `0` |
| `vitest` (بطاقة السند + حمولة النموذج) | `23/23` |
| `vitest` كامل | `210` ملفًا / `2294` ناجحًا / `0` فاشل (`exit 0`). تشغيل سابق أعطى فشلًا واحدًا في `App.test.tsx` (مهلة تحميل كسولة تحت الحمل) — أُعيدت المناطق المتأثرة `570/570` ثم الكامل نظيفًا ⇒ تذبذب بيئي معروف لا انحدار |
| `migration-concurrency-guard --self-test` | `8/8` |
| `determinism` · `dead-code` · `module-size` · `a11y` · `use-effect-fetch` · `migration-safety` · `migration-watchlist` · `secrets` | نظيفة |

> **ملاحظة تصحيح (2026-12-08):** الصياغة الأولى لهذا الـ`PR` استخدمت `TimeProvider.System` في
> مساعد الاختبار، فكشف `determinism-guard` تكرارًا لقاعدة `467` (ساعة بيئية في اختبارات).
> استُبدل بـ`TestClock.Provider`/`TestClock.TimeZone` ⇒ `determinism-guard` نظيف الآن.
> كما جُعل احتياط حارس الهجرات **فشلًا مغلقًا** (`(unknown)`) بدل نسب الكتلة بلا حارس إلى أول
> معرّف (حالة self-test ثامنة).

## 6. البند المؤجَّل بقرار مالك — `F3-B-R1`

**الوضع:** تباعد تصنيف تاريخي بين مسار `SQL` (`btrim` رباعي المحارف) وبقية القراءات على
الصفوف **القديمة** فقط. كل كتابة جديدة مطبَّعة (`F3-A`) فلا أثر عليها.

**قرار الإغلاق (مسجَّل في `REVIEW_DEBT` §8):** قبل أي بيانات إنتاج حقيقية، اختر واحدًا:
1. **تطبيع بيانات لمرة واحدة** بأداة C# تستخدم مجموعة `ContractTypeCatalog` نفسها
   (كل فراغ Unicode + `U+FEFF`) — لا `btrim` وحده — مع نسخة احتياطية مُتحقَّقة ولقطة قبل/بعد، أو
2. **توسيع محارف `btrim`** في موضعي `StatisticsRepository.Dashboard.cs` لتطابق مجموعة الكتالوج.

**إفصاح لازم (من خطة `§3.5`):** تحرير صف قديم غير مطبَّع يطبّعه عند الحفظ، فينتقل تصنيفه من سلة
`Amount*` إلى `InclusionAmount*` (أو العكس) — تغيير مقصود مفهوم، لا صامت.

**معيار الإغلاق:** استعلام تدقيق = صفر صفوف خارج المجموعة القياسية + `PostgresFact` يثبت وحدة
نتيجة اللوحة وإحصاءات المدير على **صف قديم** (`Insert` خام بقيمة `"عادي\u00A0"`).

## 7. المراجع

- `docs/audit/467-w8b-f3-f6-independent-review-20261208.md`
- `docs/audit/468-w8b-f3b-unification-20261208.md` + `468-addendum1-review-and-parity-20261208.md`
- `backend/src/DocGenerator.Application/Services/DocumentDelegationService.{Helpers,Mirror,Mirror.Sync,Mirror.Guard}.cs`
- `backend/tests/DocGenerator.Application.Tests/DocumentDelegationBondNormalizationTests.cs` ·
  `DocumentDelegationServiceTests.cs` · `DocumentValidationMappingTests.cs`
- `frontend/src/components/view/ExecutoryDocumentCard.tsx` (+ اختباره) ·
  `frontend/src/pages/documentForm/documentFormPayload.test.ts`
- `scripts/migration-concurrency-guard.mjs` · `scripts/migration-safety-guard.mjs`
- `docs/REVIEW_DEBT.md` §8 · `docs/PLAN-w8b-f3-f6-remediation.md`
