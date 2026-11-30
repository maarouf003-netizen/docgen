# `P6-01g/20` — ترحيل الجلب اليدوي المتبقي (المرحلة الأولى) — 2026-11-30

> **الفرع:** `refactor/roadmap-batch-19` (الدفعة 19).
> **الأساس:** `master` = `6745c1c1` (بعد `#426`).
> **النطاق:** `frontend/` فقط. لا `API`/`DTO`/هجرة.

## 1. ما نُقل (21 سطحًا)

| السطح | المفتاح | ملاحظات |
|---|---|---|
| `PendingRegistrationsPage` | `['documents','my-pending-registrations']` | مزامنة حقول الصفوف محفوظة. |
| `EntityRegistryReview` | `['entity-registry','pending-review']` + `['entity-registry','groups',q]` | بحث النافذة `enabled` بالنص والفتح. |
| `CircuitPickerModal` | `['execution-circuits','picker',fetchUrl]` | الرابط في المفتاح. |
| `CircuitEmptyingWizard` | `['execution-circuits',id,'files']` + محامو الفرع المشتركون | `refetch` بعد الإفراغ. |
| `BaseNumbersModal` | `['base-numbers',historyUrl]` | الملف/رابط البوابة في المفتاح. |
| `AppealRotationModal` | `['appeals','base-numbers',appealId]` | سجل مستقل لكل استئناف. |
| `DelegationFormModal` | `['execution-circuits','for-delegation']` + `['branches']` | لا طلب إلا للخارجية عند الحاجة. |
| `RegisterDelegationModal` | `['execution-circuits','for-delegation']` | `enabled: isExternal`. |
| `AssignDelegationModal` | `['users','lawyers','branch']` (مشترك) | — |
| `CreateReviewLetterModal` | `['sections','branch',branchId]` | شعب ذات رئيس فقط. |
| `CreateCorrespondenceModal` | `['correspondence','targets',base,documentId,q]` | تأجيل 300ms، ولا طلب قبل الكتابة. |
| `DocumentCorrespondenceCard` | `['correspondence','document',endpoint]` | 403/404 تُخفي البطاقة وتُبلّغ الأب (تطبيع الحالة). |
| `ReviewDetail` | `['review-letters','detail',id]` | تعليم «رد جديد» عبر `setQueryData` + إبطال القائمة. |
| `CorrespondenceDetail` | `['correspondence','detail',base,id]` | `refetch` بعد الرد/التوثيق. |
| `ExecutionActionsModal` | `['documents',id,'actions']` | `load` = refetch. |
| `AppealActionsModal` | `['appeals',id,'actions']` | `load` = refetch. |
| `DocumentChangesModal` | `['documents',id,'changes',page]` | الصفحة في المفتاح. |
| `PublicEntityPickerModal` | `['entity-registry','search',q,gov,branch,tick]` | أساس المحافظة محفوظ. |
| `TransferAllFilesModal` | `['documents','owner-count',id]` | — |
| `UnifyNamesModal` | `['entity-registry','groups','unify',q,ids]` | القائمة مشتركة الشكل مع البحث. |
| `EditEntityTab` | `['entity-registry','groups',q,excluded]` | بحث الهويات الأم في تبويب التعديل. |
| النوافذ/الصفحات السابقة | — | `AssignAppealModal`/`RecipientsModal`/`AlertDetailsSheet`… من الدفعات 16–18. |

## 2. ما بقي (معلن — لا يُدّعى إغلاقه)

- `UnifyNamesTab`: قائمة الجهات + اقتراحات التشابه.
- `ParentSuggestionsTab`: أُعيدت إلى `useEffect` بعد فشل اختبار التمييز بين بيانات mock؛ تحتاج تشخيصًا مستقلًا.
- `MergeModal`: جلب الجهات النهائية للدمج.
- `CorrespondenceBell`: استطلاع عدّاد غير المقروء (له مسار تغذية من الأب).
- `useBranchManagement` (نافذة فروع الجهة): جلب داخلي.
- `useDocumentReferences` (ثلاثة `useEffect + api.get` لمراجع نموذج الملف).
- `AuthContext`: تمهيد الجلسة (`/auth/me`) — يبقى خارج `TanStack Query` عمدًا (مصدر الهوية نفسه).

هذه البنود مسجّلة في `P6-01g/20` كمرحلة ثانية، ولا تُغلق البند رسميًا.

## 3. الاختبارات

| الملف | قبل | بعد |
|---|---|---|
| `CreateCorrespondenceModal.test.tsx` | 10 | **12** (لا بحث قبل الكتابة + تبديل الملف) |
| `RegisterDelegationModal.test.tsx` | 5 | **6** (الداخلية لا تطلب دوائر التسجيل) |
| `ExecutionActionsModal.test.tsx` | 17 | 17 (إثبات إعادة الجلب بعد الحذف) |
| `TransferAllFilesModal.test.tsx` | — | **1** (فشل العدّاد يُعلن) |
| `AppealActionsModal.test.tsx` | 6 | **7** (فشل الجلب يُعلن) |
| `ReviewDetail.test.tsx` | 1 | 1 (إعادة الجلب لا تكرر التعليم) |
| `ExecutionActionsModal.test.tsx` | 17 | **18** (فشل الجلب يُعلن، لا فراغ كاذب) |
| الحزمة | 2135 | **2141** (200 ملفًا) |

## 4. الطفرات

| # | الطفرة | الاختبار | النتيجة |
|---|---|---|---|
| 1 | `enabled: true` لبحث المراسلات (بلا كتابة) | `CreateCorrespondenceModal` | **قُتلت** (الاختبار الجديد) |
| 2 | إسقاط `refetch` بعد الإفراغ | `CircuitEmptyingWizard` | **قُتلت** |
| 3 | `enabled: true` لبحث الجهات | `PublicEntityPickerModal` | **قُتلت** (اختباران) |
| 4 | إسقاط `refetch` بعد حذف الإجراء | `ExecutionActionsModal` | **قُتلت** (اختبار خط الأساس ≥2) |
| 5 | إسقاط `documentId` من مفتاح المرشحين | `CreateCorrespondenceModal` | **قُتلت** (اختبار تبديل الملف) |
| 6 | `enabled: true` لدوائر التسجيل الداخلية | `RegisterDelegationModal` | **قُتلت** |
| 7 | حذف حارس `seenForRef` في تفاصيل المطالعة | `ReviewDetail` | **قُتلت** |

## 5. البوابات

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `vitest` **2141/2141** ✅ · `build` ✅ ·
`guard` (96) ✅ · `budget` ✅ · `a11y-guard` (310) ✅ ·
`module-size-guard` (0 > 600) ✅ · `cancellable-guard` ✅ · `merge-marker-guard` ✅.

## 6. `P6-06e`

لم يُنفَّذ: إحلال `DocumentResponse` المولَّد يغيّر nullability العقد ويحتاج قرار المالك
(كما نصّت الخريطة). يبقى معلّقًا بقرار، لا يُخفى كإنجاز.
