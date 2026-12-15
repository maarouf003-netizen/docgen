# المرحلة 3 — محرك as-of/الحركة والعقد (تقرير إنجاز)

> **التاريخ:** 2026-12-15
> **الفرع:** `refactor/statistics-phase3`
> **الأساس:** `f9ef9fa2` (المرحلة 2 مدموجة في `master`).
> **الوثيقة الأم:** `docs/PLAN-statistics-end-of-period.md` §2، §3.4، §4، §6، §8 (المرحلة 3).
> **الطبيعة:** تقرير الكاتب + التصحيحات؛ المراجعة المستقلة النهائية أعادت
> **`APPROVE WITH FOLLOW-UP`** (مع قيد خضار CI بما فيه `backend-postgres`) والبند المتابع
> موثّق في §7 أدناه.
> **لا أسرار** في هذه الوثيقة.

## 1) ما نُفِّذ

### 1.1 محرك الإحصاءات (Application — نقي)

`EndOfPeriodStatsEngine` (`Application/Common/EndOfPeriodStatsEngine.cs`):
- **إحصائية نهاية الفترة (as-of):** لكل ملف آخر صف غير مصحَّح (`SupersedesId IS NULL`)
  بتاريخ فعّال ≤ نهاية الفترة بترتيب `(EffectiveDate, RecordedAt, Id)`، وإلا الحالة
  الابتدائية عند الدخول (`Circulating`/`Draft`) بوسم تقديري — لا الحالة الحالية.
- **المعادلة:** `TotalFiles = Circulating + Drafts + Deferred`؛ المحال/المنفذ/المشطوب
  خارج الإجمالي؛ `Unknown` لا يدخل الإجمالي ولا المتداول ويُعدّ في `UnknownStatusCount`.
- **حركة الفترة:** التنفيذ (تسوية/جبري/للضد/إيداع) من انتقالات السجل ذات التاريخ الفعّال
  داخل الفترة، مع إعادة التنفيذ بعد التراجع، وبدل المبيع للإنابات المنفذة في «منفذ جبريا»،
  وحركة «محال الى البداية»، و«الملفات المسجلة» (كوهورت القيد غير المناب وغير المسودة،
  المشطوب مشمول، المبالغ حسب الصفة الخمس)، و«إنابة منفذة» (عدد فقط، والاسترداد لا يضيف عدّادًا).
- **المبالغ:** لقطة `Details` إن وُجدت (لا تتبدل بتعديل لاحق)، وإلا القيم الحالية بوسم تقديري؛
  المناب مستبعد من كل المجاميع؛ مبالغ الطالبة من `Amount/Inclusion`، والمنفذ عليها/الإيداع
  من `ExecutedRequiredAmount`، والمحصّل من `Collected*`/`ExecutedPaidAmount*`.
- **جودة البيانات:** `ApproximateStateCount`، `ApproximatePeriod` (يشمل الفترات قبل
  `ActivationDate`)، `UnknownStatusCount`، و`AllFilesInPeriod` مقابل `InventoryFiles`.
- **الاستئنافات:** منظور حتى نهاية الفترة، محسوم للصالح/للضد خلال الفترة، ومشطوب خلال الفترة
  (`StruckOffCount` جديد).
- **الرسم الزمني:** `ComputeTrend` للمقاييس `registered|executed|circulating`.
- **قائمة الفترات:** نطاق كامل من أول حدث إلى الشهر الحالي/آخر حدث بعدد 0 للأشهر الفارغة،
  وتشمل الأشهر التي فيها حدث بلا قيد.
- **الاستبعاد:** الملفات المحذوفة منطقيًا (`IsDeleted`) مستبعدة من كل الحسابات.

### 1.2 الربط بقاعدة البيانات (Infrastructure)

`StatisticsRepository.Historical.cs`:
- يُفعَّل المحرك التاريخي عبر `StatisticsOptions.HistoricalMode` (المفتاح F18)؛ وعند `false`
  يبقى مسار توافق (legacy) مبني على التاريخ/الحالة الحالية مع حقول العقد الجديدة ونفس
  المصنّف للسلّات (لا يدّعي دقة as-of قبل التعبئة/التحقق).
- تحميل المستندات المقيَّدة بالنطاق (`InOwnerScope`) + سجلات الحالات غير المصحَّحة ≤ نهاية
  الفترة + بدل مبيع الإنابات المنفذة + الاستئنافات حسب النطاق.
- **المدير:** `GetManagerStatsAsync` (تاريخي/تقليدي).
- **المحامي:** `GetPersonalStatsAsync` مع استئنافات `AssignedLawyerId`.
- **جدول المحامين:** `GetManagerLawyerStatsAsync` مع `metric`:
  `all|circulating|draft|deferred|executed|appeals`؛ `TotalCount` حسب الخيار و`Points`
  لخيار `all` فقط؛ `all` = `InventoryFiles` (غير المشطوبين عند النهاية، بما فيهم المناب).
- **الفترات:** `GetAvailablePeriodsAsync` بالنطاق الكامل في الوضع التاريخي.
- **الرسم:** `GetTrendAsync` (12 نقطة شهرية).

