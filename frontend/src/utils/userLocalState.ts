import { clearForumDraft } from './forumDraft';
import { clearDocumentsListSession } from './listSession';

const REMEMBERED_USER_KEY = 'docgen:last-auth-user';

/**
 * مسح الحالة المحلية التي قد تحمل بيانات المستخدم السابق على جهاز مشترك:
 * مسودة المنتدى (`localStorage`) وموضع قائمة الملفات (`sessionStorage`، ويحمل
 * نص بحث/اسم طالب تنفيذ) وسجل «آخر ملف فُتح».
 *
 * يُستدعى عند الخروج، وعند دخول مستخدم مختلف. لا يمسّ شيئًا آخر في التخزين.
 */
export function clearUserLocalState(): void {
  clearForumDraft();
  clearDocumentsListSession();
}

/**
 * تذكّر هوية آخر مستخدم ناجح **في الجلسة** (sessionStorage): بعد إعادة تحميل
 * الصفحة يعرف التطبيق أن المسودة لصاحبها نفسه فلا يمسحها، بينما مستخدم آخر
 * (أو جلسة متصفح جديدة بلا تذكّر) يُمسح له ما قد يكون لسابقيه.
 */
export function rememberAuthenticatedUser(userId: number): void {
  try {
    sessionStorage.setItem(REMEMBERED_USER_KEY, String(userId));
  } catch {
    // الجلسة محجوبة — لا تذكّر؛ المسح عند الدخول سيكون احتياطيًا آمنًا.
  }
}

export function loadRememberedAuthenticatedUser(): number | null {
  try {
    const raw = sessionStorage.getItem(REMEMBERED_USER_KEY);
    if (!raw) return null;
    const id = Number(raw);
    return Number.isInteger(id) && id > 0 ? id : null;
  } catch {
    return null;
  }
}

export function forgetAuthenticatedUser(): void {
  try {
    sessionStorage.removeItem(REMEMBERED_USER_KEY);
  } catch {
    // لا شيء لمسحه أصلًا.
  }
}

/**
 * تجهيز الحالة المحلية لهوية داخلة: تُمسح فقط إذا كانت الهوية مختلفة عن آخر
 * هوية متذكَّرة، أو إذا لم توجد هوية متذكَّرة (جلسة جديدة = افتراض الخصوصية).
 * ثم تُثبَّت الهوية الحالية. هذا يمنع خسارة مسودة المستخدم نفسه بعد إعادة تحميل
 * مع الحفاظ على عزل الأجهزة المشتركة.
 */
export function prepareLocalStateForUser(userId: number): void {
  if (loadRememberedAuthenticatedUser() !== userId) clearUserLocalState();
  rememberAuthenticatedUser(userId);
}
