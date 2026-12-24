# Formatting Rules (Arabic BiDi)

عند الإجابة باللغة العربية:
- ضع المصطلحات الإنكليزية والمتغيرات والمسارات داخل `backticks`
- حافظ على محتوى الكود والأوامر كما هو دون ترجمة

# Coding Standards (Mandatory — apply to every change)

أي تعديل أو إنشاء جديد في هذا الكود **يجب أن يكون وفق الأصول البرمجية القياسية الصارمة** التي لا تقبل أي طرق مختصرة أو حلول اسعافية، لأن المخاطر كبيرة (نظام يعتمد عليه في عمل حقيقي). التزم بما يلي في كل تغيير:

- **لا حلول مختصرة**: اكتب الحل كاملًا وصحيحًا ببنية نظيفة، ولا تستبدل الحلول السليمة بإصلاحات سريعة مؤقتة.
- **الالتزام بالبنية الحالية**: اتبع أنماط المشروع القائمة (المجلدات، التسمية، الاختبارات) دون انحراف.
- **لا تغييرات كاسرة**: لا تُكسِر العقود الحالية (الواجهات، DTOs، نقاط النهاية، سلوك الفروع) إلا بتحديث شامل ومبرر.
- **التحقق الكامل إلزامي** بعد أي تغيير: شغّل الاختبارات (`dotnet test` للخلفية، `npx vitest run` للواجهة)، وأدوات الفحص (`npx oxlint src`, `npx tsc -b`)، والبناء (`npm run build`)، والتأكد من بقاء كل شيء أخضر قبل اعتبار المهمة منجزة.
- **أضف/حدّث الاختبارات** مع كل تغيير سلوكي ولا تُهمل الحالات الحدّية (قيم فارغة، `null`، الفراغ بعد التعبئة، تواريخ حدّية).
- **مراجعة المسار الكامل إلزامية قبل إعلان الإنجاز** — لا تنتظر طلب مراجعة من المستخدم، نفّذ القائمة التالية ذاتيًا بعد كل مهمة:
  1. **تدقيق العقود عبر المسار كاملًا**: تتبع تدفّقًا واحدًا من النهاية للنهاية (واجهة → `DTO` → `Service` → قاعدة → عرض/إحصاءات) وقارن أسماء الحقول وأنواعها وتسمياتها حقلًا بحقل، وخاصة العقود المشتركة بين `frontend/` و`backend/` (أنواع `DateTime?`/`decimal?`/`string` القابلة للفراغ ونحوها).
  2. **فحص بقايا المصطلحات/الأسماء القديمة** عبر البحث الشامل (`grep`/`rg`) عن المعرّفات المستبدلة، والتأكد من أنها لا تظهر إلا في الهجرات التاريخية وملفاتها `Designer` حيث يجب بقاؤها.
  3. **قائمة تحقق مقابل الخطة المعتمدة**: طابق كل بندٍ في المطلوب مع ما نُفذ فعليًا، وقِس أي انحراف.
  4. **التأكد من عدم كسر الاصطلاحات القائمة**: توظيف الدوال/المكوّنات/الصيغ المتعارف عليها (كالتمثيل النقدي) بدل تكرار الأنماط يدويًا.
- **الأمان**: لا تضع أسرارًا أو مفاتيح في الكود، ولا تُثبّت صلاحيات واسعة دون مبرر، واحترم دوال التحقق والتدقيق القائمة.

# Date Fields Rule (Mandatory — apply to every change)

**جميع حقول التواريخ في هذا النظام تكون «تواريخ حرة» بهذا الشكل المعتمد (ولا يُستخدم أي `type="date"`):**

