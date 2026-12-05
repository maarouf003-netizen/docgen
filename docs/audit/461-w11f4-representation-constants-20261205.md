# `461` — إغلاق `W11-F4`: مصدر واحد لصفات التمثيل — 2026-12-05

> **الفرع:** `refactor/w11f4-representation-constants` · **الأساس:** `origin/master` = `f4d9c9ba`.
> **الملفات:** `backend/src/.../Common/RepresentationTypeCatalog.cs` (جديد)،
> `DocumentValidator.cs`، `DocumentText.cs`، `DocumentUpsertMapper.cs`،
> `DocumentAppealService.Parties.cs`، اختبار جديد، `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا هجرة، لا `API`/`DTO`، لا تغيير سلوك.**

## 1. المشكلة

نص الصفات الثلاث («أصالة»/«إضافة لتركة»/«أصالة وإضافة») كان مكررًا حرفيًا في أربعة ملفات
إنتاجية. التكرار سمح بانحراف (مثل `W11-F2`: شرط في ملف يعرف «إضافة لتركة» وآخر لا)، ويجعل أي
تغيير مستقبلي عرضة للنسيان.

## 2. الإصلاح

`RepresentationTypeCatalog`:

```csharp
public const string Original = "أصالة";
public const string EstateOnly = "إضافة لتركة";
public const string OriginalAndEstate = "أصالة وإضافة";
public static bool IsEstate(string? value);
public static string Normalize(string? value); // غير المعروف ⇒ «أصالة»
```

واستُبدلت كل المقارنات الحرفية في:

- `DocumentValidator` (شرط الممثل + الورثة).
- `DocumentText.NormalizeHeirRepresentation`.
- `DocumentUpsertMapper` (تطبيع الطالب/المنفذ عليه و`hasEstate`).
- `DocumentAppealService.Parties.IsEstateOnly`.

**لا تغيير سلوكي**: نفس القيم ونفس التطبيع.

## 3. الحارس

`RepresentationTypeCatalogTests`:

- القيم العربية الثلاث حرفيًا (كشف أي تغيير صامت في الثابت).
- `IsEstate` للقيمتين الصحيحتين فقط، و`false` لـ«أصالة»/فارغ/`null`/قيمة قديمة.
- `Normalize` يعيد الصفتين الصحيحتين كما هما ويطبّع الباقي إلى «أصالة».

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| اختبارات الكتالوج + حزمة الاستئناف + Mapper | **94/94 ناجحة** |
| طفرة: مسافة زائدة في `EstateOnly` | **قاتلة** — 3 اختبارات فشلت |
| استرجاع `RepresentationTypeCatalog.cs` | بصمة مطابقة |
| `PublicEntityServiceTests` (تأثير غير مباشر) | بوابة `backend-postgres` في CI |

## 5. الحدود

- الواجهة تحتفظ بقوائمها (`REPRESENTATION_TYPES`/`HEIR_CAPACITIES`)؛ توحيدها في ثابت `TS`
  مستقل ممكن لاحقًا لكنه لا يغيّر العقد.
- لا يمسّ صفوف البيانات ولا الهجرات.
