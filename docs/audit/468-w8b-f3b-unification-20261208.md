# `W8b` — تنفيذ `F3-B`: توحيد دلالة «عادي/مصرفي» في القراءة والعرض — 2026-12-08

> ⚠️ **تصحيحان موثّقان في هذا الملف (§2 «مجموعة الفراغ» و§4 «الطفرة الثالثة») غير دقيقين —
> انظر الملحق المؤرخ `docs/audit/468-addendum1-review-and-parity-20261208.md`.** اللقطة
> تُترك كما هي؛ الملحق هو المرجع الصحيح.

> **النطاق:** الفرع `fix/w8b-f3-contract-type-normalize` (`PR #473`) بعد دمج `PR #472` (`F6`)
> في `master` (`2faa9e72`). الملفات المجمَّدة `347`/`348`/`467` **لا تُحرَّر** — هذا ملحق مؤرخ
> جديد، والحكم النهائي بعد المراجعة المستقلة يُضاف في ملحق مستقل.
> **المرجع:** `docs/PLAN-w8b-f3-f6-remediation.md` §`F3-B`.
> **قرار المالك (2026-12-08):** بيانات `Supabase` **وهمية/تجريبية** ⇒ أُسقط استعلام تدقيق
> البيانات، ونُفِّذ `F3-B` بلا انتظار (لا أرقام حقيقية قد تنقلب). تسوية بيانات الاستيراد
> الحقيقي مستقبلًا بندُ استيراد مستقل، لا بند `W8b`.

---

## 1. ما تغيّر

### 1.1 الخلفية (المصدر الوحيد)

| الملف | قبل | بعد |
|---|---|---|
| `DocumentContextBuilder.Context.cs` | `contractTypeSelector == "عادي"` ومقارنة يدوية | `ContractTypeCatalog.IsOrdinary(...)` + قيمة القالب مطبَّعة عبر `Normalize` |
| `ContractTypeCatalog.cs` | `IsOrdinary`/`IsBanking`/`Normalize` | + `IsExplicitBanking` (تمييز «مصرفي» صريحًا عن «غير عادي») |
| `DocumentValidator.ValidateExecutedRequest` | تشذيب يدوي ثم `selector == "مصرفي"` | `ContractTypeCatalog.IsExplicitBanking(request.ContractTypeSelector)` |

**لماذا `IsExplicitBanking`:** قاعدة «منفذ عليه/عرض وايداع» ترفض «مصرفي» **صريحًا** فقط؛ الفارغ
يُعامل «عادي» كما كان، والقيم الخارجة عن الكتالوج تبقى مسموحة هنا (تُعامل مصرفية في القراءة).
لذا لا تصلح `IsBanking` (التي تعدّ الفارغ مصرفيًا) مكانها.

### 1.2 الواجهة (مصدر واحد)

أُضيف `frontend/src/utils/contractType.ts`:

- `CONTRACT_TYPE_BANKING` / `CONTRACT_TYPE_ORDINARY` — الثابتان الوحيدان.
- `normalizeContractType(selector)` — تشذيب + رجوع «مصرفي» للفارغ/`null`.
- `isOrdinaryContract(selector)` / `isBankingContract(selector)` — مطابقان لـ`IsOrdinary`/`IsBanking`.

واستُبدلت كل المقارنات اليدوية (`=== 'عادي'`) والافتراضيات (`?? 'مصرفي'`) والخيارات في:

| الملف | الاستخدام |
|---|---|
| `components/view/viewFormat.ts` | اختيار سلة المبالغ (تضمين/سند) |
| `components/view/PartiesCard.tsx` | تسميات أطراف العقد |
| `components/view/ExecutoryDocumentCard.tsx` | تسميات بطاقة السند التنفيذي |
| `components/view/DocumentGenerationSection.tsx` | تمكين التوليد حسب النوع |
| `pages/DocumentForm.tsx` | حقول العقد/القرار |
| `pages/documentForm/useDocumentSubmit.ts` | `isOrdinary` في بناء الحمولة |
| `pages/documentForm/documentFormPayload.ts` | الافتراضي وقيمة وضع «منفذ عليه» |
| `pages/documentForm/useDocumentFormState.ts` | فرض «عادي» عند تبديل الصفة |
| `components/form/documentFormConstants.ts` | تطبيع قيمة الخادم عند التعبئة (`normalizeContractType`) |
| `components/form/IntervenerSideSections.tsx` | `isBanking` + قائمة الخيارات |
| `components/form/applicantSide/ApplicantContractSection.tsx` | قائمة الخيارات + الافتراضي |

بقيت `correspondenceDisplay.ts` (`normal: 'عادي'` = نوع مراسلة، لا نوع سند) بلا مساس.

## 2. التكافؤ الدلالي (خلفية/واجهة)

