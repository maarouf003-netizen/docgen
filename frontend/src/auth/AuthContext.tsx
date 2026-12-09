import { useEffect, useState, type ReactNode } from 'react';
import axios from 'axios';
import { api, getApiErrorMessage } from '../api/client';
import type { LoginBranchSelectionResponse, LoginResponse, UserDto } from '../types';
import { AuthContext } from './auth-context';
import { hasFullAccessRole, isHeadOrSubHeadRole } from './roles';
import {
  clearUserLocalState,
  forgetAuthenticatedUser,
  prepareLocalStateForUser,
  rememberAuthenticatedUser,
} from '../utils/userLocalState';
import {
  SESSION_EXPIRED_EVENT,
  isSessionExpiryPending,
  resetSessionExpiryNotification,
} from '../api/sessionExpiry';
import { hardNavigate } from '../utils/hardNavigate';
import { queryClient } from '../queryClient';

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserDto | null>(null);
  const [loading, setLoading] = useState(true);
  // فشل فحص الجلسة الابتدائي لأسباب مؤقتة (5xx/شبكة) ليس خروجًا: يُعرض خطأ مع
  // «إعادة المحاولة» بدل توجيه المستخدم إلى الدخول وضياع ما في الصفحة.
  const [authError, setAuthError] = useState<string | null>(null);
  const [authAttempt, setAuthAttempt] = useState(0);
  // حدث 401 قد يسبق تركيب المستمع (طلب محمي أثناء تركيب المزوّد)؛ الحالة الأولية تقرأ
  // الإشارة المعلّقة فلا يضيع الحوار.
  const [sessionExpired, setSessionExpired] = useState(() => isSessionExpiryPending());

  // الجلسة Cookie مصادقة HttpOnly يرسلها المتصفح تلقائيًا؛ يُسترجَع المستخدم دائمًا
  // من /auth/me دون أي تخزين محلي للتوكن. 401 تعني عدم وجود جلسة = غير مسجّل دخول،
  // وأي فشل آخر (شبكة/خادم) خطأ مؤقت لا يُسقط الجلسة ولا يُعاد التوجيه.
  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    api
      .get<UserDto>('/auth/me')
      .then((res) => {
        if (cancelled) return;
        setUser(res.data);
        rememberAuthenticatedUser(res.data.id);
        setAuthError(null);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        if (axios.isAxiosError(error) && error.response?.status === 401) {
          setUser(null);
          setAuthError(null);
        } else {
          setAuthError(getApiErrorMessage(error));
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [authAttempt]);

  const retryAuth = () => {
    setAuthError(null);
    setAuthAttempt((attempt) => attempt + 1);
  };

  // اعتراض 401 بعد التحميل (لا فحص /auth/me الابتدائي) يرفع العلم فقط؛ لا إبحار ولا
  // إسقاط للحالة، فيبقى النموذج المفتوح حتى يقرّر المستخدم.
  useEffect(() => {
    const onSessionExpired = () => setSessionExpired(true);
    window.addEventListener(SESSION_EXPIRED_EVENT, onSessionExpired);
    return () => window.removeEventListener(SESSION_EXPIRED_EVENT, onSessionExpired);
  }, []);

  const login = async (
    username: string,
    password: string,
    branchId?: number | null,
  ): Promise<LoginResponse | LoginBranchSelectionResponse> => {
    const res = await api.post<LoginResponse | LoginBranchSelectionResponse>('/auth/login', {
      username,
      password,
      branchId,
    });
    if (res.data && 'requiresBranchSelection' in res.data) return res.data;
    const loginRes = res.data as LoginResponse;
    // على جهاز مشترك: تُمسح الحالة فقط إذا كانت الهوية المتذكَّرة مختلفة (أو غابت
    // في جلسة متصفح جديدة)؛ المستخدم نفسه بعد إعادة تحميل يحتفظ بمسودته.
    const identityChanged = user !== null && user.id !== loginRes.user.id;
    if (!user || identityChanged) prepareLocalStateForUser(loginRes.user.id);
    else rememberAuthenticatedUser(loginRes.user.id);
    // كاش الاستعلامات لا يحمل `userId`؛ تركه يعني أن مستخدمًا جديدًا قد يرى بيانات
    // الحساب السابق من `staleTime`. يُمسح قبل `setUser` (وقبل تركيب صفحات الهوية الجديدة).
    if (identityChanged) queryClient.clear();
    setSessionExpired(false);
    resetSessionExpiryNotification();
    setAuthError(null);
    setUser(loginRes.user);
    return loginRes;
  };

  const logout = () => {
    // مسح الحالة المحلية فورًا (قبل الشبكة) لأن الخروج نية صريحة. لا تُسقط `user`
    // ولا تبحِر قبل حسم طلب الخروج: إسقاطه فورًا ينقل إلى `/login` والكوكي الخادمي
    // ما زال صالحًا، فيمكن أن يصل الرد المتأخر بعد دخول جديد فيحذف جلسته.
    clearUserLocalState();
    forgetAuthenticatedUser();
    setAuthError(null);
    setSessionExpired(false);
    resetSessionExpiryNotification();
    void api
      .post('/auth/logout')
      .catch(() => undefined)
      .finally(() => {
        setUser(null);
        hardNavigate('/login?logged_out=1');
      });
  };

  return (
    <AuthContext.Provider
      value={{
        user,
        loading,
        login,
        logout,
        sessionExpired,
        authError,
        retryAuth,
        // الرايات مشتقة من المساعدات النقية نفسها التي تستخدمها الصفحات — مصدر حقيقة واحد.
        hasFullAccess: hasFullAccessRole(user?.role),
        isHead: user?.role === 'head',
        isSubHead: user?.role === 'subhead',
        isHeadOrSubHead: isHeadOrSubHeadRole(user?.role),
        sectionId: user?.sectionId ?? null,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}
