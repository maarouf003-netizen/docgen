import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Login from './Login';
import type { LoginResponse } from '../types';

const loginMock = vi.hoisted(() => vi.fn());
const navigateMock = vi.hoisted(() => vi.fn());
const locationMock = vi.hoisted(() => ({ current: { state: null as unknown } }));

vi.mock('../auth/useAuth', () => ({
  useAuth: () => ({
    user: null,
    loading: false,
    login: loginMock,
    logout: vi.fn(),
    hasFullAccess: false,
    isHead: false,
  }),
}));

vi.mock('react-router-dom', () => ({
  useNavigate: () => navigateMock,
  useLocation: () => locationMock.current,
}));

const successResponse: LoginResponse = {
  user: {
    id: 1,
    username: 'محمد أحمد علي',
    fullName: 'محمد أحمد علي',
    role: 'lawyer',
    branchId: 1,
    branchName: 'الفرع الرئيسي - دمشق',
  },
};

beforeEach(() => {
  vi.clearAllMocks();
  loginMock.mockReset();
  navigateMock.mockReset();
  locationMock.current = { state: null };
});

describe('Login', () => {
  it('يعرض شعار الإدارة والعلم والهوية الرسمية في صفحة الدخول المقسومة', () => {
    render(<Login />);

    const logos = screen.getAllByAltText('شعار إدارة قضايا الدولة — الجمهورية العربية السورية');
    expect(logos.length).toBeGreaterThanOrEqual(2);
    // الشعار الجديد أكبر قليلًا، محفوظ النسبة، ومقصوص على شكل الدرع بلا إطار دائري.
    expect(logos[0]).toHaveClass('h-[104px]', 'w-[104px]', 'object-contain');
    expect(logos[0]).not.toHaveClass('rounded-full');
    expect(logos[1]).toHaveClass('h-[88px]', 'w-[88px]', 'object-contain');
    expect(logos[1]).not.toHaveClass('rounded-full');
    expect(screen.getByAltText('علم الجمهورية العربية السورية')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'مسار' })).toBeInTheDocument();
    expect(
      screen.getAllByText('منصة إدارة الملفات التنفيذية المدعومة بمولد مستندات آلي').length,
    ).toBeGreaterThanOrEqual(2);
  });

  it('يعرض ثلاث نجوم حمراء داخل الشريط الأبيض في شريط العلم الرفيع', () => {
    render(<Login />);

    expect(screen.getAllByTestId('flag-star')).toHaveLength(3);
  });

  it('يعرض التسلسل الرسمي: الجمهورية ثم الوزارة ثم الإدارة في لوحة الهوية', () => {
    render(<Login />);

    const branding = screen.getByRole('region', {
      name: 'الجمهورية العربية السورية — وزارة العدل — إدارة قضايا الدولة',
    });
    expect(branding).toBeInTheDocument();
    expect(branding).toHaveTextContent('الجمهورية العربية السورية');
    expect(branding).toHaveTextContent('وزارة العدل');
    expect(branding).toHaveTextContent('إدارة قضايا الدولة');
  });

  it('ينجح الدخول العادي ويوجّه للرئيسية', async () => {
    loginMock.mockResolvedValue(successResponse);
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'lawyer1');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(loginMock).toHaveBeenCalledWith('lawyer1', '123456', undefined));
    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/'));
  });

  it('يعود إلى المسار الذي أُبطلت جلسته بعد الدخول (state.from)', async () => {
    locationMock.current = { state: { from: { pathname: '/documents', search: '?q=x' } } };
    loginMock.mockResolvedValue(successResponse);
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'lawyer1');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/documents?q=x'));
  });

  it('يرفض مسار عودة خارجيًا أو صفحة الدخول ويعود للرئيسية', async () => {
    locationMock.current = { state: { from: { pathname: '//evil.example', search: '' } } };
    loginMock.mockResolvedValue(successResponse);
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'lawyer1');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/'));
  });

  it('يحذف محارف الاتجاه غير المرئية من اسم المستخدم قبل الإرسال', async () => {
    loginMock.mockResolvedValue(successResponse);
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'lawyer1\u2069');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(loginMock).toHaveBeenCalledWith('lawyer1', '123456', undefined));
  });

  it('يعرض اختيار الفرع عند تكرار الاسم ثم يدخل بالفرع المختار', async () => {
    loginMock.mockResolvedValueOnce({
      requiresBranchSelection: true,
      branches: [
        { branchId: 1, branchName: 'الفرع الرئيسي - دمشق' },
        { branchId: 2, branchName: 'فرع حلب' },
      ],
    });
    loginMock.mockResolvedValueOnce(successResponse);
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'محمد أحمد علي');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    expect(await screen.findByText(/يوجد أكثر من حساب/)).toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText('الفرع'), '2');
    await user.click(screen.getByRole('button', { name: 'متابعة الدخول' }));

    await waitFor(() => expect(loginMock).toHaveBeenLastCalledWith('محمد أحمد علي', '123456', 2));
    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/'));
  });

  it('يطلب اختيار الفرع قبل المتابعة إذا لم يُختار', async () => {
    loginMock.mockResolvedValueOnce({
      requiresBranchSelection: true,
      branches: [
        { branchId: 1, branchName: 'الفرع الرئيسي - دمشق' },
        { branchId: 2, branchName: 'فرع حلب' },
      ],
    });
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'محمد أحمد علي');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    expect(await screen.findByText(/يوجد أكثر من حساب/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'متابعة الدخول' }));

    const branchAlert = await screen.findByRole('alert');
    expect(branchAlert).toHaveTextContent('يرجى اختيار الفرع');
    expect(branchAlert).toHaveAttribute('id', 'login-error');

    const branchSelect = screen.getByLabelText('الفرع');
    expect(branchSelect).toHaveAttribute('name', 'branchId');
    expect(branchSelect).toHaveAttribute('aria-invalid', 'true');
    expect(branchSelect).toHaveAttribute('aria-describedby', 'login-error');
    // أول خطأ يُركَّز عليه بعد فشل الإرسال.
    expect(branchSelect).toHaveFocus();
    expect(loginMock).toHaveBeenCalledTimes(1);
  });

  it('يوجّه المندوب إلى بوابته مباشرة لا إلى لوحة لا يملكها', async () => {
    loginMock.mockResolvedValue({
      user: { ...successResponse.user, role: 'entitymanager' },
    });
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'delegate1');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/portal/stats'));
  });

  it('يعرض رسالة الخطأ عند كلمة مرور خاطئة ولا يوجّه', async () => {
    loginMock.mockRejectedValue({
      isAxiosError: true,
      response: { status: 401, data: { message: 'اسم المستخدم أو كلمة المرور غير صحيحة' } },
    });
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'lawyer1');
    await user.type(screen.getByLabelText('كلمة المرور'), 'bad');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('اسم المستخدم أو كلمة المرور غير صحيحة');
    expect(alert).toHaveAttribute('id', 'login-error');

    const username = screen.getByLabelText('اسم المستخدم');
    expect(username).toHaveAttribute('autocomplete', 'username');
    expect(username).toHaveAttribute('aria-invalid', 'true');
    expect(username).toHaveAttribute('aria-describedby', 'login-error');
    expect(username).toHaveFocus();
    expect(navigateMock).not.toHaveBeenCalled();
  });

  it('تسميات الحقول مرتبطة فعليًا (label/for) وزر الإرسال نصه متاح لغير البصريين', () => {
    render(<Login />);

    expect(screen.getByLabelText('اسم المستخدم')).toHaveAttribute('id', 'login-username');
    expect(screen.getByLabelText('كلمة المرور')).toHaveAttribute('id', 'login-password');
    expect(screen.getByLabelText('كلمة المرور')).toHaveAttribute('type', 'password');
    expect(screen.getByRole('button', { name: 'دخول' })).toHaveAttribute('type', 'submit');
  });

  it('يعرض رسالة رفض الحساب بلا فرع (400) ولا يوجّه', async () => {
    // أول حالة دخول تُرجع `400`: الرسالة التوجيهية للخادم يجب أن تظهر
    // حرفيًا (لا رسالة عامة)، والحساب المحرّم لا يغادر صفحة الدخول.
    // الرسالة عامة عمدًا: الحالة تشمل رئيس القسم والمحامي بلا فرع.
    loginMock.mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 400,
        data: { message: 'الحساب غير مرتبط بفرع — تواصل مع المشرف لتعيين فرعك' },
      },
    });
    const user = userEvent.setup();
    render(<Login />);

    await user.type(screen.getByLabelText('اسم المستخدم'), 'head1');
    await user.type(screen.getByLabelText('كلمة المرور'), '123456');
    await user.click(screen.getByRole('button', { name: 'دخول' }));

    expect(
      await screen.findByText('الحساب غير مرتبط بفرع — تواصل مع المشرف لتعيين فرعك'),
    ).toBeInTheDocument();
    expect(navigateMock).not.toHaveBeenCalled();
  });
});
