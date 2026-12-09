import { useEffect, useRef, useState, type FormEvent } from 'react';
import axios from 'axios';
import { useAuth } from '../auth/useAuth';
import { getApiErrorMessage, readApiProblemBody } from '../api/client';
import { useFocusTrap } from '../hooks/useFocusTrap';
import { getHomeForRole } from '../auth/roleHome';
import { hardNavigate } from '../utils/hardNavigate';
import type { LoginBranchSelectionResponse } from '../types';

/**
 * رسالة فشل الدخول داخل حوار الجلسة: 401 بلا رسالة خادم عربية لا تعني «انتهت
 * الجلسة» (نحن داخل حوارها أصلًا) بل كلمة المرور غير صحيحة.
 */
function getLoginErrorMessage(error: unknown): string {
  if (
    axios.isAxiosError(error) &&
    error.response?.status === 401 &&
    !readApiProblemBody(error.response.data)?.message
  ) {
    return 'كلمة المرور غير صحيحة';
  }
  return getApiErrorMessage(error);
}

/**
 * بوابة انتهاء الجلسة: تُركَّب فقط عند انتهاء الجلسة (لا تُبقى مركّبة فارغة) كي
 * يعمل `useFocusTrap` عند ظهور الحوار. الحوار يعيد المصادقة **داخل الصفحة** بلا
 * إبحار، فيبقى النموذج المفتوح وكل ما كتبه المستخدم في مكانه.
 */
export default function SessionExpiredGate() {
  const { sessionExpired } = useAuth();
  return sessionExpired ? <SessionExpiredDialog /> : null;
}

