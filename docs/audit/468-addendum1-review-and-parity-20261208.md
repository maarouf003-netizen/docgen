# `W8b` — ملحق مراجعة `F3-B` وتصحيح ادعاءين + تكافؤ الفراغ الكامل — 2026-12-08

> **النطاق:** الالتزامان `0014116f` (تنفيذ `F3-B`) و`1444517b` (إزاحة استثناء الحارس) على
> `fix/w8b-f3-contract-type-normalize` (`PR #473`)، مقابل الملحق `468`.
> **المراجع:** جلسة وكيل مستقلة (قراءة فقط) — الكاتب ليس المراجع.
> **اللقطة `468` لم تُحرَّر:** بقيت كما هي في `1444517b`؛ التصحيحان في هذا الملحق فقط.
> **تحديث (2026-12-08):** المراجعة النقدية بعد الدمج كشفت أن عبارة «لا يتباعد عن `btrim`» صحيحة
> **للكتابات الجديدة فقط**؛ الصفوف القديمة تبقى متباعدة في إحصاءات اللوحة — التفاصيل والبند
> المؤجَّل في `docs/audit/469-w8b-postmerge-critical-review-20261208.md`.

## 1. حكم المراجعة المستقلة

**`APPROVE WITH FOLLOW-UP`** — لا عيب وظيفي حاجز، ولا تغيير كاسر، ولا هجرة. بنود المتابعة
الثلاثة أُصلحت (لا وُثّقت فقط):

| البند | الملاحظة | الإصلاح |
|---|---|---|
| `F1` | ادعاء «`Trim()` و`trim()` يشذّبان نفس مجموعة الفراغ» **غير دقيق** | تكافؤ حقيقي: الخلفية تشذّب `U+FEFF` أيضًا، والواجهة تشذّب `U+0085` أيضًا — فالمجموعتان متطابقتان في الاتجاهين |
| `F2` | ادعاء الطفرة الثالثة في `468` **خاطئ** | صُحّح **وصف** الطفرة إلى ما يقتل الاختبار فعلًا (تعطيل `Normalize`)؛ الاختبار نفسه لم يُعدَّل |
| `F3` | `REVIEW_DEBT` أشار لإغلاق `F3-B` قبل ملحق المراجعة | أُضيفت إشارة هذا الملحق إلى `REVIEW_DEBT` و`CODE_HEALTH_REVIEW` |

## 2. تصحيح `F1` — الانحرافان الحقيقيان

**الادعاء الخاطئ في `468` §2:** «`Trim()` في C# و`trim()` في JS يشذّبان كتلة الفراغ Unicode
نفسها».

**الدليل (مثبت — أمر قابل للتنفيذ):**

```powershell
$s = [string][char]0xFEFF + 'عادي'
$s.Length                 # 5 — الطول قبل التشذيب
$s.Trim().Length          # 5 — .NET لم يُشذّب U+FEFF
[char]::IsWhiteSpace([char]0xFEFF)   # False
```

```javascript
'\uFEFFعادي'.trim().length   // 4 — JS أزال U+FEFF
'\u0085عادي'.trim().length   // 5 — JS لا يعتبر U+0085 فراغًا (الطول 4 بعد النمط)
```

- `U+FEFF` (BOM/ZWNBSP): يزيله JS، ولا يعتبره .NET فراغًا.
- `U+0085` (NEL): يعتبره .NET فراغًا، ولا يشمله `\s` في JS.

**الإصلاح المطبَّق (مثبت):**
- الخلفية (`ContractTypeCatalog`): مشذّب صريح `char.IsWhiteSpace(c) || c == '\uFEFF'` في
  `IsOrdinary`/`IsBanking`/`IsExplicitBanking`/`Normalize`.
- الواجهة (`utils/contractType.ts`): `trim` بمجموعة `[\s\u0085]` (تساوي مجموعة .NET ∪ `U+FEFF`).
- متجهات جديدة في الاثنين: `"\u0085عادي"`, `"\uFEFFعادي"`, `"عادي\uFEFF"`, `"\uFEFF"`.

