import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AuthProvider } from './AuthContext';
import { useAuth } from './useAuth';
import { api } from '../api/client';
import {
  SESSION_EXPIRED_EVENT,
  notifySessionExpired,
  resetSessionExpiryNotification,
} from '../api/sessionExpiry';
import { rememberAuthenticatedUser } from '../utils/userLocalState';
import { queryClient } from '../queryClient';
import type { UserDto } from '../types';

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
}));

const hardNavigateMock = vi.hoisted(() => vi.fn());
vi.mock('../utils/hardNavigate', () => ({ hardNavigate: hardNavigateMock }));

const userA: UserDto = {
  id: 1,
  username: 'a',
  fullName: 'المستخدم الأول',
  role: 'lawyer',
  branchId: 1,
  branchName: 'دمشق',
  sectionId: null,
  sectionName: null,
};

const userB: UserDto = { ...userA, id: 2, username: 'b', fullName: 'المستخدم الثاني' };

function Probe() {
  const { login, logout, user, loading, sessionExpired } = useAuth();
  return (
    <div>
      <span data-testid="user">{user?.id ?? 'none'}</span>
      <span data-testid="loading">{String(loading)}</span>
      <span data-testid="expired">{String(sessionExpired)}</span>
      <button type="button" onClick={logout}>خروج</button>
      <button type="button" onClick={() => void login('b', 'password123')}>دخول</button>
    </div>
  );
}

function seedSharedDeviceState() {
  localStorage.setItem('forum:composer-draft', 'مسودة المستخدم السابق');
  sessionStorage.setItem('documentsListPosition', JSON.stringify({ query: 'اسم متقاضٍ', page: 1 }));
  sessionStorage.setItem(
    'lastViewedDocument',
    JSON.stringify({ version: 2, userId: 1, documentId: 7 }),
  );
}