- **النموذج (Frontend)**: حقل نص عادي (`type="text"`) مع `placeholder="مثال: 1/8/2026"`، وتمرّ القيمة عند الإرسال عبر `normalizeArabicDigits(...).trim()` في `DocumentForm` قبل بناء الـ payload.
- **العقد (DTO)**: يُرسَل ويُعاد كـ `string?` (وليس `DateTime?`) في الطلب والاستجابة.
- **الخلفية (Service)**: كل تاريخ يُفسَّر عبر `DocumentValidator.ParseDateTime(value, "اسم الحقل")` (الذي يفوّض إلى `FreeDateParser.Parse` ← `ActionDateParser.TryParse`) فيحوّله إلى `DateTime?`. الصيغ المعتمدة **خمس فقط**، حتمية وبلا بديل مرن: `d/M/yyyy`, `dd/MM/yyyy`, `d-M-yyyy`, `dd-MM-yyyy`, `yyyy-MM-dd` (قرار المالك `RF-014`).
  - الترتيب **يوم/شهر/سنة** دائمًا (الرقم الأول يوم والثاني شهر): `1/8/2026` = 1 آب 2026.
  - **السنة بأربع خانات إلزامية**: `1/8/26` مرفوض (لا عتبة `TwoDigitYearMax` صامتة تجعل `30` = 1930)، وأي نص خارج الصيغ الخمس مرفوض (`1.8.2026`، `August 1, 2026`، `01/13/2026`)، وبلا بديل مرن يعتمد على ثقافة الخادم أو يتجاهل المسافات.
  - الأرقام العربية/الفارسية تُطبَّع إلى `ASCII` قبل التحليل (`ArabicDigitNormalizer`)، فـ `١/٨/٢٠٢٦` صالحة.
  - الفارغ/الأبيض → `null`؛ والقيمة غير الصالحة (غير الفارغة) تُرفض برسالة: `"{اسم الحقل} غير صالح — استخدم مثال: 1/8/2026"`.
  - المراجع الحاكمة: `ActionDateParserTests` و`RF014DateAcceptanceTests` و`docs/audit/units/RF-014.md`.
- **التخزين (Entity/DB)**: يُخزَّن `DateTime?`؛ والاستجابة تنسّقه `"yyyy-MM-dd"` (InvariantCulture) ليُعرض نصًا، وتُقبل الصيغة ISO عند إعادة الإرسال.
- **حالات لا يتغير فيها الكيان**: إذا كان التخزين الحالي `DateTime?` فلا حاجة لهجرة، إلا إذا تغيّر نوع العمود نفسه.
- **مثال مرجعي مطبّق**: `RegistrationDate` (المتجر المسجل) و`LicenseDate` (المتجر غير المسجل) في `AssetDto` و`ApplicantSideSections.tsx`.
- **التخزين الزمني (قاعدة ملزمة)**: أي كتابة `DateTime` في الأعمدة = `DateTime.UtcNow` حصرًا؛ توقيت دمشق الجداري (`ServerClock.Now`) للعرض والحسابات فقط. الخروج عنها مستقبلًا (كتابة `Local`) يسمّيه `UtcDateTimeConverter` الزمن `UTC` خطأً صامتًا (+3 ساعات).


# Frontend Rules (Mandatory — apply to every change)

المشروع يعمل على شاشة الكمبيوتر والجوال معًا، وحوالي نصف الاستخدام من الجوال. لذلك التزم بهذه القواعد في **أي تعديل** على `frontend/`:

- **Mobile-first**: ابنِ أي واجهة أو مكوّن جديد للجوال أولاً ثم أضف نقاط الكسر (`sm:`/`md:`/`lg:`).
- **ممنوع الأبعاد الثابتة** للحاويات/الخطوط التي تسبب تجاوزًا أفقيًا؛ استخدم المرن `flex-wrap`، `min-w-*`, `max-w-*`, `grid` مع `minmax()`.
- **الجداول الواسعة**: على المقاسات الصغيرة حوّلها إلى بطاقات (Cards) كما في `DocumentsList.tsx`، أو على الأقل لفها بـ `overflow-x-auto`.
- **أهداف اللمس**: أي زر/حقل/قائمة تفاعلية بارتفاع أدنى `44px` (`min-h-11`) في المتصفح الجوال.
- **استخدم** `useIsMobile()` (`src/hooks/useMediaQuery.ts`) عند الحاجة لسلوك مختلف جوهريًا بين المقاسين.
- **لا تكسر التنقل**: الشريط الجانبي ثابت على المكتبي، ودرج (Drawer) + شريط تنقل سفلي على الجوال (`Layout.tsx`).
- **التحقق**: بعد أي تعديل على الواجهة، شغّل `npx oxlint src` و `npx tsc -b` و `npx vitest run` و `npm run build`، وأضف/حدّث اختبارات الجوال عند تغيير السلوك.
- **فحص جوال بصري**: عند تغيير يؤثر على التخطيط، تحقّق بصريًا من الشاشات الرئيسية على مقاس جوال (مثلًا 375px) بحثًا عن تجاوز أفقي أو عناصر مقطوعة أو كسر تنقّل، ويفضّل بأتمتة عبر Playwright CLI/DevTools عند توفرها.

