# `P6-01e` — ترحيل `ArchivedDocumentsList` إلى TanStack Query — 2026-11-28

> **لقطة مؤرخة** — تُجمَّد بعد الدمج. **الأساس:** `master 05dbf16e` (بعد `P6-03c`).
> **الفرع:** `refactor/p6-01e-archived-list-query`.

## 1. التغيير

- `ArchivedDocumentsList` (تخدم المحذوفة/المشطوبة/المنفذة/المحالة إلى البداية):
  `useCancellableRequest` ← `useQuery` بمفتاح `['archived-documents', config.fetchEndpoint, query, page]`،
  و`signal`، و`placeholderData: keepPreviousData`.
- الاستعادة والتجديد: `useMutation` مع `invalidateQueries` بدل `refetch` اليدوي؛
  `restoringId` مشتق من حالة الطفرة، وخطأ القائمة/الفعل عبر `getApiErrorMessage`.
- لا تغيير في الواجهة/الصلاحيات/نقاط النهاية.
- الاختبارات: wrapper محلي يزوّد `QueryClientProvider` ويحافظ عليه في `rerender`،
  و4 ملفات صفحات تستخدم `renderWithQueryClient`.

## 2. الاختبارات

- `ArchivedDocumentsList` **11/11** + الصفحات الأربع = **54/54** في 5 ملفات.
- `oxlint`/`tsc -b` نظيفان.

## 3. المراجعة المستقلة

- `BLOCK` أولي: **إرسال استعادة مزدوج** — `restoreMutation.reset()` في `beginRestore` كان يفصل
  مراقب طفرة جارية فتعود الأزرار قابلة للنقر ويفقد الفشل عرضه. أُزيل `reset`، ومُنع فتح
  تأكيد جديد أثناء `isPending`، وعُطِّل زر التأكيد/الإلغاء، وأصبح `onSuccess` يغلق تأكيد
  الصف نفسه فقط (`setConfirmId(current => …)`)، مع مؤشر `isFetching` عند تغيير الصفحة/البحث.
- **اختبارات جديدة:** (1) POST واحد فقط أثناء طفرة معلّقة + إعادة جلب بعد النجاح
  (طفرة تغيير مفتاح الإبطال تُفشله)، (2) بقاء صفوف الصفحة السابقة أثناء جلب التالية
  (`keepPreviousData`) وظهور `role="status"`.
- **متبقٍ معلن:** `restoreEndpoint` المفقود مع `canRestore`، والرجوع صفحةً عند استعادة آخر
  عنصر، و`<label>` لحقل البحث، وحذف mock `useAuth` الميت.

## 4. المتبقي

- شريحة أخرى من الصفحات اليدوية (شريحة/PR).
- توحيد مؤشر `isFetching` وحالات الخطأ على مستوى الصفحات.