### 1.3 العقد وOpenAPI والواجهة (تزامن نظيف)

- `ManagerStatsDto`: `Active` → `Circulating`، `ActiveSplit` → `CirculatingSplit`، وإضافة
  `RegisteredFiles`/`RegisteredAmounts`/`RegisteredSplit`، `DelegationExecutedCount`،
  `ExecutedTotal`، `AllFilesInPeriod`، `InventoryFiles`، `ApproximateStateCount`،
  `ApproximatePeriod`، `UnknownStatusCount`، `DepositTradingAmounts` (اختياري).
- `AppealsStatsDto`: إضافة `StruckOffCount`؛ `ManagerRegisteredSplitDto`/`ManagerRegisteredSideDto`؛
  `MonthPointDto`؛ `StatsTrendMetric`؛ `ManagerLawyerMetric`.
- `GET /api/stats/manager/lawyers?metric=...` مع رفض `metric` غير الصالح بـ400 صريح.
- `GET /api/stats/trend?metric=registered|executed|circulating&year=&branchId=` مع رفض غير
  الصالح بـ400 ونطاق المالك/الفرع.
- تحديث `docs/openapi/docgen-v1.json` وإعادة توليد `frontend/src/api/generated.ts`.
- تحديث الواجهة لتوافق الكسر النظيف (`circulating`/`circulatingSplit`، واستخدام
  `allFilesInPeriod` في صفحة الحساب «ملفاتي هذه السنة»).
- **المرحلة 4 (الواجهة الجديدة الكاملة: بطاقات نهاية الفترة/الحركة/الرسم الزمني/جدول
  المحامين بالمقياس) لم تبدأ بعد** — هذه المرحلة غطّت العقد والمحرك وتوافق البناء.

## 2) الاختبارات

- `EndOfPeriodStatsEngineTests` (21 حالة وحدة تعمل محليًا): مثال حزيران/آب، نفس الشهر،
  الشطب/التريث/التراجع/الإحالة قبل/بعد النهاية، المناب الجاري/المنفذ/المسترد/الموروث،
  الحالة غير المعروفة، الاحتياط إلى الحالة الابتدائية لا الحالية، ترتيب اليوم نفسه، إعادة
  التنفيذ بعد التراجع، تصحيح `SupersedesId`، المحذوف منطقيًا، أصناف التنفيذ والمبالغ،
  `AllFilesInPeriod` ≠ `InventoryFiles`، الفترة التقديرية، التسجيلات بالصفات الخمس،
  الاتجاهات الزمنية، قائمة الفترات، والاستئنافات.
- `HistoricalStatisticsRepositoryTests` (PostgresFact — تُثبَت في `backend-postgres`):
  الربط بقاعدة البيانات للوضع التاريخي: as-of/الحركة، جدول المحامين بالمقاييس، الفترات
  والاتجاه، واستئنافات المحامي.
- `ManagerStatsIntegrationTests` + `StatisticsHandlerParityTests`: أخطاء `metric` و12 نقطة
  للاتجاه، وتمرير الوسائط.
- تحديث توقعات الاختبارات القديمة لحقول العقد الجديدة (المتداول/الإجمالي/المناب/الإحالة).

## 3) الطفرات الفعلية (محليًا على اختبارات المحرك — خط الأساس 21/0)

| الطفرة | النتيجة بعد الطفرة | الحكم |
|---|---|---|
| استخدام الحالة الحالية بدل الابتدائية عند غياب السجل | Failed 1 / Passed 20 | قُتلت |
| استبعاد المناب الجاري من المتداول | Failed 2 / Passed 19 | قُتلت |
| إضافة المحال الى الإجمالي | Failed 1 / Passed 20 | قُتلت |
| عكس شرط انتقال التنفيذ | Failed 6 / Passed 15 | قُتلت |
| إسقاط عدّاد «إنابة منفذة» | Failed 1 / Passed 20 | قُتلت |

أُعيد الملف بايتًا بايتًا بعد كل طفرة، والاختبارات بعد الاستعادة 21/21.

## 4) البوابات المحلية