describe('AuthProvider — حالة الجهاز المشترك', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    sessionStorage.clear();
    resetSessionExpiryNotification();
    hardNavigateMock.mockClear();
  });

  it('الخروج يمسح مسودة المنتدى وموضع القائمة فورًا حتى لو فشل طلب الخادم', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    // طلب الخروج لا يحسم: يثبت أن المسح تم قبل الشبكة ولا ينتظر الإبحار.
    (api.post as ReturnType<typeof vi.fn>).mockReturnValue(new Promise(() => {}));

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('loading')).toHaveTextContent('false'));
    seedSharedDeviceState();

    await userEvent.click(screen.getByRole('button', { name: 'خروج' }));

    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
    expect(sessionStorage.getItem('documentsListPosition')).toBeNull();
    expect(sessionStorage.getItem('lastViewedDocument')).toBeNull();
    // الحساب يبقى معلنًا حتى تُحسم استجابة الخروج (F-9) فلا يسبق الانتقالُ حذفَ الكوكي.
    expect(screen.getByTestId('user')).toHaveTextContent('1');
    expect(hardNavigateMock).not.toHaveBeenCalled();
  });

  it('لا يُسقط المستخدم ولا يبحِر قبل حسم طلب الخروج، ثم يبحِر بعد الحسم', async () => {
    let resolveLogout!: (value: unknown) => void;
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockReturnValue(
      new Promise((resolve) => {
        resolveLogout = resolve;
      }),
    );

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));

    await userEvent.click(screen.getByRole('button', { name: 'خروج' }));

    expect(screen.getByTestId('user')).toHaveTextContent('1');
    expect(hardNavigateMock).not.toHaveBeenCalled();

    await act(async () => {
      resolveLogout({ data: {} });
    });

    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('none'));
    expect(hardNavigateMock).toHaveBeenCalledWith('/login?logged_out=1');
  });

  it('فشل طلب الخروج لا يترك المستخدم عالقًا: يُسقطه ويبحِر في finally', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('network down'));

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));

    await userEvent.click(screen.getByRole('button', { name: 'خروج' }));

    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('none'));
    expect(hardNavigateMock).toHaveBeenCalledWith('/login?logged_out=1');
  });

  it('دخول مستخدم مختلف يمسح حالة المستخدم السابق', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userB } });

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));
    seedSharedDeviceState();

    await userEvent.click(screen.getByRole('button', { name: 'دخول' }));

    expect(localStorage.getItem('forum:composer-draft')).toBeNull();
    expect(sessionStorage.getItem('documentsListPosition')).toBeNull();
    expect(screen.getByTestId('user')).toHaveTextContent('2');
  });

  it('دخول المستخدم نفسه لا يمسح مسودته', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userA } });

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));
    localStorage.setItem('forum:composer-draft', 'مسودتي');

    await userEvent.click(screen.getByRole('button', { name: 'دخول' }));

    expect(localStorage.getItem('forum:composer-draft')).toBe('مسودتي');
  });

  it('تبديل الهوية يمسح كاش الاستعلامات، ودخول الهوية نفسها لا يمسحه', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userB } });
    const clearSpy = vi.spyOn(queryClient, 'clear');

    try {
      render(<AuthProvider><Probe /></AuthProvider>);
      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));

      await userEvent.click(screen.getByRole('button', { name: 'دخول' }));
      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('2'));
      expect(clearSpy).toHaveBeenCalledTimes(1);
    } finally {
      clearSpy.mockRestore();
    }
  });

  it('دخول الهوية نفسها لا يمسح كاش الاستعلامات', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userA } });
    const clearSpy = vi.spyOn(queryClient, 'clear');

    try {
      render(<AuthProvider><Probe /></AuthProvider>);
      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));

      await userEvent.click(screen.getByRole('button', { name: 'دخول' }));
      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));
      expect(clearSpy).not.toHaveBeenCalled();
    } finally {
      clearSpy.mockRestore();
    }
  });

  it('دخول المستخدم نفسه بعد إعادة تحميل (user=null) يحتفظ بمسودته بفضل الهوية المتذكَّرة', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('no session'));
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userA } });
    rememberAuthenticatedUser(userA.id);
    localStorage.setItem('forum:composer-draft', 'مسودة المستخدم نفسه');
    const clearSpy = vi.spyOn(queryClient, 'clear');

    try {
      render(<AuthProvider><Probe /></AuthProvider>);
      await waitFor(() => expect(screen.getByTestId('loading')).toHaveTextContent('false'));
      expect(screen.getByTestId('user')).toHaveTextContent('none');

      await userEvent.click(screen.getByRole('button', { name: 'دخول' }));

      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));
      expect(localStorage.getItem('forum:composer-draft')).toBe('مسودة المستخدم نفسه');
      // جلسة متصفح جديدة = كاش فارغ أصلًا؛ لا مسح عند `!user`.
      expect(clearSpy).not.toHaveBeenCalled();
    } finally {
      clearSpy.mockRestore();
    }
  });

  it('إعادة البث بعد إعادة المصادقة تعمل (تصفير حارس الحدث داخل AuthContext)', async () => {
    resetSessionExpiryNotification();
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userA } });
    const listener = vi.fn();
    window.addEventListener(SESSION_EXPIRED_EVENT, listener);

    try {
      render(<AuthProvider><Probe /></AuthProvider>);
      await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));

      act(() => notifySessionExpired());
      await waitFor(() => expect(screen.getByTestId('expired')).toHaveTextContent('true'));

      await userEvent.click(screen.getByRole('button', { name: 'دخول' }));
      await waitFor(() => expect(screen.getByTestId('expired')).toHaveTextContent('false'));

      act(() => notifySessionExpired());
      await waitFor(() => expect(screen.getByTestId('expired')).toHaveTextContent('true'));
      expect(listener).toHaveBeenCalledTimes(2);
    } finally {
      window.removeEventListener(SESSION_EXPIRED_EVENT, listener);
      resetSessionExpiryNotification();
    }
  });

  it('حدث انتهاء الجلسة يرفع العلم، وإعادة الدخول الناجحة تخفضه مع بقاء الهوية', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    (api.post as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { user: userA } });

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('1'));
    expect(screen.getByTestId('expired')).toHaveTextContent('false');

    act(() => {
      window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT));
    });
    await waitFor(() => expect(screen.getByTestId('expired')).toHaveTextContent('true'));

    await userEvent.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(screen.getByTestId('expired')).toHaveTextContent('false'));
    expect(screen.getByTestId('user')).toHaveTextContent('1');
  });

  it('حدث انتهاء جلسة سبق تركيب المزوّد لا يضيع (الحالة الأولية تقرأ الإشارة المعلّقة)', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: userA });
    notifySessionExpired();

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('loading')).toHaveTextContent('false'));

    expect(screen.getByTestId('expired')).toHaveTextContent('true');
  });
});
