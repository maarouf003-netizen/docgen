# `458` — إغلاق `W11-F3b`: مزامنة المتدخل الجهة العامة عند الحلول/الإلغاء — 2026-12-05

> **الفرع:** `fix/w11-f3b-abolish-interventions` · **الأساس:** `origin/master` = `f4d9c9ba`.
> **الملفات:** `backend/src/.../PublicEntityRepository.cs`،
> `backend/src/.../AbolishAndReplacePublicEntityGroupCommand.cs`،
> `backend/tests/.../PublicEntityServiceTests.cs`، `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا هجرة، لا `API`/`DTO`.**

## 1. المشكلة

`AbolishAndReplacePublicEntityGroupCommand` يحدّث `ApplicantPublicEntities` و
`ExecutedPublicEntities` فقط. والمتدخل الجهة العامة (`DocumentIntervention.Nature == PublicEntity`)
يبقى على:

- `RegistryId` = القيد الملغى (رابط معطّل)،
- `EntityName` = الاسم الملغى.

كما أن `ListDocumentsLinkedToEntryAsync` لا يجمع المتدخلين، فملفٌ رابطُه الوحيد متدخل جهة عامة
**لا يدخل** `affectedDocs` أصلًا، فلا تُزامَن نصوصه ولا لقطة استئنافه — خصم يبقى باسم جهة ملغاة.

## 2. الإصلاح

1. **`PublicEntityRepository.ListDocumentsLinkedToEntryAsync`:** إضافة معرفات ملفات المتدخلين
   الجهات العامة المرتبطين بالقيد (`RegistryId == entryId`)، فتدخل الملفات ذات الرابط الوحيد.
2. **`AbolishAndReplace...`:** بعد تحديث صفوف الأطراف، تحديث كل متدخل جهة عامة مرتبط بالقيد:
   `RegistryId = newParentEntry.Id` و`EntityName = newCanonical` — فتلتقط مزامنة اللقطات الاسم
   الجديد من الصف نفسه (بعد `W11-F3`).

## 3. الاختبارات

- `AbolishAndReplace_UpdatesPublicInterventionWhenItIsTheOnlyLink`: ملف رابطُه الوحيد متدخل جهة
  عامة؛ يتحقق من تحديث الاسم/الرابط واللقطة.
- `AbolishAndReplace_UpdatesInterventionWhenDocumentAlsoHasLinkedPartyRow`: الملف متأثر عبر صف
  طرفي أيضًا؛ يثبت أن حلقة تحديث المتدخل تعمل في المسار العادي لا فقط مسار الرابط الوحيد.

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| الاختبار الجديد | **2/2 ناجحان** (الرابط الوحيد + صف طرفي ومتدخل معًا) |
| طفرة `M1`: إسقاط استعلام معرفات المتدخلين | **قاتلة** — الملف لم يدخل المزامنة فبقي الاسم/الرابط قديمين |
| طفرة `M2`: إبقاء حلقة التحديث بلا أثر (`RegistryId == -1`) | **قاتلة** — الاسم والرابط والسجل بقوا قديمين |
| حزمة `PublicEntityServiceTests` كاملة | **232/232 ناجحة** |
| بصمتا الملفين | `PublicEntityRepository.cs` = `3702E34E…E7FDD1A8`، `AbolishAndReplace…cs` = `B1441570…969E1EEE` |

## 5. الحدود

- لا يمسّ `intervention-heir` (وريث لا جهة).
- لا يغيّر سلوك اللقطات التاريخية (المحسوم/المشطوب).
- **متبقٍ `W11-F3c` (خارج النطاق):** `EntityBranch`/`Governorate` للمتدخل لا يُحدَّثان عند
  الحلول/الطيّ/`SyncBranchLabelsAsync`؛ الاسم والربط صحيحان، والأثر عرضي في `DisplayName`.
- **لا هجرة ولا تغيير عقد.**
