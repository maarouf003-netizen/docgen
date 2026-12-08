# `W8b` — ملحق مراجعة `F3-B` وتصحيح ادعاءين + تكافؤ الفراغ الكامل — 2026-12-08

> **النطاق:** الالتزامان `0014116f` (تنفيذ `F3-B`) و`1444517b` (إزاحة استثناء الحارس) على
> `fix/w8b-f3-contract-type-normalize` (`PR #473`)، مقابل الملحق `468`.
> **المراجع:** جلسة وكيل مستقلة (قراءة فقط) — الكاتب ليس المراجع.
> **اللقطة `468` لا تُحرَّر:** التصحيحان هنا، وأُضيف سطر إشارة في رأسها فقط.

## 1. حكم المراجعة المستقلة

**`APPROVE WITH FOLLOW-UP`** — لا عيب وظيفي حاجز، ولا تغيير كاسر، ولا هجرة. بنود المتابعة
الثلاثة أُصلحت (لا وُثّقت فقط):

| البند | الملاحظة | الإصلاح |
|---|---|---|
| `F1` | ادعاء «`Trim()` و`trim()` يشذّبان نفس مجموعة الفراغ» **غير دقيق** | تكافؤ حقيقي: الخلفية تشذّب `U+FEFF` أيضًا، والواجهة تشذّب `U+0085` أيضًا — فالمجموعتان متطابقتان في الاتجاهين |
| `F2` | ادعاء الطفرة الثالثة في `468` **خاطئ** | أُعيد ضبط الاختبار والطفرة إلى ما يقتلهما فعلًا (تطبيع `Normalize`) |
| `F3` | `REVIEW_DEBT` أشار لإغلاق `F3-B` قبل ملحق المراجعة | أُضيفت إشارة هذا الملحق إلى `REVIEW_DEBT` و`CODE_HEALTH_REVIEW` |

## 2. تصحيح `F1` — الانحرافان الحقيقيان

**الادعاء الخاطئ في `468` §2:** «`Trim()` في C# و`trim()` في JS يشذّبان كتلة الفراغ Unicode
نفسها».

**الدليل (مثبت):**

```text
PS> [char]::IsWhiteSpace([char]0xFEFF)  ⇒ False
PS> ("\uFEFF" + "عادي").Trim().Length     ⇒ 5   (لم يُشذَّب)
node> ('\uFEFFعادي').trim()               ⇒ "عادي" (شُذِّب)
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
| حذف فرع `U+FEFF` من `IsTrimmable` | `ContractTypeCatalogTests` | **قُتلت** — `7` فشل (منها `Normalize` لـ`عادي\uFEFF`) ثم أُعيد ⇒ `51/51` |
| حذف `\u0085` من نمط التشذيب في `contractType.ts` | `contractType.test.ts` | **قُتلت** — `3` فشل ثم أُعيد ⇒ `36/36` |
| حذف `.Trim()` من `IsExplicitBanking` | نظرية `IsExplicitBanking` | **قُتلت** — `2` فشل (المراجعة السابقة) |
| حذف `.trim()` من `isOrdinaryContract` (السابق) | `contractType.test.ts` | **قُتلت** — `6` فشل (المراجعة السابقة) |
| تعطيل `Normalize` في `DocumentContextBuilder` | `BuildContext_OrdinarySelectorWithUnicodeWhitespace_IsTreatedAsOrdinary` | `تحليل ثابت` — يفشل تأكيد `contract_type_selector`؛ تنفيذيًا في `backend-postgres` |

## 5. اختبار تغطية إضافي (من المراجعة)

`DocumentValidationMappingTests.ValidateExecutedRequest_ExecutedSide_AllowsBlankSelector`
(`null` / `""` / `"   "`) يثبّت أن «منفذ عليه» يمرّ بالفارغ كما كان، و«مصرفي» صريحًا فقط مرفوض.

## 6. الأدلة التشغيلية (مثبت)

| البوابة | الأمر | النتيجة |
|---|---|---|
| بناء الخلفية | `dotnet build backend/DocGenerator.sln -warnaserror` | `0 Warning(s) / 0 Error(s)` |
| اختبارات الخلفية | `dotnet test ...Application.Tests` | `985` ناجح / `0` فاشل / `1718` متخطّى |
| اختبارات `F3-B` المستهدفة | `--filter ContractTypeCatalogTests|DocumentValidationMappingTests` | `51/51` |
| الواجهة: نوع/لينت | `npx tsc -b` · `npx oxlint src` | `0` · `0` |
| الواجهة: الاختبار | `npx vitest run src/utils/contractType.test.ts` | `36/36` |
| الواجهة: كامل | `npx vitest run` | يُحدَّث بعد التشغيل (انظر تقرير الإنجاز) |
| الحراس | `use-effect-fetch-guard` · `migration-concurrency-guard` (على أثر `--idempotent` المولَّد) | نظيفان |

## 7. ما بقي

- لا هجرة في هذا التغيير ⇒ لا أمر `dotnet ef database update` إضافي (قائمة `14` هجرة مطبّقة
  على البيئة الحية تبقى كما هي).
- `F3` مغلق بالكامل (A + B). تطبيع بيانات الاستيراد الحقيقي يبقى بند استيراد مستقل.

## 8. المراجع

- `backend/src/DocGenerator.Domain/Enums/ContractTypeCatalog.cs`
- `backend/tests/DocGenerator.Application.Tests/ContractTypeCatalogTests.cs`
- `backend/tests/DocGenerator.Application.Tests/DocumentValidationMappingTests.cs`
- `frontend/src/utils/contractType.ts` · `frontend/src/utils/contractType.test.ts`
- `docs/audit/468-w8b-f3b-unification-20261208.md` (اللقطة الأصلية — بلا تحرير)
