import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import BranchLawyers from './BranchLawyers';
import { renderWithQueryClient } from '../test/queryClient';
import type { LawyerListItem } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), patch: vi.fn(), put: vi.fn() },
  getApiErrorMessage: (error: unknown) => {
    const e = error as {
      isAxiosError?: boolean;
      response?: { status?: number; data?: { message?: string } };
    };
    if (e?.isAxiosError) {
      if (e.response?.data?.message) return e.response.data.message;
      if (e.response?.status === 403) return 'لا تملك صلاحية تنفيذ هذا الإجراء';
      return 'تعذر الاتصال بالخادم. تحقق من الاتصال وأعد المحاولة';
    }
    return 'حدث خطأ غير متوقع';
  },
}));

import { api } from '../api/client';
import { stubMobile } from '../test/stubMobile';

function lawyer(overrides: Partial<LawyerListItem> = {}): LawyerListItem {
  return {
    id: 1,
    username: 'lawyer_x',
    fullName: 'محامي دمشق',
    isActive: true,
    branchId: 1,
    branchName: 'دمشق',
    version: 8,
    ...overrides,
  };
}

function mockGetWithCount(count: number) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url.startsWith('/documents/owner/')) return Promise.resolve({ data: { count } });
    return Promise.resolve({ data: [lawyer(), lawyer({ id: 2, fullName: 'محامي ثانٍ' })] });
  });
}

function renderPage() {
  return renderWithQueryClient(<BranchLawyers />);
}

beforeEach(() => {
  vi.clearAllMocks();
  stubMobile(false);
  useAuthMock.mockReturnValue({ user: { role: 'head' } });
  Object.defineProperty(window, 'confirm', { writable: true, value: vi.fn(() => true) });
  (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [lawyer()] });
});

