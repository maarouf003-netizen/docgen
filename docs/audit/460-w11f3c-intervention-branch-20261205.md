# `460` — إغلاق `W11-F3c`: تحديث فرع/محافظة المتدخل الجهة العامة — 2026-12-05

> **الفرع:** `fix/w11-f3b-abolish-interventions` (تكملة `458`) · **الأساس:** `origin/master` = `f4d9c9ba`.
> **الملفات:** `PublicEntityService.Branches.Lifecycle.cs`،
> `AbolishAndReplacePublicEntityGroupCommand.cs`،
> `backend/tests/.../PublicEntityServiceTests.cs`، `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا هجرة، لا `API`/`DTO`.**

## 1. المشكلة

مراجعة `#455` كشفت أن `AbolishAndReplace` كان يحدّث `EntityName`/`RegistryId` للمتدخل الجهة
العامة فقط، ويترك `EntityBranch`/`Governorate` قديمين. كما أن `SyncBranchLabelsAsync` (إعادة
تسمية فرع القيد) تحدّث صفوف الطالب/المنفذ عليه فقط. النتيجة: `DisplayName` (اسم + فرع) قد يعرض
فرعًا/محافظة لقيد مُلغى، رغم صحة الاسم والربط.

## 2. الإصلاح

1. `SyncBranchLabelsAsync`: تحديث `EntityBranch` للمتدخلين الجهات العامة المرتبطين بالقيد
   (`RegistryId == entry.Id`)، بعد أن صار استعلام الملفات المرتبطة يضمهم (`W11-F3b`).
2. `AbolishAndReplace`: مع الاسم/الربط، تعيين `EntityBranch = newParentEntry.BranchName` و
   `Governorate = newParentEntry.Governorate` للمتدخل.

## 3. الاختبارات

| الاختبار | يثبت |
|---|---|
| `RenameBranch_HeadInScope_SyncsBranchLabelsAndWritesEvent` (موسَّع) | إعادة تسمية فرع القيد تحدّث `EntityBranch` للمتدخل المرتبط، لا صف الطالب فقط |
| `AbolishAndReplace_UpdatesInterventionWhenDocumentAlsoHasLinkedPartyRow` (موسَّع) | الحلول يحدّث اسم/ربط/فرع/محافظة المتدخل من القيد الأم الجديد |

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| الاختباران | **2/2 ناجحان** |
| طفرة `M1`: تعطيل تحديث فرع المتدخل في `SyncBranchLabelsAsync` | **قاتلة** — اختبار إعادة تسمية الفرع فشل |
| طفرة `M2`: إسقاط تحديث الفرع/المحافظة في الحلول | **قاتلة** — اختبار الحلول فشل |
| استرجاع الملفين | بصمتان مطابقتان |
| حزمة `PublicEntityServiceTests` | **232/232 ناجحة** |

## 5. الحدود

- لا يمسّ `intervention-heir` ولا اللقطات التاريخية.
- `UpdatePublicEntity` عند تغيير المحافظة/الفرع بلا إعادة تسمية ما زال خارج النطاق (لم يُمسّ).
- **لا هجرة ولا تغيير عقد.**