# Web Design Guidelines (Mandatory — apply to every UI change)

راجع أي تعديل واجهة مقابل إرشادات Vercel Web Interface Guidelines (المصدر: `https://github.com/vercel-labs/web-interface-guidelines`) — النقاط التالية هي المستخلصة الملزمة هنا:

- **إمكانية الوصول (Accessibility)**: الأزرار الأيقونية بلا نص تحتاج `aria-label`؛ كل حقل نموذج يحتاج `<label>` أو `aria-label`؛ الأزرار بـ `<button>` والتنقل بـ `<a>`/`<Link>` (لا `<div onClick>`)؛ الصور تحتاج `alt` (و`alt=""` للزخرفية)؛ الأيقونات الزخرفية `aria-hidden="true"`؛ العناوين هرمية `<h1>`–`<h6>`.
- **حالة التركيز**: كل عنصر تفاعلي يحتاج حالة تركيز مرئية (`focus-visible:ring-*` أو ما يعادلها)؛ ممنوع `outline-none` بلا بديل تركيز؛ يُفضَّل `:focus-visible` على `:focus`.
- **النماذج**: كل إدخال يحتاج `autocomplete` و`name` ذا معنى؛ استخدم النوع الصحيح (`email`/`tel`/`number`) و`inputmode` المناسب؛ الملصقات قابلة للنقر؛ أخطاء التحقق تُعرض بجانب الحقل ويُركَّز أول خطأ عند الإرسال؛ placeholder يعرض نمطًا مثالًا وينتهي بـ `…`.
- **الحركة (Animation)**: احترم `prefers-reduced-motion`؛ احرّك `transform`/`opacity` فقط؛ ممنوع `transition: all` — اذكر الخصائص صراحة.
- **الطباعة**: `…` لا `...`؛ في أعمدة/مقارنات الأرقام استخدم `tabular-nums`؛ على العناوين `text-wrap: balance` أو `text-pretty`.
- **معالجة المحتوى**: حاويات النصوص الطويلة تحتاج `truncate`/`line-clamp-*`/`break-words`؛ أبناء `flex` يحتاجون `min-w-0` ليعمل القص؛ عالج الحالات الفارغة (لا تعرض واجهة مكسورة لسلاسل/مصفوفات فارغة).
- **الصور**: `<img>` بأبعاد صريحة `width`/`height` (منع CLS)؛ صور أسفل الطيّ `loading="lazy"`.
- **الأداء**: القوائم الكبيرة (>50 عنصرًا) تُرقّمن (virtualize) أو `content-visibility: auto`؛ لا قراءات تخطيط أثناء `render`؛ الحقول ذات التحكّم المحكوم يجب أن تكون رخيصة لكل ضغطة.
- **التنقل والحالة**: الأفعال الخطرة تتطلب تأكيدًا (modal) أو تراجعًا — لا تنفيذ فوري؛ الروابط بـ `<a>`/`<Link>`.
- **اللمس**: `touch-action: manipulation`؛ في المودالات/الأدراج `overscroll-behavior: contain`؛ تجنّب التمرير/الضغط غير المقصود.
- **المناطق الآمنة**: منع الأشرطة غير المرغوبة بإصلاح المحتوى المتجاوز؛ استخدم `flex`/`grid` بدل قياس JS للتخطيط.
- **الأرقام والعملات**: للعرض استخدم `Intl.NumberFormat` (بدل صيغ مكتوبة يدويًا)؛ والاستثناء الوحيد للتواريخ هو قاعدة `Date Fields Rule` أعلاه.
- **ممنوعات (Anti-patterns)**: `user-scalable=no`/`maximum-scale=1`؛ `onPaste`+`preventDefault`؛ `transition: all`؛ `outline-none` بلا بديل؛ `<div>` بنقرة (يجب `<button>`)؛ صور بلا أبعاد؛ مدخلات بلا ملصقات؛ أزرار أيقونات بلا `aria-label`؛ صيغ تاريخ/رقم مكتوبة يدويًا؛ `autoFocus` بلا مبرر.

