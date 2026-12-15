# المرحلة 4 — واجهة الإحصاءات الجديدة + إغلاق متابعات (تقرير إنجاز)

> **التاريخ:** 2026-12-15
> **الفرع:** `feature/statistics-phase4`
> **الأساس:** `fa5ef413` (المرحلة 3 مدموجة في `master`).
> **الوثيقة الأم:** `docs/PLAN-statistics-end-of-period.md` §4–§6، §8 (المرحلة 4)، والملاحق ب–د.
> **المراجعة المستقلة:** `docs/audit/477-statistics-phase4-independent-review-20261215.md` — الحكم
> **`APPROVE WITH FOLLOW-UP`** (لا `BLOCK`؛ كل الطفرات المطلوبة قُتلت).
> **لا أسرار** في هذه الوثيقة.

## 1) ما نُفِّذ

### 1.1 الواجهة الجديدة (Mobile-first)

- **شريط الفترة** (`StatsPeriodControls` / `ManagerStatsSection` / `LawyerStatsSection`):
  شهري/ربعي/سنوي + منتقي الفترات (النطاق الكامل من `/stats/periods` مع 0 للأشهر الفارغة) +
  مرشّح الفرع للمدير + وقت التحديث، مع `aria-pressed` و`focus-visible:ring` و`min-h-11`.
- **إحصائية نهاية الفترة** (`StatsCards` + `CirculatingBreakdown` + `ApproximateBadge`):
  - بطاقة بطل «إجمالي الملفات» تعرض دائمًا النص الإلزامي «تشمل المتداول وتحت الرفع والتريث»
    والمعادلة الظاهرة `المتداول + تحت الرفع + التريث = ...`.
  - «متداول» بطل ثانٍ + «تحت رفع» + «تريث».
  - تفصيل المتداول حسب الصفات الخمس (طالبة تنفيذ/طالبة ترميم/متدخلة/منفذ عليها/عرض وايداع)
    مع مبالغ كل صفة حسب العملة (`circulatingSideSplit` جديد)، وسقوط آمن إلى التجميع القديم إن لم
    يوفّره خادم أقدم.
  - شارة «تقديري» عند `approximatePeriod` مع عرض `approximateStateCount`، وتنبيه جودة بيانات
    صريح عند `unknownStatusCount > 0` بلا صفر كاذب ولا إسقاط صامت.
- **حركة الفترة** (`StatsFlowCards` + `AppealsCard`):
  - «منفذ» مع تفصيل التسوية/الجبري/للضد/عرض وايداع منفذ ومبالغها، و«إنابة منفذة» **عدد فقط بلا مبالغ**.
  - «محال الى البداية» + تفصيله.
  - «الملفات المسجلة» + مبالغها حسب العملة وحسب الصفات الخمس.
  - «الاستئنافات» بأربعة عدّادات: منظور · محسوم للصالح · محسوم للضد · **مشطوب** (`struckOffCount`
    مشمول في المجموع المعروض)، وتظهر إن أعادها الخادم للمحامي/المدير/الرئيس.
- **الرسم الزمني** (`StatsTrendChart`): SVG خفيف بلا مكتبة UI إضافية، يستخدم
  `GET /api/stats/trend?metric=registered|executed|circulating&year=&branchId=` مع مبدّل
  وصولي، حالات تحميل/فارغ/خطأ واضحة، ويُبقي آخر بيانات ناجحة عند فشل إعادة الجلب، ولا حركة
  فيه أصلًا (احترام `prefers-reduced-motion`)؛ متاح للمدير/المشرف/رئيس القسم/الشعبة فقط لأن
  النقطة محصورة بهذه الأدوار خلفيًا (المحامي لا يستدعيها).
- **إحصائيات محامي الفرع** (`LawyersTable`): قائمة منسدلة
  `all|circulating|draft|deferred|executed|appeals` ترسل `metric` إلى `/stats/manager/lawyers`،
  عمود واحد لكل خيار مختار بلا أعمدة شهرية، وتحوّل إلى بطاقات على الجوال عبر `useIsMobile`.
- **روابط التعمّق** للمحامي فقط حيث تنطبق، مع عدم استخدام فلاتر مضللة للأرقام المركّبة.
- التزام قواعد `AGENTS.md`: `min-w-0`/`break-words`، `tabular-nums`، `formatNumber` عبر
  `Intl.NumberFormat`، أهداف لمس `min-h-11`، `focus-visible:ring-*`، تسميات حقول،
  `aria-label`/`aria-expanded`/`aria-pressed`، لا `type="date"`، لا `transition: all`.
