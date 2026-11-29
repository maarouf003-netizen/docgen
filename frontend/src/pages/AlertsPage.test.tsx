import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import AlertsPage from './AlertsPage';
import { renderWithQueryClient } from '../test/queryClient';
import { makeHeadAlertSummary } from '../test/factories';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to, ...rest }: { children: ReactNode; to: string } & Record<string, unknown>) => (
    <a href={to} {...rest}>
      {children}
    </a>
  ),
}));

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), patch: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

const get = api.get as unknown as ReturnType<typeof vi.fn>;
const patch = api.patch as unknown as ReturnType<typeof vi.fn>;

function pageBody(items: ReturnType<typeof makeHeadAlertSummary>[], totalCount = items.length) {
  return {
    data: {
      items,
      page: 1,
      perPage: 100,
      totalCount,
      totalPages: totalCount === 0 ? 0 : 1,
    },
  };
}

function receivedAlert() {
  return makeHeadAlertSummary({
    id: 1,
    kind: 'manual_to_branch',
    messagePreview: 'تعميم للفرع بخصوص الدوام',
    isRead: false,
    previewTruncated: true,
  });
}

function sentAlert() {
  return makeHeadAlertSummary({
    id: 5,
    kind: 'manual_to_branch',
    messagePreview: 'تنبيه صادر للفرع',
    isRead: null,
    recipientCount: 2,
    unreadCount: 1,
  });
}

/** يوجّه كل مسار إلى استجابة واقعية؛ أي مسار غير متوقع يعيد صفحة فارغة. */
function mockApi({ received = [receivedAlert()], sent = [sentAlert()] as ReturnType<typeof sentAlert>[] } = {}) {
  get.mockImplementation((url: string) => {
    if (url === '/alerts?archived=active') return Promise.resolve(pageBody(received));
    if (url === '/alerts/sent?archived=active') return Promise.resolve(pageBody(sent));
    if (url.startsWith('/alerts?')) return Promise.resolve(pageBody([]));
    if (url.startsWith('/alerts/sent?')) return Promise.resolve(pageBody([]));
    if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 3 } });
    if (url === '/alerts/1')
      return Promise.resolve({
        data: {
          ...receivedAlert(),
          message: 'النص الكامل للتعميم الذي لا تحمله القائمة',
        },
      });
    if (url === '/alerts/5/recipients')
      return Promise.resolve({
        data: [
          { id: 11, userId: 2, fullName: 'سامر الأحمد', role: 'lawyer', isRead: false, readAt: null },
        ],
      });
    if (url === '/users/lawyers') return Promise.resolve({ data: [] });
    return Promise.resolve({ data: {} });
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  useAuthMock.mockReturnValue({
    user: { id: 1, username: 'lawyer1', fullName: 'أحمد الخطيب', role: 'lawyer', branchId: 3 },
  });
});

