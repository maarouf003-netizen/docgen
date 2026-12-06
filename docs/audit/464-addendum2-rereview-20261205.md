# 464-ملحق2 — إعادة المراجعة المستقلة لإصلاحات صفة «الجهة العامة متدخلة»

> **التاريخ:** 2026-12-05 · **الفرع:** `feature/public-entity-intervener` · **نطاق المراجعة:** `0bd61b78..0ac8dce8`.
> ملحق مؤرخ ثانٍ (لا تحرير للقطات السابقة). لا أسرار.

## 1) حكم إعادة المراجعة

- **`BLOCK` محدود ببند واحد (G1)** كان يُبطل ادعاء الملحق `464-addendum1` أن الطرف العام بلا
  `RegistryId` يُرفض. باقي البنود (F1/F2/F4/F7) أُغلقت بدليل كافٍ (F2 غير مثبت وقت التشغيل لغياب Postgres).
- طفرة حذف `Include` (F1) **باقية**: لا اختبار تكامل يغطي مسار القراءة الكامل (يُغلق في CI/Postgres).

## 2) الثغرات والإصلاحات

| # | الثغرة | الإصلاح |
|---|---|---|
| G1 | مقارنة `Nature == "public"` بلا تشذيب ⇒ قيمة `" public "` تتجاوز إلزام `RegistryId` فيُحفظ طرف عام بلا ربط واسم من العميل | **أُصلحت**: `PartyNatureCatalog.IsPublic(nature)` (Trim + Ordinal) في `DocumentValidator.ValidateIntervenerRequest` و`DocumentIntervenerRules.ResolveRegistryAsync`، + اختبار `Padded_Public_Nature_Without_Registry_Throws`. |
| G4 | `DocumentIntervenerRules` لم يورّث قاعدة `keepExisting` ⇒ تعديل ملف تدخل بعد تعطيل قيده يفشل 400 | **أُصلحت**: `CollectExistingRegistryIds(doc)` في مسار التعديل؛ يقبل القيد نفسه وإن عُطّل (كالمتدخل الحالي). |
| G5 | `SyncBranchLabelsAsync` لا يحدّث فرع جهة التدخل/الأطراف العامة | **أُصلحت**: إضافة `IntervenerPublicEntities.Branch` و`IntervenerParties.EntityBranch` (للطبيعة العامة). |
| G2 | لا اختبارات لـ`DocumentIntervenerRules` ولا لمسار F1 (طفرة Include باقية) | **مؤجّلة موثقة**: اختبار تكامل `create→GET→update` على Postgres — تُسجَّل في دين المراجعة (لا تمنع بعد إصلاح G1). |
| G3 | لا اختبارات واجهة لـ`PartiesCard`/`FileDataCard` في وضع التدخل | **جزئيًا**: أُضيف اختبار رسالة `sideLabel`. اختبارات العرض تُسجَّل متابعة. |

## 3) تصحيح صياغة الملحق الأول

ادعاء الملحق `464-addendum1` أن «الطرف العام بلا `RegistryId` يُرفض» كان صحيحًا **للقيمة الدقيقة
`public` فقط**؛ بعد G1 أصبح صحيحًا لأي قيمة تُشذَّب إلى `public` (`" public "`, `"\tpublic"`).

## 4) الحالة

- G1 مغلقة الآن. يبقى قبل الدمج: إعادة تشغيل البوابات الست كاملة (ومنها `backend-postgres` و`e2e`)
  في CI — وهي المكان الوحيد الذي يتثبت فيه `OpenApiContractTests` واختبارات التكامل.
- **تنبيه النشر:** الهجرة `20261205180913_AddPublicEntityIntervener` تُطبَّق قبل النشر بـ
  `dotnet ef database update --context DocGeneratorPostgresDbContext` فقط، بعد نسخة احتياطية، مع
  `ACCESS EXCLUSIVE` لحظي على `Documents`.
