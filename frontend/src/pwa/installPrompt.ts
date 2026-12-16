/**
 * مخزن حالة تثبيت التطبيق (PWA) على أندرويد:
 * يلتقط حدث `beforeinstallprompt` مرة واحدة باكرًا قبل تركيب React حتى لا يضيع،
 * ثم يتيح للمكوّن الاشتراك فيه عبر `useSyncExternalStore` وتشغيل نافذة التثبيت الرسمية
 * عند ضغط زر «تثبيت».
 *
 * ملاحظة: الحدث يطلقه المتصفح فقط عند استيفاء شروط PWA (HTTPS + manifest بأيقونات
 * 192 و512 + display standalone) وبعد تفاعل المستخدم مع الصفحة؛ لا يمكن استدعاء نافذة
 * التثبيت دون هذا الحدث.
 */

export interface BeforeInstallPromptEvent extends Event {
  readonly platforms: string[];
  readonly userChoice: Promise<{ outcome: 'accepted' | 'dismissed'; platform: string }>;
  prompt(): Promise<void>;
}

/** إخفاء الرسالة لبقية جلسة التصفح الحالية فقط (تظهر مجددًا عند فتح التطبيق لاحقًا). */
const DISMISSED_STORAGE_KEY = 'docgen:pwa-install-dismissed';

let deferredPrompt: BeforeInstallPromptEvent | null = null;
let listenerRegistered = false;
const listeners = new Set<() => void>();

function emitChange(): void {
  for (const listener of [...listeners]) listener();
}

function handleBeforeInstallPrompt(event: Event): void {
  // منع شريط المتصفح التلقائي حتى نعرض رسالتنا المخصّصة.
  event.preventDefault();
  deferredPrompt = event as BeforeInstallPromptEvent;
  emitChange();
}

function handleAppInstalled(): void {
  deferredPrompt = null;
  clearInstallBannerDismissed();
  emitChange();
}

/** يُستدعى مرة واحدة في `main.tsx` قبل `createRoot`. */
export function initInstallPrompt(): void {
  if (listenerRegistered || typeof window === 'undefined') return;
  listenerRegistered = true;
  window.addEventListener('beforeinstallprompt', handleBeforeInstallPrompt);
  window.addEventListener('appinstalled', handleAppInstalled);
}

export function subscribeInstallPrompt(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function getInstallPrompt(): BeforeInstallPromptEvent | null {
  return deferredPrompt;
}

export function getServerInstallPrompt(): BeforeInstallPromptEvent | null {
  return null;
}

/** الحدث يُستهلك بعد أول `prompt()` ولا يصلح لإعادة الاستخدام. */
export function consumeInstallPrompt(event: BeforeInstallPromptEvent): void {
  if (deferredPrompt !== event) return;
  deferredPrompt = null;
  emitChange();
}

/** التطبيق مفتوح حاليًا كتطبيق مثبّت (standalone) فلا داعي لعرض الرسالة. */
export function isStandaloneMode(): boolean {
  if (typeof window === 'undefined') return false;
  const displayStandalone =
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(display-mode: standalone)').matches;
  const iosStandalone = (navigator as Navigator & { standalone?: boolean }).standalone === true;
  return displayStandalone || iosStandalone;
}

export function isInstallBannerDismissed(): boolean {
  try {
    return sessionStorage.getItem(DISMISSED_STORAGE_KEY) === '1';
  } catch {
    return false;
  }
}

export function markInstallBannerDismissed(): void {
  try {
    sessionStorage.setItem(DISMISSED_STORAGE_KEY, '1');
  } catch {
    // التخزين قد يكون معطلًا في وضع التصفح الخاص؛ يكفي الإخفاء داخل المكوّن.
  }
}

function clearInstallBannerDismissed(): void {
  try {
    sessionStorage.removeItem(DISMISSED_STORAGE_KEY);
  } catch {
    // لا شيء.
  }
}
