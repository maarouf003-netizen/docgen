# مراجعة مستقلة — المتدخلون وأوراثهم في أطراف الاستئناف — 2026-11-30

> **الفرع:** `feature/appeal-interveners` · **النطاق المراجَع:** `fe89b779..78c765fe`
> (‏`78c765fe` أُعيد تركيبه لاحقًا فأصبح `d5ba9dfe`؛ الملفات الخمسة المعنية متطابقة بين الاثنين:
> `git diff --stat 78c765fe d5ba9dfe -- <الملفات>` = فرق فارغ).
> **المراجِع:** جلسة مستقلة، بلا تعديل على المصدر (كل الطفرات في شجرة معزولة أُزيلت بعدها).
> **قاعدة الاختبار:** PostgreSQL محلي `127.0.0.1:55432` (مستخدم `postgres`، بلا كلمة مرور، `SSL Mode=Disable`).

## 1. الحكم

- **APPROVE** لمحتوى الالتزام المراجَع `78c765fe`/`d5ba9dfe`: التنفيذ مطابق للمطلوب، والطفرات الثلاث تُقتل،
  والبناء والاختبارات خضراء على قاعدة حقيقية.
- **BLOCK على الفرع في حالته الحالية** (`HEAD` = `a0a337da`، التزام لاحق بعد بدء المراجعة):
  أسقط بالخطأ سطرًا واحدًا `AddInterventions(doc, parties);` من `BuildAllParties`، فصارت نسخة الفرع
  لا تضيف المتدخل/الوريث إلى «المستأنف عليهم» — ويُثبت ذلك بفشل الاختبار الجديد نفسه على `a0a337da`
  (§5). لا دفع/دمج قبل إعادة السطر وإعادة تشغيل الاختبارات.

## 2. التحقق من المطلوب (كل ادعاء موسوم)

| البند | النتيجة | الوسم |
|---|---|---|
| `AddInterventions` يُستدعى في `BuildOptions` و`BuildAllParties` | نعم، نداء واحد لكل مسار؛ وحذفه من أي منهما يُفشل الاختبار (M-1/M-2) | **مثبت** |
| الأسماء: طبيعي ثلاثي/ممثل، اعتباري وعام `EntityName` | خلفية: `TripleOr(Name, Father, Family, RepresentativeName)` وإلا `Single(EntityName)`؛ واجهة: `triple(...) \|\| representativeName` وإلا `entityName` | **مثبت** (قراءة + اختبار) |
| أوراث المتدخل بنوع `intervention-heir` | يُبنون من `HeirName/HeirFather/HeirFamily`، والاستجابة تُسقِطها على `HeirDto.Name/Father/Family` (`DocumentDtos.cs:550`) وهو ما تقرأه الواجهة (`HeirDto`) | **مثبت** (قراءة) |
| عدم تغيير منطق الاتجاه/الاختيار/الباقي | التغيير البنيوي الوحيد: حذف `return options` من فرع الصفة وجعل `if (executedLike)` ← `else if`، وهي مكافئة لأن الفرع الأول مشروط بـ`direction == Appellants`؛ حساب «الباقي» لم يُمَس | **مثبت** (قراءة + 73/73) |
| تحميل `Interventions` و`Heirs` في مسار الإنتاج | `Repository.WithIncludes` يضمّن `Interventions.ThenInclude(i => i.Heirs)` (`Repository.cs:71-72`) فلا تصل القائمة فارغة عند قراءة حقيقية | **مثبت** (قراءة) |
| `kind` الجديد لا يكسر `AppealPartyDto`/اللقطات/العرض | `record AppealPartyDto(string Kind, int PartyId, string Name)` بلا قائمة أنواع مسموحة؛ العرض يطبع الأسماء فقط (`AppealDetailsBody.tsx:62,66`) | **مثبت** (قراءة) |
| لا تغيير `API`/`DTO`/هجرة | فرق الالتزام = 5 ملفات فقط (خدمة، اختبار خلفي، `appealOptions.ts`، اختباره، وثيقة 443)؛ لا `Migrations` ولا `generated.ts` | **مثبت** |
| مرآة الواجهة في الاتجاهين + `buildAllParties` | الإضافة موجودة في الفروع الأربعة، والاختبار يغطي الاتجاهين والباقي | **مثبت** (تشغيل) |
| غياب المتدخلين لا يكسر الخيارات القائمة | `(doc.interventions ?? [])`، وكل اختبارات مجلد `appeal` ناجحة | **مثبت** (تشغيل) |

## 3. الأرقام (تشغيل فعلي)

- بيئة معزولة `git worktree` على `78c765fe` (خارج شجرة العمل المشتركة، لتفادي تعديلات جارية متزامنة)، أُزيلت بعد الانتهاء.
- `dotnet build backend/DocGenerator.sln -warnaserror` → **Build succeeded، 0 تحذير، 0 خطأ** (46.5s).
- `DOCGEN_TEST_POSTGRES=Host=127.0.0.1;Port=55432;Database=docgen_test;Username=postgres;SSL Mode=Disable` و`DOCGEN_REQUIRE_POSTGRES=1`؛
  `dotnet test backend/tests/DocGenerator.Application.Tests --no-build --filter "FullyQualifiedName~DocumentAppealServiceTests"`
  → **Failed 0 / Passed 73 / Skipped 0** (4m53s) — أي أن Postgres استُخدم فعلًا لا تُخطّي.
