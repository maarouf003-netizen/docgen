# مراجعة مستقلة — إغلاق متابعة F3 (تغطية `intervener` في الأرشيف/البحث/مرساة الإحصاء)

> **التاريخ:** 2026-12-09 · **المراجع:** جلسة المراجعة المستقلة (ليست جلسة الكاتب).
> **الفرع:** `test/side-matrix-intervener-coverage` · **الرأس:** `331cfdf1` · **القاعدة:** `master` = `46ea2b7f`.
> **الوثائق المجمّدة (لا تُحرَّر):** التقرير الأصلي + `addendum1` + `addendum2`.
> **لا أسرار** في هذا التقرير.

**الحكم النهائي: `APPROVE WITH FOLLOW-UP`** — تغطية F3 أُضيفت صحيحة ومُوجَّهة، والتوقعات مطابقة
لسلوك `ApplicantFamily` ومرساة `PeriodDate`. **إثبات التنفيذ يبقى في بوابة `backend-postgres`**
(بيئة المراجعة بلا Postgres)، مع ملاحظتين توثيقيتين غير حاجزتين.

---

## 1) الفرق — `git diff master..HEAD`

| الملف | التغيير |
|---|---|
| `backend/tests/DocGenerator.Api.Tests/SideMatrixPostgresTests.cs` | +78: `ArchiveLists_Include_Intervener` (القائمة/البحث + أرشيف المشطوب + أرشيف المنفذ) |
| `backend/tests/DocGenerator.Application.Tests/IntervenerStatisticsAnchorTests.cs` | جديد 81: صنف `PostgresDbTest` + اختبارا مرساة `PeriodDate` والاحتياط إلى `CreatedAt` |
| `docs/REVIEW_DEBT.md` | سطر واحد: F3 مغلق ويذكر الاختبارين |

**صفر تغيير إنتاجي**، **صفر هجرة** (`git diff --name-status` = 3 ملفات فقط).

---

## 2) جدول الادعاءات (موسومة)

| # | الادعاء | الوسم | الدليل |
|---|---|---|---|
| 1 | اختبار `ArchiveLists_Include_Intervener` موجود ويبذر 4 ملفات `intervener` (متداول/مشطوب/منفذ بالتسوية/محال) | **مثبت** | `SideMatrixPostgresTests.cs:139–220`؛ يستعمل `SeedBaseAsync`/`NewDocument` القائمين في الملف نفسه |
| 2 | تواقيع الاستدعاء صحيحة: `SearchListAsync`=17، `SearchStruckOffListAsync`=14، `SearchExecutedListAsync`=9 | **مثبت** | `Search.cs:54–71` (17 وسيطًا)؛ `Archive.cs:47–61` (14)؛ `Archive.cs:260–269` (9)؛ الاستدعاءات تمرّر 17/14/9 بالترتيب نفسه (page/perPage/ct/ownerSection/cursor/side) — والبناء `-warnaserror` أخضر |
| 3 | التوقعات تطابق سلوك `ApplicantFamily` | **تحليل ثابت** | القائمة الرئيسية: `ApplySearchFilters` (`Search.cs:309–322`) يستثني `StateStruckOff`/`ReferredToStart`/`ExecutedBySettlement` — والمتداول (`ExecStatus=''`) داخل؛ أرشيف المشطوب (`Archive.cs:113–114`) = `ApplicantFamily && ExecStatus==StateStruckOff` ⇒ `intervener` داخلة؛ أرشيف المنفذ (`Archive.cs:315–321`) = `ApplicantFamily && (ExecutedBySettlement\|DelegationExecuted\|Recovered\|Forcibly كامل)` ⇒ داخلة. قائمة المشطوب/المنفذ **لا تشمل** المتداول والمحال ⇒ تستثناءات القائمة الرئيسية صحيحة |
| 4 | `IntervenerStatisticsAnchorTests` صنف `PostgresDbTest` باختبارَي `[PostgresFact]` | **مثبت (اكتشاف)** | Application **Skipped: 1718 → 1720 (+2)** في التشغيل الفعلي |
| 5 | مرساة `PeriodDate` لـ`intervener` = `InterventionDate ?? CreatedAt` | **تحليل ثابت** | `StatisticsRepository.Manager.cs:65–70` (المسار الأول) — و`PeriodDateFromCreatedAt` لـ`intervener` = `InterventionDate == null` (سطور 75–80) |
| 6 | `TotalFiles = active + drafts + deferred + referredToStart` والاعتماد على `ExecStatus='' && !IsDraft ⇒ active` | **تحليل ثابت** | `StatisticsRepository.Aggregate.cs:172–178` و`182`؛ لا فرع خاص بـ`intervener` يقطع قبل `active++` (الفروع القاطعة لـ`Executed`/`Deposit` فقط، سطور 64–106) |
| 7 | وسم الاحتياط: intervener بلا `InterventionDate` ⇒ `PeriodDateFallbackCount=1` ولا يُنسب إلى «تعذّر تاريخ القيد» | **تحليل ثابت** | `Aggregate.cs:56–60` (`PeriodDateReceiptMissing` للـexecuted/deposit فقط، ثم `PeriodDateFromCreatedAt`)، و`Manager.cs:81–83` |
| 8 | صحة البذر: `CreatedById` غير قابل للفراغ، مستخدم مبذور، تواريخ منتصف الشهر Utc | **تحليل ثابت** | `SeedBranchAndOwnerAsync` تُنشئ `Branch`+`User{Username="u1",Role=Lawyer,BranchId}` وتعيد `(branchId,userId)`؛ `PasswordHash` افتراضيه `""` و`User.cs:14` غير nullable ⇒ لا انتهاك NOT NULL؛ `NewIntervener` يضبط `ExecStatus=string.Empty` (وإلا لَسقط الصف من فلتر `!=` في `Manager.cs:20`) و`IsDraft=false`؛ التواريخ 12:00Z في 15/20 من الشهر ⇒ آمنة لحدود نافذة دمشق (±3 ساعات) |
| 9 | دليل الاكتشاف العددي: Api tests **958 Passed** (+1)، Application Skipped **1720** (+2) | **مثبت (تشغيل)** | التشغيل الفعلي أدناه — مطابق تمامًا للادعاء |
| 10 | `docs/REVIEW_DEBT.md` يذكر الاختبارين ويغلق F3 | **مثبت** | `REVIEW_DEBT.md:326` — يُسمّي `SideMatrixPostgresTests.ArchiveLists_Include_Intervener` و`IntervenerStatisticsAnchorTests` ومرساة `PeriodDate`، ويحفظ شرط B1 (`backend-postgres`، Skipped=653) |

