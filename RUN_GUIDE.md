# دليل التشغيل والتجربة

> ## ⚠️ قبل أي نشر على بيئة حقيقية — اقرأ هذا أولًا
>
> 1. **افتح §9 «تطبيق هجرات قاعدة البيانات عند النشر»** واقرأ **قائمة المهجرات المعلّقة**
>    (قائمة تراكمية في نهاية §9) — كل سطر غير مشطوب **يجب** تطبيقه في نافذة النشر.
> 2. **الهجرات المعلّقة:** بعد `P0-02` يوجد **Baseline PostgreSQL واحد**
>    (`20261114101737_InitialPostgresBaseline`)؛ راجع الحالة التفصيلية في القائمة
>    التراكمية بنهاية §9. لا هجرات `SQLite` في التشغيل بعد اليوم.
> 3. **⚠️ `Database:AutoMigrate=false` في الإنتاج** ⇒ التطبيق **يرفض الإقلاع** إن كانت الهجرات
>    غير مطبّقة على القاعدة الحية. **طبّق الهجرات قبل نشر النسخة، وإلا انقطاع إقلاع مقصود.**
> 4. **نسخة احتياطية + استعادة مجرَّبة قبل النافذة** — لا «نسخة لم تُجرَّب استعادتها ليست نسخة».
> 5. **بعد النشر**: فحص دخان (دخول + فتح `/alerts` + إنشاء تنبيه + تعليم قراءة + فتح تفاصيل
>    نص طويل 12,000 حرف + عدّاد الشارة + `/alerts/sent`).

## 0) التشغيل بكبسة زر (الأسهل)

