# المراجعة المستقلة — المرحلة 4 (واجهة الإحصاءات الجديدة)

> **التاريخ:** 2026-12-15
> **المراجع:** جلسة/وكيل مستقل منفصل عن الكاتب.
> **الفرع:** `feature/statistics-phase4` — الأساس `fa5ef413` (`master`).
> **الوثيقة الأم:** `docs/PLAN-statistics-end-of-period.md` §4–§6 و§8 (المرحلة 4).
> **الحكم النهائي (بعد جولة التصحيحات):** **`APPROVE WITH FOLLOW-UP`** — لا `BLOCKER`.
> **لا أسرار** في هذه الوثيقة.

## 1) الحكم والادعاءات الموسومة

| # | الادعاء | الوسم | الدليل/الأمر |
|---|---|---|---|
| 1 | التغييرات على الفرع `feature/statistics-phase4` والأساس `fa5ef413` (22 ملفًا معدّلًا + 7 جديدة) | مثبت | `git branch --show-current`، `git status --short`، `git diff --stat HEAD` |
| 2 | لم تُعدَّل لقطات `docs/audit/` ولا هجرات EF | مثبت | `git status --short` — لا ملفات تحت `docs/audit/` أو `MigrationsPostgres` |
| 3 | المحرك يحسب `CirculatingSideSplit` للصفات الخمس مع استبعاد مبالغ المناب | تحليل ثابت + مثبت | قراءة `EndOfPeriodStatsEngine.cs` + نجاح `CirculatingSideSplit_FiveSides_CountsAndAmounts_ExcludeDelegatedAmounts` ضمن 23/23 |
| 4 | المسار التقليدي يحسب `CirculatingSideSplit` ويستبعد `Unknown` من البطاقات ويشمله في «الملفات المسجلة» (تطابق المحرك) | تحليل ثابت | قراءة `StatisticsRepository.Aggregate.cs` |
| 5 | إغلاق متابعة 475: `struckOffCount` غير صفري + `metric` و`struckOff` في legacy + 4 اختبارات `PostgresFact` | تحليل ثابت + مثبت جزئيًا | `StatsCards.test.tsx` (قيمة 4/مجموع 10) و`StatsPage.test.tsx` (المدير struckOff=2) ناجحان؛ اختبارات `PostgresFact` Skipped محليًا |
| 6 | عقد `circulatingSideSplit`/`ManagerCirculatingSplitDto` متزامن في DTO وOpenAPI و`generated.ts` و`types/management.ts` | تحليل ثابت | قراءة الفروقات؛ الحقول/الأنواع متطابقة والحقل اختياري في `generated.ts` |
| 7 | الواجهة تغطي شريط الفترة، إحصائية نهاية الفترة (بطل + نص إلزامي + معادلة + صفات خمس + تقديري + unknown)، حركة الفترة (منفذ/إنابة منفذة عددًا/محال/مسجلة/استئنافات)، الرسم الزمني SVG بمبدّل ثلاثي، وجدول المحامين بالمقياس/عمود واحد/بطاقات جوال | تحليل ثابت + مثبت جزئيًا | قراءة المكونات الجديدة + نجاح اختبارات `StatsCards`/`StatsTrendChart`/`ApproximateBadge`/`LawyersTable`/`StatsPage` |
| 8 | التزام قواعد `AGENTS.md` للواجهة (`min-h-11`، `focus-visible`، `aria-*`، `tabular-nums`، `Intl.NumberFormat`، `min-w-0`/`break-words`، لا `type=date`، لا `transition-all`، لا مكتبة UI ثقيلة) | تحليل ثابت + مثبت | فحص الملفات + `npx tsc -b` + `npx oxlint src scripts` |
| 9 | احترام `prefers-reduced-motion` في الرسم الزمني | تحليل ثابت | لا حركة في `StatsTrendChart` أصلًا، والتحميل `motion-safe:animate-pulse` |
| 10 | `npx tsc -b` | مثبت | نجاح |
| 11 | `npx oxlint src scripts` | مثبت | نجاح |
| 12 | اختبارات vitest المتأثرة (6 ملفات) | مثبت | `6 passed / 51 passed` بعد التصحيحات وبعد الاستعادة |
| 13 | `dotnet test` كامل لـ`Application.Tests` | مثبت | `Passed: 1111 / Failed: 0 / Skipped: 1750 / Total: 2861` |
| 14 | `EndOfPeriodStatsEngineTests` قبل/بعد الطفرات | مثبت | `23 passed / 0 failed` |
| 15 | `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` | مثبت | `0 Warning / 0 Error` |
| 16 | `dotnet format --verify-no-changes --no-restore` | مثبت | نجاح |
| 17 | `npm run build` و`npm run guard` | مثبت | نجاح / `csp-guard: نظيف — 99 ملفًا` |
| 18 | `git diff --check` | مثبت | نجاح |
| 19 | اختبارات `PostgresFact` الجديدة/القديمة | غير مثبت محليًا | Skipped لغياب PostgreSQL؛ تحتاج `backend-postgres` |
| 20 | `OpenApiContractTests.SwaggerDocument_MatchesTheCommittedContract` | غير مثبت محليًا | `[PostgresFact]`؛ التطابق متحقق تحليلًا ساكنًا فقط |
| 21 | Playwright/الجوال البصري 375px | غير مثبت محليًا | لم يُشغَّل e2e محليًا؛ يوجد اختبار وحدة لبطاقات الجوال ومواصفة e2e محدّثة |
| 22 | لا أسرار جديدة في الملفات المغيَّرة | تحليل ثابت | لا مفاتيح/سلاسل اتصال |