- `AccountPage` يبقى على `allFilesInPeriod` (كوهورت سنة «ملفاتي هذه السنة») بلا تغيير.

### 1.2 إضافة عقد لتفصيل المتداول حسب الصفة الخمس

- `ManagerStatsDto.CirculatingSideSplit` (`ManagerCirculatingSplitDto?`) جديد اختياري في نهاية
  العقد (لا كسر للحقول القائمة) يعيد للصفات الخمس: `count` + `amounts` حسب العملة.
- يُحسب في `EndOfPeriodStatsEngine` (historical) وفي `StatisticsRepository.Aggregate.cs`
  (legacy)؛ المناب الجاري يُعدّ بالعدد دون مبالغ، والمنفذ عليها/الإيداع بمبلغ
  `ExecutedRequiredAmount`، والطالبة بمبلغ الدين/الإدراج.
- تحديث `docs/openapi/docgen-v1.json` وإعادة توليد `frontend/src/api/generated.ts`،
  وتحديث `frontend/src/types/management.ts` (`ManagerCirculatingSplitDto`, `MonthPointDto`,
  `StatsTrendMetric`, `ManagerLawyerMetric`).

### 1.3 إغلاق/تحديث بنود متابعة 475

- **`struckOffCount` في الواجهة:** `AppealsCard` واختبار بقيمة غير صفرية (`4` ومجموع `10`)،
  واختبار `StatsPage` لبطاقة استئنافات المدير (`struckOffCount=2`).
- **المسار التقليدي (`StatisticsRepository.*`):**
  - `GetManagerLawyerStatsAsync` أصبح يحترم `metric` لكل الخيارات (تصنيف الحالة الحالية
    للملفات داخل نافذة الفترة) و`Points` لخيار `all` فقط، مع `metric=appeals` عبر نطاق
    الاستئنافات.
  - `GetPersonalAppealsStatsAsync` يضيف `StruckOffCount` في الفترة.
  - `GetManagerStatsAsync` يضيف `Appeals` (بنفس `ComputeAppeals` التاريخية ونطاق الفرع/القسم).
  - `AggregateManagerStats`: «الملفات المسجلة» تشمل `Unknown` (حدث قيد) لتطابق المحرك، مع
    استبعاده من البطاقات/الإجمالي كما هو.
  - اختبارات `PostgresFact` جديدة: `LegacyManagerStats_ExcludesUnknownAndInheritedDeferredFromMain_KeepsStruckInRegistered`،
    `LegacyPersonalAppeals_CountsStruckOffInPeriod`، `LegacyManagerLawyerStats_HonorsMetric`
    (بما فيه استئناف منظور ومشطوب)، `LegacyManagerStats_IncludesScopedAppealsWithStruckOff`.
- **الرسم الزمني:** مُغطّى باختبارات مكوّن (`StatsTrendChart.test.tsx`) واختبار `StatsPage` للتبديل والخطأ.
- **الأداء/التوقيت/التقدير:** بقيت بنود 475 (1–3) متابعة موثّقة أدناه.

## 2) الاختبارات والطفرات

- **واجهة (`vitest`):** ملفات جديدة/محدّثة: `StatsCards.test.tsx` (10 حالات: النص الإلزامي،
  المعادلة، الصفات الخمس، fallback، تقديري، unknown، العملات، المنفذ/الإنابة، المسجلة،
  الاستئنافات مع مشطوب غير صفري)، `StatsTrendChart.test.tsx` (5)، `ApproximateBadge.test.tsx` (3)،
  `LawyersTable.test.tsx` (المقياس وعمود واحد وبطاقات الجوال)، `StatsPage.test.tsx` (20:
  الفترات/الفرع، تبديل مقياس الرسم وجدول المحامين، عدم استدعاء trend للمحامي، فشل
  الرسم، بطاقة استئنافات المدير)، وتحديث `ManagerStatsSection.test.tsx`.
- **خلفية:** `EndOfPeriodStatsEngineTests` أضاف `CirculatingSideSplit_FiveSides_CountsAndAmounts_ExcludeDelegatedAmounts`
  (المجموع = المتداول، استبعاد مبالغ المناب)؛ و4 اختبارات `PostgresFact` legacy في `StatisticsTests.cs`.
