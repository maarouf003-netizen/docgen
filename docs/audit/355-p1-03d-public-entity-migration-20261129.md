# `P1-03d` — ترحيل بقية `new PublicEntity` إلى الباني + قياس الوحدات — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-4` (فوق `master` عند `fc5d958f`).
> **النطاق:** اختبارات فقط — لا كود إنتاجي ولا هجرة.

## 1. ما نُفِّذ

- توسيع `backend/tests/DocGenerator.TestSupport/Builders/PublicEntityBuilder.cs`:
  - `WithId(int)` — للمواضع التي تثبّت معرّفًا صريحًا (`HeadAlertServiceTests`، `Id=66`).
  - `ForGroup(PublicEntityGroup)` — يضبط `Group` و`GroupId` من الهوية نفسها (0 لهوية جديدة)
    بدل افتراضي الباني `GroupId=1`، فلا علاقة زائفة بهوية رقم 1.
  - `CreatedBy(User)` / `ReviewedBy(User)` — يضبطان الـnavigation والمفتاح معًا لبذور
    علاقات المراجعة (`SchemaIntegrityTests`).
- ترحيل **43/43** موضع `new PublicEntity` في `backend/tests` إلى الباني:
  - `Application.Tests` (36 موضعًا في 14 ملفًا) و`Api.Tests` (7 مواضع في 6 ملفات).
  - القيم الصريحة حُفظت حرفيًا: `Governorate/BranchName/Status/NeedsReview/IsActive/CreatedAt`.
  - مواضع `CreatedAt = DateTime.UtcNow` الصريحة أُبقيت كما هي (لم تُستبدل بالتاريخ الحتمي)
    لتفادي أي تغيير سلوكي غير مقصود في اختبارات القياس/الفترات.
- `PublicEntityBuilderTests`: 5 → **8** اختبارات (ForGroup/CreatedBy/ReviewedBy/WithId/null).

## 2. التحقق

| الادعاء | الوسم | الدليل |
|---|---|---|
| لا `new PublicEntity` متبقٍ في `backend/tests` | مثبت | `grep` ⇒ **0** مطابقة بعد الترحيل |
| البناء بلا تحذير | مثبت | `dotnet build ... -warnaserror` ⇒ 0 Warning/0 Error |
| اختبارات الباني | مثبت | `PublicEntityBuilderTests` **8/8** |
| حزمة وحدات `Application` < 5 دقائق | مثبت | `--filter Category=Unit`: **713/713** في **4s** (10.6s جدارية) |
| حزمة وحدات `Api` < 5 دقائق | مثبت | `--filter Category=Unit`: **890/890** في **8s** (13.6s جدارية) |
| الحزمة الكاملة على `PostgreSQL` | غير مثبت محليًا | لا قاعدة محلية؛ حاجز `backend-postgres` في `CI` |

## 3. الطفرات

| الطفرة | النتيجة |
|---|---|
| حذف `_entity.GroupId = group.Id` من `ForGroup` | `ForGroup_UsesGroupKeyInsteadOfBuilderDefault` **فشل** ثم أُعيد |
| `_entity.CreatedById = 0` في `CreatedBy` | `CreatedByAndReviewedBy_LinkNavigationAndKey` **فشل** ثم أُعيد |

## 4. الحكم

**APPROVE WITH FOLLOW-UP** — الترحيل مكتمل والقياس يثبت شرط الوحدات. المتبقي المعلن:
زمن `Application` الكاملة لا يُقاس محليًا بلا `PostgreSQL`، ويُغطى في `backend-postgres`.
الافتراضيان `GroupId=1`/`CreatedById=1` مقصودان لكيان معزول فقط، وأي بذرة علائقية
تستخدم `ForGroup`/`CreatedBy` صراحةً.
