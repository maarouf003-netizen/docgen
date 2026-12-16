import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import Layout from './Layout';
import { renderWithQueryClient } from '../test/queryClient';
import { CORRESPONDENCE_UNSEEN_EVENT } from './correspondence/correspondenceDisplay';

vi.mock('../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: () => 'خطأ',
}));

import { api } from '../api/client';

const apiGet = api.get as unknown as ReturnType<typeof vi.fn>;

vi.mock('react-router-dom', () => ({
  NavLink: ({
    children,
    to,
    end: _end,
    className,
    onClick,
    ...rest
  }: {
    children: ReactNode;
    to: string;
    end?: boolean;
    className?: (props: { isActive: boolean }) => string | undefined;
    onClick?: () => void;
  } & Record<string, unknown>) => (
    <a
      href={to}
      className={typeof className === 'function' ? className({ isActive: false }) : className}
      onClick={onClick}
      {...rest}
    >
      {children}
    </a>
  ),
  Link: ({ children, to }: { children: ReactNode; to: string }) => <a href={to}>{children}</a>,
  useLocation: () => ({ pathname: '/', search: '', hash: '', state: null, key: 'test' }),
  Outlet: () => <div>محتوى الصفحة</div>,
}));

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('./NetworkStatusBanner', () => ({
  default: () => null,
}));

function stubMatchMedia(matches: boolean) {
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches,
      media: query,
      onchange: null,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  });
}

function baseUser() {
  return {
    user: {
      fullName: 'أحمد الخطيب',
      role: 'lawyer',
      branchName: 'دمشق',
    },
    logout: vi.fn(),
    hasFullAccess: false,
    isHead: false,
  };
}

beforeEach(() => {
  vi.clearAllMocks();
  useAuthMock.mockReturnValue(baseUser());
  apiGet.mockResolvedValue({ data: { count: 0 } });
});

