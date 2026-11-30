# `P6-01g/18` — نوافذ الأفعال وخطّافات الصفحات المتبقية — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-17` (الدفعة 17).
> **الأساس:** `master` = `af68720e` (بعد `#424`).
> **النطاق:** `frontend/` فقط. لا `API`/`DTO`/هجرة، ولا سلوك خلفي.

## 1. الشرائح والالتزامات

| # | الشريحة | الالتزام | الملفات |
|---|---|---|---|
| 1 | خطّاف محامي الفرع المشترك + نوافذ الأفعال | `e7ff3823` | `hooks/useBranchLawyers.ts` + اختباره، `AssignAppealModal`، `TransferAllAppealsModal`، `TransferDocumentModal`، `AlertsPage` |
| 2 | تفاصيل التنبيه/المستلمين/شريط الإنابة | `fab511ec` | `AlertDetailsSheet`، `RecipientsModal`، `DelegationActivityStrip` + اختباراتها |
| 3 | الفروع وقائمة الملفات | `7dd7c815` | `useBranchesManagement`، `BranchSectionsPanel`، `useDocumentsList` + اختبارات |
| 4 | إزالة الخطّاف المهجور | `4a938641` | حذف `useCancellableRequest.ts/.test.tsx`، وتحديث المراجع النصية |

## 2. المفاتيح والسلوك

| المستهلك | المفتاح | ملاحظات |
|---|---|---|
| نوافذ المحامين الثلاث + نموذج التنبيه | `['users','lawyers','branch']` | طلب واحد مشترك؛ فتح نافذة بعد أخرى خلال `staleTime` بلا جلب مكرر. |
| تفاصيل التنبيه | `['alerts','detail',id]` | فتح التنبيه نفسه لا يكرر؛ فتح آخر لا يعرض نص السابق. |
| مستلمو التنبيه | `['alerts','recipients',id]` | `enabled: id != null`؛ لا طلب بلا حوار. |
| شريط الإنابة | `['alerts','by-delegation',id]` | مفتاح الكيان المفرد يمنع عرض إنابة سابقة تحت الجديدة. |
| الفروع | `['branches']` | مشترك؛ إبطال `exact` بعد الإنشاء/التعديل/الحذف. |
| قائمة الملفات | `['documents','list', listKey]` | `listKey` يحمل كل الفلاتر؛ `keepPreviousData` + مرآة آخر صفحة ناجحة عند فشل مفتاح جديد. |

- **الأفعال** عبر `useMutation` مع إبطال دقيق: الإسناد/النقل → `['appeals','list']` +
  `['appeals','detail',id]`؛ النقل الجماعي → نطاق القائمة والتغذية (تغيّر جماعي)؛
  نقل الملف → `['documents','detail',id]` (exact) + `['documents','list']`.
- **الخطأ**: خطأ جلب يُعلن نصًا مع زر «إعادة المحاولة» حقيقي، ولا «لا يوجد/0» كاذبة،
  وفشل قائمة الفروع لم يعد يعرض قائمة اختيار فارغة (حالة تحميل صريحة بدلًا منها).
- **الجوال/a11y**: أزرار الإعادة بأهداف `min-h-11` وحلقات تركيز، `role=status` للتحميل،
  و`role=alert` للخطأ — بلا تغيير تخطيطي كاسر.

## 3. الاختبارات

| الملف | قبل | بعد |
|---|---|---|
| `useCancellableRequest.test.tsx` | 16 | **محذوف** (الخطّاف أُزيل بعد آخر مستهلك) |
| `useBranchLawyers.test.tsx` | — | **4** |
| `AssignAppealModal.test.tsx` | — | **5** |
| `RecipientsModal.test.tsx` | — | **4** |
| الحزمة | 2127 | **2124** (198 ملفًا؛ +13 اختبارًا جديدًا، −16 لخطّاف محذوف) |

تحديثات المزوّد: `DocumentsList`/`BranchesManagement`/`DelegationStatusCard`/
`AlertDetailsSheet`/`DelegationActivityStrip`/`TransferDocumentModal`/
`TransferAllAppealsModal` صارت ترسم داخل `QueryClientProvider`، وأُضيف
`withQueryClient` لإعادة الرسم على العميل نفسه.

## 4. الطفرات (نسخ في `%TEMP%` واسترجاع فوري)

| # | الطفرة | الاختبار | النتيجة |
|---|---|---|---|
| 1 | تجاهل `enabled` في `useBranchLawyers` | `useBranchLawyers` | **قُتلت** |
| 2 | إسقاط `alertId` من مفتاح تفاصيل التنبيه | `AlertDetailsSheet` | **قُتلت** |
| 3 | إسقاط مرآة آخر صفحة ناجحة في `useDocumentsList` | `DocumentsList` | **قُتلت** |
| 4 | إسقاط `alertId` من مفتاح المستلمين | `RecipientsModal` | **قُتلت** |

بعد كل استرجاع: `git status --short` نظيف، والبصمات مطابقة لنسخ `%TEMP%`.

## 5. البوابات

`oxlint src scripts e2e` ✅ · `tsc -b` ✅ · `vitest` **2124/2124** ✅ · `build` ✅ ·
`guard` (96) ✅ · `budget` (1819.0kB) ✅ · `a11y-guard` (310) ✅ ·
`module-size-guard` (0 > 600) ✅.

## 6. ملاحظة

لا يبقى أي مستهلك لـ`useCancellableRequest` في `frontend/src`؛ حُذف الخطّاف
واختباره. حارس الدفعة 18 يمنع عودته.
