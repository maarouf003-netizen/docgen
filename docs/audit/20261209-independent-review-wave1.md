# مراجعة مستقلة — الموجة 1 المتبقية `M-1..M-13` (PR #479)

> **النطاق:** `git diff master...HEAD` — القاعدة `cd018694`، الرأس `a678e5c5`
> (`feature/production-remediation-wave1`).
> **المراجع:** جلسة منفصلة عن جلسة الكاتب (READ-ONLY على المستودع؛ لم أعدّل أي ملف قائم
> ولم أدفع/ألتزم). الملف الوحيد المُنشأ هو هذا التقرير.
> **البنود:** `M-1, M-2, M-3, M-4, M-5, M-8, M-9, M-11, M-13` حسب
> `docs/PLAN-production-remediation-20261209.md §12.1` و`docs/REVIEW_DEBT.md §10`.
> **التاريخ:** 2026-12-09.
> **الحجم المقيس:** `git diff --stat master...HEAD` = **52 ملفًا، +967/−521**.
> **الهجرات:** **صفر** — لا ملف في `backend/src/.../MigrationsPostgres` تغيّر
> (`git diff --name-only master...HEAD -- backend/src/DocGenerator.Infrastructure/Persistence`
> = فارغ)، وعدد ملفات الهجرات (بلا `Designer`/`Snapshot`) = **14**.

## 1) المنهج وبيئة القياس

- نسخة معزولة كاملة: `%TEMP%\opencode\review-wave1` (منسوخة من الشجرة، بلا `.git`)،
  و`frontend/node_modules` كـjunction إلى الأصل. **كل الطفرات نُفِّذت هناك فقط.**
- نقلتُ `bin`/`obj` من الأصل لتجاوز تعذّر `nuget restore` بلا شبكة؛ البناء بعده:
  `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` = **0 Warning / 0 Error**.
- بعد كل طفرة: استرجاع فوري + تجزئة، ثم في النهاية **مقارنة تجزئة كاملة للشجرة**:
  `checked=2909 diffs=0` (مستثنى `bin/obj/dist/node_modules`)، و`git status --short`
  في المستودع الحقيقي **فارغ**. لا طفرة متروكة.
- ادعاءات CI مأخوذة من `gh pr checks 479` وسجلات المهمة نفسها (الأوامر والمقتطفات في §4).

## 2) جدول الادعاءات (موسومة)