# Deploy Reminder (Mandatory — apply to every change that touches EF migrations)

هذا النظام يعمل بقاعدة بيانات **PostgreSQL فقط** في التشغيل (`DocGeneratorPostgresDbContext`، هجراته في `backend\src\DocGenerator.Infrastructure\Persistence\MigrationsPostgres`). أُزيل مسار SQLite التشغيلي بعد `ADR-0001`، ولا هجرات SQLite بعد `P0-02`. أي تغيير يضيف أو يعدّل هجرات EF **لا يُطبَّق على القواعد الموجودة عند النشر تلقائيًا**، فيجب:

- في تقرير الإنجاز النهائي لأي مهمة تتضمن هجرات جديدة، ذِكر الهجرات بأسمائها وعددها.
- كتابة تنبيه صريح للمستخدم بوجوب التطبيق في نافذة النشر: `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط**. لا تُشغّل `--context DocGeneratorDbContext` (لا هجرات له).
- عدم اعتبار المهمة «منجزة» قبل أن يُقرّ هذا التنبيه في التقرير، لأن نسيان التطبيق يؤدي لفشل تشغيل فعلي («no such column: …») رغم نجاح الاختبارات محليًا.
- المرجع العملي للمستخدم: `RUN_GUIDE.md` §9 «تطبيق هجرات قاعدة البيانات عند النشر».

## ⚠️ تذكير الهجرات المعلّقة (Migration Watchlist — راجعه قبل كل نشر)

**P0-02 (2026-11-14):** سُحقت الهجرات إلى Baseline واحد. القائمة التراكمية في `RUN_GUIDE.md` §9؛ كل هجرة جديدة تُضاف إليها فور إنشائها، وتُشطب فقط بعد `dotnet ef database update` ناجح في البيئة المستهدفة.

- **الحالة (2026-11-30):** الهجرات العشر **مطبّقة جميعها** على بيئة `Render` التجريبية الحية
  (`docgen-1-tt3j`): `__EFMigrationsHistory` = **10 صفوف**، **52** جدولًا، 16 مشغّلًا غير
  داخلي، والفهرس `IX_Documents_CreatedAt_Id` موجود و`indisvalid = true`، و`pg_trgm` مفعّل.
  الدليل: `docs/audit/436-migrations-applied-render-20261130.md`. **لا هجرة معلّقة على تلك
  البيئة**، وآخر نشر (`50abd5ce`) أقلع بنجاح.
- **الحالة (2026-12-06):** أُضيفت هجرتا `AddPublicEntityIntervener` و`AddPublicEntityRestoration`
  وطُبّقتا على البيئة الحية (أمر `dotnet ef database update --context DocGeneratorPostgresDbContext`
  فقط) ⇒ `__EFMigrationsHistory` = **13 صفًّا**، و`dotnet ef migrations list` = 13 مطبّقة و**0
  معلّقة**. الهجرتان غير هدّامتين للبيانات (الأولى جداول/أعمدة + قيد، والثانية قيد `CHECK` فقط).
- **الحالة (2026-12-07):** أُضيفت هجرة `AddRestorationSourceFields` (ثلاثة أعمدة نصية قابلة للفراغ
  على `Documents` لحقول «الملف المرمم») **وطُبّقت على البيئة الحية (Supabase) 2026-12-07** بأمر
  `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط ⇒ `__EFMigrationsHistory`
  = **14 صفًّا، 0 معلّقة** (`migrations list`)، والأعمدة الثلاثة موجودة، وعدد صفوف `Documents`
  وحجم القاعدة لم يتغيرا. إضافية وآمنة (بلا قيود/فهارس/جداول وبلا إعادة كتابة جدول —
  `ADD COLUMN … NULL` يقفل `ACCESS EXCLUSIVE` لحظيًا). النسخة الاحتياطية والدليل في
  `docs/audit/466-addendum2-ci-and-migration-applied-20261207.md`.