---

## 3) «الطفرات» — تحليل ثابت (Postgres غير متاح) + قياس محلي

بيئة المراجعة بلا `DOCGEN_TEST_POSTGRES`، والاختبارات الجديدة `[PostgresFact]`/`[Fact]+return` ⇒
تُتخطّى محليًا. لذلك نُفِّذت الطفرات وصُنِّف الأثر، مع **قياس محلي يُثبت أنها لا تُمسك إلا في
`backend-postgres`**.

| # | الطفرة | الاختبار المستهدف | قياس محلي (فعلي) | السلوك المتوقع في `backend-postgres` | التعليل |
|---|---|---|---|---|---|
| 1 | حذف `Intervener` من `DocumentSidePredicates.ApplicantFamily` | `ArchiveLists_Include_Intervener` | Api **958 Passed / 0 Failed** (لا تغيير) ⇒ الطفرة **لا تُمسك محليًا** | **يفشل** عند `Assert.Contains(struckId, …)` | أرشيف المشطوب/المنفذ يبني عضويته على `ApplicantFamily.Contains` (`Archive.cs:113`, `315`)؛ بحذف `Intervener` يصبح `intervener && StateStruckOff` لا يطابق شيئًا، و`intervener && ExecutedBySettlement` كذلك ⇒ الملفان المبذوران يغيبان عن قائمتهما |
| 2 | تغيير `PeriodDate` لـ`intervener` في `StatisticsRepository.Manager` إلى `CreatedAt` | `ManagerStats_Intervener_Anchor_Is_InterventionDate_Not_CreatedAt` | Application **1020 Passed / 0 Failed** (لا تغيير) ⇒ لا تُمسك محليًا | **يفشل** عند `Assert.Equal(1, may.TotalFiles)` | المرساة تصبح 1 آذار ⇒ `window` أيار [1/5,1/6) لا يحتوي الصف ⇒ `TotalFiles=0` (كذلك `PeriodDateFromCreatedAt` يبقى `false` لأن `InterventionDate != null`، فيُفلتر بنافذة الشهر المحلية بلا احتياط) |
| 2-بديل | تغيير المرساة إلى `RegistrationDate.DateParsed` | اختبارا الصنف | لا تُمسك محليًا | **يفشل** الاثنان | `RegistrationDate` غير مبذور ⇒ `PeriodDate = NULL` ⇒ استبعاد من النافذتين؛ وفي اختبار الاحتياط يصبح `PeriodDateFromCreatedAt=true` مع `PeriodDate=null` ⇒ `TotalFiles=0` بدل 1 |

