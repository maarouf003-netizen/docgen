import { useState } from 'react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AuthContext, type AuthContextValue } from '../auth/auth-context';
import SessionExpiredGate from './SessionExpiredGate';
import type { LoginBranchSelectionResponse, LoginResponse, UserDto } from '../types';

const hardNavigateMock = vi.hoisted(() => vi.fn());
vi.mock('../utils/hardNavigate', () => ({ hardNavigate: hardNavigateMock }));

const user: UserDto = {
  id: 1,
  username: 'lawyer1',
  fullName: 'المحامي الأول',
  role: 'lawyer',
  branchId: 1,
  branchName: 'دمشق',
  sectionId: null,
  sectionName: null,
};

function authValue(overrides: Partial<AuthContextValue> = {}): AuthContextValue {
  return {
    user,
    loading: false,
    login: vi.fn(),
    logout: vi.fn(),
    sessionExpired: true,
    authError: null,
    retryAuth: vi.fn(),
    hasFullAccess: false,
    isHead: false,
    isSubHead: false,
    isHeadOrSubHead: false,
    sectionId: null,
    ...overrides,
  };
}

describe('SessionExpiredGate', () => {
  beforeEach(() => {
    hardNavigateMock.mockClear();
  });

  it('لا يعرض شيئًا ما دامت الجلسة سليمة', () => {
    render(
      <AuthContext.Provider value={authValue({ sessionExpired: false })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('يعيد المصادقة داخل الصفحة بلا إبحار ويحفظ النموذج', async () => {
    const login = vi.fn().mockResolvedValue({ user } satisfies LoginResponse);
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    expect(screen.getByRole('dialog', { name: 'انتهت صلاحية الجلسة' })).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByLabelText('كلمة المرور')).toHaveFocus(),
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    await waitFor(() =>
      expect(login).toHaveBeenCalledWith('lawyer1', 'password123', undefined),
    );
    // نفس الهوية: لا إبحار صلب — الصفحة والنموذج يبقيان كما هما.
    expect(hardNavigateMock).not.toHaveBeenCalled();
  });

  it('لا يحتفظ بكلمة المرور بعد نجاح إعادة المصادقة (إعادة فتح نظيفة)', async () => {
    function Harness() {
      const [expired, setExpired] = useState(true);
      const login = vi.fn(async () => {
        setExpired(false);
        return { user } satisfies LoginResponse;
      });
      return (
        <AuthContext.Provider value={{ ...authValue({ login }), sessionExpired: expired }}>
          <SessionExpiredGate />
          <button type="button" onClick={() => setExpired(true)}>إعادة الفتح</button>
        </AuthContext.Provider>
      );
    }

    render(<Harness />);
    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

    await userEvent.click(screen.getByRole('button', { name: 'إعادة الفتح' }));

    expect(screen.getByLabelText('كلمة المرور')).toHaveValue('');
    expect(screen.getByRole('button', { name: 'متابعة' })).toBeDisabled();
  });

  it('يعرض اختيار الفرع عند تكرار الاسم ويمرر الفرع في المحاولة الثانية', async () => {
    const selection: LoginBranchSelectionResponse = {
      requiresBranchSelection: true,
      branches: [
        { branchId: 1, branchName: 'دمشق' },
        { branchId: 2, branchName: 'حلب' },
      ],
    };
    const login = vi.fn()
      .mockResolvedValueOnce(selection)
      .mockResolvedValueOnce({ user } satisfies LoginResponse);

    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    expect(await screen.findByLabelText('الفرع')).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('الفرع'), '2');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    await waitFor(() =>
      expect(login).toHaveBeenLastCalledWith('lawyer1', 'password123', 2),
    );
  });

  it('يحاصر التركيز داخل الحوار ويوفر مخرجًا للخروج', async () => {
    const login = vi.fn();
    const logout = vi.fn();
    render(
      <AuthContext.Provider value={authValue({ login, logout })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    const passwordInput = screen.getByLabelText('كلمة المرور');
    const logoutButton = screen.getByRole('button', { name: 'تسجيل الخروج' });
    const submitButton = screen.getByRole('button', { name: 'متابعة' });

    expect(passwordInput).toHaveFocus();
    await userEvent.tab();
    expect(logoutButton).toHaveFocus();
    await userEvent.tab();
    expect(submitButton).toHaveFocus();
    await userEvent.tab();
    expect(passwordInput).toHaveFocus();

    await userEvent.click(logoutButton);
    expect(logout).toHaveBeenCalledTimes(1);
  });

  it('نجاح إعادة المصادقة لا يفكّ النموذج الخلفي (بقاء القيمة في DOM)', async () => {
    function Harness() {
      const [expired, setExpired] = useState(true);
      const login = vi.fn(async () => {
        setExpired(false);
        return { user } satisfies LoginResponse;
      });
      return (
        <AuthContext.Provider value={{ ...authValue({ login }), sessionExpired: expired }}>
          <input data-testid="draft" defaultValue="نص غير محفوظ" />
          <SessionExpiredGate />
        </AuthContext.Provider>
      );
    }

    render(<Harness />);
    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByTestId('draft')).toHaveValue('نص غير محفوظ');
  });

  it('اختيار حساب مختلف (نفس اسم الدخول بين فروع) يعيد التحميل لرئيسية الدور الجديد', async () => {
    const login = vi.fn().mockResolvedValue({ user: { ...user, id: 2 } } satisfies LoginResponse);
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    await waitFor(() => expect(hardNavigateMock).toHaveBeenCalledWith('/'));
  });

  it('تبديل الهوية إلى دور له رئيسية مختلفة يبحر إلى رئيسية الدور الجديد لا إلى الجذر', async () => {
    const entityManager: UserDto = {
      ...user,
      id: 3,
      username: 'entity1',
      role: 'entitymanager',
    };
    const login = vi.fn().mockResolvedValue({ user: entityManager } satisfies LoginResponse);
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'password123');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    await waitFor(() => expect(hardNavigateMock).toHaveBeenCalledWith('/portal/stats'));
    expect(hardNavigateMock).not.toHaveBeenCalledWith('/');
  });

  it('يعرض رسالة الخادم العربية عند وجودها ولا يستبدلها بالرسالة المحلية', async () => {
    const login = vi.fn().mockRejectedValue({
      isAxiosError: true,
      response: { status: 401, data: { message: 'الحساب مقفل مؤقتًا' } },
    });
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'wrong');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('الحساب مقفل مؤقتًا');
    expect(alert).not.toHaveTextContent('كلمة المرور غير صحيحة');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('401 بلا رسالة خادم يعرض «كلمة المرور غير صحيحة» ويوسم الحقل غير الفارغ بالخطأ', async () => {
    const login = vi.fn().mockRejectedValue({
      isAxiosError: true,
      response: { status: 401, data: {} },
    });
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    const passwordField = screen.getByLabelText('كلمة المرور');
    await userEvent.type(passwordField, 'wrong-not-empty');
    await userEvent.click(screen.getByRole('button', { name: 'متابعة' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('كلمة المرور غير صحيحة');
    expect(alert).not.toHaveTextContent('انتهت صلاحية الجلسة');
    expect(passwordField).toHaveValue('wrong-not-empty');
    expect(passwordField).toHaveAttribute('aria-invalid', 'true');
    expect(passwordField).toHaveAttribute('aria-describedby', alert.id);
  });

  it('لا يربط aria-describedby بخطأ غير موجود قبل الفشل', () => {
    render(
      <AuthContext.Provider value={authValue()}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    expect(screen.getByLabelText('كلمة المرور')).not.toHaveAttribute('aria-describedby');
    expect(screen.getByLabelText('كلمة المرور')).toHaveAttribute('aria-invalid', 'false');
  });

  it('فرع !user يعرض مخرجًا يستدعي logout', async () => {
    const logout = vi.fn();
    render(
      <AuthContext.Provider value={authValue({ user: null, logout })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    await userEvent.click(screen.getByRole('button', { name: 'الانتقال إلى الدخول' }));
    expect(logout).toHaveBeenCalledTimes(1);
  });

  it('نقرتان سريعتان على «متابعة» ترسلان محاولة دخول واحدة فقط', async () => {
    const login = vi.fn().mockReturnValue(new Promise(() => {}));
    render(
      <AuthContext.Provider value={authValue({ login })}>
        <SessionExpiredGate />
      </AuthContext.Provider>,
    );

    const passwordField = screen.getByLabelText('كلمة المرور');
    await userEvent.type(passwordField, 'password123');
    const form = passwordField.closest('form');
    expect(form).not.toBeNull();

    fireEvent.submit(form!);
    fireEvent.submit(form!);

    expect(login).toHaveBeenCalledTimes(1);
  });

  it('يقفل تمرير الخلفية ويعيد التركيز للعنصر السابق عند الإغلاق', async () => {
    function Harness() {
      const [expired, setExpired] = useState(false);
      const logout = vi.fn(() => setExpired(false));
      return (
        <AuthContext.Provider value={authValue({ sessionExpired: expired, logout })}>
          <button type="button" onClick={() => setExpired(true)}>فتح الحوار</button>
          <SessionExpiredGate />
        </AuthContext.Provider>
      );
    }

    render(<Harness />);
    const opener = screen.getByRole('button', { name: 'فتح الحوار' });
    opener.focus();
    await userEvent.click(opener);

    await waitFor(() => expect(screen.getByLabelText('كلمة المرور')).toHaveFocus());
    expect(document.body.style.overflow).toBe('hidden');

    await userEvent.click(screen.getByRole('button', { name: 'تسجيل الخروج' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(document.body.style.overflow).toBe('');
    expect(opener).toHaveFocus();
  });
});