describe('Layout', () => {
  it('يجلب عدّاد المراسلات ويعيد الجلب عند حدث المشاهدة', async () => {
    stubMatchMedia(false);
    apiGet.mockResolvedValue({ data: { count: 4 } });
    renderWithQueryClient(<Layout />);

    await waitFor(() =>
      expect(apiGet).toHaveBeenCalledWith(
        '/correspondence/unseen-count',
        expect.objectContaining({ signal: expect.any(AbortSignal) }),
      ),
    );

    const unseenCalls = () =>
      apiGet.mock.calls.filter(([url]) => url === '/correspondence/unseen-count').length;
    const before = unseenCalls();
    apiGet.mockResolvedValue({ data: { count: 0 } });
    await act(async () => {
      window.dispatchEvent(new Event(CORRESPONDENCE_UNSEEN_EVENT));
    });
    await waitFor(() => expect(unseenCalls()).toBeGreaterThan(before));
  });

  it('يستطلع عدّاد المراسلات كل 60 ثانية', async () => {
    vi.useFakeTimers();
    try {
      stubMatchMedia(false);
      apiGet.mockResolvedValue({ data: { count: 1 } });
      renderWithQueryClient(<Layout />);

      const unseenCalls = () =>
        apiGet.mock.calls.filter(([url]) => url === '/correspondence/unseen-count').length;

      await act(async () => {
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(unseenCalls()).toBeGreaterThan(0);
      const before = unseenCalls();

      await act(async () => {
        await vi.advanceTimersByTimeAsync(60_000);
      });
      await act(async () => {
        await vi.advanceTimersByTimeAsync(0);
      });
      expect(unseenCalls()).toBeGreaterThan(before);
    } finally {
      vi.useRealTimers();
    }
  });

  it('يعرض الشريط الجانبي على الشاشة المكتبية دون زر القائمة', () => {
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    expect(screen.getByRole('navigation', { name: 'القائمة الرئيسية' })).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'التنقل السفلي' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'فتح القائمة' })).not.toBeInTheDocument();
  });

  it('يعرض شعار الإدارة والهوية وبطاقة الحساب للمحامي دون خروج/كلمة مرور في التذييل', () => {
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const logo = screen.getByAltText('شعار إدارة قضايا الدولة — الجمهورية العربية السورية');
    expect(logo).toHaveClass('w-16', 'h-16', 'object-contain');
    expect(logo).not.toHaveClass('rounded-full');
    expect(screen.getByText('منصة إدارة الملفات التنفيذية المدعومة بمولد مستندات آلي')).toBeInTheDocument();
    expect(screen.queryByAltText('علم الجمهورية العربية السورية')).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'مسار' })).toBeInTheDocument();
    // بطاقة التذييل المضغوطة تنقل إلى الحساب الشخصي بدل بندي الخروج وكلمة المرور
    // (اسم الرابط من نصه المرئي — بلا aria-label يخالف WCAG 2.5.3).
    expect(screen.getByRole('link', { name: /أحمد الخطيب/ })).toHaveAttribute('href', '/account');
    expect(screen.getByText('أحمد الخطيب')).toBeInTheDocument();
    expect(screen.getByText('محامي — دمشق')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'تسجيل الخروج' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'تغيير كلمة المرور' })).not.toBeInTheDocument();
  });

  it('يعرض للمدير/المشرف بطاقة حساب في التذييل بلا خروج/كلمة مرور (كالمحامي ورئيس القسم)', () => {
    for (const role of ['manager', 'admin'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        hasFullAccess: true,
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);

      expect(screen.getByRole('link', { name: /أحمد الخطيب/ })).toHaveAttribute('href', '/account');
      expect(screen.queryByRole('button', { name: 'تسجيل الخروج' })).not.toBeInTheDocument();
      expect(screen.queryByRole('link', { name: 'تغيير كلمة المرور' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('يعرض لرئيس القسم بطاقة حساب في التذييل بلا خروج/كلمة مرور (كالمحامي)', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'head' },
      isHead: true,
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    expect(screen.getByRole('link', { name: /أحمد الخطيب/ })).toHaveAttribute('href', '/account');
    expect(screen.getByText('رئيس قسم — دمشق')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'تسجيل الخروج' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'تغيير كلمة المرور' })).not.toBeInTheDocument();
  });

  it('يعرض للمحامي 4 بنود فقط: اللوحة والملفات والمنتدى والمكتبة (بلا مطالعات/مراسلات)', () => {
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).getByRole('link', { name: 'لوحة التحكم' })).toHaveAttribute('href', '/');
    expect(within(sidebar).getByRole('link', { name: 'الملفات التنفيذية' })).toHaveAttribute(
      'href',
      '/documents',
    );
    expect(within(sidebar).getByRole('link', { name: /المنتدى/ })).toHaveAttribute('href', '/forum');
    expect(within(sidebar).getByRole('button', { name: /المكتبة/ })).toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'المطالعات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'المراسلات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('button', { name: 'المزيد' })).not.toBeInTheDocument();
  });

  it('يعرض بنود المحامي الأربعة في الشريط السفلي بلا زر «المزيد» على الجوال', () => {
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    const bottomNav = screen.getByRole('navigation', { name: 'التنقل السفلي' });
    expect(within(bottomNav).getAllByRole('link')).toHaveLength(3);
    expect(within(bottomNav).getAllByRole('button')).toHaveLength(1);
    expect(within(bottomNav).queryByRole('button', { name: /المزيد/ })).not.toBeInTheDocument();
  });

  it('يفتح تنبيه «قيد البناء» عند نقر المكتبة ويغلقه زر الإغلاق', async () => {
    const user = userEvent.setup();
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    await user.click(within(sidebar).getByRole('button', { name: /المكتبة/ }));
    expect(screen.getByRole('status')).toHaveTextContent('الميزة قيد البناء حاليا');

    await user.click(screen.getByRole('button', { name: 'إغلاق التنبيه' }));
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('يعرض زر القائمة والتنقل السفلي على شاشة الموبايل', () => {
    stubMatchMedia(true);
    const { container } = renderWithQueryClient(<Layout />);

    expect(screen.queryByRole('navigation', { name: 'القائمة الرئيسية' })).not.toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'التنقل السفلي' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'فتح القائمة' })).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    const mobileLogo = container.querySelector('img[aria-hidden="true"]');
    expect(mobileLogo).toHaveClass('w-10', 'h-10', 'object-contain');
    expect(mobileLogo).not.toHaveClass('rounded-full');
  });

  it('يفتح الدرج عند النقر على زر القائمة ويغلقه عند النقر على رابط', async () => {
    const user = userEvent.setup();
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    await user.click(screen.getByRole('button', { name: 'فتح القائمة' }));
    const dialog = screen.getByRole('dialog', { name: 'قائمة التنقل' });
    expect(dialog).toBeInTheDocument();

    await user.click(within(dialog).getByRole('link', { name: 'الملفات التنفيذية' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('يعرض لرئيس القسم 4 بنود فقط: اللوحة والملفات والمنتدى والمكتبة (بلا بنود الصلاحيات)', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'head' },
      isHead: true,
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).getByRole('link', { name: 'لوحة التحكم' })).toHaveAttribute('href', '/');
    expect(within(sidebar).getByRole('link', { name: 'الملفات التنفيذية' })).toHaveAttribute(
      'href',
      '/documents',
    );
    expect(within(sidebar).getByRole('link', { name: /المنتدى/ })).toHaveAttribute('href', '/forum');
    expect(within(sidebar).getByRole('button', { name: /المكتبة/ })).toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'كتب المطالعات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'المراسلات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'طلبات الإنابة' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'سجل التدقيق' })).not.toBeInTheDocument();
  });

  it('يعرض بنود رئيس القسم الأربعة في الشريط السفلي بلا زر «المزيد» على الجوال', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'head' },
      isHead: true,
    });
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    const bottomNav = screen.getByRole('navigation', { name: 'التنقل السفلي' });
    expect(within(bottomNav).getAllByRole('link')).toHaveLength(3);
    expect(within(bottomNav).getAllByRole('button')).toHaveLength(1);
    expect(within(bottomNav).queryByRole('button', { name: /المزيد/ })).not.toBeInTheDocument();
  });

  it('يعرض للمدير 4 بنود فقط مثل المحامي: اللوحة والملفات والمنتدى والمكتبة (بلا بنود صلاحيات)', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'manager' },
      hasFullAccess: true,
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).getByRole('link', { name: 'لوحة التحكم' })).toHaveAttribute('href', '/');
    expect(within(sidebar).getByRole('link', { name: 'الملفات التنفيذية' })).toHaveAttribute(
      'href',
      '/documents',
    );
    expect(within(sidebar).getByRole('link', { name: /المنتدى/ })).toHaveAttribute('href', '/forum');
    expect(within(sidebar).getByRole('button', { name: /المكتبة/ })).toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'كتب المطالعات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'المراسلات' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'إدارة المستخدمين' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'سجل التدقيق' })).not.toBeInTheDocument();
  });

  it('يعرض للمشرف 4 بنود فقط مثل المحامي (بلا بنود صلاحيات)', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'admin' },
      hasFullAccess: true,
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).getByRole('link', { name: 'لوحة التحكم' })).toHaveAttribute('href', '/');
    expect(within(sidebar).getByRole('link', { name: 'الملفات التنفيذية' })).toHaveAttribute(
      'href',
      '/documents',
    );
    expect(within(sidebar).getByRole('link', { name: /المنتدى/ })).toHaveAttribute('href', '/forum');
    expect(within(sidebar).getByRole('button', { name: /المكتبة/ })).toBeInTheDocument();
  });

  it('لا يعرض «نشاط المستخدمين» المحذوف لأي دور (الصفحة والمسار محذوفان نهائيًا)', async () => {
    for (const role of ['manager', 'admin', 'head', 'lawyer'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        hasFullAccess: role === 'manager' || role === 'admin',
        isHead: role === 'head',
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(within(sidebar).queryByRole('link', { name: 'نشاط المستخدمين' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('لا يعرض رابط «الملفات المحذوفة» في الشريط الجانبي لأي دور (انتقل داخل الملفات التنفيذية)', () => {
    for (const [role, flags] of [
      ['head', { isHead: true }],
      ['lawyer', {}],
      ['admin', { hasFullAccess: true }],
    ] as const) {
      useAuthMock.mockReturnValue({ ...baseUser(), user: { ...baseUser().user, role }, ...flags });
      stubMatchMedia(true);
      const { unmount } = renderWithQueryClient(<Layout />);
      expect(screen.queryByRole('link', { name: 'الملفات المحذوفة' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('لا يعرض رابط «الملفات المحذوفة» عن المدير في الشريط الجانبي', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'manager' },
    });
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    expect(screen.queryByRole('link', { name: 'الملفات المحذوفة' })).not.toBeInTheDocument();
  });

  it('يخفي روابط الصلاحيات الخاصة عن المحامي', () => {
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    expect(screen.queryByRole('link', { name: 'نشاط المستخدمين' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'سجل التدقيق' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'محامو الفرع' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'إدارة المستخدمين' })).not.toBeInTheDocument();
  });

  it('لا يعرض «محامو الفرع» في الشريط لأي دور (يُفتح من بطاقة لوحة المشرف)', async () => {
    for (const role of ['admin', 'manager', 'head', 'lawyer'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        isHead: role === 'head',
        hasFullAccess: role === 'admin' || role === 'manager',
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(within(sidebar).queryByRole('link', { name: 'محامو الفرع' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('يُخفي بند «المراسلات» عن المحامي ورئيس القسم (تُفتح من بطاقة اللوحة) ويُبقيه للمندوب', async () => {
    // محامي (مكتبي): لا بند مراسلات في القائمة الرئيسية.
    stubMatchMedia(false);
    const { unmount } = renderWithQueryClient(<Layout />);
    expect(screen.queryByRole('link', { name: 'المراسلات' })).not.toBeInTheDocument();
    unmount();

    // رئيس قسم (مكتبي): لا بند مراسلات في الشريط — يُفتح من بطاقة اللوحة.
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'head' },
      isHead: true,
    });
    stubMatchMedia(false);
    const second = renderWithQueryClient(<Layout />);
    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).queryByRole('link', { name: 'المراسلات' })).not.toBeInTheDocument();
    second.unmount();

    // مندوب جهة: بند «المراسلات» في الشريط السفلي للبوابة.
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'entitymanager' },
    });
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);
    const portalNav = screen.getByRole('navigation', { name: 'التنقل السفلي' });
    expect(within(portalNav).getByRole('link', { name: 'المراسلات' })).toHaveAttribute(
      'href',
      '/portal/correspondence',
    );
  });

  it('لا يعرض «طلبات الإنابة» في الشريط لأي دور (تُفتح من بطاقة اللوحة)', () => {
    for (const [role, flags] of [
      ['head', { isHead: true }],
      ['manager', { hasFullAccess: true }],
      ['admin', { hasFullAccess: true }],
      ['lawyer', {}],
    ] as const) {
      useAuthMock.mockReturnValue({ ...baseUser(), user: { ...baseUser().user, role }, ...flags });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(within(sidebar).queryByRole('link', { name: 'طلبات الإنابة' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('لا يعرض «إدارة المستخدمين» في الشريط لأي دور (تُفتح من بطاقة اللوحة)', async () => {
    for (const role of ['admin', 'manager', 'head', 'lawyer'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        isHead: role === 'head',
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(within(sidebar).queryByRole('link', { name: 'إدارة المستخدمين' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('لا يعرض «اقتراحات التطوير» في الشريط لأي دور داخلي (تُفتح من بطاقة اللوحة)', async () => {
    for (const role of ['admin', 'manager', 'head', 'lawyer'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        isHead: role === 'head',
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(
        within(sidebar).queryByRole('link', { name: 'اقتراحات التطوير' }),
      ).not.toBeInTheDocument();
      unmount();
    }
  });

  it('لا يعرض «إدارة الفروع» في الشريط لأي دور (تُفتح من بطاقة اللوحة)', async () => {
    for (const role of ['admin', 'manager'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
        hasFullAccess: true,
      });
      stubMatchMedia(false);
      const { unmount } = renderWithQueryClient(<Layout />);
      const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
      expect(within(sidebar).queryByRole('link', { name: 'إدارة الفروع' })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('يعرض بنود المدير والمشرف الأربعة في الشريط السفلي بلا زر «المزيد» على الجوال', () => {
    for (const role of ['admin', 'manager'] as const) {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role },
      });
      stubMatchMedia(true);
      const { unmount } = renderWithQueryClient(<Layout />);
      const bottomNav = screen.getByRole('navigation', { name: 'التنقل السفلي' });
      expect(within(bottomNav).getAllByRole('link')).toHaveLength(3);
      expect(within(bottomNav).getAllByRole('button')).toHaveLength(1);
      expect(within(bottomNav).queryByRole('button', { name: /المزيد/ })).not.toBeInTheDocument();
      unmount();
    }
  });

  it('يبقي الشريط الجانبي على الموبايل داخل الدرج عند فتحه', async () => {
    const user = userEvent.setup();
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    await user.click(screen.getByRole('button', { name: 'فتح القائمة' }));
    const dialog = screen.getByRole('dialog', { name: 'قائمة التنقل' });
    expect(dialog).toBeInTheDocument();
  });

  it('يقصر قائمة مندوب الجهة على بوابته القرائية حصرًا (الإحصائيات + الملفات + المراسلات)', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'entitymanager', fullName: 'مندوب الوزارة' },
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    const sidebar = screen.getByRole('navigation', { name: 'القائمة الرئيسية' });
    expect(within(sidebar).getByRole('link', { name: 'الإحصائيات' })).toHaveAttribute('href', '/portal/stats');
    expect(within(sidebar).getByRole('link', { name: 'الملفات التنفيذية' })).toHaveAttribute('href', '/portal/files');
    expect(within(sidebar).getByRole('link', { name: 'المراسلات' })).toHaveAttribute('href', '/portal/correspondence');
    expect(within(sidebar).queryByRole('link', { name: 'لوحة التحكم' })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole('link', { name: 'سجل التدقيق' })).not.toBeInTheDocument();
  });

  it('يعرض تسمية دور المندوب «مندوب جهة» في الشريط الجانبي', () => {
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'entitymanager', fullName: 'مندوب الوزارة' },
    });
    stubMatchMedia(false);
    renderWithQueryClient(<Layout />);

    expect(screen.getByText('مندوب جهة — دمشق')).toBeInTheDocument();
  });

  it('لا يعرض أي جرس مطالعات/مراسلات لرئيس القسم (مكتبي ولا جوال) — الشارات في بطاقات اللوحة', () => {
    const hrefs = () =>
      screen.getAllByRole('link').map((a) => (a as HTMLAnchorElement).getAttribute('href'));
    useAuthMock.mockReturnValue({
      ...baseUser(),
      user: { ...baseUser().user, role: 'head' },
      isHead: true,
    });

    stubMatchMedia(false);
    const { unmount } = renderWithQueryClient(<Layout />);
    expect(hrefs()).not.toContain('/reviews');
    expect(hrefs()).not.toContain('/correspondence');
    unmount();

    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);
    expect(hrefs()).not.toContain('/reviews');
    expect(hrefs()).not.toContain('/correspondence');
  });

  it('يُبقي جرس المراسلات للمحامي في شريط الجوال العلوي', () => {
    stubMatchMedia(true);
    renderWithQueryClient(<Layout />);

    // الشريط السفلي للمحامي رابطان فقط (/ + /documents) — رابط /correspondence الوحيد هو جرس الشريط العلوي.
    const bells = screen
      .getAllByRole('link')
      .filter((a) => (a as HTMLAnchorElement).getAttribute('href') === '/correspondence');
    expect(bells).toHaveLength(1);
  });

  describe('عقد إمكانية الوصول والجوال (`P6-03a`)', () => {
    it('زر فتح القائمة أيقوني باسم مقروء ونوع button وحالة توسّع مرتبطة بالدرج', async () => {
      const user = userEvent.setup();
      stubMatchMedia(true);
      renderWithQueryClient(<Layout />);

      const trigger = screen.getByRole('button', { name: 'فتح القائمة' });
      expect(trigger).toHaveAttribute('type', 'button');
      expect(trigger).toHaveAttribute('aria-haspopup', 'dialog');
      expect(trigger).toHaveAttribute('aria-expanded', 'false');

      await user.click(trigger);
      expect(trigger).toHaveAttribute('aria-expanded', 'true');
      const dialog = screen.getByRole('dialog', { name: 'قائمة التنقل' });
      expect(dialog).toHaveAttribute('aria-modal', 'true');

      const close = within(dialog).getByRole('button', { name: 'إغلاق القائمة' });
      expect(close).toHaveAttribute('type', 'button');
      await user.click(close);
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });

    it('روابط التنقل السفلية أهداف لمس ≥44px وتحتفظ بحلقة تركيز مرئية', () => {
      stubMatchMedia(true);
      renderWithQueryClient(<Layout />);

      const bottomNav = screen.getByRole('navigation', { name: 'التنقل السفلي' });
      for (const link of within(bottomNav).getAllByRole('link')) {
        expect(link).toHaveClass('min-h-14');
        expect(link.className).toContain('focus-visible:ring-2');
      }
    });

    it('زر تسجيل الخروج (للأدوار الاحتياطية) نوعه button وليس زر إرسال ضمني', () => {
      useAuthMock.mockReturnValue({
        ...baseUser(),
        user: { ...baseUser().user, role: 'unknown-role' },
      });
      stubMatchMedia(false);
      renderWithQueryClient(<Layout />);

      expect(screen.getByRole('button', { name: 'تسجيل الخروج' })).toHaveAttribute(
        'type',
        'button',
      );
    });
  });
});