| القيمة | `IsOrdinary` (C#) | `isOrdinaryContract` (TS) | متطابقان؟ |
|---|---|---|---|
| `"\u0085عادي"` | `true` | `true` | ✔ |
| `"\uFEFFعادي"` | `true` | `true` | ✔ |
| `"عادي\uFEFF"` | `true` | `true` | ✔ |
| `"\uFEFFمصرفي"` (صريح) | `false` (عادي) / `true` (`IsExplicitBanking`) | `false` / `true` | ✔ |

**إثبات التكافؤ الشامل (مثبت):** تعداد كل نقاط BMP (`0x0000–0xFFFF`) ومقارنة مجموعة .NET
(`char.IsWhiteSpace` ∪ `{U+FEFF}`) بمجموعة نمط التشذيب في JS (`[\s\u0085]`):

```text
NET_COUNT=26
JS_COUNT=26
PARITY: EXACT MATCH (26 code points)
```

**أثر على البيانات:** لا شيء عمليًا — قائمة الواجهة مغلقة بقيمتين، والقيمة المخزَّنة الجديدة
تخرج مطبَّعة من `Normalize`. التصحيح يغلق الفجوة النظرية عبر `API` مباشر ولا يغيّر أي صف قائم.

## 3. تصحيح `F2` — الطفرة التي يقتلها اختبار `DocumentContextBuilder`

**الادعاء الخاطئ في `468` §4:** «استبدال `IsOrdinary` بمقارنة صريحة يُفشل الاختبار».

**الصحيح:** القيمة تصل إلى `IsOrdinary` **بعد** `Normalize` في
`DocumentContextBuilder.Context.cs`، فمقارنة صريحة `contractTypeSelector == "عادي"` تعطي
النتيجة نفسها ⇒ **لا تفشل الاختبار**.

**الطفرة الصحيحة:** تعطيل تطبيع القيمة في `DocumentContextBuilder` (إبقاء `IsOrdinary`)
⇒ يفشل تأكيد `contract_type_selector == "عادي"` لأن القيمة تعود `"عادي\u00A0"`.
الوسم: `تحليل ثابت`؛ التحقق التنفيذي في `CI/backend-postgres` (`PostgresFact` لا يعمل محليًا).
ملاحظة: `IsOrdinary` على مدخل مطبَّع **دفاع مزدوج**، لا اختبار مستقل.

## 4. الطفرات (أُعيدت فورًا)

| الطفرة | الاختبار المتأثر | النتيجة |
|---|---|---|
| حذف فرع `U+FEFF` من `IsTrimmable` | `ContractTypeCatalogTests` | **قُتلت** — `7` فشل (1 `IsBanking` + 2 `IsOrdinary` + 1 `IsExplicitBanking` + 3 `Normalize`) ثم أُعيد ⇒ `74/74` |
| حذف `\u0085` من نمط التشذيب في `contractType.ts` | `contractType.test.ts` | **قُتلت** — `4` فشل (1 `isOrdinary` + 1 `isBanking` + 2 `normalize`) ثم أُعيد ⇒ `38/38` |
| حذف `.Trim()` من `IsExplicitBanking` | نظرية `IsExplicitBanking` | **قُتلت** — `2` فشل (المراجعة السابقة) |
| حذف `.trim()` من `isOrdinaryContract` (السابق) | `contractType.test.ts` | **قُتلت** — `6` فشل (المراجعة السابقة) |
| تعطيل `Normalize` في `DocumentContextBuilder` | `BuildContext_OrdinarySelectorWithUnicodeWhitespace_IsTreatedAsOrdinary` | `تحليل ثابت` — يفشل تأكيد `contract_type_selector`؛ تنفيذيًا في `backend-postgres` |

## 5. اختبار تغطية إضافي (من المراجعة)

`DocumentValidatorTests.ValidateExecutedRequest_ExecutedSide_AllowsBlankSelector`
(`null` / `""` / `"   "`) يثبّت أن «منفذ عليه» يمرّ بالفارغ كما كان، و«مصرفي» صريحًا فقط مرفوض.

## 6. الأدلة التشغيلية (مثبت)

| البوابة | الأمر | النتيجة |
|---|---|---|
| بناء الخلفية | `dotnet build backend/DocGenerator.sln -warnaserror` | `0 Warning(s) / 0 Error(s)` |
| اختبارات الخلفية | `dotnet test ...Application.Tests` | `986` ناجح / `0` فاشل / `1718` متخطّى |
| اختبارات `F3-B` المستهدفة | `--filter "FullyQualifiedName~ContractTypeCatalogTests\|FullyQualifiedName~DocumentValidatorTests"` | `74/74` (فيهما `52` للكتالوج و`22` للمدقّق) |
| الواجهة: نوع/لينت | `npx tsc -b` · `npx oxlint src` | `0` · `0` |
| الواجهة: الاختبار | `npx vitest run src/utils/contractType.test.ts` | `38/38` |
| الواجهة: كامل | `npx vitest run` | `209` ملفًا / `2286` اختبارًا ناجحًا / `0` فاشل (`exit 0`) — التشغيل الكامل أعيد بعد الإصلاح وبعد متجهَي `D`؛ الفشل البيئي السابق (`App.test.tsx`) لم يتكرر |
| الحراس | `use-effect-fetch-guard` (نظيف) · `migration-concurrency-guard --self-test` (`5/5`) · `migration-concurrency-guard` على أثر `--idempotent` المولَّد (نظيف) | نظيفة |

## 7. ما بقي

- لا هجرة في هذا التغيير ⇒ لا أمر `dotnet ef database update` إضافي (قائمة `14` هجرة مطبّقة
  على البيئة الحية تبقى كما هي).
- `F3` مغلق بالكامل (A + B). تطبيع بيانات الاستيراد الحقيقي يبقى بند استيراد مستقل.

## 7.1 تصحيحات المراجعة الثانية (نفس الالتزام `2a3d9b8e`)

المراجع المستقل أعاد مراجعة هذا الملحق نفسه فرصد أخطاء توثيق دقيقة (لا كود) وأُصلحت:

| البند | الخطأ | التصحيح |
|---|---|---|
| `C1` | الأمر `--filter` استخدم اسم ملف (`DocumentValidationMappingTests`) مكان اسم الصنف | `DocumentValidatorTests`؛ الأمر الصحيح يعطي `74/74` (`52` كتالوج + `22` مدقّق) |
| `C2` | صف `vitest` الكامل كان «يُحدَّث بعد التشغيل» داخل جدول «مثبت» | مُلئ بالقياس الفعلي (`209` ملفًا / `2284` ناجحًا`) وقتها، وأُعيد التشغيل بعد إضافة متجهات `D` |
| `C3` | دليل `PowerShell` غير قابل للتنفيذ (`\uFEFF` لا يفسّره)، وصياغة «أُعيد ضبط الاختبار»، وتعديل رأس `468` | أمر قابل للتنفيذ، «صُحّح **وصف** الطفرة»، وأُعيد `468` لحرفه الأصلي بلا أي تحرير |
| `D` (اختياري) | — | متجها `normalizeContractType('\u0085')` و`('\uFEFF')` ⇒ «مصرفي»، ونظيرهما الخلفي `Normalize("\u0085") == ""` و`Normalize("\uFEFF") == ""` |

## 8. المراجع

- `backend/src/DocGenerator.Domain/Enums/ContractTypeCatalog.cs`
- `backend/tests/DocGenerator.Application.Tests/ContractTypeCatalogTests.cs`
- `backend/tests/DocGenerator.Application.Tests/DocumentValidationMappingTests.cs`
- `frontend/src/utils/contractType.ts` · `frontend/src/utils/contractType.test.ts`
- `docs/audit/468-w8b-f3b-unification-20261208.md` (اللقطة الأصلية — بلا تحرير)
