# 465 — ملحق 4: عيب اكتشفته بوابة `backend-postgres` في CI وإصلاحه (2026-12-06)

> **المرجع:** الملاحق 1–3 واللقطة `465-public-entity-restoration-20261206.md`.
> **الحالة:** البوابات التسع خضراء، و`backend-postgres` سقط على حارس عقد واحد — أُصلح وأُعيد الدفع.
> لا أسرار.

## 1) العيب (اكتشاف CI — قيمة الحارس)

- **الاختبار الساقط:** `PortalRestructureTests.PortalListItem_EveryPropertyHasExplicitDisposition`
  (PostgresFact — لذلك تُخطّي محليًا).
- **السبب:** أُضيف `GeneralEntitySide` إلى `PortalFileListItemDto` (لشارة «مرمم» في بطاقة البوابة)،
  وحارس العقد يشترط **تصريفًا صريحًا** لكل حقل جديد: `consumed` (يُقرأ في البطاقة) أو `accepted`
  (بيانات قضية غير حساسة موثّقة) — وإلا يفشل.
- **التصنيف الصحيح:** الحقل **مستهلك** في `PortalFileCard` (الشارة) — لا «مقبول».

## 2) الإصلاح

- أُدرج `"GeneralEntitySide"` في `consumed` داخل الحارس مع تعليق يوضح الاستهلاك (شارة «مرمم»).
- لا تغيير سلوكي — تصريح عقد صريح فقط.

## 3) الدروس المثبتة

- حرّاس العقود (`PortalListItem_EveryPropertyHasExplicitDisposition` وأخوه للتفاصيل) تعمل كما صُممت:
  كشفت حقل DTO جديدًا بلا تصريف قبل الدمج — وهي من الفئة التي لا تظهر في التشغيل المحلي بلا Postgres.
- هذا يعزز لماذا لا تُعدّ «صفر فشل محلي» إثباتًا لخضرية `backend-postgres` (كما وسمت المراجعة).

## 4) الحالة

- `backend`, `frontend`, `guards`, `audit`, `migration-guard`, `e2e`, `CodeQL` (csharp/js)،
  `Dependency review` — **خضراء** على `083a60f4`.
- `backend-postgres` — أُعيد تشغيله على رأس جديد بعد الإصلاح (`3d69cb02`+)، والنتيجة تُتابع على PR #463.
