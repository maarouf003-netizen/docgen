import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { APP_ICONS } from './icons/AppIcons';

/**
 * بانر تنبيه للروابط القديمة المعاد توجيهها (تحسين 8.6): يظهر نبيهًا بأن الرابط
 * القديم لم يعد معتمدًا ويعرض الوجهة الجديدة، ثم يعيد التوجيه تلقائيًا بعد
 * مهلة قصيرة حتى لا يكسر الإشارات المرجعية الحالية للمستخدمين.
 */
export default function LegacyRouteBanner({
  to,
  message,
  delayMs = 3500,
}: {
  to: string;
  message: string;
  delayMs?: number;
}) {
  const navigate = useNavigate();
  const [secondsLeft, setSecondsLeft] = useState(() => Math.max(1, Math.ceil(delayMs / 1000)));

  useEffect(() => {
    const timer = window.setTimeout(() => navigate(to, { replace: true }), delayMs);
    return () => window.clearTimeout(timer);
  }, [to, delayMs, navigate]);

  useEffect(() => {
    const tick = window.setInterval(() => {
      setSecondsLeft((s) => (s > 1 ? s - 1 : 1));
    }, 1000);
    return () => window.clearInterval(tick);
  }, []);

  return (
    <div
      role="alert"
      aria-live="polite"
      className="bg-warning-100 border border-warning-300 rounded-xl shadow-sm p-4 mx-4 mt-4 flex gap-3 items-start"
    >
      <span aria-hidden="true" className="shrink-0 text-warning-800">
        <APP_ICONS.alertTriangle className="w-5 h-5" />
      </span>
      <div className="flex-1 min-w-0">
        <p className="text-warning-900 text-sm font-medium text-wrap-pretty">{message}</p>
        <p className="text-warning-800 text-xs mt-2">
          سيُعاد التوجيه تلقائيًا خلال {secondsLeft} ثانية — أو انتقل مباشرة:{' '}
          <Link to={to} className="font-bold underline underline-offset-2 hover:text-warning-950 focus-visible:ring-2 focus-visible:ring-warning-500 rounded">
            الوجهة الجديدة ›
          </Link>
        </p>
      </div>
    </div>
  );
}