describe('BranchLawyers', () => {
  it('يعرض قائمة محامي الفرع لرئيس القسم دون منتقي الفرع', async () => {
    renderPage();

    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();
    expect(screen.queryByLabelText('الفرع')).not.toBeInTheDocument();
  });

  it('يطلب وضع الفرع الكامل فيطلب الرئيس كل المحامين بمن فيهم الجدد بلا ملفات (§5.4)', async () => {
    renderPage();

    await screen.findByText('محامي دمشق');
    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith(
        '/users/lawyers',
        expect.objectContaining({ params: expect.objectContaining({ mode: 'branch' }) }),
      );
    });
  });

  it('يطلب وضع "mine" لرئيس الشعبة (نطاق الكتابة شعبته فقط — W2/B3)', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'subhead' } });
    renderPage();

    await screen.findByText('محامي دمشق');
    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith(
        '/users/lawyers',
        expect.objectContaining({ params: expect.objectContaining({ mode: 'mine' }) }),
      );
    });
  });

  it('يعرض منتقي الفرع للمشرف ويطلب الفرع عند الإضافة', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'admin' } });
    (api.get as unknown as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({ data: [{ id: 1, name: 'دمشق', code: 'DAM' }] })
      .mockResolvedValueOnce({ data: [lawyer()] });
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByLabelText('الفرع')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '+ إضافة محامٍ' }));
    await user.type(screen.getByPlaceholderText('مثال: محمد أحمد علي'), 'محامي جديد');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'TestPass1234');
    await user.click(screen.getByRole('button', { name: 'حفظ المحامي' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/users/lawyers', {
        username: 'محامي جديد',
        fullName: 'محامي جديد',
        password: 'TestPass1234',
        branchId: 1,
      });
    });
  });

  it('يرسل بدون فرع عند إضافة محامٍ من قبل رئيس القسم', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: '+ إضافة محامٍ' }));
    await user.type(screen.getByPlaceholderText('مثال: محمد أحمد علي'), 'محامي جديد');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'TestPass1234');
    await user.click(screen.getByRole('button', { name: 'حفظ المحامي' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/users/lawyers', {
        username: 'محامي جديد',
        fullName: 'محامي جديد',
        password: 'TestPass1234',
        branchId: null,
      });
    });
  });

  it('يوقف محامياً عبر PATCH بعد التأكيد', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'إيقاف' }));

    await waitFor(() => {
      expect(api.patch).toHaveBeenCalledWith('/users/1/active', { isActive: false });
    });
  });

  it('يعدّل اسم المحامي عبر PUT ويحدّث القائمة', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'تعديل' }));
    const nameInput = screen.getByLabelText(/الاسم الثلاثي/);
    await user.clear(nameInput);
    await user.type(nameInput, 'محامي معدل');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/users/lawyers/1', {
        fullName: 'محامي معدل',
        password: null,
        version: 8,
      });
    });
    expect(api.get).toHaveBeenCalled();
  });

  it('يعيد تعيين كلمة مرور المحامي عبر PUT', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'تعديل' }));
    await user.type(screen.getByLabelText(/كلمة مرور جديدة/), 'TestPass5678');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/users/lawyers/1', {
        fullName: 'محامي دمشق',
        password: 'TestPass5678',
        version: 8,
      });
    });
  });

  it('يمنع التعديل بكلمة مرور قصيرة ويعرض رسالة خطأ', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'تعديل' }));
    await user.type(screen.getByLabelText(/كلمة مرور جديدة/), '123');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    expect(await screen.findByText(/كلمة المرور الجديدة يجب أن تكون 10 أحرف/)).toBeInTheDocument();
    expect(api.put).not.toHaveBeenCalled();
  });

  it('يمنع التعديل بلا اسم ويعرض رسالة خطأ', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'تعديل' }));
    const nameInput = screen.getByLabelText(/الاسم الثلاثي/);
    await user.clear(nameInput);
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    expect(await screen.findByText(/الاسم الثلاثي مطلوب/)).toBeInTheDocument();
    expect(api.put).not.toHaveBeenCalled();
  });

  it('يمنع الإضافة عند كلمة مرور قصيرة ويعرض رسالة خطأ', async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole('button', { name: '+ إضافة محامٍ' }));
    await user.type(screen.getByPlaceholderText('مثال: محمد أحمد علي'), 'محامي جديد');
    await user.type(screen.getByLabelText(/كلمة المرور/), '123');
    await user.click(screen.getByRole('button', { name: 'حفظ المحامي' }));

    expect(await screen.findByText(/يجب أن تكون 10 أحرف/)).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يعرض زر النقل الجماعي لرئيس القسم فقط', async () => {
    renderPage();

    expect(await screen.findByRole('button', { name: 'نقل كامل ملفاته' })).toBeInTheDocument();
  });

  it('لا يعرض زر النقل الجماعي للمشرف', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'admin' } });
    (api.get as unknown as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({ data: [{ id: 1, name: 'دمشق', code: 'DAM' }] })
      .mockResolvedValueOnce({ data: [lawyer()] });
    renderPage();

    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'نقل كامل ملفاته' })).not.toBeInTheDocument();
  });

  it('يمنع متابعة النقل الجماعي دون اختيار الهدف', async () => {
    mockGetWithCount(2);
    const user = userEvent.setup();
    renderPage();

    const buttons = await screen.findAllByRole('button', { name: 'نقل كامل ملفاته' });
    await user.click(buttons[0]);
    await user.click(await screen.findByRole('button', { name: 'متابعة' }));

    expect(screen.getByText('اختر المحامي المستهدف')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('ينفذ النقل الجماعي بخطوتين ويعرض النتيجة', async () => {
    mockGetWithCount(3);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { transferredCount: 3 } });
    const user = userEvent.setup();
    renderPage();

    const buttons = await screen.findAllByRole('button', { name: 'نقل كامل ملفاته' });
    await user.click(buttons[0]);

    // الخطوة الأولى: معاينة العدد واختيار المحامي المستهدف.
    expect(await screen.findByText(/سيتم نقل 3 ملفًا من محامي دمشق/)).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('المحامي المستهدف'), '2');
    await user.click(screen.getByRole('button', { name: 'متابعة' }));

    // الخطوة الثانية: التأكيد النهائي ثم التنفيذ.
    expect(screen.getByText(/تأكيد نهائي/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'تأكيد النقل النهائي' }));

    await waitFor(() => {
      // مفتاح عدم التكرار (RF-011): ترويسة `uuid` مع كل نقل.
      expect(api.post).toHaveBeenCalledWith('/documents/transfer-all', {
        sourceLawyerId: 1,
        targetLawyerId: 2,
      }, expect.objectContaining({ headers: expect.objectContaining({ 'X-Idempotency-Key': expect.any(String) }) }));
    });
    expect(await screen.findByText(/تم نقل 3 ملفًا إلى محامي ثانٍ/)).toBeInTheDocument();
  });

  it('فشل الجلب الأول يعرض الخطأ ولا يدّعي «لا يوجد محامون»', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('network'));
    renderPage();

    expect(await screen.findByText('حدث خطأ غير متوقع')).toBeInTheDocument();
    expect(screen.queryByText('لا يوجد محامون')).not.toBeInTheDocument();
  });

  it('فشل إعادة الجلب لا يخفي آخر قائمة ناجحة', async () => {
    let lawyerCalls = 0;
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (String(url).startsWith('/users/lawyers')) {
        lawyerCalls += 1;
        if (lawyerCalls === 1) return Promise.resolve({ data: [lawyer()] });
        return Promise.reject(new Error('network'));
      }
      return Promise.resolve({ data: [] });
    });
    const { queryClient } = renderPage();

    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();
    await queryClient.refetchQueries({ queryKey: ['branch-lawyers'] });

    expect(await screen.findByText('حدث خطأ غير متوقع')).toBeInTheDocument();
    expect(screen.getByText('محامي دمشق')).toBeInTheDocument();
  });

  it('فشل جلب الفروع يعرض خطأً قابلًا لإعادة المحاولة ولا يدور بلا نهاية', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'admin' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return Promise.reject(new Error('network'));
      return Promise.resolve({ data: [lawyer()] });
    });
    renderPage();

    expect(await screen.findByText('حدث خطأ غير متوقع')).toBeInTheDocument();
    expect(screen.queryByText('جارِ التحميل...')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeInTheDocument();
    // لا طلب محامين بلا فرع محدد/فروع ناجحة.
    expect(
      (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.some(
        ([url]) => url === '/users/lawyers',
      ),
    ).toBe(false);
  });

  it('المشرف لا يطلب المحامين قبل نجاح الفروع', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'admin' } });
    let resolveBranches!: (value: { data: Array<{ id: number; name: string; code: string }> }) => void;
    const branchesPromise = new Promise<{ data: Array<{ id: number; name: string; code: string }> }>(
      (resolve) => {
        resolveBranches = resolve;
      },
    );
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return branchesPromise;
      return Promise.resolve({ data: [lawyer()] });
    });
    renderPage();

    expect(screen.getByText('جارِ التحميل...')).toBeInTheDocument();
    expect(
      (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.some(
        ([url]) => url === '/users/lawyers',
      ),
    ).toBe(false);

    await act(async () => resolveBranches({ data: [{ id: 1, name: 'دمشق', code: 'DAM' }] }));
    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();
  });

  it('تبديل الفرع لا يُبقي صفوف الفرع السابق ويطلب الفرع الجديد', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'admin' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      (url: string, config?: { params?: { branchId?: number } }) => {
        if (url === '/branches')
          return Promise.resolve({
            data: [
              { id: 1, name: 'دمشق', code: 'DAM' },
              { id: 2, name: 'حلب', code: 'ALP' },
            ],
          });
        if (url === '/users/lawyers' && config?.params?.branchId === 2)
          return Promise.resolve({
            data: [lawyer({ id: 2, fullName: 'محامي حلب', branchId: 2, branchName: 'حلب' })],
          });
        return Promise.resolve({ data: [lawyer()] });
      },
    );
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('الفرع'), '2');

    expect(await screen.findByText('محامي حلب')).toBeInTheDocument();
    expect(screen.queryByText('محامي دمشق')).not.toBeInTheDocument();
    expect(api.get).toHaveBeenCalledWith(
      '/users/lawyers',
      expect.objectContaining({ params: expect.objectContaining({ branchId: 2 }) }),
    );
  });

  it('إنشاء محامٍ يبطل قائمة الفرع ويعيد جلبها', async () => {
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('محامي دمشق');

    const callsBefore = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
      .filter(([url]) => String(url).startsWith('/users/lawyers')).length;

    await user.click(screen.getByRole('button', { name: '+ إضافة محامٍ' }));
    await user.type(screen.getByPlaceholderText('مثال: محمد أحمد علي'), 'محامي جديد');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'TestPass1234');
    await user.click(screen.getByRole('button', { name: 'حفظ المحامي' }));

    await waitFor(() => expect(api.post).toHaveBeenCalled());
    await waitFor(() => {
      const callsAfter = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls
        .filter(([url]) => String(url).startsWith('/users/lawyers')).length;
      expect(callsAfter).toBe(callsBefore + 1);
    });
  });
});