كل الطفرات أُرجعت فورًا بـ`git checkout --` (`DocumentSidePredicates.cs`، `StatisticsRepository.Manager.cs`)،
والتحقق بعد الإرجاع: بناء `-warnaserror` أخضر والاختبارات الثلاثة خضراء بنفس أرقامها.

> **حدّ صريح:** لا يوجد أي اختبار محلي (غير Postgres) يغطي هذين المسارين، فالحكم على الطفرات
> **تحليل ثابت** لا «مثبت تنفيذيًا». الإثبات النهائي = بوابة `backend-postgres`.

---

## 4) البوابات (شُغّلت من المراجع على الشجرة النهائية)

| البوابة | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | **نجاح** — 0 Warning / 0 Error |
| `dotnet format --verify-no-changes --no-restore` | **نجاح** — `EXIT=0` |
| Application tests | **1020 Passed / 0 Failed** — Total 2740، **Skipped 1720** (+2 عن الأساس) |
| Api tests | **958 Passed / 0 Failed** — Total 1611، Skipped 653 (**+1 Passed** عن الأساس) |
| Architecture tests | **41 Passed / 0 Failed** |
| `backend-postgres` | **لم تُشغَّل** — بيئة بلا `DOCGEN_TEST_POSTGRES`؛ لا أدّعيها |
| الواجهة | غير متغيّرة في هذا الفرق ⇒ لا `vitest` (بحسب النطاق) |

---

## 5) الحكم والبنود

### F3 — **مغلق على مستوى الكود** ✅ (التنفيذ مشروط بالبوابة)
- التغطية المطلوبة في الجولة الثالثة نُفِّذت بالضبط: البحث/القائمة الرئيسية + أرشيف المشطوب +
  أرشيف المنفذ لصفة `intervener`، ومرساة `PeriodDate` (`InterventionDate`) مع الاحتياط إلى
  `CreatedAt` ووسم `PeriodDateFallbackCount`.
- التوقعات مبنية على الشروط الفعلية للاستعلامات (لا على الخريطة) ⇒ تمسك انحدار `ApplicantFamily`
  وانحدار المرساة (الطفرتان أعلاه).
- **الإغلاق التنفيذي:** باخضرار `backend-postgres` فقط (Skipped محليًا) — كما هو حال B1.

### متابعات غير حاجزة
1. **صياغة سجل الدين:** `REVIEW_DEBT.md:326` يعلن F3 «**مغلقة**» بينما لم تُثبت الاختبارات تنفيذيًا
   بعد. الأفضل: «F3 مغلق كتغطية؛ يُغلق نهائيًا باخضرار `backend-postgres`» — بنفس صياغة B1 في
   السطر نفسه (وهي موجودة بالفعل لـB1). غير حاجز لكنه يمنع «إغلاقًا ورقياً».
2. **صيغة الاكتشاف:** الاختبار الجديد في `SideMatrixPostgresTests` يستخدم `[Fact]` + عودة مبكرة
   (نمط الملف القائم)، فيظهر «Passed» محليًا بلا تحقق. مقبول للاتساق، لكن `[PostgresFact]` كان
   سيُظهر «Skipped» صريحًا (كما فعلت `IntervenerStatisticsAnchorTests`). غير حاجز.
3. **تقوية اختيارية:** أضف تأكيدًا سلبيًا في اختبار الأرشيف (المتداول لا يظهر في قائمة المشطوب/المنفذ،
   والمشطوب لا يظهر في المنفذ) — يرفع دقة الحارس بلا تكلفة تذكر.

---

## 6) حالة الشجرة

- لا دفع، لا commits، لم تُلمس `master`؛ الرأس ما زال `331cfdf1`.
- كل الطفرات أُرجعت، و`git status --short` = **فارغ** عدا هذا التقرير الجديد.
- لا ملفات إنتاج أو هجرات في الفرق.
