/**
 * إشارة واحدة لانتهاء الجلسة: المعترِض لا يبحِر مباشرة (كان يفقد النموذج غير المحفوظ)،
 * بل يبثّ حدثًا يستهلكه `AuthContext` فيعرض مودالًا حاجبًا ويحفظ المسار الحالي.
 * الحارس يمنع فيضًا من طلبات 401 المتوازية إلى حدث/مودال واحد.
 */
export const SESSION_EXPIRED_EVENT = 'docgen:session-expired';

let notified = false;

/**
 * جيل الجلسة: يزيد عند كل مصادقة/خروج ناجح (عبر `resetSessionExpiryNotification`).
 * كل طلب يلتقطه في المعترِض، فأي 401 يعود من طلب بدأ قبل آخر مصادقة ناجحة يُتجاهل
 * ولا يعيد فتح الحوار على جلسة صالحة.
 */
let sessionEpoch = 0;

export function currentSessionEpoch(): number {
  return sessionEpoch;
}

export function bumpSessionEpoch(): number {
  sessionEpoch += 1;
  return sessionEpoch;
}

export function notifySessionExpired(): void {
  if (notified) return;
  if (typeof window === 'undefined') return;
  // يُثبَّت قبل البث كي لا يكرر مستمعٌ (حالي أو مستقبلي) يستدعي `notify` تزامنيًا
  // البثَّ نفسه، وكي لا يعيد مستمعٌ يستدعي التصفير تزامنيًا إطلاق الإشارة بعدها.
  notified = true;
  window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT));
}

/** هل بُثّ حدث انتهاء جلسة لم يُصفَّر بعد؟ يقرأه `AuthContext` كحالة أولية. */
export function isSessionExpiryPending(): boolean {
  return notified;
}

/** يُصفَّر عند الدخول الناجح أو إقرار المودال، فتعود الإشارة للعمل في الجلسة الجديدة. */
export function resetSessionExpiryNotification(): void {
  notified = false;
  bumpSessionEpoch();
}