- `npx tsc -b` → نظيف (`exit=0`).
- `npx vitest run src/components/appeal` → **7 ملفات / 40 اختبارًا ناجحة**؛ و`appealOptions.test.ts` وحده **5/5**.

## 4. الطفرات (كل طفرة أُعيدت ثم استُرجعت، والشجرة النهائية نظيفة)

| # | الطفرة | النتيجة | الدليل |
|---|---|---|---|
| `M-1` | حذف `AddInterventions(doc, options)` من `BuildOptions` | **قُتلت** | `1 failed / 0 passed` — `ArgumentException: أحد المستأنفين المختارين لا يتبع أطراف الملف` |
| `M-2` | حذف `AddInterventions(doc, parties)` من `BuildAllParties` | **قُتلت** | `1 failed` — `Assert.Contains() Failure: Filter not matched in collection` (سطر الاختبار 285) |
| `M-3` | حذف `...interventionOptions(doc)` من `buildAllParties` (فرع executed) في الواجهة على البلوب المراجَع `e55c9916` | **قُتلت** | `1 failed \| 4 passed` (5) |

- بعد الاسترجاع: إعادة بناء الحل + `--filter "FullyQualifiedName~IntervenerAndHeir"` → **1/1 ناجح**، و`git status` في الـworktree المعزول نظيف.

## 5. الحادثة الحرجة (سبب BLOCK) — تفصيل

1. أثناء المراجعة، أنشأت جلسة التنفيذ التزامًا جديدًا **`a0a337da`** («refactor(appeals): name intervention party kinds…»)
   من **نفس مجلد العمل** الذي كانت فيه طفرة `M-2` اللحظية (سطر محذوف)، فالتُقط الحذف في الالتزام:
   `git show a0a337da -- …/DocumentAppealService.Parties.cs` يُظهر `- AddInterventions(doc, parties);` وحده
   (مع إضافة `KindIntervention`/`KindInterventionHeir` في `AppealSnapshotSerializer` وتحديث تعليق `AppealDtos`).
2. هذا يتعارض مع اختبار الميزة نفسه (يتوقع `intervention-heir` في `Appellees`). **إثبات أحمر (مثبت):** في شجرة معزولة،
   `git checkout --detach a0a337da` ثم بناء مشروع الاختبار ثم `dotnet test --filter …IntervenerAndHeir`
   → **Failed 1 / Passed 0**.
3. الشجرة الحالية تحمل فوق ذلك تعديلًا **غير مُودَع** (منطق «المتوفي يُستبدل بوريثه» في الخلفية والواجهة + تعديل مباشر لوثيقة
   `443` المجمّدة) يتجاوز نطاق «أبقِ كل شيء كما هو»، ويعاني الغياب نفسه لسطر `AddInterventions(doc, parties)`. لم أراجعه ولم أعدّله.
4. **المطلوب قبل الدفع:** إعادة `AddInterventions(doc, parties);` في `BuildAllParties`، وتشغيل الحزمة كاملة؛
   وإن كان «استبدال المتوفي بوريثه» مطلوبًا فعلًا فبتأكيد المالك + ملحق مؤرخ (لا بتحرير لقطة مجمّدة).
5. **درس إجرائي:** لا تُطبَّق طفرات/تعديلات في مجلد عمل مشترك أثناء جلسات متزامنة؛ كل تحقق هذه المراجعة أُعيد في
   `git worktree` معزول عند `78c765fe` (وأُزيل بعدها) كي لا تلوّث الأدلة ولا تُلتقط في التزامات الآخرين.

## 6. متبقٍ (غير حاجب — `FOLLOW-UP`)

1. **تغطية**: لا اختبار لاسم متدخل **طبيعي** (والممثل الشرعي بديلًا)، ولا لمتدخل **عام**، ولا لمسار «مستأنفين» على ملف غير منفَّذ. (`تحليل ثابت`)
2. **فارق حافة عرض**: `entityName = ""` → الواجهة تعرض فراغًا (`?? '—'` لا يلتقط السلسلة الفارغة) والخلفية تعرض `—` (`Single`). يُرجَّح عدم وصوله (تحقق الإدخال)، ويمكن توحيده بـ`|| '—'`.
3. **توسيع حارس الأهلية**: `BuildSnapshots` يرفض عندما تكون خيارات المستأنف فارغة؛ بإضافة المتدخلين يصبح ملف بلا أطراف في جهته لكن بمتدخل قابلًا للاستئناف. لا اختبار يغطي الحالة الفارغة، والتغيير محتمل أنه مقصود لكنه سلوك جديد يستحق اختبارًا صريحًا.
4. **فرق ترتيب سابق**: الواجهة تبني ورثة «الباقي» من `executionApplicants.executedNaturalPersons` بينما الخلفية من `ExecutedHeirs` — قائم قبل هذا التغيير ولا يُعالَج في هذا النطاق.

> لا أسرار ولا سلاسل اتصال في هذا التقرير؛ بيئة الاختبار محلية فقط.