انقر نقراً مزدوجاً على `start-app.bat` في جذر المشروع (أي في نفس المجلد الذي يحتوي `backend\` و`frontend\`):

1. يفتح نافذة «DocGen API» (الخلفية على `http://localhost:5199`) ونافذة «DocGen Frontend» (الواجهة على `http://localhost:5173`).
2. ينتظر ~15 ثانية ثم يفتح المتصفح تلقائياً على `http://localhost:5173`.
3. بعد التجربة انقر `stop-app.bat` لإيقاف الخدمتين.

> يتطلب `.NET SDK 10` و`Node.js 20+` في المسارات الافتراضية (`C:\Program Files\dotnet` و`C:\Program Files\nodejs`).
> يتطلب التشغيل أيضاً قاعدة `PostgreSQL` (ADR-0001) وسلسلة اتصال في `DATABASE_URL` أو
> `ConnectionStrings__DefaultConnection` قبل `start-app.bat`؛ بدونه يرفض الخادم الإقلاع عمدًا.
> يمكنك إيقاف التشغيل يدوياً أيضاً بالطريقة اليدوية في القسم 8.

## 1) المتطلبات

| الأداة | الإصدار | ملاحظة |
|--------|---------|--------|
| .NET SDK | 10.x | مطلوب للخلفية |
| Node.js | 20+ | مطلوب للواجهة |
| PostgreSQL | 16+ | مطلوب للتشغيل (ADR-0001) والاختبارات المتكاملة |

> ⚠️ في هذا الجهاز الأدوات ليست على `PATH`، لذا في كل نافذة PowerShell جديدة نفّذ أولاً:
> ```powershell
> $env:PATH="C:\Program Files\dotnet;C:\Program Files\nodejs;$env:PATH"
> ```

## 2) تشغيل الخلفية (API)

```powershell
cd "C:\Users\pc\Desktop\document_generator\working 3.8 32b\backend"
dotnet run --project src/DocGenerator.Api --urls http://localhost:5199
```

- يتطلب التشغيل قاعدة `PostgreSQL` (ADR-0001): اضبط `DATABASE_URL` أو
  `ConnectionStrings__DefaultConnection` قبل `dotnet run`؛ ثم تُطبَّق الهجرات (وفق
  `Database:AutoMigrate`) ويُبذر المستخدمون/الفروع في بيئة التطوير.
- يظهر نص مثل `Now listening on: http://localhost:5199` — اترك النافذة مفتوحة.

## 3) تشغيل الواجهة (Vite) — نافذة جديدة

```powershell
cd "C:\Users\pc\Desktop\document_generator\working 3.8 32b\frontend"
npm run dev
```

- تفتح على `http://localhost:5173` وتُمرر طلبات `/api` تلقائياً إلى الخلفية على المنفذ `5199`.

## 4) فتح المتصفح والتسجيل

افتح `http://localhost:5173` وسجّل الدخول. الحسابات المبذرة في `Development`: `admin`, `manager`, `head1`, `lawyer1`.

> كلمة سر البذر **عشوائية** وتُطبع في نافذة أوامر الخلفية عند إنشاء حسابات البذر أول مرة فقط:
> `[DbSeeder] Development accounts seeded. One-time password: <كلمة عشوائية>` (نتيجة RF-006/SEC-004 — لا كلمة عامة ثابتة).

| المستخدم | الدور | ماذا يفعل |
|----------|-------|-----------|
| `admin` | مشرف نظام | كل الصلاحيات + سجل التدقيق + نشاط المستخدمين |
| `manager` | مدير | قراءة كل المستندات، لا يُدخل ولا يحذف، سجل التدقيق |
| `head1` | رئيس قسم دمشق | يدخل ويعدّل ويحذف مستندات فرعه، يغيّر الحالة |
| `lawyer1` | محامي دمشق | يدخل ويعدّل **مستنداته فقط**، يغيّر حالتها |

## 5) سيناريوهات تجربة جاهزة

### أ) إدارة المستندات (كـ `lawyer1`)
- «مستند جديد» → املأ اسم المقترض ونوع العقد والمبلغ → حفظ.
- المستند يظهر في «المستندات» كمسودة.
- افتحه → «تغيير الحالة» → اختر «منفذ» أو «تريث» وأدخل بيانات البراءة/التريث.

### ب) الصلاحيات (كـ `head1`)
- جرّب الحذف → ينجح. ثم ادخل بنفسك كـ `manager` وجرّب الحذف → مرفوض.
- كـ `manager` حاول «مستند جديد» → رسالة «المدير لا يمكنه إدخال مستندات».

### ج) سجل التدقيق (كـ `admin` أو `manager`)
- من القائمة الجانبية «سجل التدقيق» → تشاهد كل الأحداث (`login`, `create`, `status`, `delete`...).
- استخدم فلتر المستخدم ونوع الحدث، وترقيم الصفحات في الأسفل.

### د) تغيير كلمة المرور
- من القائمة الجانبية «تغيير كلمة المرور» → غيّرها، ثم سجّل خروجاً وأعد الدخول بالجديدة.

### هـ) تحديد المحاولات (Rate Limit)
- من شاشة الدخول أدخل كلمة سر خاطئة 6 مرات → يظهر «محاولات دخول كثيرة جداً» (429) لمدة 5 دقائق.

## 6) تشغيل الاختبارات (اختياري)

الخلفية:

```powershell
cd "C:\Users\pc\Desktop\document_generator\working 3.8 32b\backend"
dotnet test DocGenerator.sln
```

النتيجة المتوقعة: ما يزيد على `3300` اختبار (نحو `930` وحدويًا سريعًا + الباقي تكاملي
عبر `TestDb`/`ApiFactory` بقاعدة اختبار معزولة — لن تلمس قاعدة التشغيل). الأرقام
تقريبية بتاريخ 2026-11-15 وتكبر مع كل ميزة.

> بوابة التسلسل: اختبارات وسيط الإثراء (`EnricherMiddlewareTests`) موسومة
> `Category=Sequential` لأنها تستبدل `Log.Logger` العام — عند أي فشل عابر فيها
> أعد التشغيل على خطوتين (الكل متوازيًا عدا الوسم، ثم الوسم وحده تسلسليًا):
>
> ```powershell
> dotnet test backend/DocGenerator.sln --filter "Category!=Sequential"
> dotnet test backend/tests/DocGenerator.Api.Tests --filter "Category=Sequential"
> ```

حلقة سريعة (وحدات فقط — ≈30 ثانية):

```powershell
dotnet test backend/tests/DocGenerator.Application.Tests --filter "Category=Unit"
dotnet test backend/tests/DocGenerator.Api.Tests --filter "Category=Unit"
```

> الاتفاقية (P1-07): الأصناف التي لا تلمس قاعدة/مضيف تحمل `Category=Unit`، وما عداها
> تكاملي ضمنيًا. `CI` لا يستخدم مرشّح فئات ويشغّل الكل، فلا تُستخدم هذه الحلقة بديلًا
> عن التحقق الكامل قبل `PR`. التفاصيل: `docs/audit/23-p1-07-fast-slow-20261115.md`.

الواجهة:

```powershell
cd "C:\Users\pc\Desktop\document_generator\working 3.8 32b\frontend"
npm test
```

النتيجة المتوقعة: ما يزيد على `1500` اختبار (Vitest + Testing Library) تغطي النماذج والصفحات والمنطق (الرقم تقريبي بتاريخ 2026-10-16).

### بروتوكول تسريع الجولات (محليًا — دون تخفيف بوابات `CI`)

- **أثناء التطوير:** استخدم مرشّحات مستهدفة (`--filter "FullyQualifiedName~…"`) ثم شغّل
  المصفوفة الكاملة **مرة واحدة** قبل `PR`، لا مع كل تعديل.
- **حسب المنطقة المتغيرة:**
  - `frontend/` فقط ⇒ `oxlint` + `tsc -b` + `vitest` + `build`؛ لا تُعد مصفوفة الخلفية
    الثقيلة محليًا (‏`CI` يشغّلها على الـ`PR`).
  - `backend/` فقط ⇒ `build -warnaserror` + `format` + `Architecture` + الاختبارات
    المستهدفة؛ ثم المصفوفة الكاملة (‏`Application` ثم `Api` تسلسليًا) قبل `PR`.
  - `docs/` فقط ⇒ الحراس الخفيفة (`subhead`/`determinism`/`migration-*`/`secrets`).
- **PR واحد لكل بند خريطة**، وليس لكل نوع/ملف؛ إحالات الأنواع المتشابهة تُدمج في PR واحد
  (مثل `P6-06`) لتفادي تكرار انتظار `backend-postgres` (‏10–20 دقيقة لكل جولة).
- `CI` يبقى الحكم النهائي: البوابات الثماني مطلوبة كاملة قبل الدمج، ولا يُستبدل أي فحص
  محلي بها.

## 6.1) منصة قياس الأداء (PostgreSQL/Release — P3-01)

لا تُستخدم أزمنة `SQLite` أو بناء `Debug` كحكم إنتاجي. منصة القياس المستقلة في
`backend/tools/DocGenerator.Benchmarks` تنشئ قاعدة `PostgreSQL` معزولة، تُهاجرها بهجرات EF
الحقيقية، تبذرها حتميًا، تثبّت الإحصاءات بـ`VACUUM (ANALYZE)`، ثم تقيس الاستعلامات الساخنة
بعد إحماء وتلتقط `EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)`:

```powershell
$env:DOCGEN_BENCH_POSTGRES = "Host=127.0.0.1;Port=55432;Database=postgres;Username=postgres"
dotnet run -c Release --project backend/tools/DocGenerator.Benchmarks -- --scale 10000 --iterations 20 --warmup 5
dotnet run -c Release --project backend/tools/DocGenerator.Benchmarks -- --scale 50000 --iterations 20 --warmup 5
dotnet run -c Release --project backend/tools/DocGenerator.Benchmarks -- --self-test
```

- كل تشغيل ينشئ قاعدة باسم مؤقت ويسقطها في النهاية؛ `--keep-database` يبقيها للتشخيص.
- تُفحص `pg_stat_statements` فعليًا؛ إن غابت تُسجَّل الحالة صراحةً في التقرير ولا تُختلق أرقام.
- النتائج تُكتب في `docs/audit/measurements/<YYYYMMDD>-p3-01-<scale>.{json,md}`.
- **الاحتفاظ:** خط أساس واحد لكل `(task, scale)`؛ إعادات التشغيل إلى `%TEMP%`/`artifacts`،
  لا إلى المستودع. لا تُشغّل البذر على بيانات إنتاج (الأثر يحفظ قيم معاملات `EXPLAIN`).
  التفاصيل: `docs/audit/measurements/README.md`.
- المرجع: `docs/audit/81-p3-01-measurement-harness-20261121.md` و`P3-01` في الخريطة.

## 7) Swagger (توثيق API)

الخلفية شغّالة → افتح `http://localhost:5199/swagger` في المتصفح لاستعراض/تجربة كل نقاط النهاية
(يتطلب زر `Authorize` بإدخال التوكن). مغلق خارج بيئة التطوير ما لم تُفعّل `Swagger:Enabled`.

## 8) الإيقاف

- **الأسهل:** انقر `stop-app.bat` (يوقف الخدمتين على المنفذين `5199` و`5173`).
- أو يدوياً:
  - أوقف الواجهة: اضغط `Ctrl+C` في نافذة Vite.
  - أوقف الخلفية: اضغط `Ctrl+C` في نافذة `dotnet run`.

## 9) ملاحظات الإنتاج

- **PostgreSQL فقط (ADR-0001)**: اضبط `DATABASE_URL` (بصيغة `postgres://`) أو
  `ConnectionStrings__DefaultConnection` (بصيغة Npgsql). لا راية `Database:UsePostgres` ولا
  `Database:AllowSqliteInProduction` بعد الآن؛ بلا سلسلة صالحة يرفض التطبيق الإقلاع عمدًا.
  `DATABASE_URL` فارغة تُعامَل كغائبة.
- عيّن `Jwt:Secret` قوياً (إلزامي خارج بيئة التطوير).
- الإقلاع المتزامن لنسخ عدة على `Postgres` يعتمد قفل الهجرات المدمج في `EF Core` — يمنع التسابق على
  الهجرات دون قفل استشاري مخصص، لكنه لا يغني عن النسخة الاحتياطية قبل النشر (الهجرة نفسها قد تسقط).
- `Swagger:Enabled` مغلق افتراضياً خارج التطوير؛ فعّله صراحةً عند الحاجة.
- `RateLimiting:MaxLoginAttempts` / `RateLimiting:WindowMinutes` — إعدادات تحديد محاولات الدخول
  (مخزّنة في جدول `LoginAttempts` لتكون مشتركة بين عقد النشر).
- **جرد كلمات المرور قبل النشر (`M-9`/`F-4`):** بعد تطبيق الهجرات وقبل تشغيل النسخة، شغّل على
  قاعدة الهدف الاستعلام المصنَّف في
  `docs/audit/20261209-independent-review-wave1-addendum2.md §1` وسجّل نتيجته المؤرخة.
  **الإصلاح الإلزامي يقتصر على** `unsalted_sha256` (64 hex بلا ملح) + `malformed_v1` + القيم
  الفارغة/الغريبة (إعادة تعيين كلمة المرور أو تعطيل الحساب)؛ أما `werkzeug_salted`
  و`legacy_salt_hex` فتُقبل وتُرقّى إلى `$docgen$v1$` عند أول دخول ناجح **بلا إجراء**، و
  `non_canonical_total` جرد عام لا يُستخدم معيار تعطيل. (على مشاريع `Supabase` المجانية قد
  يرفع المضيف المباشر `db.*.supabase.co` سجل `AAAA` فقط؛ يُنفَّذ الفحص عبر اتصال `pooler`.)
- `Logging:File` — مجلد `logs/` (تحت جذر الخلفية `backend/src/DocGenerator.Api/`) **يجب أن يكون قابلًا للكتابة
  على المضيف**، وإلا تعذّر إنشاء ملف السجل اليومي (`logs/logs-YYYYMMDD.txt`) وبقيت الأخطاء على `stdout`
  فقط. في الحاويات ثبّت المجلد عبر `mount`/`volume`، أو غيّر `Logging:File:Path` إلى مسار قابل للكتابة
  (الاحتفاظ 60 يومًا بقرار المالك 2026-10-16، وبحد 50MB للملف عبر `RetainedDays` / `FileSizeLimitBytes`). المجلد مُتجاهَل في `git`
  (`backend/src/DocGenerator.Api/.gitignore`) فلا يُرفع مع الكود — أنشئه بأذونات كتابة عند النشر.
- `Database:AutoMigrate` — **مغلق افتراضيًا** (`false`) في `appsettings.json` (قاعدة الإنتاج) ومفتوح
  (`true`) في `appsettings.Development.json` (تطوير/اختبار). مع الإغلاق **لا يطبّق التطبيق الهجرات عند
  الإقلاع**، بل يتحقق من مطابقة المخطط لنسخة التطبيق: فإن وُجدت هجرات معلّقة **يرفض الإقلاع** برسالة
  تحمل أوامر التطبيق (§ «تطبيق هجرات قاعدة البيانات عند النشر» أدناه). فالتطبيق الصريح يسبق تشغيل النسخة.
  - **الترتيب الإلزامي في النافذة:** (1) نسخة احتياطية + استعادة مجرَّبة، (2) تطبيق الهجرات على القاعدة
    الحية، (3) التحقق من `__EFMigrationsHistory`، (4) **ثم** تشغيل النسخة الجديدة. تطبيق النسخة قبل
    الهجرات = رفض إقلاع مقصود (لا «no such column» عند أول طلب).
  - هجرات `SQLite` أُزيلت نهائيًا في `P0-02`؛ لا تُطبَّق على أي قاعدة تشغيل. المرجع الوحيد
    للإنتاج هو سياق `DocGeneratorPostgresDbContext` + `InitialPostgresBaseline`.
- **Runtime المضيف (بند إصدار 2026-12-14):** نصيحة `GHSA-jhxf-6qff-p2jg` تشمل
  `Microsoft.NETCore.App.Runtime.*`/`System.Text.Json` في runtime 10.0.x المتأثر. **قبل النشر**
  تأكد أن runtime المضيف **10.0.16+** (أو 11.0.1+)؛ الحزمة `Microsoft.Bcl.Cryptography` ثُبّتت
  على 10.0.16 في المستودع، لكن ترقية runtime مسؤولية المضيف. الدليل: `docs/REVIEW_DEBT.md`.
- `Database:RetryMaxCount` / `RetryMaxDelaySeconds` — **معطّلة افتراضيًا** (`0`). بعد `P0-03`
  لا تُفعّل الإعادة إلا للعمليات التي تستخدم
  `ITransactionRunner.RunAsync(..., retryable: true)` ومعها `IUnitOfWorkFactory`
  (نطاق DI جديد لكل محاولة). `SaveChanges` داخل معاملة نشطة **لا يُعاد** حتى مع التفعيل.
- `Database:Pool` — **`P3-09`**: حدود مجمّع `Npgsql`، تُطبَّق **كافتراضات فقط**
  (أي مفتاح مذكور صراحةً في سلسلة الاتصال يتقدم عليها):
  - `MaxPoolSize=20` · `MinPoolSize=0` · `ConnectionTimeoutSeconds=15` ·
    `CommandTimeoutSeconds=30` · `IdleLifetimeSeconds=300` · `HealthCheckTimeoutSeconds=5`.
  - **معادلة التوسع الأفقي:** `MaxPoolSize × عدد النسخ` + هامش للإدارة/الهجرات يجب أن يبقى
    داخل حد اتصالات `Postgres` (Supabase/Render). مثال: نسختان × 20 = 40 اتصالًا.
  - `HealthCheckTimeoutSeconds` يقيّد `/readyz` كي لا ينتظر اتصالًا من مجمّع مستنزف
    حتى مهلة الاتصال الكاملة؛ تجاوزه = `Unhealthy` بلا تفاصيل داخلية.
  - القيم خارج الحدود ترفض الإقلاع برسالة تسمّي المفتاح (`validate` في `DatabasePoolOptions`).

### اقتران نشر `PR-4` + `PR-5` (تنبيهات — إلزامي)

- **حالة الزوج (2026-11-02):** `#54` = `97a4a93` و`#55` = `4e421f4` **مدموجان ومنشوران حيًّا** على `Render`
  (`Supabase`/`PostgreSQL`)؛ والنشر تلقائي على `master` بصورة واحدة ⇒ لا نافذة اقتران ولا خطوة `dotnet ef`
  (الحيّ `PG` على 63 هجرة). `PR‑5b` (`#58` = `db7aefd`) منشور كذلك. دخان §د‑4 هو المتبقي.
- **`PR-4` لا يُنشر وحده** (ولا يُدمج قبل جهوزية `PR-5`): القوائم تحوّلت إلى
  `PagedResult<HeadAlertSummaryDto>`، والواجهة المنشورة (`Dashboard`/`AccountPage`/`DelegationActivityStrip`)
  ما تزال تتوقع **مصفوفة** — فالنشر المنفرد يعني قوائم فارغة ونصوصًا مفقودة **بصمت**
  (`docs/HEAD_ALERTS_RESTRUCTURE_PLAN.md` §15).
- **الترتيب المعتمد (`D10=atomic` — قرار المالك 2026-10-31):** نشر واحد متزامن (الخلفية ثم الواجهة
  فورًا داخل النافذة نفسها)؛ **وحدة التراجع = الزوج**، فتراجع أحدهما وحده يكسر القائمة أو النص.
  - (مرجعي فقط إن غُيّر القرار إلى `normalizer`: الواجهة أولًا تقبل الشكلين، ثم الخلفية، والتراجع بالعكس.)
- **لا هجرات في الزوج:** لا خطوة `dotnet ef database update` إضافية، وقائمة «هجرات بانتظار التطبيق» أدناه
  تبقى كما هي (`SQLite` 4 معلّقة، `PostgreSQL` 63/صفر).
- **فحص دخاني بعد النافذة (إلزامي):**
  - `GET /alerts` و`/alerts/sent` و`/alerts/by-delegation/{id}` → `{items,page,perPage,totalCount,totalPages}`.
  - `POST /alerts` → `201` بجسم ملخص + `Location`.
  - `PATCH /alerts/{id}/read` → `204` بلا جسم.
  - شارة غير المقروء: **`?scope=user` لكل الأدوار** («غير المقروء لي») — في لوحة التحكم وصفحة
    الحساب وصفحة `/alerts` **معًا** (رقم واحد)، وليست مجموع الصفحة المعروضة. (حُسم 2026‑11‑02:
    `received` للرئيس/الشعبة كان تجميعيًا فيبقى رقمًا بعد قراءة صاحب الحساب لكل تنبيهاته.)
    **ومنذ `PR‑6a`:** `?scope=received` → `400` برسالة عربية («قيمة scope غير صالحة — استخدم user»)
    — لا 500 ولا سقوط صامت إلى `user`، ولا هجرة مرافقة.
  - قائمة أطول من 100: زر «تحميل المزيد» يجلب الصفحة التالية ويُلحقها بلا تكرار، ويختفي عند
    اكتمال التحميل؛ وفشل الجلب يعرض «إعادة المحاولة» (لا شاشة بلا مخرج) ويُبقي المعروض،
    وإعادة التحميل بعد إصدار تنبيه لا تُفرغ القائمة أثناء الجلب.
  - إزاحة الترقيم (تنبيه جديد يُدرج بين تحميل صفحتين): لا تتكرر الطلبات بلا نهاية — يظهر
    «تغيّرت القائمة أثناء التصفّح فتعذّر تحميل البقية» مع زر «تحديث» يعيد من الصفحة الأولى،
    ويختفي «تحميل المزيد» (لا وعد ترقيم لا يُغلق ولا صفحات فارغة متتالية).
  - رئيس/شعبة بلا فرع: حالة صريحة («حسابك غير مرتبط بفرع…») بلا طلبات تنبيهات ولا `403` متوقع.
  - **تعليم المقروء للرئيس/الشعبة:** زر «تمت القراءة» في تبويب «مستلمة» يُنقص شارة `user`
    وعدّاد الصف بمقدار واحد لكلٍّ (تنبيهات نطاق `head` تُستلَم فعلًا)، ولا يظهر في «مرسلة».
  - **فشل العقد يُعلَن لا يُبتلع:** جسم قائمة لا يطابق `{items,page,perPage,totalCount}` (ومنها
    المصفوفة القديمة) يعطي لافتة خطأ عربية صريحة + «إعادة المحاولة» في اللوحة وشريط الإنابة —
    لا «لا توجد تنبيهات» كاذبة ولا اختفاءً صامتًا (حارس `readAlertsPage`).
  - `GET /alerts/{id}` يعيد `message` كاملًا، والقوائم لا تحمله.
  - أي فشل ⇒ تراجع للزوج، أو للواجهة أولًا في وضع `normalizer`.

### قائمة النشر الملزمة (بوابات — صالحة لأي مضيف)

> المضيف النهائي مجهول بعد؛ `render.yaml` هدف مرجعي لا قيد. أي مضيف يُقبل إن حقق الشروط الأربعة: (1) قاعدة `Postgres` مدارة، (2) نسخ يومي + استعادة مختبَرة (§ النسخ أدناه)، (3) `TLS` كامل للتطبيق والقاعدة، (4) أسرار بيئية (`Jwt__Secret` + `Bootstrap__AdminPassword`) لا في المستودع أبدًا.

- **قبل النافذة**: نسخة احتياطية + تسجيل الهجرات المطبقة حيًا (`SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;`) + فحص `Postgres` قبل النشر (§ أدناه) + استعلامات الكشف المطلوبة للهجرات ذات ⚠️ (§ القائمة التراكمية).
- **أثناء النافذة**: تطبيق السياق الوحيد `DocGeneratorPostgresDbContext` (`database update` واحد — § أعلاه) + فحص الانحراف باتصال قراءة فقط (مقارنة سجل `__EFMigrationsHistory` الحي مع هجرات الحزمة — أي فرق = إيقاف وتحقيق قبل المتابعة).
- **بعد النافذة (فحص دخاني)**: دخول + بحث + فتح تفاصيل + توليد + `GET /healthz` — أي فشل = تراجع للنسخة.
- **التراجع**: استعادة النسخة حصرًا (لا `Down` على الحي — § سلامة التراجع).

### إعدادات الحماية للمخدّم الخاص (خطة `docs/SECURITY_PLAN.md`)

- **`P2-03`/`M-5` — لا إقلاع خارج `Development` بوضع ناقص:** أي بيئة غير
  `ASPNETCORE_ENVIRONMENT=Development` (`Production` أو `Staging` أو `Prod`…) ترفض الخدمة
  الإقلاع (fail-closed) حتى تُضبط **كلها** — تسمية البيئة وحدها لم تعد تُعفيها:
  - `AllowedHosts` صريح بلا `*` (مثال `docgen.gov.sy;127.0.0.1`)؛
  - `Security__HstsEnabled=true` و`Security__HttpsRedirectionEnabled=true`؛
  - `Security__CspReportOnly=false` (فرض `CSP` لا مراقبتها)؛
  - `Swagger__Enabled=false`؛
  - **إما** `Security__KnownProxies__0=<IP/CIDR صالح>` (يُرفض `0.0.0.0/0` و`::/0` والإدخال غير الصالح)
    **أو** `Security__TlsTerminatedByApp=true` إذا أنهى `Kestrel` الـ`TLS` بنفسه.
  الرسالة تجمع كل المفاتيح الناقصة مرة واحدة. الحارس: `SecurityProductionPosture`
  (`SecurityProductionPostureTests` + `ProductionPostureIntegrationTests` + `CspProductionIntegrationTests`).
  **قبل ترقية نسخة تحمل هذا الحارس، اضبط هذه المتغيّرات في لوحة المضيف، وإلا لن تقلع الخدمة.**
- `Security:KnownProxies` — **إلزامي على المخدّم الخاص**: عناوين `IP` البروكسي العكسي (`nginx`/`Traefik`)
  أو نطاقات `CIDR` ضيقة حصرًا (مثال `["10.0.0.5"]` أو `["10.0.0.0/31"]`)؛ **لا تُستخدم نطاقات واسعة**
  كـ`/8` لأن أي مضيف فيها يستطيع تزوير `X-Forwarded-For`. بدونها يُرى كل الزوار بعنوان البروكسي
  فينهار مفتاح تحديد محاولات الدخول (`IP:user`) وتُشوَّه سجلات التدقيق.
  - **مغلقة افتراضيًا فعليًا (`H-02`)**: بلا وكيل معلَن تُصفَّر قوائم الثقة وتُعطَّل معالجة
    `X-Forwarded-*` كليًا (`ForwardedHeaders.None`) — بما فيها افتراضيات الإطار (`::1` و`127.0.0.0/8`)
    التي كانت تجعل أي عملية محلية قادرة على تزوير `X-Forwarded-For`.
    ⚠️ **لا تكتب `[]` وتظنّها مغلقة**: قائمتا ثقة فارغتان بلا تعطيل صريح تعنيان عند الإطار
    «ثق بكل المصادر» — وهذا سبب اعتماد `None` في الكود، فلا تُعِد المنطق يدويًا في وكيل خارجي.
  - **إعداد الوكيل إلزامي أيضًا**: `proxy_set_header X-Forwarded-For $remote_addr;` (لا
    `$http_x_forwarded_for` الذي يمرّر قيمة العميل كما هي ⇒ تزوير مباشر)، مع `X-Forwarded-Proto`.
- `Security:AllowDevelopmentEnvironment` — **`false` افتراضيًا (`H-02`)**: تشغيل `Development` يُعطّل
  تطهير رسائل الاستثناء ويُفعّل الترحيل التلقائي و`Swagger` و`CORS` المحلي ويجعل كوكي `CSRF` بلا
  `Secure`، فترفض الخدمة الإقلاع بلا راية صريحة. تُضبط محليًا من `launchSettings.json` أو
  `dotnet user-secrets` فقط — **ولا تُضبط في `appsettings*.json` ولا في متغيّرات بيئة الخادم**.
  (استثناء مقصود: `dotnet ef` زمن التصميم يبني المضيف بلا راية فلا يحتاجها محليًا.)
- `Security:HstsEnabled` / `Security:HttpsRedirectionEnabled` — `false` افتراضيًا (لـ `Render` التجريبي
  الذي يتولى `TLS`)، و`true` على المخدّم الخاص **بعد التأكد من `HTTPS` الكامل**.
  - **خلف وكيل ينهي `TLS`:** `UseHsts` لا يرسل الترويسة إلا إذا كان `Request.IsHttps=true`، وهذا لا
    يتحقق إلا بـ`X-Forwarded-Proto` من وكيل **معلَن** في `Security:KnownProxies` (انظر بند الوكيل
    أعلاه). بلا ذلك يعمل `HTTPS` للمستخدم بينما **`HSTS` غائب صامتًا** — افحصه بعد النشر بالأمر أدناه.
- `Security:HstsMaxAgeDays` — مدة `HSTS` بالأيام، `365` افتراضيًا. القيمة غير الموجبة أو التي تتجاوز
  السقف `3650` يومًا (عشر سنوات) ترفض الإقلاع برسالة تسمّي المفتاح (بدل ترويسة لا يعمل بها المتصفح
  أو فيض في `TimeSpan`).
- `Security:HstsIncludeSubDomains` — `false` افتراضيًا، و**راية صريحة**: الترويسة تفرض `HTTPS` على
  كل النطاقات الفرعية، فأي نطاق فرعي يخدم عبر `HTTP` فقط ينكسر فورًا. يُفعَّل بعد تأكيد `HTTPS`
  الكامل لكل النطاقات الفرعية. **يُفرَض `true` تلقائيًا عند `HstsPreload=true`** لأن قوائم المتصفحات
  لا تقبل `preload` بدونه.
- `Security:HstsPreload` — `false` افتراضيًا، و**مستقل عن `HstsEnabled` عمدًا**: إدراج النطاق في قوائم
  `preload` المدمجة التزام شبه دائم (إزالته تستغرق أشهرًا)، فلا يُفعَّل إلا على النطاق النهائي بعد سنة
  من `HTTPS` كامل. يرفض الإقلاع إن فُعّل بلا `HstsEnabled` أو مع `HstsMaxAgeDays < 365` (متطلب
  المتصفحات). **`preload` إشارة أهلية لا إدراج تلقائي**: بعد النشر يجب تقديم النطاق يدويًا في
  `https://hstspreload.org` وقبول مراجعته، وإلا بقيت الترويسة بلا أثر في القوائم المدمجة.
  الرمز: `HstsSetup.Validate`/`Configure`، والحراس: `HstsSetupTests` + `HstsHeaderTests`
  + `HstsProductionIntegrationTests`.
- `Security:CspReportOnly` — `true` افتراضيًا (وضع المراقبة على التجريبي)، و`false` على المخدّم الخاص
  بعد جولة اختبار واحدة لفرض `Content-Security-Policy`. **منذ `P2-03` صار `false` إلزاميًا في
  `Production`** (رفض إقلاع)، فالبروفة أدناه تُنفَّذ في `staging` قبل الترقية.
  - **`upgrade-insecure-requests` أُزيلت من السياسة نهائيًا (`W0-CSP`)**: على خادم يخدم عبر `HTTP`
    (حالة النقل الأولى على الشبكة الداخلية) تُحوِّل المتصفحات كل أصول الصفحة إلى `https` فتفشل ⇒
    **صفحة بيضاء**. تحديث البروتوكول مسؤولية `HSTS`/`HttpsRedirection` صراحةً. لا تُعِدها عند تعديل
    `SecurityHeadersMiddleware` (الحارس: `SecurityHeadersMiddlewareTests.Csp_DoesNotUpgradeInsecureRequests`).
  - **حارس بناء `CSP`:** `cd frontend && npm run build && npm run guard` — يفشل عند أي
    سكربت/معالج حدث مضمّن، أو أصل خارجي في وسوم الموارد أو في `CSS` (`url(...)`/`@import`)،
    أو `eval`/`Function`/`WebAssembly` في حزم `dist`، أو مرجع `/assets/...` غير موجود
    (بعلامات تنصيص مفردة أو مزدوجة). يعمل في وظيفة `frontend` بـ`CI` بعد البناء **وفي مرحلة
    بناء `Dockerfile`**، فلا تُكتشف المخالفة أول مرة في متصفح المستخدم.
  - **بروفة إلزامية قبل الفرض** (بيئة `Production` حقيقية لا `Vite`): افتح الصفحات الرئيسية
    وسجّل أي مخالفة في وحدة تحكم المتصفح، ثم مرّ على المسارات التي تعتمد أصولًا ديناميكية:
    1. **تنزيل `Word`/`Excel`**: ملف `.docx` وملف `.xlsx` فعليان (المسار `blob:` + رابط تنزيل) —
       لا حجب `blob:` في `default-src`.
    2. **معاينة الصور**: صورة مرفوعة (`img-src 'self' data: blob:`) وظهورها كاملًا.
    3. **المحرر الغني**: كتابة نص منسّق (عريض/ألوان) ثم حفظه وإعادة عرضه (`span[style]` مع
       `style-src 'unsafe-inline'`).
    4. **الطباعة**: `Ctrl+P` على ملف طويل — بلا عناصر مقطوعة أو أنماط مفقودة.
    5. **روابط `SPA` العميقة**: فتح `/documents/<id>` مباشرة وتحديث الصفحة (`MapFallbackToFile`)
       ثم مسار غير موجود للتأكد من صفحة `404` لا صفحة بيضاء.
    الاختبار `CspProductionIntegrationTests` يثبت أن الترويسة المفروضة تصل مع مستند
    `index.html` فعلًا، لكنه لا يغني عن هذه الجولة السلوكية.
- `Security:CspReportUri` — **المسار المدمج `/api/csp-report` حرفيًا فقط**، أو فارغ لتعطيل
  الجمع. أي قيمة أخرى (رابط مطلق، `//host`, مسار مختلف، مسافة/محارف مكسرة) **تمنع الإقلاع**
  برسالة تسمّي المفتاح (`CspSetup.Validate`)، لأن قبول مسار غير جامع يعني فقدان التقارير
  بصمت أو توجيهها إلى مسار حساس.
  - **جامع جاهز على الأصل نفسه:** `POST /api/csp-report` يستقبل `application/csp-report`
    (القديم) و`application/reports+json` (الحديث)، بحد حجم `16KB` وحد
    `RateLimiting:CspReportPerMinute` (60 افتراضيًا) لكل `IP`، ويُرجع `204`.
    عند ضبطه تُضاف `report-uri` (احتياط) و`report-to csp` مع ترويسة
    `Reporting-Endpoints: csp="/api/csp-report"` **و**`Report-To` القديمة (JSON) للمتصفحات
    الأقدم. النقطة عامة بلا مصادقة/CSRF عمدًا (المتصفح يرسل التقرير تلقائيًا)، فلا تضعها
    خلف بوابة دخول.
  - **السجل:** سطر ملخص واحد لكل طلب (`Count`/`Truncated`/أول 5 توجيهات/أول عيّنة) بدل
    سطر لكل تقرير؛ العناوين تُجرَّد من الاستعلام/المقطع، ولا تُسجَّل الحمولة الخام.
  - `report-to` يتطلب سياقًا آمنًا (`HTTPS`)؛ على `HTTP` الداخلي يبقى `report-uri` هو
    المسار الفعلي (غير مشفّر — البيانات لا تحمل أسرارًا لكنها تحمل مسارات الصفحات).
  - الحارس: `SecurityHeadersMiddlewareTests.ReportUri_*` + `CspSetupTests` +
    `CspReportEndpointTests` + `CspProductionIntegrationTests`.
- `AllowedHosts` — `*` للتطوير فقط؛ على الإنتاج النطاق الحقيقي حصرًا **مع عنوان الوكيل/الموازن**:
  مثال `"docgen.gov.sy;127.0.0.1;10.0.0.5"`. فلتر المضيف يردّ `400` لأي `Host` آخر، وفحص الصحة يصل
  عادةً بـ`Host: 127.0.0.1:8080` — وقد تحقّقنا باختبار أن **إدراج العنوان وحده يطابق `IP:port`**،
  أما إدراج النطاق وحده فيُسقط فحص الصحة ويُعلن الموازن الخادم ميتًا. الاختبارات الحارسة:
  `AllowedHostsIntegrationTests` (مُدرج ⇒ 200، `IP:port` ⇒ 200، غريب ⇒ 400) — شغّلها بعد أي تعديل هنا.
- `Jwt:Secret` — 32 بايت (256 بت) حدًا أدنى، ويُرفض الإقلاع بدونه؛ دوّر `Jwt__Secret` وسلسلة `Postgres`
  دوريًا ولا تُخزَّن في المستودع أبدًا.
- `RateLimiting` — الحدود العامة (`general-anon` لكل `IP` و`general-auth` لكل مستخدم و`expensive`
  للتصدير/الإحصاءات) تُضبط من `appsettings.json` بلا إعادة بناء، وتُراقب الردود `429` بعد النشر
  لضبط القيم على الاستخدام الحقيقي. `csp-report` لكل `IP` حدود مستقلة (`CspReportPerMinute`،
  افتراضي `60`) لحماية جامع تقارير `CSP` العام.
- `Cache-Control` — ردود `/api/**` تحمل `no-store` تلقائيًا (`H-03`) فلا تُخزَّن بيانات ما بعد
  المصادقة في متصفح مشترك ولا في وسيط تخزين أمامي. تحقُّق ما بعد النشر:
  `curl -sI https://<host>/api/meta/current-year | grep -i cache-control` ⇒ `no-store`.
- `CSP` — تحقُّق ما بعد الفرض (`CspReportOnly=false`): `curl -sI https://<host>/ | grep -i '^content-security-policy'`
  ⇒ ترويسة `Content-Security-Policy` (لا `Report-Only`) **بلا** `upgrade-insecure-requests`، ومعها
  `script-src 'self'`. وإن ظهرت صفحة بيضاء بعد الفرض فالسبب المعتاد أصل خارجي أو سكربت مضمّن —
  شغّل `cd frontend && npm run guard` بعد البناء لالتقاطه قبل النشر.
- `HSTS` — تحقُّق ما بعد التفعيل على المخدّم الخاص (بعد التأكد أن `KnownProxies` يمرّر
  `X-Forwarded-Proto`): `curl -sI https://<host>/ | grep -i '^strict-transport-security'`
  ⇒ `max-age=<HstsMaxAgeDays*86400>` مع `includeSubDomains` فقط إن فُعّلت رايته (أو مع `preload`)،
  و`preload` فقط إن فُعّل صراحةً. **غياب الترويسة مع نجاح `HTTPS` يعني أن الوكيل غير موثوق أو لا
  يمرّر `X-Forwarded-Proto`** — راجع `Security:KnownProxies` أولًا، ثم أعد الاختبار.

### تطبيق هجرات قاعدة البيانات عند النشر (إلزامي)

- **حالة البيئة الحيّة (2026-12-24):** migrations `Supabase` المطبّقة = **18 صفًّا**
  (آخرها `20261224095817_AddAssetMovableDescription`)، و**0 هجرة معلّقة**
  (`dotnet ef migrations list` بلا `Pending`؛ `migration-history-check`: الملفات 18،
  المطبَّق 18، المعلّق 0). أمر التطبيق (لأي بيئة أخرى): `dotnet ef database update
  --context DocGeneratorPostgresDbContext` فقط.
  الدليل: `docs/audit/485-migration18-applied-supabase-20261224.md` (والدليل التاريخي
  للهجرة 17: `docs/audit/484-migration17-applied-supabase-20261224.md`).
  حالة بيئة `Render` التجريبية المؤرخة 2026-11-30 (10 صفوف) وملاحظة 14 صفًّا المؤرخة
  2026-12-07 **تاريخيتان** ولا تُستخدمان معيارًا حاليًا.
- **تحديث 2026-12-23 (مطبَّق):** `AddPrecautionarySeizureFields` (نوع السند «احتياطي»
  وقرار الحجز الاحتياطي: عمودان `PrecautionaryType`/`PrecautionaryExecutionDate` على
  `Documents` + قيود `CHECK` + إعادة إنشاء `CK_Documents_ExecStatus` ليشمل «منفذ»).
  **طُبّقت على بيئة `Supabase` الحية 2026-12-23** بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط ⇒
  `__EFMigrationsHistory` = **16 صفًّا، 0 معلّقة**.
- **تحديث 2026-12-24 (مطبَّق):** هجرة `AddLawsuitBaseNumber` (عمود `LawsuitBaseNumber`
  varchar(100) قابل للفراغ على `Documents` + قيد `CHECK` يربطه بنوع السند «احتياطي»).
  **طُبّقت على بيئة `Supabase` الحية 2026-12-24** بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط ⇒
  `__EFMigrationsHistory` = **17 صفًّا، 0 معلّقة** (تحقق `migration-history-check`:
  الملفات 17، المطبَّق 17، المعلّق 0).
- **تحديث 2026-12-24 (مطبَّق — هجرة 18):** هجرة `AddAssetMovableDescription` (عمود
  `MovableDescription` varchar(1000) قابل للفراغ على `Assets` لنوع «منقولات أخرى»؛ إضافية
  وآمنة). **طُبّقت على بيئة `Supabase` الحية 2026-12-24** بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** ⇒
  `__EFMigrationsHistory` = **18 صفًّا، 0 معلّقة** (`migration-history-check`: الملفات 18،
  المطبَّق 18، المعلّق 0).
- **تحديث 2026-12-14/15:** أُضيفت هجرة `AddDocumentStatusHistory` (جدول سجل حالات الملف) ثم
  طُبّقت على `Supabase` الحية **2026-12-15** بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط ⇒ الحد المطلوب
  وقتها **15 صفًّا، 0 معلّقة**. جدول `DocumentStatusHistory` موجود (0 صفوف) و`Documents` بقي 29 صفًّا.
- **قائمة التحقق التشغيلية:** استخدم خطوات «أثناء نافذة نشر خاضعة للتحكم» أدناه
  (النسخة الاحتياطية ← `database update` ← التحقق: **18 صفًّا** بعد هجرة `AddAssetMovableDescription` المطبّقة على بيئة Supabase الحية 2026-12-24 — بلا تثبيت عدد جداول قديم).
  ملف `docs/runbooks/release-window-pending-migrations.md` **لقطة تاريخية** لنافذة
  `P0-04 → W8b`؛ أرقامه (10 صفوف/52 جدولًا) تخصّ تلك النافذة ولا تصلح معيار تحقق حاليًا.
- بعد `P0-02` يوجد **Baseline واحد** (`20261114101737_InitialPostgresBaseline`). أي
  تغيير لاحق يضيف هجرة جديدة (`dotnet ef migrations add ...`) **لا يصل تلقائيًا** إلى
  القواعد الموجودة؛ الكود الجديد وحده لا يكفي.
- أثناء نافذة نشر خاضعة للتحكم (من مجلد `backend\`):
  1. نسخة احتياطية + استعادة مجرَّبة.
  2. `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  3. تحقق: `__EFMigrationsHistory` = **18 صفًّا** (آخرها `AddAssetMovableDescription` بعد تطبيق الهجرة المعلّقة)،
     والجداول/المشغّلات وفق آخر هجرة (لا تُثبّت عددًا قديمًا)، والمشغّلات الأربعة على
     `AuditLogs`/`DocumentFieldChanges` موجودة، والفهرس `IX_Documents_CreatedAt_Id` موجود.
  4. **ثم** شغّل النسخة الجديدة (`Database:AutoMigrate=false` يرفض الإقلاع إن كان
     المخطط ناقصًا).
  5. **بعد نشر الكاتب وقبل تفعيل الوضع التاريخي للإحصاءات:** شغّل أداة التعبئة والتحقق
     حسب `docs/runbooks/statistics-backfill.md` (محاكاة جافة ← `--apply` ← تحقق
     `failedDocuments = 0` للفترة الجديدة ← `Statistics__HistoricalMode=true`).
- **تحقق آلي من تاريخ الهجرات (`P7-02b`):** بعد تطبيق الهجرات على القاعدة المستهدفة، شغّل:
  ```powershell
  $env:DOCGEN_MIGRATION_CONNECTION="Host=...;Port=...;Database=...;Username=...;Password=..."
  node scripts/migration-history-check.mjs
  ```
  يفشل عند أي هجرة معلّقة (`Pending`)، أو ملف بلا صف في `__EFMigrationsHistory`، أو صف
  بلا ملف. يُشغَّل في `CI` داخل `backend-postgres` بعد الاختبارات (قاعدة `docgen_test`)،
  ويكمل `migration-watchlist-guard` (الذي يتحقق من التوثيق فقط).
- تتصل أوامر التصميم بسلسلة `PostgreSQL` من `POSTGRES_CONNECTION` (يقرأها
  `PostgresDbContextFactory` حصرًا)؛ أما التشغيل فيقرأ `DATABASE_URL` أو
  `ConnectionStrings__DefaultConnection`. إن لم يكن `dotnet-ef` مثبتًا عالميًا:
  `dotnet tool install --global dotnet-ef`.
- **لا تُشغّل `--context DocGeneratorDbContext`**: لم يبقَ له هجرات بعد P0-02،
  والمرجع الوحيد هو `DocGeneratorPostgresDbContext`.
- **سياسة «صفر تحذيرات» تسري على هذا الأمر** (يبني الخلفية وقت التصميم): أي تحذير مترجم/محلل/NuGet
  أو من محرك MSBuild في مرحلة البناء يُفشِله برسالة `Build failed. Use dotnet build to see the errors.` —
  أصلح التحذير أو وثّق `NoWarn` مضيقة في الـ`PR` (المصدر: `backend/Directory.Build.props`؛ وتُغطّى تحذيرات
  تقييم المشروع المبكرة في بوابة CI بمفتاح `-warnaserror`).
- **تذكير للجلسات القادمة**: بعد كل تعديل يضيف هجرات جديدة، يجب ذكرها بالاسم وعددها في تقرير الإنجاز وتنبيه النشر — انظر `AGENTS.md`.

### مراجعة SQL الهجرات قبل النشر (P5-05b — إلزامي)

- كل تشغيل `CI` لوظيفة `migration-guard` يُولّد سكربت `PostgreSQL` **idempotent** كاملًا
  ويرفعه كأثر `migrations-sql` باسم `pg-idempotent-REVIEW-ONLY.sql` (احتفاظ 30 يومًا) —
  **للمراجعة فقط، لا يُطبَّق** (التطبيق عبر `dotnet ef database update --context
  DocGeneratorPostgresDbContext`). حارس `migration-concurrency-guard` يفشل إن وُجد
  `CREATE INDEX CONCURRENTLY` **داخل `DO`** لهجرة غير مُدرجة في
  `scripts/migration-concurrency-allowlist.json` (لأن الأثر الـidempotent غير صالح للتطبيق حينها).
  راجع **نص DDL الفعلي** للـPR قبل دمجه، لا وصف الهجرة فقط.
- قائمة المراجعة السريعة قبل التطبيق:
  1. **expand أولًا:** الهجرة الحالية تضيف أعمدة/جداول/فهارس ولا تحذف شيئًا.
  2. **أي هدم** (`Drop*`/`Rename*`/`AlterColumn`/`DeleteData`) في `Up` يجب أن يكون
     استثناءً موثّقًا في `scripts/migration-safety-allowlist.json` بسببه، ويفضّل في
     إصدار لاحق بعد نقل البيانات — حارس `migration-safety-guard` يمنعه بلا استثناء.
  3. **الترتيب:** نسخة احتياطية مجرَّبة ← `dotnet ef database update --context
     DocGeneratorPostgresDbContext` ← تحقق `__EFMigrationsHistory` ← تشغيل النسخة.
  4. **لا `--context DocGeneratorDbContext`** (لا هجرات له بعد `P0-02`).
  5. القيود المعتمدة على البيانات (`P0-07b` وما بعدها): شغّل فحص ما قبل النشر المرفق
     (`scripts/p0-07b-preflight.sql`) على القاعدة المستهدفة أولًا.
- تفاصيل وأدلة: `docs/audit/33-p5-05a-migration-safety-20261116.md` و`docs/audit/34-p5-05b-ddl-artifact-20261116.md`.

### سلامة التراجع `Down` (تحذيرات — `RF-001`/`INT-013`)

- القاعدة: **لا تراجع (`MigrateAsync` لنسخة أقدم) على أي قاعدة تحمل بيانات حية** — التراجع
  للطوارئ فقط بعد نسخة احتياطية مُتحقَّق منها (§ النسخ الاحتياطي أعلاه)، ويُختبَر حصرًا على نسخة
  مهملة لا على الإنتاج.
- حالات موثقة في هذا المستودع:
  - `AllowMultipleBaseNumbersPerYear` (وهجرة `Pg` نظيرتها): الـ`Down` يعيد إنشاء فهرسين فريدين —
    **يفشل بوجود أي رقم أساس مكرر** (موثق في تعليق الهجرة). قبل أي تراجع: ابحث عن التكرار ونظّفه.
  - `AddAppSuggestions` (ونظيرتها): الـ`Down` يسقط الجدول `AppSuggestions` — **خسارة بيانات**
    الاقتراحات عند الرجوع.
  - هجرتا التعبئة `BackfillMirrorLawyer` و`BackfillDelegationTargetCourt`: الـ`Down` فارغ عمدًا
    (التعبئة غير قابلة للعكس) — آمنة إعادةً (`idempotent`) لكن لا تراجع لها.
  - `AddExecutionCircuitRegistry` (ونظيرتها): الـ`Down` يسقط جدول `ExecutionCircuits` والأعمدة
    `ExecutionCircuitId`/`DelegatedCircuitId`/`NeedsRegistration` — **خسارة روابط الدوائر نهائيًا**
    (لا ترقية لاحقة تستعيدها)، ويعيد إنشاء فهرسين فريدين عامين على `Court/CourtNorm` —
    **يفشل بوجود دائرتين بالاسم نفسه في فرعين بمحافظة واحدة** (مسموح في النموذج الجديد).
- هجرات التحويل/الحذف مستقبلًا (مثل قيد الترقيم الفريد في `RF-009`) تتطلب: تنظيف البيانات المخالفة
  أولًا، ونسخة احتياطية، ونص `SQL` مولّد محفوظ في `docs/audit/migrations/`، واعتمادًا صريحًا منفصلًا.

### فحص Postgres قبل النشر (إلزامي عند تغيّر المخطط)

- بعد `P1-08` أصبحت كل اختبارات القاعدة على `PostgreSQL` حقيقي (لا `SQLite`): محليًا عبر
  `DOCGEN_TEST_POSTGRES`، وفي `CI` وظيفة `backend-postgres` مع `DOCGEN_REQUIRE_POSTGRES=1`
  (تخطٍّ صفري). فما يبقى لهذا الفحص قبل النشر هو **قاعدة مرحلية مهاجَرة ببيانات قريبة من الواقع**
  وسلوك الهجرات المعلّقة، لا فروق مزوّد.
- قبل أي نشر يمسّ المخطط: ارفع Postgres مؤقتًا (حاوية `Docker` تُحذف بعد الفحص، أو ثنائي محمول، أو قاعدة مرحلية على الاستضافة — لا شيء دائم على جهازك ولا مساس بقاعدة التشغيل)، طبّق هجرات Postgres، ثم شغّل:
  ```powershell
  $env:DOCGEN_TEST_POSTGRES="Host=...;Port=5432;Database=...;Username=...;Password=..."
  dotnet test backend/tests/DocGenerator.Api.Tests --filter "FullyQualifiedName~DatabaseInitializerTests"
  ```
  (يُفعّل هذا اختبار Postgres الاختياري في `DatabaseInitializerTests` الذي يُتجاهل بدونه).
- لا تنشر إن فشل الفحص — أصلح الانجراف أولًا (سابقة: `AlignPostgresTimestampTypes`).

### النسخ الاحتياطي لقاعدة الإنتاج (إلزامي)

- **الأهداف المعتمدة (قرار المالك — جلسة `BQ-018/036`):** `RPO` 24 ساعة و`RTO` 4 ساعات.
  **اقتراح `P5-06` غير المعتمد:** تشديد إلى `RPO ≤ 15 دقيقة`/`RTO ≤ ساعتين` بعد تفعيل
  `PITR` وتوقيع تمرين استعادة مُقاس؛ لا يُغيَّر الهدف المعلن قبل موافقة المالك.
- **الأدوات (2026-11-26):** `scripts/backup/pg-backup.*` (نسخة `custom` + بصمة `SHA-256` +
  تشفير اختياري + تقليم)، `pg-restore.*` (استعادة كاملة/جدول واحد مع `--yes` وحارس إنتاج)،
  و`verify-backup.*` (تحقق بلا استعادة + رأس الهجرة). الدليل الكامل والجدولة وقائمة التمرين
  الموقّعة: `docs/runbooks/backup-restore.md`؛ الحارس في `CI`: `backup-scripts-guard.mjs`.
- **النطاق المحمول (2026-11-26):** الافتراضي في `pg-backup` هو **مخطط التطبيق `public` فقط**
  (`--schema=public`)، ليكون الأرشيف قابلًا للاستعادة على `PostgreSQL` عادي ولا يحمل مخططات
  `Supabase` الداخلية (`auth`/`storage`/`vault`…) أو امتداداتها. `--all-schemas` يعيد النسخة
  الكاملة للمنصة (غير محمولة). `pg-restore` افتراضيًا يستعيد `public` وينشئ `pg_trgm` قبل
  الاستعادة؛ `--all-schemas` للاستعادة على نفس المنصة فقط. **بيانات `DataProtectionKeys`
  مستثناة** من الأرشيف (لا مفاتيح جلسات في النسخة؛ تُنشأ جديدة بعد الاستعادة).
  التمرين المثبت: `docs/audit/275-restore-drill-portable-backup-20261126.md`.
- **قبل النافذة:** نسخة احتياطية **مُتحقَّقة** (وليس نسخًا فقط) + استعادة تجريبية إلى قاعدة
  غير إنتاجية. لا تُشغَّل الاستعادة فوق الإنتاج إلا بـ`--allow-production` وبموافقة مكتوبة.
- **الاستضافة المُدارة:** فعّل النسخ اليومي + `PITR` من لوحة المزوّد (`Supabase` تتطلب إعدادًا
  وخطة مدفوعة)، واضبط الاحتفاظ (7 أيام حدًا أدنى، 30 للحرجة)، وسجّل `RPO/RTO` في الدليل.
  **هذه خطوة مالك/بنية تحتية وليست منفّذة بالمستودع** — السكربتات لا تفعّل `PITR` ولا ترفع
  النسخ خارج الموقع تلقائيًا.
- **القاعدة الذهبية: نسخة احتياطية قبل كل نشر** — فأي تغيير في المخطط لا يُتراجَع إلا بالاستعادة من نسخة.
  **ملاحظة دقيقة عن الترحيل التلقائي:** `Database:AutoMigrate` افتراضيه `true` في التطوير فقط؛ وفي الإنتاج
  (`AutoMigrate=false`) **لا تُطبَّق الهجرات عند الإقلاع**، بل يُرفض الإقلاع إن وُجدت هجرة معلّقة — فالتطبيق
  خطوة يدوية **قبل** تشغيل الحزمة الجديدة (انظر «تطبيق هجرات قاعدة البيانات عند النشر» أعلاه).
- **التحقق الدوري:** `verify-backup.sh --file <artifact> --expected-head <deployed-head>` أسبوعيًا،
  و`pg-restore` شهريًا إلى قاعدة تمرين مع قياس `RTO` وتوقيع القائمة (قسم 10 في الدليل).
  نسخة لم تُجرَّب استعادتها ليست نسخة.
- لا تُخزَّن النسخ في المستودع أبدًا، وحصر الوصول إليها بمشغّل النشر فقط (تحوي بيانات قانونية حقيقية).
  التشفير في النقل (`sslmode`) وفي السكون (المزوّد + `BACKUP_ENCRYPTION_KEY` الاختياري) ونسخ
  `offsite` مسؤولية المالك/التشغيل.
- قاعدة التطوير المحلية (`PostgreSQL` تجريبية) لا تحتاج نسخًا — بيانات تجريبية قابلة لإعادة البذر.

> **قبل النقل إلى المخدّم الحكومي (البيئة النهائية):** راجع الملحق
> `docs/audit/production-readiness/GOV-SERVER-LAUNCH-DELTA-20261103.md` — يغطي ما لا تُجرّبه استضافة
> `Render` المؤقتة: الوكيل العكسي و`Security:KnownProxies`، و`HSTS`/`AllowedHosts` على النطاق النهائي،
> وحدود حجم الطلب الطرفية، وفرض `CSP` مع بروفة إلزامية وتراجع، والنشر اليدوي وحزمة الإصدار ومسار الرجوع.

### قيد النسخة الواحدة لمشغّل صندوق الصادر (إلزامي)

- `HeadAlertOutboxDispatcher` (خدمة خلفية واحدة) يعمل على **نسخة تطبيق واحدة** افتراضيًا. القفل
  الحالي **قفل استشاري جلسي** (`pg_try_advisory_lock`) على اتصال مخصص + lease في الجدول، فيمنع
  نسختين من معالجة الصف نفسه حتى على مضيفين مختلفين (كان هناك فرع `SemaphoreSlim` محلي لمزوّد
  أُزيل في `P1-08`؛ وبقيت الـ`SemaphoreSlim` كمانع إعادة دخول داخل العملية فقط).
- **التوسّع الأفقي** (أكثر من نسخة تطبيق) يتطلب `PostgreSQL` (وهو الوحيد في التشغيل) + هذا القفل
  الاستشاري، أو تشغيل المشغّل كعملية مستقلة واحدة.
- المرجع: خطة التنبيهات §6.4 و§16.1؛ وسجل قرار التشغيل في `docs/audit/10-head-alerts-pr2b-deploy-20261025.md`.

### فحوص الصحة (P5-03)

- `GET /healthz` — **liveness**: حياة العملية فقط (بلا قاعدة). انقطاع القاعدة لا يقتل
  حاوية سليمة، ولا يعني هذا المسار أن الحركة جاهزة.
- `GET /readyz` — **readiness**: القاعدة + صندوق الصادر. يفشل (`503`) إذا تأخّر أقدم
  رسالة معلّقة فوق `HeadAlerts:Outbox:Health:LagThresholdMinutes` (افتراضي 15).
- `GET /healthz/outbox` — صندوق الصادر وحده (مراقبة تشغيلية؛ `Degraded` عند وجود
  رسائل فاشلة تحتاج مراجعة يدوية).
- **إعداد النشر (إلزامي):** `Health Check Path = /readyz` في `Render` (مثبّت في
  `render.yaml`). لا تُضبط `⁦/healthz⁩` كفحص جهوزية.

### الرصد والتتبع (P5-01 — اختياري، معطَّل افتراضيًا)

- **التفعيل:** عيّن نقطة نهاية `OTLP` بإحدى طريقتين (الأولى تتقدّم):
  1. `Observability:OtlpEndpoint` في الإعدادات (أو `Observability__OtlpEndpoint` بيئيًا).
  2. `OTEL_EXPORTER_OTLP_ENDPOINT` (المتغيّر القياسي في `OpenTelemetry`).
- **التعطيل:** القيمة الفارغة/الفراغ فقط (وهي الافتراضي في `appsettings.json`) ⇒ **لا** يُسجَّل
  مزوّد تتبع/مقاييس ولا مُصدِّر ولا يُفتح أي اتصال، وسلوك التطبيق وتكلفته كما هما.
- **الصيغة:** عنوان مطلق `http(s)` بصيغة `gRPC` (عادةً `http://collector:4317`). أي قيمة
  غير صالحة تُفشل الإقلاع صراحةً برسالة تسمّي المفتاح — لا تجاوز صامت.
- **اسم الخدمة:** `Observability:ServiceName` (افتراضي `docgen-api`). تُضاف سمة
  `service.version` من `InformationalVersion` وسمة `deployment.environment` من
  `ASPNETCORE_ENVIRONMENT`.
- **ما يُرسَل عند التفعيل:** تتبّع لطلبات `ASP.NET Core`، و`HttpClient`، واستعلامات `EF Core`،
  وأنشطة معالجات `Application` (أوامر/استعلامات)؛ ومقاييس `ASP.NET Core` و`HttpClient`
  و`Runtime`. **لا** تُصدَّر سجلات التطبيق عبر `OTLP` (تبقى على `Serilog`).
- **الارتباط:** عندما يوجد نشاط حالي تُضاف `TraceId`/`SpanId` إلى حدث السجل تلقائيًا
  (عبر `TraceContextEnricher`)؛ بلا نشاط لا تُضاف أي خاصية. لا تُغيَّر نصوص الرسائل.
- **الخصوصية (PII) — إلزامي:** لا تضع أجسام الطلبات أو كلمات المرور أو قيم الحقول في
  وسوم الأنشطة. الوسوم المضافة هنا محصورة باسم نوع الطلب واسم المعالج والنتيجة
  (`success`/`exception`)، ونص الاستثناء لا يُسجَّل في وسم. لا تفعّل التقاط
  الترويسات/الأجسام في حزم الأدوات عند تطوير الإعداد.
- **بلا هجرات:** هذه الجولة لا تمسّ قاعدة البيانات؛ لا خطوة `dotnet ef database update` لها.
  التفاصيل: `docs/audit/255-p5-01-opentelemetry-20261126.md`.

### الرصد و`SLO` (P5-02 — كرمز، لا تغيير وقت تشغيل)

- **التعريف والأهداف:** [`docs/SLO.md`](docs/SLO.md) — الإتاحة 99.5%، قراءة `p95 ≤ 500ms`،
  كتابة `p95 ≤ 1s`، `Outbox` (15 دقيقة)، المجمّع، المصادقة/حدّ المعدل، وميزانية الخطأ.
- **ملفات جاهزة للاستيراد:** `ops/observability/otel-collector.yaml` (جامع `OTLP`)،
  `alerts.yaml` (24 قاعدة `PrometheusRule`)، `dashboard.json` (13 لوحة `Grafana`).
- **الدليل الكامل:** [`docs/runbooks/observability.md`](docs/runbooks/observability.md)
  (التفعيل، `blackbox`، الاستيراد، التحقق، وإجراء لكل تنبيه).
- **التحقق قبل الدمج:** `node scripts/observability-config-guard.mjs --self-test`.
- **لا تغيير في التطبيق:** لا حزم/نقاط نهاية/هجرة؛ يبقى الرصد اختياريًا كما في `P5-01`.
  `SLO-5` (مجمّع `Npgsql`) **غير مقيس** حتى تفعيل متر `Npgsql` في تغيير لاحق.

### هجرات بانتظار التطبيق (قائمة تراكمية — تُشطب بعد التطبيق)

> **حارس آلي (P7-02a):** `CI` (وظيفة `guards`) يشغّل `node scripts/migration-watchlist-guard.mjs`
> ويفشل إذا وُجدت هجرة في `MigrationsPostgres` غير مسجّلة هنا وفي `AGENTS.md`
> (أو إذا اختفى أحد القسمين). لا تُدمج هجرة بلا تسجيلها في الموضعين.

> **P0-02 (2026-11-14):** سُحقت الهجرات إلى Baseline واحد. لا هجرات SQLite في التشغيل،
> ولا تُشغَّل `--context DocGeneratorDbContext` على أي قاعدة. المرجع الوحيد:
> `DocGeneratorPostgresDbContext` + `20261114101737_InitialPostgresBaseline`.
> النسخة الاحتياطية والتحقق في `docs/audit/17-postgres-baseline-20261114.md`.

- [x] **2026-11-14 — `InitialPostgresBaseline`** — طُبِّق على القاعدة التجريبية بعد
  النسخة الاحتياطية. `__EFMigrationsHistory` = صف واحد، 51 جدولًا، 4 مشغّلات،
  وقيدا `CK_HeadAlerts_Kind_NotEmpty` و`CK_Documents_FileNumberRequiresCircuit`.
- [x] **2026-11-14 — `AddIdempotencyResponseMetadata` (`P0-04`)** — يضيف
  `StatusCode`/`ContentType`/`ResponseLocation` إلى `IdempotencyKeys` (إضافي وغير كاسر).
  **لم يُطبّق على أي بيئة بعد**؛ طبّقه قبل نشر نسخة `P0-04`:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
- [x] **2026-11-14 — `P0_06_OptimisticConcurrency` (`P0-06`)** — يضيف عمود
  `Version` (`bigint NOT NULL DEFAULT 0`) إلى 12 جدولًا قابلة للتعديل (Users، PublicEntities،
  PublicEntityGroups، Correspondences، Sections، Branches، ReviewLetters، ReviewLetterMessages،
  PersonalReminders، ForumMessages، ExecutionActions، DocumentInterventions) لتفعيل التزامن
  المتفائل. إضافي وغير كاسر، لكنه **إلزامي قبل نشر نسخة `P0-06`** (وإلا رفض الإقلاع في الإنتاج):
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
- [x] **2026-11-14 — `P0_07_SafeConstraints` (`P0-07`)** — قيود آمنة فقط: قيد
  `[Version] >= 0` على 16 جدولًا يحمل عدّاد التزامن، وفهرس `(BranchId, SectionId)` على
  `Users`. لا يمسّ بيانات قائمة (كل النسخ الحالية ≥ 0). **إلزامي قبل نشر نسخة `P0-07`**:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  (القيود المؤجلة — وحدانية رقم الأساس والمبالغ والحالات — موثقة في
  `docs/audit/20-p0-07-safe-constraints-20261114.md`.)
- [x] **2026-11-14 — `P0_07b_AmountConstraints` (`P0-07b`)** — قيد
  `CHECK ([<AmountColumn>] >= 0)` على 15 عمودًا رقميًا في `Documents` (المبلغ، الإدراج،
  المحصل، المطلوب والمدفوع المنفذ). **تعتمد على البيانات**: شغّل
  `scripts/p0-07b-preflight.sql` على **مشروع الإنتاج الفعلي** قبل التطبيق؛ أي قيمة سالبة
  تُفشل الهجرة. الهجرة إلزامية قبل نشر نسخة `P0-07b`:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
- [x] **2026-11-21 — `P3_02_PortalSearchIndexes` + `P3_02_PortalSearchIndex` (`P3-02`)** —
  الأولى تفعّل إضافة `pg_trgm` (contrib قياسية في PostgreSQL)، والثانية تضيف فهرس
  `GIN ("SearchText" gin_trgm_ops)` جزئيًا (`SearchText IS NOT NULL AND NOT "IsDeleted"`)
  بـ`CREATE INDEX` داخل معاملة الهجرة (لا `CONCURRENTLY` لأن سكربت الهجرات الـidempotent
  يلفّ الأوامر في `DO`/معاملة). **إلزاميتان قبل نشر نسخة `P3-02`** في نافذة نشر، ويجب أن
  تتوفر `pg_trgm` على الخادم (متوفرة في صورة `postgres:16` الرسمية و`PostgreSQL` الكامل).
  التطبيق: `dotnet ef database update --context DocGeneratorPostgresDbContext`. المرجع:
  `docs/audit/82-p3-02-portal-search-20261121.md`.
- [x] **2026-11-26 — `AddDataProtectionKeys` (`P6-01b`)** — جدول `DataProtectionKeys`
  (`Id` identity، `FriendlyName`، `Xml`) لحفظ حلقة مفاتيح `Data Protection` في القاعدة
  بدل حاوية عابرة، فتبقى الجلسات صالحة بعد النشر/إعادة التشغيل. **إضافي وآمن** (لا يمسّ
  البيانات القائمة). إلزامي قبل نشر نسخة تُشغّل `DataProtection:PersistToDatabase=true`
  (الإنتاج): `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  المرجع: `docs/audit/276-data-protection-keys-20261126.md`.
- [x] **2026-11-27 — `W1_DepositExecutedBackfill` (`W1/B1`)** — هجرة **بيانات فقط**:
  تضبط `WasDepositExecuted = TRUE` لصفوف `deposit` بحالة `منفذ` (كانت العلامة تُضبط في
  مسار تغيير الحالة وحده، فيسقط المبلغ من إحصاءات المدير بعد الإرجاع). آمنة/متكررة
  (`WHERE ... = FALSE`)، ولا تُرجع الصفوف التي أُرجعت سابقًا (تحتاج سجل الوقوعات).
  التطبيق: `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  المرجع: `docs/audit/331-w1-money-state-concurrency-20261127.md`.
- [x] **2026-11-28 — `W8b_DocumentsCreatedAtIdIndex` (`W8b`)** — فهرس مركّب
  `IX_Documents_CreatedAt_Id` على `("CreatedAt", "Id")` يخدم ترتيب قوائم المستندات
  وحدود المؤشر (`keyset`) بلا فرز، ويبقى فهرس `CreatedAt` المفرد (expand-only:
  لا حذف/تعديل). يُنشأ بـ`CREATE INDEX CONCURRENTLY` خارج معاملة الهجرة لتفادي
  حجب الكتابة على جدول حيّ. **إلزامي قبل نشر نسخة `W8b`**:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  > **ملاحظة سكربت `--idempotent`:** مولّد `EF` يلفّ هذه الهجرة في `DO $EF$ … $EF$;`،
  > و`CONCURRENTLY` غير صالح داخل كتلة `DO`. لا تُطبّق الملف الـidempotent لهذه الهجرة؛
  > المسار المعتمد هو `dotnet ef database update` (مُتحقَّق محليًا: الفهرس موجود
  > و`__EFMigrationsHistory` = 10). سكربت DDL غير الـidempotent (`dotnet ef migrations script`)
  > صحيح ويضع `CONCURRENTLY` خارج أي معاملة.
  > المرجع: `docs/audit/347-w8b-performance-index-20261128.md`.
- [x] **2026-12-05 — `RemoveExecutedHeirsTable` (`W13`)** — حذف جدول `ExecutedHeirs` بعد تصحيح
  نمذجة أطراف «منفذ عليه/عرض وايداع» إلى «الوارث أولًا» (الطرف حيٌّ يحمل صفته ومورثه، لا قائمة
  ورثة تحته). **هجرة حذف لا رجعة سهلة لها** — نسخة احتياطية مُتحقَّقة إلزامية قبل التطبيق.
  التطبيق: `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  (مطبّقة على بيئة Supabase الحية — 11 صفًّا في `__EFMigrationsHistory`.)
  المرجع: `docs/audit/463-w13-executed-parties-heir-first-20261205.md`.
- [x] **2026-12-05 — `AddPublicEntityIntervener` («الجهة العامة متدخلة» — مطبّقة 2026-12-06):** جدولان
  (`IntervenerPublicEntities` صف واحد لكل ملف، `IntervenerParties` موحّد بعمودي الدور/الطبيعة)
  + أربعة أعمدة على `Documents` (`InterventionDate` مرساة الفترة، `PublicEntityLetterNumber`,
  `PublicEntityLetterDate`, `InterventionSubject`) + إعادة بناء قيد
  `CK_Documents_GeneralEntitySide` ليشمل `intervener`. التطبيق:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  (إعادة بناء القيد تتطلب `ACCESS EXCLUSIVE` لحظيًا على `Documents` — خطّط نافذة نشر.)
  المرجع: `docs/audit/464-public-entity-intervener-20261205.md`.
- [x] **2026-12-06 — `AddPublicEntityRestoration` («الجهة العامة طالبة ترميم» — مطبّقة 2026-12-06):**
  صفر جداول وأعمدة: إعادة بناء قيد `CK_Documents_GeneralEntitySide` فقط ليشمل `restoration`
  (صفة خامسة نسخة طبق الأصل من `applicant`). التطبيق:
  `dotnet ef database update --context DocGeneratorPostgresDbContext` (بعد نسخة احتياطية
  مُتحقَّقة؛ قفل `ACCESS EXCLUSIVE` لحظي على `Documents`). `__EFMigrationsHistory` = **13 صفًّا،
  0 معلّقة** (`migrations list`).
  المرجع: `docs/audit/465-public-entity-restoration-20261206.md` وملاحقها.
- [x] **2026-12-07 — `AddRestorationSourceFields` (حقول «الملف المرمم» — صفة الترميم — مطبّقة 2026-12-07):** ثلاثة
  أعمدة نصية قابلة للفراغ على `Documents` (`RestoredFileNumber` varchar(100) ·
  `RestoredFileType` varchar(100) · `RestoredFileYear` varchar(50)) بلا قيود/فهارس/جداول وبلا
  إعادة كتابة للجدول (`ADD COLUMN … NULL` يأخذ `ACCESS EXCLUSIVE` لحظيًا قصيرًا فقط).
  **إضافي وآمن**، لكنه **إلزامي قبل نشر نسخة الميزة**
  (إلزام الرقم/السنة على مستوى التحقق لا القاعدة):
  `dotnet ef database update --context DocGeneratorPostgresDbContext` — **فقط**، بعد نسخة احتياطية.
  **طُبّقت على البيئة الحية (Supabase) 2026-12-07:** `__EFMigrationsHistory` = **14 صفًّا، 0 معلّقة**
  (`migrations list`)، والأعمدة الثلاثة موجودة؛ وعدد صفوف `Documents` وحجم القاعدة لم يتغيرا
  (إضافة أعمدة `NULL` فقط). الدليل والنسخة الاحتياطية في
  `docs/audit/466-addendum2-ci-and-migration-applied-20261207.md`.
  المرجع: `docs/audit/466-restoration-source-fields-20261207.md`.
- [x] **2026-12-14 — `AddDocumentStatusHistory` (سجل حالات الملف — إحصاءات نهاية الفترة):**
  جدول جديد `DocumentStatusHistory` (وثيقة/صفوف إلحاقية لحالة الملف بتاريخ فعّال محلي +
  `RecordedAt` UTC + مصنّف قبل/بعد + مصدر/دقة + `SupersedesId` للتصحيح) بفهارس as-of
  وحركة الفترة. **إضافي وآمن** (جدول جديد فقط، لا يمسّ بيانات قائمة).
  **طُبّقت على البيئة الحية (Supabase) 2026-12-15:** `__EFMigrationsHistory` = **15 صفًّا،
  0 معلّقة**، وجدول `DocumentStatusHistory` موجود (0 صفوف)، و`Documents` بقي 29 صفًّا. النسخة
  الاحتياطية الكاملة لمخطط `public` (351,325 بايت، مشفّرة `EFS` خارج المستودع،
  `SHA-256 = a1225cdfd3812dd5ee6621d334828080a6a5bd2b22cb8a93e8b5f806a15da6a8`) أُخذت
  وتحقّقت بـ`pg_restore` قبل التطبيق. التطبيق تمّ بـ:
  `dotnet ef database update --context DocGeneratorPostgresDbContext` — **فقط**.
  الدليل: `docs/audit/478-statistics-migration-applied-supabase-20261215.md`.
  التعبئة الرجعية أداة لاحقة (المرحلة 2)، والبيانات القديمة تُوسم تقديرية.
  المرجع: `docs/PLAN-statistics-end-of-period.md` و`docs/audit/470-statistics-history-readiness-phase0-20261214.md`.
- [x] **2026-12-23 — `AddPrecautionarySeizureFields` (نوع السند «احتياطي» — مطبّقة 2026-12-23):**
  عمودان قابلان للفراغ على `Documents` (`PrecautionaryType` varchar(20)،
  `PrecautionaryExecutionDate` timestamp with time zone) + خمسة قيود `CHECK` جديدة
  (`PrecautionaryType`/`PrecautionaryExecutionDate`相关性 مع `ContractTypeSelector`/`ExecStatus`)
  + إعادة إنشاء `CK_Documents_ExecStatus` ليشمل `'منفذ'`. طُبّقت على بيئة `Supabase` الحية
  2026-12-23 بأمر `dotnet ef database update --context DocGeneratorPostgresDbContext` — **فقط**.
- [x] **2026-12-24 — `AddLawsuitBaseNumber` (رقم أساس الدعوى للاحتياطي — مطبّقة 2026-12-24):**
  عمود نصي قابل للفراغ على `Documents` (`LawsuitBaseNumber` varchar(100)) + قيد `CHECK` واحد
  (`CK_Documents_LawsuitBaseNumber_RequiresPrecSel`) يربطه بنوع السند «احتياطي». طُبّقت على بيئة
  `Supabase` الحية 2026-12-24 بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` — **فقط** ⇒ 17 صفًّا،
  0 معلّقة. الدليل: `docs/audit/484-migration17-applied-supabase-20261224.md`.
- [x] **2026-12-24 — `AddAssetMovableDescription` (وصف «منقولات أخرى» — مطبّقة 2026-12-24):**
  عمود نصي قابل للفراغ على `Assets` (`MovableDescription` varchar(1000)) لنوع «منقولات أخرى»؛
  إضافي وآمن. طُبّقت على بيئة `Supabase` الحية 2026-12-24 بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` — **فقط** ⇒ 18 صفًّا،
  0 معلّقة. الدليل: `docs/audit/485-migration18-applied-supabase-20261224.md`.
- [ ] **أي هجرة جديدة بعد Baseline** — تُضاف هنا فور إنشائها، وتُطبَّق قبل نشر النسخة،
  ثم تُشطب بعد `dotnet ef database update --context DocGeneratorPostgresDbContext`.

> السطور التاريخية لهجرات ما قبل الـBaseline (PostgreSQL/SQLite) أُزيلت من هذه القائمة
> لأنها لم تعد قابلة للتطبيق بعد إعادة الضبط؛ سجلها الكامل في Git والنسخة الاحتياطية.

### صلاحيات سجل التدقيق (P0-08 — إلزامي في النشر)

- سجلات `AuditLogs` و`DocumentFieldChanges` **إلحاق فقط**: يحرسها التطبيق (`EF`) ومشغّلات
  القاعدة معًا. لتفعيل طبقة الصلاحيات، شغّل السكربت بدور المالك/الـDBA بعد الهجرات وقبل
  تشغيل النسخة:
  ```bash
  psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -v app_role=<runtime_role> -f scripts/audit-readonly-privileges.sql
  ```
- الشرط: جداول التدقيق مملوكة لدور الهجرة لا لدور التطبيق (المالك يتجاوز الصلاحيات).
- تحقق: استعلام `has_table_privilege` المضمّن يجب أن يعيد `false` للأربعة، وعدد المشغّلات 4.
- التفاصيل والسياسة والحدود: `docs/audit/21-p0-08-audit-integrity-20261114.md`.

## 10) تذكير نشر سجل أرقام الأساس v2 (تاريخي — 2026-11-09)

> **P0-02 (2026-11-14):** هذا القسم تاريخي. سُحق `BaseNumberRegistry` ضمن
> `InitialPostgresBaseline`؛ لا تُشغّل `--context DocGeneratorDbContext` بعد الآن.
>
> **النطاق:** `DocumentBaseNumbers` وهجرتا `BaseNumberRegistry` (SQLite) و`BaseNumberRegistry_Pg` (PostgreSQL).
> **مهم:** الإنتاج على `PostgreSQL` جديدة؛ لا تعتمد على قواعد `SQLite`/`Supabase` التجريبية.

### قبل النشر
1. خُذ نسخة احتياطية من قاعدة PostgreSQL (حتى لو كانت جديدة): لقطة مزوّد أو `pg_dump` إلى ملف خارج المستودع.
2. شغّل التدقيق المسبق (قراءة فقط):
   - عبر `psql`: `psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f scripts/base-number-registry-preflight.sql`
   - أو عبر محرر SQL في مزوّد القاعدة بنسخ محتوى `scripts/base-number-registry-preflight.sql`.
   - يجب أن تكون نتائج V‑18/السنوات/التكرارات/تبديل الدائرة صفرًا قبل المتابعة.
3. أوقف الخدمة مؤقتًا (Render Suspend) إن أمكن — لا كتابة أثناء الهجرة.

### تطبيق الهجرات (إلزامي قبل تشغيل النسخة)
```bash
dotnet ef database update --context DocGeneratorPostgresDbContext
```
- `Database:AutoMigrate=false` في الإنتاج؛ **إن لم تُطبّق الهجرات سيرفض التطبيق الإقلاع**.
- الهجرتان تحملان نفس الاسم (`BaseNumberRegistry` / `BaseNumberRegistry_Pg`) لكن محتواهما يشمل
  تعبئة الصفوف، `VoidedAt=document-deleted` للمحذوف، صف القيد، الفهرس الفريد الجزئي، وقيد
  `CK_Documents_FileNumberRequiresCircuit` على PostgreSQL.

### بعد النشر
1. شغّل الخدمة وتحقق من `GET /healthz`.
2. راقب سجل `[schema-check]` عند أول إقلاع: يجب ألا يظهر تحذير/فشل R9.
3. تأكد أن `NumberRegistry:AllowCircuitlessLegacy` **غير موجود** في أي إعداد إنتاجي (لا يوجد مسار تكوين يفعّله).
4. افتح ملفًا تجريبيًا وتحقق من: سجل أرقام الأساس، تصحيح صف، تدوير سنة، ومنع رقم مكرر صلب.

### التراجع
- أوقف النسخة الجديدة أولًا، ثم `dotnet ef database update <PreviousMigration> --context ...` (Down) بحسب الحاجة.
- `Down` يحذف صفوف `Source=registration` التي أنشأتها التعبئة؛ لا تُشغّله والكود الجديد يكتب.
- `render.yaml` غير مُودَع/غير مُعدّل في هذه المهمة.