## 2) الطفرات الفعلية

كل الطفرات أُجريت بتعديل مؤقت مع استعادة `byte[]` الأصلية وتحقّق `SHA-256` بعد الاستعادة.

| # | الطفرة | الأمر | النتيجة | الحكم |
|---|---|---|---|---|
| أ | `EndOfPeriodStatsEngine.cs`: `if (!delegated)` → `if (delegated)` | `dotnet test ... --filter "FullyQualifiedName~EndOfPeriodStatsEngineTests"` | Failed 1 / Passed 22 / Total 23 | قُتلت |
| ب | `AppealsCard.tsx`: إسقاط `struckOffCount` من `appealsTotal` | `npx vitest run src/components/dashboard/StatsCards.test.tsx` | 1 failed / 8 passed (9) | قُتلت |
| ج | `StatsTrendChart.tsx`: منع عرض الرسم عند الخطأ | `npx vitest run src/components/dashboard/StatsTrendChart.test.tsx` | 1 failed / 4 passed (5) | قُتلت |
| د | `StatsPage.tsx`: إسقاط `metric` من طلب `/stats/manager/lawyers` | `npx vitest run src/pages/StatsPage.test.tsx` | 1 failed / 18 passed (19) | قُتلت |
| هـ | `LawyersTable.tsx`: تعطيل مسار بطاقات الجوال | `npx vitest run src/components/dashboard/LawyersTable.test.tsx` | 1 failed / 7 passed (8) | قُتلت |
| F1 | `CirculatingBreakdown.tsx`: إسقاط مبالغ fallback (`amounts: []`) | `npx vitest run src/components/dashboard/StatsCards.test.tsx` | 1 failed / 9 passed (10) | قُتلت |
| F2 | `StatsPage.tsx`: تمرير `appealsStats={null}` للمدير | `npx vitest run src/pages/StatsPage.test.tsx` | 1 failed / 19 passed (20) | قُتلت |

أُعيدت الملفات بايتًا بايتًا بعد كل طفرة (بصمات `SHA-256` مطابقة)، شجرة العمل عادت للحالة
نفسها (22 معدّلًا + 7 جديدة، بلا commits).

## 3) جولة التصحيحات بعد المراجعة الأولى

بعد `APPROVE WITH FOLLOW-UP` الأولى صُحّحت الملاحظات القابلة للإصلاح وراجعها المراجع نفسه:

- `Aggregate.cs`: «الملفات المسجلة» تشمل `Unknown` (تطابق المحرك) مع بقاء استبعاده من البطاقات.
- `Manager.cs`: `GetManagerStatsAsync` التقليدي يضيف `Appeals = ComputeAppeals(...)` بنفس نطاق
  التاريخي (`LoadManagerAppealsAsync`).
- `StatisticsTests.cs`: توقع `RegisteredFiles=3`، استئناف مشطوب في `metric=appeals` (المتوقع 2)،
  واختبار `LegacyManagerStats_IncludesScopedAppealsWithStruckOff`.
- `StatsPage.tsx`: إزالة `placeholderData: keepPreviousData` من `lawyersQuery`/`trendQuery`
  (يمنع ظهور بيانات المقياس السابق تحت عنوان الجديد؛ فشل إعادة الجلب لنفس المفتاح يُبقي آخر
  بيانات ناجحة حسب سلوك TanStack Query — مثبت تحليلًا من `queryObserver.js`).
- تحديث تعليقات الاستئنافات للرئيس في `StatsPage`/`LawyerStatsSection` واختبار `StatsPage`
  لبطاقة استئنافات المدير (`struckOffCount=2`) واختبار fallback في `StatsCards`.

الحكم بعد الجولة الثانية: **`APPROVE WITH FOLLOW-UP`** (لا `BLOCK`)، مع تأكيد أن التصحيحات
الستة صحيحة وأن الطفرتين الجديدتين F1/F2 قُتلتا. الطفرة على إضافة `Appeals` في legacy لم تُجرَ
محليًا لأن اختبارها `PostgresFact` (Skipped محليًا) — **غير مثبت محليًا**.

## 4) النتائج المتبقية

### BLOCKER
- لا يوجد.

### MAJOR (متابعة موثّقة)
- **دلالات `metric` في المسار التقليدي لجدول المحامين** عند `HistoricalMode=false`:
  `GetManagerLawyerStatsAsync` يحسب الملفات الداخلة في نافذة الفترة فقط (لا `InventoryFiles`)،
  و`executed` يعتمد الحالة الحالية لا تاريخ التنفيذ. موثّق كبند `STATS4-1` في
  `docs/audit/476-statistics-phase4-ui-20261215.md` و`docs/REVIEW_DEBT.md`؛ يُغلق عمليًا
  بتفعيل `Statistics:HistoricalMode=true` بعد التعبئة/التحقق أو بمواءمة legacy لاحقًا.

### MINOR (متابعة موثّقة)
- `GetPersonalAppealsStatsAsync` التقليدي يحسب «المنظور» بشرط `CreatedAt` داخل الفترة بدل
  «منظور حتى نهاية الفترة» (`STATS4-2`).
- لا اختبار انحدار لفشل إعادة جلب نفس المفتاح في `lawyersQuery`/`trendQuery` بعد إزالة
  `placeholderData` (`STATS4-3`).
- بنود 475 الموروثة: SQL `LATERAL/ROW_NUMBER` + الميزانية، توقيت `DelegationSalesAmount`،
  و`ApproximateStateCount` (المبالغ التقديرية).
