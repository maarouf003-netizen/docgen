# `450` — إغلاق `W11-F1-b`: قتل الطفرة الناجية `M-14` في `BuildAllParties` — 2026-12-04

> **الفرع:** `test/w11-f1-b-build-all-parties` · **الأساس:** `origin/master` = `3931b831`.
> **الملفات:** `backend/tests/DocGenerator.Application.Tests/DocumentAppealServiceTests.cs`،
> `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا تغيير إنتاجي، لا هجرة، لا `API`/`DTO`.** التغيير اختباري بحت.

## 1. المصدر

المراجعة المستقلة `447 §1.3` أثبتت أن الطفرة `M-14` **نجت** من الحزمة كاملة (`77/77`):

> توسيع `IsEstateOnly` في `BuildAllParties` وحدها (`!(x.Heirs.Count > 0)` للطبيعيين).

أي أن استبدال شرط «إضافة لتركة + ورثة» بشرط «أي شخص له ورثة» داخل `BuildAllParties` لا يكشفه
أي اختبار. السطرآن المتأثران:

```csharp
foreach (var a in doc.ExecutionApplicants.Where(x => !IsEstateOnly(x.RepresentationType, x.Heirs.Count)))
foreach (var p in doc.ExecutedNaturalPersons.Where(x => !IsEstateOnly(x.RepresentationType, x.Heirs.Count)))
```

## 2. سبب الثغرة

الاختبار الموجود `Create_AppellantsDirection_OriginalAndEstatePersonWithHeirs_StaysSelectable`
يختار الشخص «أصالة وإضافة» **مستأنفًا**، فيُستبعد من «المستأنف عليهم» بحكم **الاختيار** لا بحكم
`BuildAllParties`؛ لذلك لا يلاحظ إسقاطه من سجل الأطراف. الاختبار الوحيد الذي يمسّ «الباقي» يخص
المتوفى «إضافة لتركة» (يُستبعد عمدًا من الجهتين)، فلا يغطي «أصالة وإضافة».

النتيجة العملية للطفرة: شخص حيّ «أصالة وإضافة» **غير مختار** يختفي من `Appellees` ⇒ خصومة ناقصة
(بطلان إجراء محتمل)، بلا أي اختبار يحمرّ.

## 3. الحارس الجديد

`Create_AgainstUs_UnselectedOriginalAndEstatePartiesWithHeirs_StayInAppellees`:

1. ملف «منفذ عليه» بطبيعيين (`سامر`, `فادي`).
2. طالب تنفيذ جديد «أصالة وإضافة» + وريث.
3. `سامر` يُحوَّل إلى «أصالة وإضافة» + وريث.
4. يُختار `فادي` (طبيعي عادي) مستأنفًا — أي أن الطرفين «أصالة وإضافة» **غير مختارين**.
5. التأكيدات:
   - `Appellants` = `فادي` وحده.
   - `Appellees` يحوي `execution-applicant` بالمعرّف نفسه واسمه الثلاثي.
   - `Appellees` يحوي `executed-natural` بالمعرّف نفسه واسمه الثلاثي.
   - `Appellees` يحوي وريث `سامر` بمعرّفه (لا باسمه، تفاديًا لهشاشة الدمج).

بهذا يُغطّى **فرعا** `BuildAllParties` معًا (طالب التنفيذ والمنفذ عليه الطبيعي)، وأي إسقاط لأحدهما
يُفشل الاختبار.

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| بصمة `DocumentAppealService.Parties.cs` قبل الطفرة | `SHA256` = `C9BA6F63262B9B5491A728ED6255E1F4E22A6F12069CDFCA5E32F30468A67F4D` (مطابقة لبصمة `447`) |
| طفرة `M-14` (استبدال الموضعين داخل `BuildAllParties` فقط) | `REPLACEMENTS=2` |
| الاختبار الجديد وحده تحت الطفرة | **فشل** (`Failed: 1, Passed: 0`) |
| الحزمة القديمة كاملة تحت الطفرة | **`1 failed / 77 passed`** — الفاشل هو الاختبار الجديد فقط (تأكيد أن `77/77` القديمة كانت عمياء) |
| استرجاع الملف | بصمة مطابقة `C9BA6F63…A67F4D` |
| الحزمة النظيفة `DocumentAppealServiceTests` | **78/78** |
| `dotnet build` لمشروع الاختبارات | ناجح، 0 تحذير/0 خطأ |
| `dotnet test backend/DocGenerator.sln` (كامل، Postgres محلي) | قيد التشغيل — يُحدَّث بالنتيجة الفعلية |

## 5. الحدود

- لا يمسّ التغيير منطق الإنتاج ولا `BuildOptions` (تغطيته قائمة: `M-11`/`M-12b`).
- لا يفحص نص رسالة `ArgumentException` في الاختبار القائم (ملاحظة `447 §1.4/3` غير المانعة)؛
  خارج نطاق `W11-F1-b`.
- يتطلب `PostgreSQL` حقيقيًا (`DOCGEN_TEST_POSTGRES`) كسائر اختبارات الاستئناف؛ لا يعمل على
  `SQLite` لأن الحزمة `[PostgresFact]`.
- **لا هجرة قاعدة بيانات ولا تغيير عقد.**