| البند | الادعاء | الوسم | الدليل |
|---|---|---|---|
| `M-1` | `401` = `user=null` بلا `authError` | **مثبت** | `AuthContext.test` («401 … «غير مسجّل» بلا خطأ مؤقت») مرّ + طفرة «كل `AxiosError` = خروج» أسقطت اختبارين؛ لا `authError` في 401 (`axios.isAxiosError && status===401`) |
| `M-1` | `5xx`/شبكة = `authError` + إعادة محاولة بلا إبحار | **مثبت** | `AuthContext.test` (5xx) + (إعادة المحاولة تنجح وتستدعي `api.get` مرتين) مرّا؛ الطفرة نفسها أسقطتهما |
| `M-1` | `RequireAuth` يعرض اللافتة بدل التوجيه | **مثبت** | `App.test` («لافتة وإعادة محاولة لا شاشة الدخول») مرّ؛ حذف `if (authError) return <AuthStartupError …>` أسقطه |
| `M-1` | إلغاء/تركيب مزدوج لا يضيّع النتيجة | **تحليل ثابت** | `cancelled` + تنظيف `useEffect`؛ لا اختبار إلغاء صريح |
| `M-2` | شارة قابلة للإزالة لكل فلتر مطبَّق | **مثبت** | `DocumentsList.test` («الفلتر المطبَّق يظهر كشارة…») مرّ؛ إخفاء الشارات أسقطه |
| `M-2` | القيمة تظهر في قائمة العمود حتى لو غابت عن الخيارات | **مثبت** | إسقاط `optionsWithValue` من `ColumnFilter` أسقط الاختبار نفسه |
| `M-2` | الإزالة تُزيل المعامل من طلب القائمة | **مثبت** | حذف `clear()` من `removeFilter` أسقط الاختبار (`params.get('applicant') === null`) |
| `M-2` | القيمة تظهر في **منتقي الجوال** عند غياب الخيارات | **غير مثبت** | إزالة `|| applicant !== ''` من فرع الجوال: **99/99 مرّت** (طفرة نجت — §5 `F-2`) |
| `M-3` | خطأ الجلب لا يعرض «لا توجد دوائر» ولا جدولًا | **مثبت** | `CircuitStatsPage.test` («فشل جلب…) مرّ؛ إعادة `{loading ? …}` بلا `error ? null` أسقطته |
| `M-3` | التحميل الأولي لا يعرض «لا توجد دوائر» | **غير مثبت** | إعادة `loading = isFetching` (الشرط القديم): **8/8 مرّت** (طفرة نجت — §5 `F-1`) |
| `M-4` | `Dialog` يحبس التركيز ويعيده | **مثبت** | `Dialog.test` («يحبس التركيز…») مرّ؛ استبدال `useFocusTrap` بـ`useRef` أسقطه |
| `M-4` | `Escape` يغلق إلا مع `closeDisabled` | **مثبت** | `Dialog.test` حالة `closeDisabled` مرّت (الفرعان في اختبار واحد) |
| `M-4` | قفل التمرير وإعادته | **مثبت** | `Dialog.test` (`overflow` = `hidden` ثم `auto`) مرّ |
| `M-4` | `aria-labelledby` يشير لعنوان موجود | **مثبت** | `Dialog.test` (`document.getElementById(id)` = العنوان) مرّ |
| `M-4` | النوافذ الخمس المهاجرة ما زالت تعمل | **مثبت** | `ExecutionActionsModal`/`StatusChangeModal`/`TransferDocumentModal`/`DelegationFormModal`/`DocumentView` ضمن 516 اختبارًا مرّت؛ `NumberReuseWarningModal` بلا اختبار مخصص (§5 `F-6`) |
| `M-5` | Development يمر | **مثبت** | `Development_WithInsecureSettings_Passes` مرّ (17/17 في الملف) |
| `M-5` | Staging/Testing/Prod ترفض + الرسالة تسمّي البيئة | **مثبت** | `NonDevelopment_WithInsecureSettings_Refuses` ×3؛ طفرة `!IsProduction` أسقطت **3** حالات |
| `M-5` | Production المتوافق يمر (لا كسر) | **مثبت** | `Production_WithCompliantSettings_Passes` مرّ |
| `M-8` | كلمة خاطئة لاسم مكرر ⇒ `InvalidCredentials` بلا فروع | **مثبت** | `AuthServiceBranchGateTests` (11/11) + `LoginCommand` يعيد `Branches=null`؛ `_ => true` أسقط اختبارين |
| `M-8` | عدم المطابقة يعدّ المحاولة على المرشحين | **مثبت** | حذف `RegisterFailedAttempt` من الفرع أسقط اختبار العدّ (`FailedLoginCount=1` للاثنين) |
| `M-8` | الصحيحة ⇒ فروع المطابقين فقط | **مثبت** | `Login_DuplicateName_CorrectPassword_ReturnsOnlyMatchingBranches` مرّ |
| `M-8` | التكامل الفعلي (HTTP 401 بلا `branches`/`requiresBranchSelection`) | **مثبت (CI)** | `AuthIntegrationTests.Login_DuplicateTripartiteName_WrongPassword_…` = `Passed` في مهمة `backend-postgres`؛ محليًا `[PostgresFact]` مُتخطّى (لا Postgres) |
| `M-9` | `SHA-256` غير المملّح مرفوض بلا ترقية صامتة | **مثبت** | `PasswordHasherTests.Verify_UnsaltedSha256Hash_IsRejected` + `PasswordHasherLegacyTests`؛ `return true` أسقط **3** اختبارات |
| `M-9` | الصيغ المملّحة ما زالت تُقبل/تُرقّى | **مثبت** | `SecurityTests`/`PasswordHasherLegacyTests` (13 اختبارًا في فلتر `PasswordHasher` بلا فشل بعد الاسترجاع) |
| `M-9` | التكامل: رفض الدخول ثم النجاح بعد إعادة التعيين | **مثبت (CI)** | `AuthIntegrationTests.Login_WithLegacyUnsaltedSha256_IsRejectedUntilPasswordReset` = `Passed` (CI) |
| `M-11` | النقطة `POST` فقط بنفس القالب/سياسة `expensive` | **مثبت** | `EndpointContractTests` مرّ؛ `[HttpGet]` أسقطه، وحذف `[EnableRateLimiting]` أسقطه |
| `M-11` | اللقطة/`generated.ts` متطابقان | **مثبت** | `npx openapi-typescript ../docs/openapi/docgen-v1.json` على نسخة معزولة ⇒ **لا فرق** مع `src/api/generated.ts`؛ و`OpenApiContractTests.SwaggerDocument_MatchesTheCommittedContract` = `Passed` في CI |
| `M-11` | الواجهة تستخدم `api.post` | **تحليل ثابت** | `DocumentGenerationSection.tsx:72`؛ لا اختبار (كل اختبارات التوليد داخل `generationEnabled=false`) — §5 `F-3` |
| `M-11` | لا مستهلك خارجي لـ`GET` | **مثبت (بحث)** | `rg "/generate"` عبر المستودع: المتحكم، عميل SPA، اختبارات، لقطة — لا سكربت/عميل خارجي |
| `M-13` | النقطة/المخطط غائبان عن المتحكم/اللقطة/العميل | **مثبت** | `EndpointContractTests` مرّ؛ إعادة `[HttpGet("dashboard")]` أسقطته؛ اللقطة/`generated.ts` بلا `dashboard`/`DashboardStatsDto`؛ `rg` لا يجد مستهلك واجهة |
| `M-13` | الاستعلام الداخلي باقٍ (وفق الخطة) | **تحليل ثابت** | `GetDashboardStatsQuery`/`Handler`/`StatisticsRepository.Dashboard.cs`/تسجيل DI باقية؛ تُستخدم في اختبارات المستودع والقياس |
| `M-13` | `404` فعلي مقابل النقطة المحذوفة | **مثبت (CI)** | `StatisticsIntegrationTests.DashboardEndpoint_IsRemoved` = `Passed` (CI، بيئة `Development`)؛ ملاحظة fallback في §5 `F-10` |