- **طفرات فعلية (المراجعة المستقلة):** 5 طفرات في الجولة الأولى + 2 في جولة التصحيحات، كلها
  قُتلت وأعيدت الملفات بايتًا بايتًا (التفاصيل في `477`):
  1. عكس شرط إضافة مبالغ `CirculatingSideSplit` ⇒ فشل اختبار المحرك (1 failed).
  2. إسقاط `struckOffCount` من مجموع `AppealsCard` ⇒ فشل `StatsCards.test` (1 failed).
  3. إسقاط بقاء الرسم عند الخطأ ⇒ فشل `StatsTrendChart.test` (1 failed).
  4. إسقاط تمرير `metric` لجدول المحامين ⇒ فشل `StatsPage.test` (1 failed).
  5. تعطيل بطاقات الجوال في `LawyersTable` ⇒ فشل `LawyersTable.test` (1 failed).
  6. `CirculatingBreakdown` fallback بلا مبالغ ⇒ فشل `StatsCards.test` (1 failed).
  7. إسقاط تمرير `appealsStats` للمدير ⇒ فشل `StatsPage.test` (1 failed).

## 3) البوابات المحلية

| الأمر | النتيجة |
|---|---|
| `dotnet restore backend/DocGenerator.sln --locked-mode` | نجاح |
| `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` | 0 Warning / 0 Error |
| `dotnet format backend/DocGenerator.sln --verify-no-changes --no-restore` | نظيف |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Application.Tests` | Passed 1111 / Failed 0 / Skipped 1750 (Total 2861) |
| `Api.Tests` | Passed 959 / Failed 0 / Skipped 656 (Total 1615) |
| `npx oxlint src scripts` / `npx tsc -b` | نظيفان |
| `npx oxlint e2e playwright.config.ts` | نظيف |
| `npx vitest run` | 219 ملفًا / 2374 اختبارًا ناجحًا |
| `npm run build` / `npm run guard` / `npm run budget` | نجاح / csp-guard نظيف / ضمن الميزانية |
| `npm run generate:api` | لا فرق إضافي بعد التوليد |
| حراس الهجرة/الأمان/التحديدية/السب-هيد/الحجم/a11y/... | نظيفة (15 هجرة، لا هجرة جديدة) |

**غير مثبت محليًا (يُثبَت في CI):** اختبارات `PostgresFact` الجديدة/القديمة (Skipped لعدم توفر
PostgreSQL محليًا) ⇒ `backend-postgres`؛ `OpenApiContractTests` (PostgresFact) ⇒ CI؛
`Playwright`/فحص الجوال 375px (`mobile-overflow.spec.ts` المحدّث) ⇒ `e2e`.

## 4) ما تبقّى / بنود متابعة موثّقة

1. **`STATS4-1` (MAJOR — legacy metric semantics):** عند `HistoricalMode=false` يبقى
   `GetManagerLawyerStatsAsync` التقليدي يحسب المقاييس على الملفات الداخلة في نافذة الفترة
   فقط، و`all` ليس `InventoryFiles`، و`executed` يعتمد الحالة الحالية لا تاريخ التنفيذ. هذا
   سلوك legacy سابق/موثّق كنطاق تخفيف حتى تفعيل الوضع التاريخي؛ يلزم توحيده أو قبول أن التفعيل
   الدقيق يتطلب `Statistics:HistoricalMode=true` بعد التعبئة والتحقق.
2. **`STATS4-2` (MINOR — legacy pending semantics):** `GetPersonalAppealsStatsAsync` التقليدي
   يحسب «المنظور» بشرط `CreatedAt` داخل الفترة بدل «منظور حتى نهاية الفترة» مثل `ComputeAppeals`.
3. **`STATS4-3` (MINOR — test):** إضافة اختبار انحدار لفشل إعادة جلب نفس المفتاح في
   `lawyersQuery`/`trendQuery` بعد إزالة `placeholderData` (السلوك الحالي صحيح).
4. **موروث من 475:** تحسين استعلام as-of إلى `LATERAL/ROW_NUMBER` وتجميع SQL + ميزانية كاملة
   عبر `stats-manager-historical`؛ تثبيت توقيت `DelegationSalesAmount` (لا حقل تاريخ بيع في
   النموذج)؛ `ApproximateStateCount` يعدّ دقة الحالة فقط.
5. **التشغيل:** تفعيل `Statistics:HistoricalMode` بعد تشغيل التعبئة والتحقق على القاعدة
   المستهدفة، ثم دخان الإنتاج (خطة §7).
6. **الهجرات:** لا هجرة جديدة في هذا التغيير؛ العدد يبقى **15** هجرة مطبّقة على بيئة
   Supabase الحية (0 معلّقة). أي تطبيق لاحق للهجرات يبقى بـ:
   `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط.
