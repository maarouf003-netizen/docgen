# ملحق 2 — تصحيحات الجولة الثانية (BLOCK → إعادة مراجعة ثالثة)

> **التاريخ:** 2026-12-14
> **الوثيقة:** تكملة `docs/audit/472-addendum1-corrections-20261214.md` بعد حكم الجولة
> الثانية `BLOCK`.
> **الحالة:** التصحيحات منفَّذة؛ **بانتظار إعادة المراجعة المستقلة الثالثة**.
> **لا أسرار** في هذه الوثيقة.

## 1) R2-B1 — اختبار B1 التكاملي (مُغلق)

- سبب الفشل: الاختبار كان يضبط `CreatedAt = DateTime.UtcNow` (14/12/2026) بينما حدث
  العودة من `TestClock` (1/8/2026)، فيقصّ الكاتب التاريخ إلى 14/12 ويوسمه `approximate`.
- الإصلاح: `CreatedAt` ثابت `2026-06-01 09:00 UTC` (قبل الحدث) في
  `ReturnFromReferred_Partial_UsesEventDate_NotOldForcedExecutionDate`.
- **الوسم:** إصلاح تحليل ثابت + الاختبار ما زال `PostgresFact` (يُثبت في `backend-postgres`).

## 2) R2-M1 — حارس معماري غير قابل للتجاوز (مُغلق)

- استُبدل المحلّل النصي بمحلّل **شجرة Roslyn**:
  - مراجع `Microsoft.CodeAnalysis(.CSharp)` من SDK نفسه (`$(MSBuildSDKsPath)/../Roslyn/bincore`)
    بلا حزمة NuGet إضافية (تفاديًا لتبعية تُدخل `NU1903` في بيئة بلا شبكة).
  - يلتقط الإسنادات في: الدوال العادية، expression-bodied، الأنواع المتداخلة،
    اللاندات (تُنسب للدالة الأم)، و**object initializers لـ`new Document` فقط**
    (لا مخطّطات DTO).
  - الاستثناءات بمفتاح (ملف، نوع، دالة).
- اختبارات ضبط: الأشكال الأربعة الملتبسة تُكتشف (بما فيها expression-bodied ونوع متداخل
  وinitializer)، ومخطّط DTO لا يُبلَّغ زورًا، والاستثناء لا يسري بالاسم وحده.
- طفرة فعلية: `private static void MutationProbe(Document doc) => doc.ExecStatus = …;`
  داخل `DocumentStatusCommands` ⇒ الحارس **فشل** وحدد `[UpdateDocumentStatusCommandHandler.MutationProbe]`،
  ثم أُزيلت. والطفرة بنوع متداخل/initializer يغطيها اختبار الضبط.

## 3) R2-M2 — ادعاء تسجيل المناب (مُغلق)

- الادعاء السابق «Draft → Circulating» **خاطئ**: المصنّف يعدّ المناب الجاري «متداولًا»
  حتى قبل التسجيل (§1.3 بند 2)، فالصف عند التسجيل `FromBucket = ToBucket = Circulating`
  مع تغيّر `IsDraft` فقط.
- أُضيف اختبار `DelegationTargetRegistration_RecordsRow_EvenWhenBucketsStayCirculating`
  يثبت وجود الصف، أن السلّتين `Circulating`، أن الحالات فارغة، وأن التاريخ = تاريخ القيد.
- الكتابة داخل معاملة التسجيل ثابتة بتحليل الكود (نفس `_uow.SaveChangesAsync`).

## 4) R2-Minor

- عودة غير جزئية: توثيق أن `StruckOffDate` يُستخدم تاريخ حدث إن قُدّم، وإلا لحظة العودة
  (في تعليق `ForReturnFromReferredToStart`).
- تعليق allowlist لـ`DocumentText.FillDerivedFields` صُحّح ليذكر مرآة الإنابة أيضًا.
- وصف 471 لصف المناب صُحّح إلى «مسودة عند الإنشاء ثم مقيد عند التسجيل».

## 5) الدين الأمني (أُغلق بالترقية، لا بالكبح)

- `Microsoft.IdentityModel.Tokens 8.19.2` كان يسحب `Microsoft.Bcl.Cryptography 10.0.2`
  الحامل لـ`GHSA-jhxf-6qff-p2jg` (عالي).
- **الإغلاق:** تثبيت صريح `Microsoft.Bcl.Cryptography 10.0.16` (المُصحَّح) في
  `Directory.Packages.props` + `DocGenerator.Api` + `DocGenerator.Infrastructure`،
  وتحديث ملفات `packages.lock.json`. **لم يبقَ أي `NuGetAuditSuppress`.**
- **الدليل:** `dotnet restore --force-evaluate` نظيف، و
  `dotnet list DocGenerator.sln package --vulnerable --include-transitive` بلا حزم متأثرة،
  والبناء بلا `NU1903`.
- **ملاحظة:** أي نصيحة مستقلة لـruntime `Microsoft.NETCore.App` تُعالَج بترقية runtime في
  نافذة النشر (خارج المستودع) — لا كبح في الكود.
- **الوسم:** مثبت (أوامر أعلاه).

## 6) البوابات بعد التصحيح

| الأمر | النتيجة |
|---|---|
| `dotnet restore DocGenerator.sln --locked-mode` | نجاح |
| `dotnet build DocGenerator.sln` (بلا `--no-restore`) | 0 Warning / 0 Error |
| `Application.Tests` | Passed 1068 / Failed 0 / Skipped 1726 |
| `Architecture.Tests` | Passed 44 / Failed 0 |
| `Api.Tests` | Passed 956 / Failed 0 / Skipped 653 |
| حراس الهجرة الثلاثة | نظيفة (15 هجرة) |

## 7) المطلوب

إعادة مراجعة مستقلة ثالثة لنفس النطاق، والتحقق من:
1. اختبار B1 التكاملي (لا يمكن إثباته محليًا — PostgreSQL).
2. الحارس Roslyn: إعادة طفرات expression-bodied/nested/initializer.
3. شكل صف تسجيل المناب والادعاء المصحَّح.
4. قبول أو رفض كبح `NuGetAuditSuppress` المضيّق مقابل بند الدين.
5. حكم جديد `APPROVE` / `APPROVE WITH FOLLOW-UP` / `BLOCK`.

> **تنبيه الهجرة:** `20261214092444_AddDocumentStatusHistory` ما تزال غير مطبّقة؛ التطبيق
> `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط قبل نشر النسخة.