## 3) البوابات — أوامر ونتائج فعلية

| البوابة | الأمر (في `%TEMP%\opencode\review-wave1`) | النتيجة |
|---|---|---|
| TypeScript | `npx tsc -b` (frontend) | `EXIT=0` |
| Lint | `npx oxlint src scripts` | `EXIT=0` (بلا ملاحظات) |
| Frontend tests | `npx vitest run` | **216 ملفًا / 2351 اختبارًا — كلها مرّت** (360.29s) |
| البناء | `npm run build` | `EXIT=0` (`built in 1.56s`) |
| الميزانية | `npm run budget` | `JS=96 · إجمالي=1855.6kB · أكبر=RichTextEditor 388.2kB · دخول=283.1kB · ضمن الميزانية` |
| CSP | `npm run guard` | `99` ملفًا نظيف |
| a11y | `node scripts/a11y-guard.mjs` | `321` ملفًا نظيف |
| حجم الوحدات | `node scripts/module-size-guard.mjs` | `321` ملفًا، `0` مجمّد فوق `600` |
| Backend build | `dotnet build backend/DocGenerator.sln --no-restore -warnaserror` | `0 Warning / 0 Error` |
| Application tests | `dotnet test …Application.Tests --no-build` | **1022 مرّ / 1720 تخطي** (2742، 9s) |
| Api tests | `dotnet test …Api.Tests --no-build` | **956 مرّ / 653 تخطي** (1609، 10s) |
| Architecture | `dotnet test …Architecture.Tests --no-build` | **41/41** |
| عقد الإصدار | `dotnet test … --filter ApiVersioningPolicyTests\|…` | `4 مرّ / 23 تخطي` |
| توليد العميل | `npx openapi-typescript` ثم `git diff --no-index` | **متطابق** |