describe('AlertsPage — المحامي', () => {
  it('فشل عدّاد غير المقروء يظهر تنبيهًا لا صفرًا صامتًا', async () => {
    get.mockImplementation((url: string) => {
      if (url === '/alerts/unread-count') return Promise.reject({ message: 'فشل العدّاد' });
      if (url === '/alerts?archived=active') return Promise.resolve(pageBody([receivedAlert()]));
      if (url.startsWith('/alerts/sent')) return Promise.resolve(pageBody([]));
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<AlertsPage />);

    expect(await screen.findByText(/تعذّر تحديث عدّاد غير المقروء/)).toBeInTheDocument();
    expect(await screen.findByText('تعميم للفرع بخصوص الدوام')).toBeInTheDocument();
  });

  it('يعرض تنبيهاته المستلمة بطلب النطاق النشط دون تبويب «مرسلة»', async () => {
    mockApi();
    renderWithQueryClient(<AlertsPage />);

    expect(await screen.findByText('تعميم للفرع بخصوص الدوام')).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith(
      '/alerts?archived=active',
      expect.objectContaining({ params: { pageSize: 100 } }),
    );
    expect(screen.queryByRole('tab', { name: /مرسلة/ })).not.toBeInTheDocument();
  });

  it('لا يجلب النص الكامل قبل فتح التنبيه، ثم يجلبه من `GET /alerts/{id}`', async () => {
    mockApi();
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم للفرع بخصوص الدوام');
    // القائمة لا تحمل النص الكامل أصلًا، ولا طلب تفاصيل قبل الفتح.
    expect(get).not.toHaveBeenCalledWith('/alerts/1', expect.anything());

    await user.click(screen.getByRole('button', { name: 'عرض التنبيه' }));

    expect(
      await screen.findByText('النص الكامل للتعميم الذي لا تحمله القائمة'),
    ).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith('/alerts/1', expect.anything());
  });

  it('تعليم المقروء يرسل `PATCH` ويُعلن الخطأ بدل الابتلاع عند الفشل', async () => {
    mockApi();
    patch.mockRejectedValueOnce(new Error('تعذّر تعليم التنبيه مقروءًا'));
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم للفرع بخصوص الدوام');
    await user.click(screen.getByRole('button', { name: 'تمت القراءة' }));

    expect(patch).toHaveBeenCalledWith('/alerts/1/read');
    expect(await screen.findByRole('alert')).toHaveTextContent('تعذّر تعليم التنبيه مقروءًا');
  });

  it('تصفية الأرشيف تغيّر النطاق المطلوب (لا تُبقي القائمة النشطة)', async () => {
    mockApi();
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم للفرع بخصوص الدوام');
    await user.click(screen.getByRole('button', { name: 'المؤرشف' }));

    await waitFor(() =>
      expect(get).toHaveBeenCalledWith(
        '/alerts?archived=only',
        expect.objectContaining({ params: { pageSize: 100 } }),
      ),
    );
  });
});

describe('AlertsPage — رئيس القسم/الشعبة', () => {
  beforeEach(() => {
    useAuthMock.mockReturnValue({
      user: { id: 2, username: 'head1', fullName: 'رئيس القسم', role: 'head', branchId: 3 },
    });
  });

  it('يعرض التبويبين ويجلب «مرسلة» بنطاقه المستقل', async () => {
    mockApi();
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم للفرع بخصوص الدوام');
    await user.click(screen.getByRole('tab', { name: /مرسلة/ }));

    expect(await screen.findByText('تنبيه صادر للفرع')).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith(
      '/alerts/sent?archived=active',
      expect.objectContaining({ params: { pageSize: 100 } }),
    );
  });

  it('ينقّل التبويبات بلوحة المفاتيح (RTL: يسار = التالي، Home/End، roving tabindex)', async () => {
    mockApi();
    renderWithQueryClient(<AlertsPage />);
    const received = await screen.findByRole('tab', { name: /مستلمة/ });
    const sent = screen.getByRole('tab', { name: /مرسلة/ });
    expect(received).toHaveAttribute('tabindex', '0');
    expect(sent).toHaveAttribute('tabindex', '-1');

    received.focus();
    fireEvent.keyDown(received, { key: 'ArrowLeft' });
    expect(sent).toHaveAttribute('aria-selected', 'true');
    expect(document.activeElement).toBe(sent);
    expect(sent).toHaveAttribute('aria-controls', 'alerts-panel-sent');
    expect(received).toHaveAttribute('tabindex', '-1');

    fireEvent.keyDown(sent, { key: 'ArrowRight' });
    expect(received).toHaveAttribute('aria-selected', 'true');
    expect(document.activeElement).toBe(received);

    fireEvent.keyDown(received, { key: 'End' });
    expect(sent).toHaveAttribute('aria-selected', 'true');
    fireEvent.keyDown(sent, { key: 'Home' });
    expect(received).toHaveAttribute('aria-selected', 'true');
  });

  it('المستلمون متاحون في «مرسلة» فقط وبالعقد القائم', async () => {
    mockApi();
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم للفرع بخصوص الدوام');
    // في «مستلمة» لا زر مستلمين (الحالة حالة المستخدم نفسه، لا قائمة مُرسلة).
    expect(screen.queryByRole('button', { name: 'المستلمون' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('tab', { name: /مرسلة/ }));
    await screen.findByText('تنبيه صادر للفرع');
    await user.click(screen.getByRole('button', { name: 'المستلمون' }));

    const dialog = await screen.findByRole('dialog', { name: 'مستلمو التنبيه' });
    expect(within(dialog).getByText('سامر الأحمد')).toBeInTheDocument();
    expect(within(dialog).getByText('غير مقروء')).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith('/alerts/5/recipients', expect.anything());
  });

  it('رئيس بلا فرع: حالة صريحة بلا أي طلب تنبيهات', () => {
    useAuthMock.mockReturnValue({
      user: { id: 3, username: 'head2', fullName: 'رئيس بلا فرع', role: 'head', branchId: null },
    });
    renderWithQueryClient(<AlertsPage />);

    expect(screen.getByText(/حسابك غير مرتبط بفرع/)).toBeInTheDocument();
    const alertCalls = get.mock.calls.filter(([url]) => String(url).startsWith('/alerts'));
    expect(alertCalls).toHaveLength(0);
  });

  it('تعليم صف الرئيس/الشعبة مقروءًا يُنقص شارة التبويب وعدّاد الصف معًا', async () => {
    get.mockImplementation((url: string) => {
      if (url === '/alerts?archived=active') {
        return Promise.resolve(
          pageBody([
            makeHeadAlertSummary({
              id: 4,
              kind: 'manual_to_branch',
              messagePreview: 'تعميم إلى رؤساء الفرع',
              targetType: 'head',
              recipientCount: 2,
              unreadCount: 2,
              isRead: false,
            }),
          ]),
        );
      }
      if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 2 } });
      if (url === '/users/lawyers') return Promise.resolve({ data: [] });
      return Promise.resolve(pageBody([]));
    });
    patch.mockResolvedValue({});
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    const tab = await screen.findByRole('tab', { name: /مستلمة/ });
    await within(tab).findByText('2', { exact: false });
    expect(await screen.findByText('غير مقروء: 2 / 2')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تمت القراءة' }));

    expect(patch).toHaveBeenCalledWith('/alerts/4/read');
    // عدّاد الصف ينقص واحدًا وشارة العدّاد الشخصي (`scope=user`) تنقص بالمقدار نفسه.
    expect(await screen.findByText('غير مقروء: 1 / 2')).toBeInTheDocument();
    expect(within(screen.getByRole('tab', { name: /مستلمة/ })).getByText('1')).toBeInTheDocument();
  });

  it('يصدر تعميماً للفرع: `POST /alerts` ثم رسالة نجاح وإعادة تحميل الصادر', async () => {
    get.mockImplementation((url: string) => {
      if (url === '/alerts?archived=active') return Promise.resolve(pageBody([receivedAlert()]));
      if (url === '/alerts/sent?archived=active') return Promise.resolve(pageBody([]));
      if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 0 } });
      if (url === '/users/lawyers') return Promise.resolve({ data: [] });
      return Promise.resolve(pageBody([]));
    });
    const post = api.post as unknown as ReturnType<typeof vi.fn>;
    post.mockResolvedValue({ data: { id: 9 } });
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await user.click(await screen.findByRole('button', { name: '+ إصدار تنبيه' }));
    await user.type(await screen.findByLabelText('نص التنبيه'), 'اجتماع الفرع يوم الأحد');
    await user.click(screen.getByRole('button', { name: 'إرسال التنبيه' }));

    expect(post).toHaveBeenCalledWith('/alerts', {
      targetType: 'branch',
      documentId: null,
      targetLawyerId: null,
      message: 'اجتماع الفرع يوم الأحد',
    });
    expect(await screen.findByRole('status')).toHaveTextContent(/تم إصدار التنبيه/);
    expect(screen.queryByLabelText('نص التنبيه')).not.toBeInTheDocument();
  });

  it('إصدار بلا نص: خطأ منسوب للحقل وتركيز عليه بلا إرسال', async () => {
    mockApi();
    const user = userEvent.setup();
    renderWithQueryClient(<AlertsPage />);

    await user.click(await screen.findByRole('button', { name: '+ إصدار تنبيه' }));
    await user.click(screen.getByRole('button', { name: 'إرسال التنبيه' }));

    const error = await screen.findByRole('alert');
    expect(error).toHaveTextContent('نص التنبيه مطلوب');
    const textarea = screen.getByLabelText('نص التنبيه');
    expect(textarea).toHaveAttribute('aria-invalid', 'true');
    expect(document.activeElement).toBe(textarea);
    expect(api.post).not.toHaveBeenCalled();
  });

  it('ربط التبويب بلوحته: `aria-controls` يشير إلى لوحة موجودة باسمها', async () => {
    mockApi();
    renderWithQueryClient(<AlertsPage />);

    const receivedTab = await screen.findByRole('tab', { name: /مستلمة/ });
    expect(receivedTab).toHaveAttribute('id', 'alerts-tab-received');
    expect(receivedTab).toHaveAttribute('aria-controls', 'alerts-panel-received');
    const panel = document.getElementById('alerts-panel-received');
    expect(panel).toHaveAttribute('role', 'tabpanel');
    expect(panel).toHaveAttribute('aria-labelledby', 'alerts-tab-received');

    // التبويب غير النشط لا يشير إلى لوحة غير مُصيَّرة (معرّف مفقود = مخالفة ARIA).
    const sentTab = screen.getByRole('tab', { name: /مرسلة/ });
    expect(sentTab).not.toHaveAttribute('aria-controls');
  });
});

