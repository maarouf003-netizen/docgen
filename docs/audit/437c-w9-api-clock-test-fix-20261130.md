# تصحيح ثالث لـ`W9` — ساعة اختبار الـAPI — 2026-11-30

> يتبع `437b`. اكتشف `backend-postgres` في CI فشل `StalePendingReservation...` بعد إصلاح
> نافذة الانتهاء.

## السبب والإصلاح

- الاختبار كان يبذر حجزًا راكدًا بـ`DateTime.UtcNow` الحقيقي، بينما `ApiFactory` يستخدم
  `ApiTestClock` الثابتة (2026-08-01 09:00 UTC). فبدا الحجز **غير راكد** بالنسبة لساعة
  middleware (بل مستقبليًا)، فأعاد `409` بدل التنفيذ.
- الإصلاح: البذر صار نسبةً إلى `ApiTestClock.UtcNow`:
  `CreatedAt = clockNow - ProcessingLease - 1m` و`ExpiresAt = clockNow + 1h`.
- **ملاحظة:** هذا عيب **اختبار** لا إنتاج؛ كود `IdempotencyStore` لم يتغيّر في هذا التصحيح.
- التحقق النهائي على CI (`backend-postgres`) هو الحكم؛ محليًا لا خادم Postgres.

لا أسرار، ولا هجرة، ولا تغيير عقد.