- **سجل الهجرات (مرجع أي بيئة جديدة):**
  - `20261114101737_InitialPostgresBaseline`
  - `20261114140029_AddIdempotencyResponseMetadata` (`P0-04`)
  - `20261114160957_P0_06_OptimisticConcurrency` (`P0-06`: 12 عمود `Version`)
  - `20261114175636_P0_07_SafeConstraints` (`P0-07`: `CHECK Version >= 0` + فهرس)
  - `20261114211659_P0_07b_AmountConstraints` (`P0-07b`: 15 قيد مبالغ — تعتمد على البيانات،
    شغّل `scripts/p0-07b-preflight.sql` قبل بناء قاعدة جديدة)
  - `20261121025258_P3_02_PortalSearchIndexes` + `20261121034750_P3_02_PortalSearchIndex`
    (`P3-02`: `pg_trgm` + فهرس GIN)
  - `20261126111327_AddDataProtectionKeys` (`P6-01b`)
  - `20261127105840_W1_DepositExecutedBackfill` (هجرة بيانات متكررة)
  - `20261128201441_W8b_DocumentsCreatedAtIdIndex` (فهرس `CONCURRENTLY`؛ لا تُطبّق سكربت
    `--idempotent` لها)
  - **`20261205113752_RemoveExecutedHeirsTable` (`W13` — مطبّقة على Supabase):** حذف جدول
    `ExecutedHeirs` بعد نمذجة «الوارث أولًا» لأطراف «منفذ عليه/عرض وايداع». **هجرة حذف** —
    نسخة احتياطية مُتحقَّقة إلزامية قبلها. تُطبّق قبل نشر نسخة `W13` فقط بـ
    `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  - **`20261205180913_AddPublicEntityIntervener` («الجهة العامة متدخلة» — مطبّقة 2026-12-06):**
    جدولان (`IntervenerPublicEntities`, `IntervenerParties`) + أربعة أعمدة على `Documents`
    (`InterventionDate`, `PublicEntityLetterNumber`, `PublicEntityLetterDate`, `InterventionSubject`)
    + إعادة قيد `CK_Documents_GeneralEntitySide` ليشمل `intervener`. إعادة بناء القيد تقتضي قفلًا
    لحظيًا (`ACCESS EXCLUSIVE`) على `Documents`. تُطبّق قبل النشر بـ
    `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  - **`20261206104946_AddPublicEntityRestoration` («الجهة العامة طالبة ترميم» — مطبّقة 2026-12-06):**
    صفر جداول/أعمدة: إعادة بناء قيد `CK_Documents_GeneralEntitySide` فقط ليشمل `restoration`
    (صفة خامسة نسخة طبق الأصل من `applicant`). إعادة بناء القيد تقتضي قفلًا لحظيًا
    (`ACCESS EXCLUSIVE`) على `Documents`. تُطبّق قبل النشر بـ
    `dotnet ef database update --context DocGeneratorPostgresDbContext`.
  - **`20261207061248_AddRestorationSourceFields` (حقول «الملف المرمم» — مطبّقة 2026-12-07):**
    ثلاثة أعمدة نصية قابلة للفراغ على `Documents` (`RestoredFileNumber` varchar(100),
    `RestoredFileType` varchar(100), `RestoredFileYear` varchar(50)) — بلا قيود/فهارس/جداول
    وبلا إعادة كتابة جدول (`ADD COLUMN … NULL` يقفل `ACCESS EXCLUSIVE` لحظيًا). طُبّقت بـ
    `dotnet ef database update --context DocGeneratorPostgresDbContext` (`__EFMigrationsHistory`
    = 14 صفًّا، 0 معلّقة).
  - **`20261214092444_AddDocumentStatusHistory` (سجل حالات الملف — إحصاءات نهاية الفترة):**
    جدول جديد `DocumentStatusHistory` + خمسة فهارس as-of/حركة/مراجع؛ **مطبّقة على بيئة
    Supabase الحية 2026-12-15** بعد نسخة احتياطية كاملة لمخطط `public` مُتحقَّقة بـ`SHA-256`
    و`pg_restore`، وبأمر `dotnet ef database update --context DocGeneratorPostgresDbContext`
    **فقط** ⇒ 15 صفًّا، 0 معلّقة. الدليل والتفاصيل:
    `docs/audit/478-statistics-migration-applied-supabase-20261215.md`.
  - **`20261223091804_AddPrecautionarySeizureFields` (نوع السند «احتياطي» — مطبّقة 2026-12-23):**
    عمودان قابلان للفراغ على `Documents` (`PrecautionaryType` varchar(20)،
    `PrecautionaryExecutionDate` timestamp with time zone) + خمسة قيود `CHECK` جديدة +
    إعادة إنشاء `CK_Documents_ExecStatus` ليشمل `'منفذ'`. **طُبّقت على بيئة `Supabase` الحية
    2026-12-23** بأمر `dotnet ef database update --context DocGeneratorPostgresDbContext`
    **فقط** ⇒ `__EFMigrationsHistory` = **16 صفًّا، 0 معلّقة**.
  - **`20261224075634_AddLawsuitBaseNumber` (رقم أساس الدعوى للاحتياطي — مطبّقة 2026-12-24):**
    عمود نصي قابل للفراغ على `Documents` (`LawsuitBaseNumber` varchar(100)) + قيد `CHECK` واحد
    (`CK_Documents_LawsuitBaseNumber_RequiresPrecSel`) يربطه بنوع السند «احتياطي». **طُبّقت على
    بيئة `Supabase` الحية 2026-12-24** بأمر
    `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** ⇒
    `__EFMigrationsHistory` = **17 صفًّا، 0 معلّقة** (`migration-history-check`: الملفات 17،
    المطبَّق 17، المعلّق 0). الدليل: `docs/audit/484-migration17-applied-supabase-20261224.md`.
  - **`20261224095817_AddAssetMovableDescription` (وصف «منقولات أخرى» — مطبّقة 2026-12-24):**
    عمود نصي قابل للفراغ على `Assets` (`MovableDescription` varchar(1000)) لنوع «منقولات أخرى».
    **طُبّقت على بيئة `Supabase` الحية 2026-12-24** بأمر
    `dotnet ef database update --context DocGeneratorPostgresDbContext` **فقط** ⇒
    `__EFMigrationsHistory` = **18 صفًّا، 0 معلّقة** (`migration-history-check`: الملفات 18،
    المطبَّق 18، المعلّق 0). إضافية وآمنة. الدليل:
    `docs/audit/485-migration18-applied-supabase-20261224.md`.
- **الحالة (2026-12-24):** بيئة `Supabase` الحية على **18 صفًّا مطبّقًا** (آخرها
  `AddAssetMovableDescription`)، و**0 هجرة معلّقة** (`dotnet ef migrations list` بلا `Pending`).
  لا توجد هجرة تحتاج تطبيقًا قبل نشر النسخة الجديدة.
- **لأي بيئة جديدة (staging/إنتاج فعلي):** ابدأ من الصفر وطبّق القائمة بالترتيب عبر
  `dotnet ef database update --context DocGeneratorPostgresDbContext`، بعد نسخة احتياطية
  مُتحقَّقة وفحص `p0-07b` إن كانت البيانات قائمة.
- **قبل أي نشر:** افتح `RUN_GUIDE.md` §9 وتأكد أن البيئة المستهدفة على **18 صفًّا مطبّقًا**
  ولا هجرة معلّقة (`dotnet ef migrations list` بلا `Pending`). أي بيئة لم تُطبّق الهجرتين
  السابعة عشرة (`AddLawsuitBaseNumber`) والثامنة عشرة (`AddAssetMovableDescription`) يجب أن
  تُطبّقهما قبل تشغيل النسخة الجديدة (بيئة `Supabase` الحية مطبّقة للاثنتين).
- **عند إنشاء هجرة جديدة:** أضِف سطرها إلى القائمة **في نفس التغيير**.
- **⚠️生产工艺:** `Database:AutoMigrate=false` في الإنتاج ⇒ التطبيق **يرفض الإقلاع** إن كانت
  الهجرات غير مطبّقة. **طبّق قبل نشر النسخة، وإلا انقطاع إقلاع مقصود.**

# Independent Review & Mutation Testing (Mandatory — applies to every change)

**الكاتب لا يكون المراجع.** المراجعة الذاتية (critical/adversarial من الجلسة نفسها) تحضير
مقبول، لكنها **لا** تُسمّى «مراجعة مستقلة» ولا تُغلق بها مرحلة. قبل دمج أي تغيير سلوكي
(واجهة/خلفية/عقد/هجرة) أو أي مراجعة بأثر رجعي:

- **مراجع مستقل فعليًا**: جلسة/وكيل منفصل (أو شخص آخر) يقرأ `git diff base..head`
  واللقطات والاختبارات دون تعديل الملفات. مهارة `independent-review` تحمل الإجراء الكامل.
- **كل ادعاء موسوم**: `مثبت` (أمر/اختبار/تشغيل فعلي)، `تحليل ثابت` (قراءة كود فقط)،
  أو `غير مثبت` (يُرفض). لا تُكتب «جُرّب فعلًا» بلا أمر ونتيجة، ولا تُقدَّر الأعداد
  (أسطر/اختبارات/طلبات) بلا قياس.
- **طفرة فعلية لكل اختبار جديد/حاسم**: عطّل السلوك المقصود ← شغّل الاختبار المتأثر ←
  أعد التغيير فورًا. إن مرّت الطفرة فاختبارك أجوف: أضف/قوِّ الاختبار قبل الإغلاق.
- **مسار الخطأ أولًا**: لا يُقبل أن يعرض خطأ جلب «لا توجد بيانات» أو صفرًا كاذبًا، ولا
  أن يضيع آخر بيانات ناجحة بسبب فشل شبكة.
- **التصحيح لا يحرّر اللقطة المجمّدة**: يُضاف **ملحق مؤرخ** جديد يذكر الادعاء الخاطئ
  والدليل والإصلاح، ويُحدَّث سجل الدين إن كان النطاق بأثر رجعي.
- **حكم صريح**: `BLOCK` / `APPROVE WITH FOLLOW-UP` / `APPROVE`؛ لا دمج مع `BLOCK`،
  و`FOLLOW-UP` يتطلب بندًا موثّقًا لا وعدًا شفهيًا.
- **دين المراجعة القديم**: يُدار في `docs/REVIEW_DEBT.md` بموجات مخاطرة (بيانات/أموال/
  صلاحيات أولًا)، ولا يُؤجَّل كله إلى ما بعد الخطة. كل موجة: نطاق محدد + مراجع مستقل
  + طفرات + ملحق + سطر سجل يُشطب عند الإغلاق.
- **لا أسرار في أي تقرير مراجعة**، ولا لصق لسلاسل اتصال/رموز؛ اذكر الملف/السطر والإجراء.

# Branch Protection (Mandatory — applies to every session)

الفرع الحي الوحيد هو `master` (الفرع `main` متقادم ومحذوف من البعيد — محتواه محفوظ بوسم `archive/main-20261004`).

- **لا دفع مباشر إلى `master` أبدًا** — كل عمل على فرع (`feature/…` أو `refactor/…` أو `docs/…`) ثم `PR`؛ حماية الفرع في `GitHub` (`Settings` ← `Branches`) تشترط `PR` + نجاح فحوصات `CI` الستة (`backend` + `frontend` + `guards` + `audit` + `backend-postgres` + `migration-guard`) + منع `force-push`/الحذف.
- **لا دمج قبل اخضرار البوابات الست على الفرع**: `dotnet test` للخلفية (`SQLite` و`PostgreSQL`)، و`npx oxlint src` و`npx tsc -b` و`npx vitest run` و`npm run build` للواجهة، وحارس الهجرات.
- سلوك موصوف في السياق (`docs/audit/00-PROJECT-CONTEXT.md` §2–§8) لا يُغيَّر بلا موافقة المالك الصريحة — يُبلَّغ كسؤال أولًا.

# Docs Policy (Mandatory — docs/audit lifecycle)

- وثائق `docs/audit/` اللقطية (اكتشاف/عدّ/تحقق بتاريخ لحظي) لا تُحرَّر بعد تجميدها — أي تحديث يكون بوثيقة/ملحق جديد مؤرخ، لا بتحرير اللقطة.

