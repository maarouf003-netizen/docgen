# `457` — إغلاق `W11-F3`: مزامنة اسم المتدخل الجهة العامة في لقطة الاستئناف — 2026-12-05

> **الفرع:** `fix/w11-f3-intervention-snapshot-sync` · **الأساس:** `origin/master` = `3931b831`.
> **الملفات:** `backend/src/.../PublicEntityService.Sync.cs`،
> `backend/src/.../AppealSnapshotSerializer.cs`،
> `backend/tests/.../PublicEntityServiceTests.cs`، `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا هجرة، لا `API`/`DTO`.**

## 1. المشكلة

`SyncAppealsAfterEntityChangeAsync` يبني خريطة الأسماء الجديدة من `ApplicantPublicEntities`
و`ExecutedPublicEntities` فقط. لكن المتدخل الجهة العامة يُخزَّن في لقطة الأطراف بنوع
`intervention` (وليس `executed-public`). فإعادة تسمية جهة عامة متدخلة كانت تُحدّث نص الملف
و`SearchText` لكن **تبقي الاسم القديم في لقطة الاستئناف المنظورة** — تناقض بين الملف واللقطة.

## 2. الإصلاح

1. في `SyncAppealsAfterEntityChangeAsync`: إضافة المتدخلين **الجهات العامة فقط**
   (`Nature == PublicEntity` و`EntityName` غير فارغ) إلى الخريطة بمفتاح
   `(KindIntervention, i.Id)` — نفس نوع المتدخل الذي تستهدفه مزامنة النص القائمة.
2. في `AppealSnapshotSerializer.IsPublicEntityKind`: إضافة `KindIntervention` كي تُقبل صور
   المتدخلين في التحديث. المتدخل الطبيعي لا يُضاف إلى الخريطة (اسمه الثلاثي في `Name` لا
   `EntityName`)، فلا يُمسّ حتى لو تطابق نصيًا مع اسم الجهة.

## 3. الاختبارات

| الاختبار | يثبت |
|---|---|
| `RenameGroup_UpdatesPublicInterventionInAppealSnapshots` | إعادة تسمية جهة عامة متدخلة تُحدّث `intervention` في لقطة الاستئناف، مع سجل تدقيق `appeal_entity_sync` |
| `RenameGroup_LeavesNaturalInterventionNameUnchanged` | المتدخل الطبيعي الذي يشابه اسمه اسم الجهة **لا** يُستبدل باسمها |

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| الاختباران الجديدان | **2/2 ناجحان** |
| اختبارات `RenameGroup_*` كلها | **11/11 ناجحة** |
| طفرة `M1`: حذف حلقة المتدخلين | **قاتلة** — اختبار الجهة المتدخلة فشل (`1 failed / 1 passed`) |
| طفرة `M2`: إسقاط `KindIntervention` من `IsPublicEntityKind` | **قاتلة** — نفس الاختبار فشل |
| طفرة `M3`: إضافة كل المتدخلين بلا شرط `PublicEntity` | **ناجية (طفرة مكافئة):** المتدخل الطبيعي لا يحمل `EntityName` أصلًا، فالشرط لا يغيّر سلوك الصفوف الطبيعية؛ اختبار المتدخل الطبيعي يبقى حارسًا ضد أي تغيير مستقبلي يقرأ `Name` بدل `EntityName` |
| استرجاع الملفين | بصمتان مطابقتان: `Sync.cs` = `508182ED…8FC1029`، `AppealSnapshotSerializer.cs` = `1D5C9457…CFDC50EC` |

## 5. الحدود

- لا يمسّ المشطوب/المحسوم (لقطات تاريخية لا تُحدَّث) — السلوك القائم.
- لا يمسّ `intervention-heir` (اسم وريث، لا جهة).
- **لا هجرة ولا تغيير عقد.**
