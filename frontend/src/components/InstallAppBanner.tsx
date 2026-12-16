import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { useIsMobile } from '../hooks/useMediaQuery';
import {
  consumeInstallPrompt,
  getInstallPrompt,
  getServerInstallPrompt,
  isInstallBannerDismissed,
  isStandaloneMode,
  markInstallBannerDismissed,
  subscribeInstallPrompt,
} from '../pwa/installPrompt';

/**
 * رسالة صغيرة تظهر عند فتح التطبيق من متصفح الجوال (أندرويد) عندما يكون قابلًا للتثبيت:
 * «تثبيت التطبيق» + زر «تثبيت» يفتح نافذة التثبيت الرسمية للمتصفح.
 * تختفي إذا كان التطبيق مثبّتًا/مفتوحًا standalone أو أُغلقت في الجلسة الحالية.
 */
export default function InstallAppBanner() {
  const isMobile = useIsMobile();
  const promptEvent = useSyncExternalStore(
    subscribeInstallPrompt,
    getInstallPrompt,
    getServerInstallPrompt,
  );
  const [installed, setInstalled] = useState(isStandaloneMode);
  const [dismissed, setDismissed] = useState(isInstallBannerDismissed);
  const [installing, setInstalling] = useState(false);
  // حارس متزامن يمنع أي استدعاء مزدوج لـ prompt قبل أن يعيد React الرسم بالزر المعطّل.
  const installingRef = useRef(false);

  useEffect(() => {
    const onAppInstalled = () => setInstalled(true);
    window.addEventListener('appinstalled', onAppInstalled);
    return () => window.removeEventListener('appinstalled', onAppInstalled);
  }, []);

  if (!isMobile || installed || dismissed || !promptEvent) return null;

  const handleInstall = async () => {
    if (installingRef.current) return;
    const event = promptEvent;
    installingRef.current = true;
    setInstalling(true);
    markInstallBannerDismissed();
    try {
      // يجب استدعاء prompt() مباشرة داخل نقرة المستخدم قبل أي انتظار.
      await event.prompt();
      await event.userChoice;
    } catch {
      // أُغلقت نافذة المتصفح أو رُفض الطلب؛ الحدث استُهلك على أي حال.
    } finally {
      consumeInstallPrompt(event);
      installingRef.current = false;
      setDismissed(true);
      setInstalling(false);
    }
  };

  const handleDismiss = () => {
    markInstallBannerDismissed();
    setDismissed(true);
  };

  return (
    <div
      dir="rtl"
      className="fixed bottom-[calc(5rem+env(safe-area-inset-bottom))] inset-x-0 z-30 flex justify-center px-4 pointer-events-none"
    >
      <section
        aria-label="تثبيت التطبيق"
        aria-live="polite"
        className="pointer-events-auto flex w-full max-w-md min-w-0 items-center gap-2 rounded-2xl border border-emerald-700 bg-emerald-900 px-3 py-2 text-white shadow-xl"
      >
        <p className="min-w-0 flex-1 text-sm font-medium break-words">تثبيت التطبيق</p>
        <button
          type="button"
          onClick={() => {
            void handleInstall();
          }}
          disabled={installing}
          className="shrink-0 min-h-11 rounded-xl bg-white px-4 text-sm font-bold text-emerald-900 transition-colors hover:bg-emerald-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-white focus-visible:ring-offset-2 focus-visible:ring-offset-emerald-900 disabled:opacity-70 touch-manipulation"
        >
          تثبيت
        </button>
        <button
          type="button"
          onClick={handleDismiss}
          aria-label="إغلاق رسالة تثبيت التطبيق"
          className="shrink-0 inline-flex min-h-11 min-w-11 items-center justify-center rounded-xl text-emerald-100 transition-colors hover:bg-white/10 hover:text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-white focus-visible:ring-offset-2 focus-visible:ring-offset-emerald-900 touch-manipulation"
        >
          <svg
            viewBox="0 0 24 24"
            width="20"
            height="20"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            aria-hidden="true"
          >
            <path d="M6 6l12 12M18 6L6 18" />
          </svg>
        </button>
      </section>
    </div>
  );
}