/**
 * وضع الإشراف (مدير/مشرف النظام) على `/alerts`: قراءة فقط عبر الفروع.
 * العقود الخلفية مغطّاة في `HeadAlertServicePermissionTests`؛ هذه الاختبارات
 * تحرس **الواجهة**: لا تبويبات/إصدار/تعليم مقروء/طلب عدّاد، وعدّادات الصف
 * الإشرافية معروضة، والمستلمون متاحون، ولا ادّعاء «لا تنبيهات غير مقروءة».
 */
describe('AlertsPage — المدير/المشرف (إشراف قرائي)', () => {
  function oversightAlert() {
    return makeHeadAlertSummary({
      id: 1,
      kind: 'manual_to_branch',
      messagePreview: 'تعميم عبر الفروع',
      isRead: null,
      recipientCount: 2,
      unreadCount: 1,
      previewTruncated: true,
    });
  }

  beforeEach(() => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير النظام', role: 'manager', branchId: null },
    });
  });

  it('قراءة فقط: بلا تبويبات ولا إصدار ولا تعليم مقروء ولا طلب عدّاد', async () => {
    mockApi({ received: [oversightAlert()] });
    renderWithQueryClient(<AlertsPage />);

    expect(await screen.findByText('تعميم عبر الفروع')).toBeInTheDocument();

    expect(screen.queryByRole('tablist')).not.toBeInTheDocument();
    // بلا تبويبات: لا tabpanel ولا مرجع ARIA إلى تبويب غير موجود.
    expect(screen.queryByRole('tabpanel')).not.toBeInTheDocument();
    expect(document.querySelector('[aria-labelledby^="alerts-tab-"]')).toBeNull();
    expect(screen.queryByRole('button', { name: '+ إصدار تنبيه' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'تمت القراءة' })).not.toBeInTheDocument();

    const urls = get.mock.calls.map((call) => String(call[0]));
    expect(urls).not.toContain('/alerts/unread-count');
    expect(urls).not.toContain('/alerts/sent?archived=active');

    // عدّاد الصف الإشرافي (مجموع المستلمين) معروض، والوصف لا يدّعي انعدام غير المقروء.
    expect(screen.getByText('غير مقروء: 1 / 2')).toBeInTheDocument();
    expect(screen.getByText('قراءة إشرافية عبر الفروع')).toBeInTheDocument();
    expect(screen.queryByText('لا تنبيهات غير مقروءة')).not.toBeInTheDocument();
  });

  it('يفتح المستلمين من القائمة الإشرافية (صلاحية إشرافية خلفية)', async () => {
    const user = userEvent.setup();
    mockApi({ received: [oversightAlert()] });
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم عبر الفروع');
    await user.click(screen.getByRole('button', { name: 'المستلمون' }));

    expect(get).toHaveBeenCalledWith('/alerts/1/recipients', expect.anything());
  });

  it('يفتح النص الكامل للقراءة فقط (بلا تعليم مقروء)', async () => {
    const user = userEvent.setup();
    mockApi({ received: [oversightAlert()] });
    renderWithQueryClient(<AlertsPage />);

    await screen.findByText('تعميم عبر الفروع');
    await user.click(screen.getByRole('button', { name: 'عرض التنبيه' }));

    expect(
      await screen.findByText('النص الكامل للتعميم الذي لا تحمله القائمة'),
    ).toBeInTheDocument();
    expect(patch).not.toHaveBeenCalled();
  });
});