function SessionExpiredDialog() {
  const { user, login, logout } = useAuth();
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [branches, setBranches] = useState<LoginBranchSelectionResponse['branches'] | null>(null);
  const [branchId, setBranchId] = useState('');
  const passwordRef = useRef<HTMLInputElement>(null);
  const branchRef = useRef<HTMLSelectElement>(null);
  const previouslyFocusedRef = useRef<HTMLElement | null>(null);
  const dialogRef = useFocusTrap<HTMLDivElement>();

  // يُسجَّل العنصر النشط قبل التركيز الأولي على كلمة المرور، ويُعاد التركيز إليه عند
  // الإغلاق/الإلغاء إن بقي في DOM؛ مع قفل تمرير الخلفية ومنع تمرير السلسلة خارج الحوار.
  useEffect(() => {
    previouslyFocusedRef.current =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    return () => {
      document.body.style.overflow = previousOverflow;
      const target = previouslyFocusedRef.current;
      if (target && target.isConnected) target.focus();
    };
  }, []);

  useEffect(() => {
    if (user) passwordRef.current?.focus();
  }, [user]);

  if (!user) {
    return (
      <div className="fixed inset-0 z-50 flex items-start sm:items-center justify-center overflow-y-auto overscroll-contain bg-black/60 backdrop-blur-sm p-4" role="presentation">
        <div ref={dialogRef} role="dialog" aria-modal="true" aria-labelledby="session-expired-title" aria-describedby="session-expired-desc-no-user" className="w-full max-w-md max-h-full overflow-y-auto rounded-2xl bg-white p-5 sm:p-6 shadow-xl">
          <h2 id="session-expired-title" className="text-lg font-bold text-gray-900 text-balance">انتهت صلاحية الجلسة</h2>
          <p id="session-expired-desc-no-user" className="mt-2 text-sm text-gray-600 break-words">سجّل الدخول مجددًا للمتابعة.</p>
          <div className="mt-5 flex justify-end">
            <button type="button" onClick={logout} className="min-h-11 rounded-lg bg-emerald-800 px-4 text-sm font-medium text-white hover:bg-emerald-700 focus-visible:ring-2 focus-visible:ring-emerald-600">
              الانتقال إلى الدخول
            </button>
          </div>
        </div>
      </div>
    );
  }

  const branchError = Boolean(error) && branches !== null && branchId === '';
  const credentialsError = Boolean(error) && !branchError;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setError('');
    if (branches && branchId === '') {
      setError('اختر الفرع للمتابعة');
      branchRef.current?.focus();
      return;
    }
    setBusy(true);
    try {
      const result = await login(
        user.username,
        password,
        branches ? Number(branchId) : undefined,
      );
      if ('requiresBranchSelection' in result) {
        setBranches(result.branches);
        setBranchId(result.branches.length === 1 ? String(result.branches[0].branchId ?? 0) : '');
        return;
      }
      if (result.user.id !== user.id) {
        // اسم الدخول مكرر بين فروع فاختير حساب آخر: لا تُبقِ نموذج الحساب السابق
        // ولا كاش استعلاماته؛ أعد التحميل إلى رئيسية الدور الجديد.
        hardNavigate(getHomeForRole(result.user.role));
        return;
      }
      // نجاح الهوية نفسها يخفض sessionExpired داخل AuthContext فيُغلق الحوار،
      // والمسار الحالي يبقى مركّبًا.
    } catch (err) {
      setError(getLoginErrorMessage(err));
      passwordRef.current?.focus();
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-start sm:items-center justify-center overflow-y-auto overscroll-contain bg-black/60 backdrop-blur-sm p-4" role="presentation">
      <div ref={dialogRef} role="dialog" aria-modal="true" aria-labelledby="session-expired-title" aria-describedby="session-expired-desc" className="w-full max-w-md max-h-full overflow-y-auto rounded-2xl bg-white p-5 sm:p-6 shadow-xl">
        <h2 id="session-expired-title" className="text-lg font-bold text-gray-900 text-balance">
          انتهت صلاحية الجلسة
        </h2>
        <p id="session-expired-desc" className="mt-2 text-sm text-gray-600 break-words">
          أدخل كلمة المرور لمتابعة العمل — بياناتك المكتوبة في الصفحة الحالية باقية ولن تُفقد.
        </p>

        <form className="mt-4" onSubmit={submit} noValidate>
          <p className="text-sm text-gray-700">
            الحساب: <span className="font-medium" dir="auto">{user.fullName || user.username}</span>
          </p>

          {branches && (
            <div className="mt-3">
              <label htmlFor="session-expired-branch" className="block text-xs font-bold text-gray-600 mb-1">
                الفرع
              </label>
              <select
                ref={branchRef}
                id="session-expired-branch"
                value={branchId}
                onChange={(e) => setBranchId(e.target.value)}
                aria-invalid={branchError}
                aria-describedby={branchError ? 'session-expired-error' : undefined}
                className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus-visible:ring-2 focus-visible:ring-emerald-500"
              >
                <option value="">اختر الفرع…</option>
                {branches.map((branch) => (
                  <option key={branch.branchId ?? 0} value={branch.branchId ?? 0}>
                    {branch.branchName ?? 'بلا فرع'}
                  </option>
                ))}
              </select>
            </div>
          )}

          <div className="mt-3">
            <label htmlFor="session-expired-password" className="block text-xs font-bold text-gray-600 mb-1">
              كلمة المرور
            </label>
            <input
              ref={passwordRef}
              id="session-expired-password"
              name="password"
              type="password"
              autoComplete="current-password"
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              aria-invalid={credentialsError}
              aria-describedby={credentialsError ? 'session-expired-error' : undefined}
              className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 text-sm focus-visible:ring-2 focus-visible:ring-emerald-500"
            />
          </div>

          {error && (
            <p id="session-expired-error" role="alert" className="mt-3 text-sm text-red-700 bg-red-50 border border-red-200 rounded-lg px-3 py-2">
              {error}
            </p>
          )}

          <div className="mt-4 flex flex-wrap justify-end gap-2">
            <button
              type="button"
              onClick={logout}
              disabled={busy}
              className="min-h-11 rounded-lg border border-gray-300 px-4 text-sm text-gray-700 hover:bg-gray-50 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-emerald-600"
            >
              تسجيل الخروج
            </button>
            <button
              type="submit"
              disabled={busy || password.length === 0}
              className="min-h-11 rounded-lg bg-emerald-800 px-4 text-sm font-medium text-white hover:bg-emerald-700 disabled:opacity-50 focus-visible:ring-2 focus-visible:ring-emerald-600"
            >
              {busy ? 'جارِ التحقق…' : 'متابعة'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