| القيمة | `IsOrdinary` (C#) | `isOrdinaryContract` (TS) | النتيجة |
|---|---|---|---|
| `"عادي"` | `true` | `true` | عادي |
| `" عادي "` / `"عادي\u00A0"` / `"\u2000عادي"` / `"عادي\u2028"` | `true` (`Trim`) | `true` (`trim`) | عادي |
| `"مصرفي"` / `"مصرفي\u00A0"` | `false` | `false` | مصرفي |
| `""` / `"   "` / `null` | `false` | `false` | مصرفي (دلالة قائمة) |
| `"تسليف"` (خارج الكتالوج) | `false` | `false` | مصرفي (دلالة قائمة) |

`Trim()` في C# و`trim()` في JS يشذّبان كتلة الفراغ Unicode نفسها (`Zs` + `\t\n\r\v\f`)، فـ`NBSP`
و`U+2000` و`U+2028` تُشذَّب في الاثنين — فلا يتباعد العرض عن الكتابة ولا عن `btrim` في SQL
بعد أن صار كل حرف مخزَّن مطبَّعًا (`F3-A`).

## 3. الأدلة (أوامر ونتائج فعلية)

| البوابة | الأمر | النتيجة |
|---|---|---|
| بناء الخلفية | `dotnet build backend/DocGenerator.sln -warnaserror` | `0 Warning(s) / 0 Error(s)` |
| اختبارات `Application` | `dotnet test ...Application.Tests` | `971` ناجح / `0` فاشل / `1718` متخطّى (`PostgresFact` بلا PG محلي) |
| `tsc` | `npx tsc -b` | `0` |
| `oxlint` | `npx oxlint src` | `0` |
| `vitest` (كامل) | `npx vitest run` | `2276` ناجح / `1` فاشل — `src/App.test.tsx` (مهلة تحميل الكتلة الكسولة)؛ **أُعيد منفردًا: `198/198` ناجح** ⇒ تذبذب بيئي لا علاقة له بالتعديل |
| `vitest` (الجديد) | `npx vitest run src/utils/contractType.test.ts` | `29/29` ناجح |
| بناء الواجهة | `npm run build` | `exit 0` |
| اختبار التكامل | `DocumentContextBuilderTests` (`PostgresFact`) | يُنفَّذ في `backend-postgres` على `CI` (لا PG محليًا) |

## 4. الطفرات (أُعيدت فورًا)

| الطفرة | الاختبار المتأثر | النتيجة |
|---|---|---|
| حذف `.Trim()` من `IsExplicitBanking` | `ContractTypeCatalogTests.IsExplicitBanking_*` | **قُتلت** — `2` فشل (`"مصرفي "`, `" مصرفي "`) ثم أُعيد التغيير ⇒ `40/40` |
| حذف `.trim()` من `isOrdinaryContract` | `contractType.test.ts` | **قُتلت** — `6` فشل ثم أُعيد ⇒ `29/29` |
| استبدال `IsOrdinary` بمقارنة صريحة في `DocumentContextBuilder` | `BuildContext_OrdinarySelectorWithUnicodeWhitespace_IsTreatedAsOrdinary` | **تحليل ثابت:** القيمة `"عادي\u00A0"` بلا `IsOrdinary` تُنتج `contract_type = "تنفيذ محرر"` بلا بادئة «قرار » ⇒ الاختبار يفشل؛ التحقق التنفيذي في `CI/backend-postgres` |

## 5. ما لم يُنفَّذ وسببه

- **استعلام تدقيق بيانات `ContractTypeSelector` على `Supabase`:** أُسقط بقرار المالك لأن
  البيانات وهمية — لا أثر مالي حقيقي، ولا قيمة لقرار تطبيع عليها.
- **بند الاستيراد الحقيقي:** عند إدخال بيانات إنتاج فعلية (نظام سابق/`pg_dump`/`Excel`) يُطبَّع
  `ContractTypeSelector` عند الاستيراد أو يُدقَّق على القاعدة الحقيقية بعد الاستيراد (لقطة
  قبل/بعد). بند استيراد، لا بند `W8b`.

## 6. المراجعة المستقلة

تُسجَّل في ملحق مستقل بعد إتمامها (الكاتب ليس المراجع). لا دمج قبل `APPROVE` والبوابات الست.

## 7. المراجع

- `backend/src/DocGenerator.Domain/Enums/ContractTypeCatalog.cs`
- `backend/src/DocGenerator.Application/Services/DocumentContextBuilder.Context.cs`
- `backend/src/DocGenerator.Application/Common/DocumentValidator.cs`
- `backend/tests/DocGenerator.Application.Tests/ContractTypeCatalogTests.cs`
- `backend/tests/DocGenerator.Application.Tests/DocumentContextBuilderTests.cs`
- `frontend/src/utils/contractType.ts` · `frontend/src/utils/contractType.test.ts`
- ملفات الواجهة المذكورة في §1.2.