describe('AlertsPage — عقد P6-01g/15 (TanStack Query)', () => {
  it('قائمة محامي الفرع تُخزَّن بمفتاح ثابت لرئيس الفرع فقط', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 2, username: 'head1', fullName: 'رئيس', role: 'head', branchId: 1 },
    });
    get.mockImplementation((url: string) => {
      if (url === '/alerts?archived=active') return Promise.resolve(pageBody([receivedAlert()]));
      if (url === '/alerts/sent?archived=active') return Promise.resolve(pageBody([]));
      if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 0 } });
      if (url === '/users/lawyers')
        return Promise.resolve({ data: [{ id: 3, fullName: 'محامي فرع', isActive: true }] });
      return Promise.resolve({ data: {} });
    });

    const { queryClient } = renderWithQueryClient(<AlertsPage />);
    await screen.findByText('تعميم للفرع بخصوص الدوام');

    expect(queryClient.getQueryData(['users', 'lawyers', 'branch'])).toEqual([
      { id: 3, fullName: 'محامي فرع', isActive: true },
    ]);
    const call = get.mock.calls.find(([url]) => url === '/users/lawyers');
    expect(call?.[1]).toMatchObject({ params: { mode: 'branch' } });
    expect((call?.[1] as { signal?: unknown })?.signal).toBeInstanceOf(AbortSignal);
  });

  it('لا يطلب المحامين للمحامي ولا يفتح مفتاحهم', async () => {
    mockApi();
    const { queryClient } = renderWithQueryClient(<AlertsPage />);
    await screen.findByText('تعميم للفرع بخصوص الدوام');

    expect(get.mock.calls.some(([url]) => url === '/users/lawyers')).toBe(false);
    expect(queryClient.getQueryData(['users', 'lawyers', 'branch'])).toBeUndefined();
  });

  it('رئيس بلا فرع لا يطلب محامين ولا يفتح مفتاحهم', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 2, username: 'head1', fullName: 'رئيس', role: 'head', branchId: null },
    });
    mockApi();
    const { queryClient } = renderWithQueryClient(<AlertsPage />);
    await screen.findByRole('heading', { level: 1 });

    expect(get.mock.calls.some(([url]) => url === '/users/lawyers')).toBe(false);
    expect(queryClient.getQueryData(['users', 'lawyers', 'branch'])).toBeUndefined();
  });

  it('فشل تحميل محامي الفرع يُعلَن داخل نموذج الإصدار بدل قائمة فارغة صامتة', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({
      user: { id: 2, username: 'head1', fullName: 'رئيس', role: 'head', branchId: 1 },
    });
    get.mockImplementation((url: string) => {
      if (url === '/alerts?archived=active') return Promise.resolve(pageBody([receivedAlert()]));
      if (url === '/alerts/sent?archived=active') return Promise.resolve(pageBody([]));
      if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 0 } });
      if (url === '/users/lawyers') return Promise.reject(new Error('تعذر المحامون'));
      return Promise.resolve({ data: {} });
    });
    renderWithQueryClient(<AlertsPage />);
    await screen.findByText('تعميم للفرع بخصوص الدوام');

    await user.click(screen.getByRole('button', { name: '+ إصدار تنبيه' }));

    expect(await screen.findByText(/تعذر تحميل قائمة محامي الفرع/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeInTheDocument();
  });
});