| الأمر | النتيجة |
|---|---|
| `dotnet restore backend/DocGenerator.sln --locked-mode` | نجاح |
| `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` | 0 Warning / 0 Error |
| `dotnet format --verify-no-changes --no-restore` | نظيف |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Application.Tests` | Passed 1110 / Failed 0 / Skipped 1746 (Total 2856) |
| `Api.Tests` | Passed 959 / Failed 0 / Skipped 656 (Total 1615) |
| `oxlint src scripts` / `tsc -b` | نظيفان |
| `vitest run` | 217 ملفًا / 2354 اختبارًا ناجحًا |
| `npm run build` + `npm run guard` | نجاح / csp-guard نظيف |
| `npm run generate:api` | لا فرق إضافيًا بعد التوليد |
| حراس الهجرة/الأمان/التحديدية/السب-هيد | نظيفة (15 هجرة) |
| `migrations has-pending-model-changes` | «No changes have been made to the model» |

**غير مثبت محليًا:** اختبارات `PostgresFact` الجديدة والقديمة (Skipped لعدم توفر PostgreSQL)
تُثبَت في `backend-postgres` عبر CI. لا هجرات جديدة في هذا التغيير (العدد يبقى 15).

## 5) تصحيحات بعد المراجعة المستقلة (BLOCK)

- **اتجاه `/stats/trend` عند `HistoricalMode=false`:** أُضيف `GetLegacyTrendAsync` يعيد
  12 نقطة شهرية من الحقول القانونية/الحالة الحالية بدل `[]`؛ اختبار
  `Trend_ReturnsTwelveMonthlyPoints` صار متسقًا في الوضعين.
- **نطاق `/stats/trend` للرؤساء:** `StatisticsController.Trend` يمرر الآن `own` (فرع
  المستخدم) مع `fullAccess=false`؛ أُضيف اختبار وحدة
  `Trend_RestrictedRole_ForcesOwnBranchAndScope` + رفض `metric` غير الصالح.
- **نطاق `metric=appeals` في جدول المحامين:** الاستئنافات تُحمَّل عبر
  `LoadManagerAppealsAsync` (فرع/قسم المستند) ثم تُقيَّد بمحاميي الفرع، بدل جمع كل
  الاستئنافات المسندة دون نطاق المستند.
- **`ComputeTrend(Registered)`:** يستبعد المسودات والمناب (تعريف «المسجلة») مع اختبار
  `TrendRegistered_ExcludesDraftsAndDelegatedDocuments`.
- **تحسين توافق المسار التقليدي:** `InventoryFiles` من عدّاد الملفات غير المشطوبة في
  النطاق، و`Unknown` يُعدّ ويُستبعد من البطاقات بدل إدخاله في المتداول/للضد، والمناب
  الموروث-تريث يُستبعد من `Deferred`، والمشطوب يُحتسب في `RegisteredFiles` ثم يُستبعد
  من البطاقات (مع `AllFilesInPeriod` غير المشطوبة فقط).
- **`StatsCards`:** مجموع بطاقة الاستئنافات يشمل `struckOffCount`، ونوع `AppealsStatsDto`
  الأمامي حُدّث.
- **الأداء:** أُضيف `stats-manager-historical` إلى `HotQueryCatalog` ضمن منصة القياس؛
  تحسين استعلام as-of إلى SQL (LATERAL/ROW_NUMBER) وقياس ميزانية كاملة يبقيان بندًا
  متابعًا موثّقًا (المحرك الحالي يحمّل حزم المستندات/السجل المقيدة بالنطاق في الذاكرة).
- **اختبار `ManagerStats_DelegationExecutedTarget_CountsAsSettled`:** صُحّح تجهيزه ليستخدم
  منابًا حقيقيًا عبر `AddDelegatedTargetAsync` (`SourceDelegationId` مربوط بإنابة) بدل
  صف `منفذ إنابة` بلا إنابة (الذي يصنّفه المصنّف `Unknown` الآن).
- **قيود موثّقة متبقية:** `DelegationSalesAmount` لحركة «منفذ جبريا» يُقرأ من الإنابات
  المنفذة الحالية (لا تاريخ بيع في النموذج)؛ و`ApproximateStateCount` يعدّ دقة الحالة
  (لا تقدير المبالغ عند غياب `Details`).

## 6) ما زال مطلوبًا

- خضار البوابات الست في CI بما فيها `backend-postgres` قبل الدمج.
- المرحلة 4: واجهة الإحصاءات الجديدة (بطاقات نهاية الفترة/الحركة/الرسم الزمني/جدول المحامين
  بالمقياس) — لم تبدأ.

## 7) بنود متابعة موثّقة (FOLLOW-UP المعتمد)

1. **الأداء والتجميع في SQL (§3.4/§6.4):** تحويل as-of/الحركة إلى استعلام
   `LATERAL`/`ROW_NUMBER` وتجميع في SQL مع قياس ميزانية عبر `stats-manager-historical`
   في `HotQueryCatalog` (المضاف الآن كنقطة قياس أولية).
2. **توقيت بدل المبيع:** `DelegationSalesAmount` المقروء من الإنابات المنفذة الحالية
   (لا تاريخ بيع في النموذج) — يحتاج تثبيتًا زمنيًا إن أُضيف حقل تاريخ بيع.
3. **`ApproximateStateCount`:** يعدّ دقة الحالة فقط؛ تقدير المبالغ عند غياب لقطة `Details`
   موثّق ضمنيًا في `ApproximatePeriod` ولا يُعدّ في العدّاد.
4. **تغطية المسار التقليدي:** إضافة اختبارات PostgresFact مخصصة لـ`InventoryFiles`/
   `UnknownStatusCount`/المناب الموروث-تريث/المشطوب في `RegisteredFiles` بعد تعديلات
   `Aggregate.cs` (المنطق مُراجَع ثابتًا حاليًا).
5. **الواجهة (المرحلة 4):** بطاقات نهاية الفترة/الحركة/الرسم الزمني/جدول المحامين
   بالمقياس، وعرض `struckOffCount` في بطاقة الاستئنافات واختبار جمع غير صفري.
