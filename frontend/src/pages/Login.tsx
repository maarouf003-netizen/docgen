import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import axios from 'axios';
import { useAuth } from '../auth/useAuth';
import { getHomeForRole } from '../auth/roleHome';
import type { LoginBranchSelectionResponse, LoginResponse } from '../types';
import { normalizeUsernameInput } from '../utils/usernameInput';
import nationalEmblem from '../assets/national.png';
import programLogo from '../assets/program-logo.png';
import syrianFlag from '../assets/flag.jpg';
import { FlagStripe } from '../components/FlagStripe';

const isBranchSelection = (
  result: LoginResponse | LoginBranchSelectionResponse,
): result is LoginBranchSelectionResponse => 'requiresBranchSelection' in result;

export default function Login() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [pendingBranches, setPendingBranches] = useState<LoginBranchSelectionResponse['branches'] | null>(null);
  const [selectedBranch, setSelectedBranch] = useState('');
  const usernameRef = useRef<HTMLInputElement>(null);
  const branchRef = useRef<HTMLSelectElement>(null);

  // العودة إلى المسار الذي أُبطلت جلسته (من RequireAuth أو بوابة انتهاء الجلسة)،
  // مع رفض أي مسار غير داخلي أو صفحة الدخول نفسها (منع حلقة/إعادة توجيه مفتوح).
  const returnTo = (() => {
    const from = (location.state as {
      from?: { pathname?: string; search?: string; hash?: string };
    } | null)?.from;
    if (
      !from?.pathname ||
      !from.pathname.startsWith('/') ||
      from.pathname.startsWith('//') ||
      from.pathname === '/login'
    ) {
      return null;
    }
    return `${from.pathname}${from.search ?? ''}${from.hash ?? ''}`;
  })();

  useEffect(() => {
    if (window.location.search.includes('logged_out')) {
      // إزالة العلامة بعد تسجيل الخروج
      window.history.replaceState({}, '', '/login');
    }
  }, []);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    if (pendingBranches && selectedBranch === '') {
      setError('يرجى اختيار الفرع');
      branchRef.current?.focus();
      return;
    }
    setBusy(true);
    try {
      const result = await login(
        normalizeUsernameInput(username),
        password,
        pendingBranches ? Number(selectedBranch) : undefined,
      );
      if (isBranchSelection(result)) {
        setPendingBranches(result.branches);
        setSelectedBranch(
          result.branches.length === 1 ? String(result.branches[0].branchId ?? 0) : '',
        );
      } else {
        // الهبوط حسب الدور مباشرة: المندوب إلى بوابته دون المرور بلوحة لا يملكها.
        navigate(returnTo ?? getHomeForRole(result.user.role));
      }
    } catch (err) {
      const message = axios.isAxiosError(err)
        ? (err.response?.data as { message?: string } | undefined)?.message
        : undefined;
      setError(message ?? 'اسم المستخدم أو كلمة المرور غير صحيحة');
      // أول خطأ يُركَّز عليه بدل بقاء التركيز على زر الإرسال المعطّل مؤقتًا.
      usernameRef.current?.focus();
    } finally {
      setBusy(false);
    }
  };

  const resetBranchSelection = () => {
    setPendingBranches(null);
    setSelectedBranch('');
    setError('');
  };

  // خطأ الفرع يخص `select` الفرع وحده؛ أي رسالة أخرى تخص بيانات الدخول.
  const branchError = error === 'يرجى اختيار الفرع';
  const credentialsError = Boolean(error) && !branchError;

  return (
    <div dir="rtl" className="min-h-screen bg-emerald-950 lg:grid lg:grid-cols-2">
      {/* لوحة الهوية الرسمية — الأولى في DOM فتظهر يميناً في RTL على الكمبيوتر فقط */}
      <section
        aria-label="الجمهورية العربية السورية — وزارة العدل — إدارة قضايا الدولة"
        className="relative hidden overflow-hidden lg:flex lg:min-h-screen lg:flex-col"
      >
        {/* طبقة الصورة: public/login-hero.avif فوق تدرج رسمي يبقى كاحتياط إن تعذّر تحميلها */}
        <div aria-hidden="true" className="absolute inset-0 bg-emerald-950" />
        <div
          aria-hidden="true"
          className="absolute inset-0 bg-cover bg-center"
          style={{ backgroundImage: "url('/login-hero.avif')" }}
        />
        <div
          aria-hidden="true"
          className="absolute inset-0 bg-gradient-to-t from-emerald-950 via-emerald-950/75 to-emerald-950/25"
        />
        <div className="relative flex flex-1 flex-col items-center justify-end px-10 pt-24 pb-12 text-center text-white">
          <img
            src={nationalEmblem}
            alt="شعار إدارة قضايا الدولة — الجمهورية العربية السورية"
            width={96}
            height={96}
            className="h-24 w-24 rounded-full bg-white p-1 shadow-xl ring-1 ring-white/40 object-cover"
          />
          <p className="mt-5 text-sm font-medium tracking-wide text-amber-200">
            الجمهورية العربية السورية
          </p>
          <p className="mt-1 text-3xl font-bold text-white text-balance">وزارة العدل</p>
          <div aria-hidden="true" className="my-4 flex w-full max-w-xs items-center gap-3">
            <span className="h-px flex-1 bg-amber-200/60" />
            <span className="h-1.5 w-1.5 rotate-45 bg-amber-200" />
            <span className="h-px flex-1 bg-amber-200/60" />
          </div>
          <p className="text-xl font-semibold text-emerald-50">إدارة قضايا الدولة</p>
          <p className="mt-3 max-w-sm text-sm leading-7 text-emerald-100/90">
            منصة إدارة الملفات التنفيذية المدعومة بمولد مستندات آلي
          </p>
        </div>
        <div aria-hidden="true" className="relative flex h-1.5">
          <span className="flex-1 bg-[#007A3D]" />
          <span className="flex-1 bg-white" />
          <span className="flex-1 bg-neutral-900" />
        </div>
      </section>

      {/* لوحة الدخول — اليسار على الكمبيوتر، وملء الشاشة على الجوال */}
      <div className="flex min-h-screen items-center justify-center bg-slate-100 px-4 py-8 sm:px-6">
        <div className="w-full max-w-md min-w-0">
          {/* هوية مضغوطة للجوال فقط (اللوحة الجانبية مخفية تحته) */}
          <div className="mb-4 text-center lg:hidden">
            <img
              src={nationalEmblem}
              alt="شعار إدارة قضايا الدولة — الجمهورية العربية السورية"
              width={80}
              height={80}
              className="mx-auto h-20 w-20 rounded-full bg-white p-1 shadow-md ring-1 ring-gray-200 object-cover"
            />
            <p className="mt-2 text-xs font-medium text-emerald-800">الجمهورية العربية السورية</p>
            <p className="text-sm font-bold text-emerald-950">وزارة العدل — إدارة قضايا الدولة</p>
          </div>

          <form onSubmit={submit} className="overflow-hidden rounded-2xl bg-white shadow-xl">
            <FlagStripe />
            <div className="p-6 sm:p-8">
              <div className="mb-4 flex items-center justify-between">
                <img
                  src={syrianFlag}
                  alt="علم الجمهورية العربية السورية"
                  width={64}
                  height={32}
                  className="w-16 rounded-md shadow-md aspect-[2/1] object-cover"
                />
                <img
                  src={programLogo}
                  alt="شعار إدارة قضايا الدولة — الجمهورية العربية السورية"
                  width={64}
                  height={64}
                  className="w-16 h-16 object-contain drop-shadow-sm"
                />
              </div>
              <h1 className="text-2xl font-bold text-emerald-900 text-center mb-1 text-balance">
                مسار
              </h1>
              <p className="text-center text-gray-500 text-sm mb-6">
                منصة إدارة الملفات التنفيذية المدعومة بمولد مستندات آلي
              </p>

              {error && (
                <div
                  id="login-error"
                  role="alert"
                  className="bg-red-50 text-red-700 border border-red-200 rounded-lg p-3 mb-4 text-sm"
                >
                  {error}
                </div>
              )}

              {pendingBranches && (
                <div className="mb-4">
                  <p className="text-sm text-amber-800 bg-amber-50 border border-amber-200 rounded-lg p-3 mb-3">
                    يوجد أكثر من حساب بهذا الاسم في فروع مختلفة. اختر الفرع ثم تابع الدخول.
                  </p>
                  <label htmlFor="login-branch" className="block text-sm font-medium text-gray-700 mb-1">الفرع</label>
                  <select
                    id="login-branch"
                    ref={branchRef}
                    name="branchId"
                    aria-required="true"
                    value={selectedBranch}
                    onChange={(e) => {
                      setSelectedBranch(e.target.value);
                      setError('');
                    }}
                    aria-invalid={branchError ? true : undefined}
                    aria-describedby={branchError ? 'login-error' : undefined}
                    className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 mb-4 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 bg-white"
                  >
                    <option value="" disabled>
                      اختر الفرع
                    </option>
                    {pendingBranches.map((branch) => (
                      <option key={branch.branchId ?? 0} value={String(branch.branchId ?? 0)}>
                        {branch.branchName ?? 'بدون فرع'}
                      </option>
                    ))}
                  </select>
                  <button
                    type="button"
                    onClick={resetBranchSelection}
                    className="text-sm text-emerald-800 underline min-h-11 touch-manipulation"
                  >
                    تسجيل الدخول باسم آخر
                  </button>
                </div>
              )}

              <label htmlFor="login-username" className="block text-sm font-medium text-gray-700 mb-1">اسم المستخدم</label>
              <input
                id="login-username"
                ref={usernameRef}
                name="username"
                autoComplete="username"
                autoCapitalize="none"
                spellCheck={false}
                value={username}
                onChange={(e) => {
                  setUsername(e.target.value);
                  if (pendingBranches) resetBranchSelection();
                  else setError('');
                }}
                required
                aria-invalid={credentialsError ? true : undefined}
                aria-describedby={credentialsError ? 'login-error' : undefined}
                className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 mb-4 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
              />

              <label htmlFor="login-password" className="block text-sm font-medium text-gray-700 mb-1">كلمة المرور</label>
              <input
                id="login-password"
                name="password"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(e) => {
                  setPassword(e.target.value);
                  setError('');
                }}
                required
                aria-invalid={credentialsError ? true : undefined}
                aria-describedby={credentialsError ? 'login-error' : undefined}
                className="w-full min-h-11 border border-gray-300 rounded-lg px-3 py-2 mb-6 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
              />

              <button
                type="submit"
                disabled={busy}
                className="w-full bg-emerald-800 hover:bg-emerald-700 disabled:opacity-50 text-white font-bold rounded-lg py-2.5 transition-colors min-h-11 touch-manipulation focus-visible:ring-2 focus-visible:ring-emerald-500 focus-visible:ring-offset-2"
              >
                {busy ? 'جارٍ الدخول…' : pendingBranches ? 'متابعة الدخول' : 'دخول'}
              </button>
            </div>
          </form>
          <p className="mt-4 text-center text-xs leading-5 text-gray-600">
            © 2026 إدارة قضايا الدولة — وزارة العدل • للاستخدام الرسمي الداخلي
          </p>
        </div>
      </div>
    </div>
  );
}