**ملاحظة قياس:** ادعاء الخطة `Api … 655 تخطي`؛ قياسي المحلي **653** (فرق بيئي محلي، لا فشل).
CI يعطي الأعداد الكاملة: Application **2842** (0 تخطي على Postgres)، Api **1650 + 5**.

**CI (PR #479) — أعدت قراءته لا استعرته:** `gh pr checks 479` ⇒ `backend`, `frontend`,
`guards`, `audit`, `backend-postgres`, `migration-guard`, `e2e` **كلها pass** (زائد
`CodeQL`/`Dependency review`). ومن سجل `backend-postgres` (Job `148527128319`) اقتباسًا:
`Login_WithLegacyUnsaltedSha256_IsRejectedUntilPasswordReset Passed`،
`Login_DuplicateTripartiteName_WrongPassword_… Passed`،
`SwaggerDocument_MatchesTheCommittedContract Passed`،
`StatisticsIntegrationTests.DashboardEndpoint_IsRemoved Passed`،
`EndpointContractTests.Generate_IsPostOnly_… Passed`.

## 4) الطفرات — قبل/بعد (17 طفرة: 14 قُتلت، 3 نجت)

> كلها على النسخة المعزولة. «قبل» = الاختبار المتأثر على الرأس بلا طفرة، «بعد» = بعد الطفرة.

| # | البند | الطفرة | الاختبار المستهدف | قبل | بعد | الحكم |
|---|---|---|---|---|---|---|
| 1 | `M-1` | `if (axios.isAxiosError(error))` بدل فحص `===401` | `AuthContext.test` | 14/14 | **2 فشل** | قُتلت |
| 2 | `M-1` | حذف `if (authError) return <AuthStartupError…>` | `App.test` | 199/199 | **1 فشل** | قُتلت |
| 3 | `M-2` | `{false && appliedFilters.length > 0 && (…` | `DocumentsList.test` | 99/99 | **1 فشل** | قُتلت |
| 4 | `M-2` | `options.filter` بدل `optionsWithValue.filter` في `ColumnFilter` | نفس الاختبار | 99/99 | **1 فشل** | قُتلت |
| 5 | `M-2` | `removeFilter` بلا `clear()` | نفس الاختبار | 99/99 | **1 فشل** | قُتلت |
| 6 | `M-2` | إزالة `\|\| applicant !== ''` من **فرع الجوال** | `DocumentsList.test` كاملًا | 99/99 | **99/99 مرّت** | **نجت** |
| 7 | `M-3` | إزالة `error ? null :` | `CircuitStatsPage.test` | 8/8 | **1 فشل** | قُتلت |
| 8 | `M-3` | `loading = isFetching` (الشرط القديم) | `CircuitStatsPage.test` | 8/8 | **8/8 مرّت** | **نجت** |
| 9 | `M-4` | `useRef` بدل `useFocusTrap` في `Dialog` | `Dialog.test` | 4/4 | **1 فشل** | قُتلت |
| 10 | `M-5` | `if (!environment.IsProduction())` بدل `IsDevelopment()` | `SecurityProductionPostureTests` | 17/17 | **3 فشل** | قُتلت |
| 11 | `M-8` | `.Where(_ => true)` بدل `_hasher.Verify` | `AuthServiceBranchGateTests` | 11/11 | **2 فشل** | قُتلت |
| 12 | `M-8` | حذف عدّ المحاولة للمرشحين | نفس الملف | 11/11 | **1 فشل** | قُتلت |
| 13 | `M-9` | `return true` نهاية `Verify` | `PasswordHasher*` | 13/13 | **3 فشل** | قُتلت |
| 14 | `M-11` | `[HttpGet]` بدل `[HttpPost]` | `EndpointContractTests` | 2/2 | **1 فشل** | قُتلت |
| 15 | `M-11` | حذف `[EnableRateLimiting(ExpensivePolicy)]` | `EndpointContractTests` | 2/2 | **1 فشل** | قُتلت |
| 16 | `M-11` | `api.get` بدل `api.post` في `DocumentGenerationSection` | `DocumentView.test` | 84/84 | **84/84 مرّت** | **نجت** |
| 17 | `M-13` | إعادة `[HttpGet("dashboard")] Dashboard()` | `EndpointContractTests` | 2/2 | **1 فشل** | قُتلت |

**ملاحظة منهجية (شفافية):** الطفرة #10 مرّت أول مرة **خطأً** لأني بنيت مشروع `Api` فقط ثم
شغّلت الاختبارات بـ`--no-build` فاستُخدمت نسخة `Api.dll` قديمة داخل `bin` مشروع الاختبار.
أعدت بناء **مشروع الاختبار** فسقطت 3 حالات. الدرس مُسجّل كي لا يُقرأ «مرّ» كذبًا: على
Windows يجب بناء مشروع الاختبار نفسه قبل `--no-build`.

**الاسترجاع:** تجزئات الملفات المتأثرة طابقت خط الأساس بعد كل طفرة، وفي النهاية فحص شامل:
`checked=2909 diffs=0`، و`git status --short` في المستودع الحقيقي فارغ.

## 5) عيوب/مخاطر جديدة (بأولويات، كلها غير حاجزة)

### `F-1` — تحسين `M-3` (`isPending || (isFetching && !data)`) غير محروس باختبار — **مثبت بطفرة ناجية**
إعادة الشرط القديم `loading = isFetching` تُبقي `8/8` ناجحة. اختبار «التحميل الأولي» لا يميّز
بين الشرطين (كلاهما `true` أول مرة). الأثر الحالي لا شيء سلوكيًا في المسار المُبلَّغ عنه
(خطأ الجلب محروس فعلًا)، لكن **ادعاء الخطة** أن الشرطين مختبَران مبالغ. الإغلاق: اختبار
`refetch` مع بيانات سابقة (`placeholderData`) يثبت أن الجدول لا يُخفى، أو حذف الادعاء.

### `F-2` — إظهار فلتر الجوال لقيمة مطبقة بلا خيارات غير محروس — **مثبت بطفرة ناجية (منخفض)**
إزالة `|| applicant !== ''` من فرع `isMobile` تُبقي `99/99` ناجحة. الشارة وقائمة العمود
محروستان، أما منتقي الجوال فلا. الإغلاق: اختبار `stubMobile(true)` بحالة `filter-options`
بلا خيارات.

### `F-3` — تحويل الواجهة إلى `POST` غير محروس باختبار — **مثبت بطفرة ناجية (منخفض، مرتبط بـ`M-12`)**
`api.get` بدل `api.post` يُبقي `DocumentView.test` `84/84`. سبب معلن في الكود: كتلة اختبارات
التوليد داخل `if (generationEnabled)` (=`false`). المخاطرة محدودة: الخلفية ترفض `GET` بـ`405`،
وأي انحدار يظهر فورًا عند تفعيل `M-12`. الإغلاق مع `M-12`: نقل التوكيدات إلى `api.post`.

### `F-4` — `M-9`: لا دليل مقيس على خلو قاعدة الإنتاج من تجزئات `SHA-256` غير المملّحة — **غير مثبت (متوسط)**
الخطة §`P1-9` تشترط التحقق أولًا: «إن لم يكن هناك ترحيل مستخدمين … إن وُجد: استعلام
`PasswordHash NOT LIKE '$docgen$v1$%'`». التنفيذ اختار المسار الأول **بلا أثر قياس** يثبت
غياب تلك الحسابات. الأثر المحتمل عند النشر: حساب بصيغة غير مملّحة يُرفض دخوله صامتًا حتى
إعادة تعيين. التخفيف: صيغة `werkzeug`/`saltHex` المملّحتان ما زالتا مقبولتين، فالمتأثر
حصرًا هو هاش `SHA-256` المجرد (إرث قديم محدود).
**إغلاق مطلوب قبل النشر:** استعلام عدّ على القاعدة المستهدفة + إن كان >0 خطة إعادة تعيين
معلنة في نافذة النشر. لا أسرار في التقرير؛ يُنفَّذ الاستعلام في بيئة النشر.

### `F-5` — `M-8`: احتساب المحاولة الخاطئة على **كل** مرشحي الاسم يضاعف أثر القفل — **تحليل ثابت (منخفض، مقصود ومعلَن)**
الخطة تنص صراحةً «عدّ المحاولة على المرشحين (لهم الاسم نفسه…)». الأثر المتبقي: من يعرف اسمًا
ثلاثيًا مكررًا يمكنه بقفل حسابات كل الفروع بطلبات أقل مما كان سابقًا (كان يحتاج اختيار فرع
لكل واحد). لا يُكشف أي حساب (الفشل عام). لا إجراء ما لم يعترض المالك؛ يُسجَّل كقرار واعٍ.

### `F-6` — تحذير إعادة استخدام الرقم (alertdialog متداخل) بلا اختبار مخصص — **تحليل ثابت (منخفض)**
`NumberReuseWarningModal` صار `Dialog` داخل `Dialog` (portalين). استُبدل فتحه على
`StatusChangeModal` بلا اختبار يفتح التحذير فعليًا (يحتاج رد خادم `warning`)، فسلوك
`Escape`/`initialFocusRef`/إرجاع التركيز للحوار المتداخل **غير مختبَر**. الإغلاق: اختبار
يحاكي `numberReuseWarning` ويتحقق من التركيز على «إدخال على أي حال» و`Escape` = إلغاء فقط.

### `F-7` — سجل الدين: صف `F10` ما زال «مؤجلًا» رغم الإغلاق — **تحليل ثابت (وثائقي، منخفض)**
`docs/REVIEW_DEBT.md §8` (سطر `F10`) يقول «**مؤجل** … معيار الإغلاق: مسار `POST` جديد…»،
وسطر ملخص الموجة `W2` (≈`274`) يقول «متبقٍ: … `F10` (تغيير `generate` إلى `POST`)»، بينما
§10 يسجّل `M-11` مغلقًا. سياسة السجل تشترط شطب الدين المغلق بسطر يذكر PR/التاريخ. الإغلاق:
تحديث الصفين بعد الدمج (أو ملحق مؤرخ) بلا لمس اللقطات المجمّدة.

### `F-8` — تعليق صف اختبار `SecurityProductionPostureTests` متقادم — **تحليل ثابت (وثائقي، منخفض)**
سطر 15: «… وعدم تقييد البيئات الأخرى» — عكس سلوك `M-5` الجديد (كل ما ليس `Development`
مقيَّد). تصحيح نصي فقط.

### `F-9` — `M-11` كسر عقد مقابل سياسة `docs/API_VERSIONING.md §5` — **مثبت (سياسة) + قرار مالك موثّق**
§5: «لا تغيير كاسر بلا إصدار … والمراجعة ترفض أي حذف/إعادة تسمية بلا قرار إصدار».
`GET → POST` كسر فعلي لأي مستدعٍ غير مُحدَّث، لكن: (أ) الخطة معتمدة من المالك (2026-12-09)،
(ب) المستهلك الوحيد `SPA` مضمَّن ويُحدَّث في الحزمة نفسها، (ج) لا مستهلك خارجي (بحث).
`deprecations.json` غير قابل لتمثيل تغيير الطريقة (العملية `Documents_Generate` باقية).
**إغلاق:** سطر مؤرخ في `docs/API_VERSIONING.md`/`CHANGELOG` يثبت استثناء المالك — أو اعتباره
مُغطّى بهذا التقرير بعد إقراره.

### `F-10` — ملاحظة غير مقدَّمة من الحزمة: مسارات `/api/*` المجهولة في الإنتاج تُخدَم بـ`index.html` — **تحليل ثابت (خارج النطاق)**
`Program.cs:542` يربط `MapFallbackToFile` خارج `Development`، فلا استثناء لـ`/api`. لذا
`DashboardEndpoint_IsRemoved` يثبت `404` في `Development` (سياق الاختبار) فقط؛ في الإنتاج
سيعود `index.html` بـ`200` لأي مسار `API` مجهول (سلوك سابق لكل النقاط المحذوفة/المكتوبة
خطأً). لا أثر على هدف `M-13` (لا بيانات)، وأثره محدود بتضليل تشخيصي. **لا يُطلب إصلاح هنا**؛
يُسجَّل كدين منفصل إن أراد المالك.

## 6) ما لم أستطع إثباته (حدود صريحة)

- **PostgreSQL محليًا:** لا خدمة على `5432`، فكل `[PostgresFact]` **متخطّى** محليًا (M-8/M-9/
  M-11/M-13 التكاملية، و`OpenApiContractTests`). عوّضت بـ: (أ) وحدات M-8/M-9 (مثبتة محليًا)،
  (ب) مطابقة `openapi-typescript` للقطة، (ج) سجلات CI الخضراء نفسها (مقتبسة في §3).
- **فحص جوال بصري (375px):** لم أُجرِه (بيئة بلا متصفح آلي في هذه الجلسة)؛ اشتغل `a11y-guard`
  واختبارات الجوال القائمة. تغيير `M-2` الجوالي مغطّى جزئيًا فقط (`F-2`).
- **قاعدة الإنتاج الحية:** لم أستعلم عن توزيع صيغ `PasswordHash` (لا وصول ولا أسرار) — أثر `F-4`.
- **`UPDATE_OPENAPI_SNAPSHOT`:** لم أُعِد توليد اللقطة من تطبيق حيّ محليًا (يحتاج قاعدة)؛
  مطابقة اللقطة للمولَّد مثبتة في CI.

## 7) الحكم

### `APPROVE WITH FOLLOW-UP`

**لا `BLOCK`.** البنود التسعة منفَّذة فعليًا: 14 طفرة قُتلت على السلوك المستهدف، والبوابات
المحلية خضراء (2351/2351، `tsc/oxlint/build/budget/guard/a11y`، 1022+956+41 خلفيًا)، وسجل CI
يُثبت المسارات التكاملية التي تعذّرت محليًا. الطفرات الثلاث الناجية كلها **فجوات تغطية لا
عيوب سلوك مثبتة**، و`F-4` مخاطرة تشغيلية معلّقة على قياس قبل النشر.

**بنود متابعة قابلة للإغلاق (لا وعد شفهي):**

| # | البند | الأولوية | معيار الإغلاق |
|---|---|---|---|
| `F-1` | اختبار حاسم لشرط `loading` في `CircuitStatsPage` أو حذف الادعاء | متوسطة | اختبار يفشل عند `isFetching` وحدها |
| `F-4` | استعلام `PasswordHash NOT LIKE '$docgen$v1$%'` على القاعدة المستهدفة قبل النشر + خطة إعادة تعيين إن >0 | متوسطة | نتيجة عدّ مؤرخة في نافذة النشر (بلا أسرار) |
| `F-2` | اختبار منتقي الجوال لقيمة مطبقة بلا خيارات | منخفضة | `stubMobile(true)` + طفرة قاتلة |
| `F-3` | نقل توكيدات التوليد إلى `api.post` عند تفعيل `M-12` | منخفضة (مع `M-12`) | طفرة `api.get` تُسقط الاختبار |
| `F-6` | اختبار تحذير رقم الأساس المتداخل (تركيز/`Escape`) | منخفضة | اختبار يفتح التحذير ويقيس الحبس |
| `F-7`/`F-8` | تحديث صف `F10`/موجز `W2` وتعليق صف الاختبار | وثائقية | فرق نصي مؤرخ |
| `F-9` | تثبيت استثناء المالك لكسر عقد `GET → POST` في وثيقة الإصدار | وثائقية | سطر مؤرخ أو اعتماد هذا التقرير |

**تذكير نشر (لا هجرات في هذه الحزمة):** `14` هجرة كما هي، **لا** حاجة إلى
`dotnet ef database update` لهذه الحزمة. لكن `M-5` يغيّر سلوك الإقلاع: **أي بيئة غير
`Development`** (بما فيها `Staging`) تحتاج متغيرات `P2-03` كاملة (HSTS/HttpsRedirection/
CSP صارم/AllowedHosts صريح/KnownProxies) وإلا **ترفض الإقلاع** — مقصود.
