import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import AppealDetail from './AppealDetail';
import { createTestQueryClient, renderWithQueryClient } from '../test/queryClient';
import type { AppealDto } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn(), patch: vi.fn() },
  getApiErrorMessage: () => 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

function appeal(overrides: Partial<AppealDto> = {}): AppealDto {
  return {
    id: 7,
    documentId: 10,
    documentLabel: 'ملف 10',
    direction: 'appellants',
    directionLabel: 'المستأنفون',
    status: 'pending',
    statusLabel: 'منظور',
    appellants: [],
    appellees: [],
    needsRotation: false,
    partiesDegraded: false,
    createdById: 3,
    createdAt: '2026-08-01',
    forwardState: 'Owned',
    ...overrides,
  } as AppealDto;
}

function renderDetail(queryClient = createTestQueryClient()) {
  return renderWithQueryClient(
    <MemoryRouter initialEntries={['/appeals/7']}>
      <Routes>
        <Route path="/appeals/:id" element={<AppealDetail />} />
      </Routes>
    </MemoryRouter>,
    queryClient,
  );
}

/** مسار يسمح بتبديل `:id` داخل المكوّن نفسه (اختبار الهوية). */
function DetailNavigator() {
  const navigate = useNavigate();
  return (
    <div>
      <button type="button" onClick={() => navigate('/appeals/8')}>اذهب للاستئناف 8</button>
      <AppealDetail />
    </div>
  );
}

function renderNavigator() {
  return renderWithQueryClient(
    <MemoryRouter initialEntries={['/appeals/7']}>
      <Routes>
        <Route path="/appeals/:id" element={<DetailNavigator />} />
      </Routes>
    </MemoryRouter>,
  );
}

describe('AppealDetail — الإحالة لرئيس القسم (§6)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
  });

  function mockAppeal(a: AppealDto) {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: a });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
  }

  it('رئيس الشعبة يرى زر الإحالة على المنظور غير المحال', async () => {
    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    mockAppeal(appeal());
    renderDetail();

    expect(await screen.findByRole('button', { name: 'إحالة لرئيس القسم' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'استرجاع الإحالة' })).not.toBeInTheDocument();
  });

  it('الإحالة تُرسَل بنسخة التزامن وتُحدَّث الشارة', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    renderDetail();

    await user.click(await screen.findByRole('button', { name: 'إحالة لرئيس القسم' }));
    expect(api.post).toHaveBeenCalledWith('/appeals/7/forward', { version: null });
  });

  it('المحيل يسترجع إحالته قبل الإسناد مع شارة البقاء حتى الحسم', async () => {
    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    mockAppeal(appeal({ forwardState: 'ForwardedToHead', assignedLawyerId: undefined }));
    renderDetail();

    expect(await screen.findByRole('button', { name: 'استرجاع الإحالة' })).toBeInTheDocument();
    expect(screen.getByText(/يبقى مرئيًا حتى الحسم النهائي/)).toBeInTheDocument();
  });

  it('رئيس القسم يعيد الإحالة للشعبة قبل الإسناد', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    mockAppeal(appeal({ forwardState: 'ForwardedToHead', assignedLawyerId: undefined }));
    renderDetail();

    expect(await screen.findByRole('button', { name: 'إعادة الإحالة للشعبة' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'إحالة لرئيس القسم' })).not.toBeInTheDocument();
  });

  it('الإسناد متاح لرئيس القسم والشعبة على المنظور', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    mockAppeal(appeal());
    const { unmount } = renderDetail();
    expect(await screen.findByRole('button', { name: 'إسناد لمحامٍ' })).toBeInTheDocument();
    unmount();

    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    mockAppeal(appeal());
    renderDetail();
    expect(await screen.findByRole('button', { name: 'إسناد لمحامٍ' })).toBeInTheDocument();
  });

  it('غير المتابع (رئيس) يرى زر عرض الإجراءات لا زر الإدخال', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    mockAppeal(appeal());
    renderDetail();

    expect(await screen.findByRole('button', { name: 'عرض الإجراءات والملاحظات' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'إدخال ملاحظات وإجراءات جديدة' })).not.toBeInTheDocument();
  });

  it('المتابع يرى زر الإدخال', async () => {
    useAuthMock.mockReturnValue({ user: { id: 7, role: 'lawyer' } });
    mockAppeal(appeal({ assignedLawyerId: 7 }));
    renderDetail();

    expect(await screen.findByRole('button', { name: 'إدخال ملاحظات وإجراءات جديدة' })).toBeInTheDocument();
  });
});

describe('AppealDetail — تعديل القيد وسجل الأرقام', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  function mockAppeal(a: AppealDto) {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: a });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
  }

  it('يعرض «تعديل القيد» لاستئناف «مستأنف علينا» للمسند مثل «مستأنفين»', async () => {
    useAuthMock.mockReturnValue({ user: { id: 7, role: 'lawyer' } });
    mockAppeal(appeal({ direction: 'against-us', assignedLawyerId: 7 }));
    renderDetail();

    expect(await screen.findByRole('button', { name: 'تعديل القيد' })).toBeEnabled();
  });

  it('يعطّل «تعديل القيد» لغير المنظور ويُبقي سجل الأرقام متاحًا', async () => {
    useAuthMock.mockReturnValue({ user: { id: 7, role: 'lawyer' } });
    mockAppeal(appeal({ direction: 'against-us', assignedLawyerId: 7, status: 'decided' }));
    renderDetail();

    expect(await screen.findByRole('button', { name: 'تعديل القيد' })).toBeDisabled();
    // سجل الأرقام يبقى متاحًا للقراءة والتصحيح الموضعي بعد الحسم.
    expect(screen.getByRole('button', { name: 'سجل الأرقام' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'حسم' })).not.toBeInTheDocument();
  });

  it('يعرض «تدوير» عند غياب هوية السنة الحالية و«سجل الأرقام» عند وجودها', async () => {
    useAuthMock.mockReturnValue({ user: { id: 7, role: 'lawyer' } });
    mockAppeal(appeal({ assignedLawyerId: 7, needsRotation: true, currentBaseNumber: '900/2025' }));
    const { unmount } = renderDetail();
    expect(await screen.findByRole('button', { name: 'تدوير' })).toBeInTheDocument();
    unmount();

    mockAppeal(appeal({ assignedLawyerId: 7, needsRotation: false, currentBaseNumber: '200/2026' }));
    renderDetail();
    expect(await screen.findByRole('button', { name: 'سجل الأرقام' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'تدوير' })).not.toBeInTheDocument();
  });
});

describe('AppealDetail — عقد P6-01g/12 (TanStack Query)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('يحمل مفتاح الاستئناف الهوية ويشارك مفتاح الملف الأساسي', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal({ documentLabel: 'ملف سبعة' }) });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    const { queryClient } = renderDetail();

    expect(await screen.findByRole('heading', { name: /ملف سبعة/ })).toBeInTheDocument();
    expect(queryClient.getQueryData(['appeals', 'detail', '7'])).toBeTruthy();
    expect(queryClient.getQueryData(['appeals', 'base-document', 10])).toBeTruthy();
  });

  it('لا يعيد جلب الملف الأساسي إن كان مخزَّنًا بالمفتاح المشترك', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const queryClient = createTestQueryClient();
    queryClient.setQueryData(['appeals', 'base-document', 10], {
      id: 10,
      executionActions: [{ id: 1, type: 'note', text: 'ملاحظة مخزَّنة', actionDate: '2026-01-01' }],
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.reject(new Error(`unexpected ${url}`));
    });
    renderDetail(queryClient);

    expect(await screen.findByText('ملاحظة مخزَّنة')).toBeInTheDocument();
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    expect(getMock.mock.calls.some(([url]) => url === '/documents/10')).toBe(false);
  });

  it('يبدّل الهوية بلا عرض استئناف سابق تحت عنوان جديد', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const user = userEvent.setup();
    let resolveSecond: (value: unknown) => void = () => {};
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal({ documentLabel: 'ملف سبعة' }) });
      if (url === '/appeals/8') return new Promise((resolve) => { resolveSecond = resolve; });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    renderNavigator();

    expect(await screen.findByRole('heading', { name: /ملف سبعة/ })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'اذهب للاستئناف 8' }));

    expect(screen.getByText('جارِ التحميل...')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: /ملف سبعة/ })).not.toBeInTheDocument();

    await act(async () => {
      resolveSecond({ data: appeal({ id: 8, documentId: 12, documentLabel: 'ملف ثمانية' }) });
    });
    expect(await screen.findByRole('heading', { name: /ملف ثمانية/ })).toBeInTheDocument();
  });

  it('يمرر AbortSignal إلى طلبي الاستئناف والملف الأساسي', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    renderDetail();

    await screen.findByRole('heading', { name: /استئناف قرار رئيس التنفيذ/ });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    const appealCall = getMock.mock.calls.find(([url]) => url === '/appeals/7');
    const documentCall = getMock.mock.calls.find(([url]) => url === '/documents/10');
    expect(appealCall?.[1]?.signal).toBeInstanceOf(AbortSignal);
    expect(documentCall?.[1]?.signal).toBeInstanceOf(AbortSignal);
  });

  it('إتمام الإحالة يحدّث الشارة بعد إعادة الجلب (إبطال المفتاح)', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') {
        const forwarded = getMock.mock.calls.filter(([u]) => u === '/appeals/7').length > 1;
        return Promise.resolve({
          data: appeal(
            forwarded
              ? { forwardState: 'ForwardedToHead', assignedLawyerId: undefined }
              : {},
          ),
        });
      }
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    renderDetail();
    await screen.findByRole('heading', { name: /استئناف قرار رئيس التنفيذ/ });
    const docCallsBefore = getMock.mock.calls.filter(([url]) => url === '/documents/10').length;

    await user.click(await screen.findByRole('button', { name: 'إحالة لرئيس القسم' }));

    expect(await screen.findByRole('button', { name: 'استرجاع الإحالة' })).toBeInTheDocument();
    expect(screen.getByText(/يبقى مرئيًا حتى الحسم النهائي/)).toBeInTheDocument();
    // الإحالة لا تمسّ الملف الأساسي: لا جلب زائد له بعد الإبطال.
    expect(getMock.mock.calls.filter(([url]) => url === '/documents/10').length).toBe(docCallsBefore);
  });

  it('إحالة معلّقة تُعطّل الزر وتمنع إرسالًا مزدوجًا', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { id: 6, role: 'subhead' } });
    let resolvePost: (value: unknown) => void = () => {};
    (api.post as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      () => new Promise((resolve) => { resolvePost = resolve; }),
    );
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    renderDetail();

    const forward = await screen.findByRole('button', { name: 'إحالة لرئيس القسم' });
    await user.click(forward);
    await vi.waitFor(() => expect(forward).toBeDisabled());
    await user.click(forward);

    expect(api.post).toHaveBeenCalledTimes(1);
    await act(async () => {
      resolvePost({ data: {} });
    });
  });

  it('فشل جلب الملف الأساسي يعرض خطأً وإعادة محاولة لا «لا توجد إجراءات»', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.reject(new Error('تعذر الملف'));
    });
    renderDetail();

    expect(
      await screen.findByText(/حدث خطأ غير متوقع — تعذر تحميل إجراءات الملف الأساس/),
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeInTheDocument();
    expect(screen.queryByText('لا توجد إجراءات على الملف الأساس.')).not.toBeInTheDocument();
  });

  it('لا يطلق طلبات هوية ناقصة (بلا id أو بلا documentId)', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation(() => Promise.resolve({ data: null }));
    renderWithQueryClient(
      <MemoryRouter initialEntries={['/appeals']}>
        <Routes>
          <Route path="/appeals" element={<AppealDetail />} />
        </Routes>
      </MemoryRouter>,
    );
    await act(async () => {});

    expect(getMock.mock.calls.some(([url]) => String(url).includes('undefined'))).toBe(false);
    expect(getMock).not.toHaveBeenCalled();
  });

  it('لا يجلب الملف الأساسي إن لم يحمل الاستئناف documentId', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') {
        return Promise.resolve({ data: appeal({ documentId: undefined as unknown as number }) });
      }
      return Promise.reject(new Error(`unexpected ${url}`));
    });
    renderDetail();

    expect(await screen.findByRole('heading', { name: /استئناف قرار رئيس التنفيذ/ })).toBeInTheDocument();
    expect(getMock.mock.calls.some(([url]) => String(url).includes('undefined'))).toBe(false);
  });

  it('فشل إعادة جلب الملف الأساسي يُبقي إجراءاته ويعرض تنبيهًا غير حاجب', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.resolve({
        data: {
          id: 10,
          executionActions: [
            { id: 1, type: 'note', text: 'إجراء محفوظ', actionDate: '2026-01-01' },
          ],
        },
      });
    });
    const { queryClient } = renderDetail();
    expect(await screen.findByText('إجراء محفوظ')).toBeInTheDocument();

    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal() });
      return Promise.reject(new Error('تعذر التحديث'));
    });
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['appeals', 'base-document'] });
    });

    expect(
      await screen.findByText(/حدث خطأ غير متوقع — تُعرض آخر نسخة ناجحة/),
    ).toBeInTheDocument();
    expect(screen.getByText('إجراء محفوظ')).toBeInTheDocument();
  });

  it('يعرض خطأ التحميل الأول مع إعادة المحاولة بدل انتظار أبدي', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const user = userEvent.setup();
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockRejectedValueOnce(new Error('boom'));
    renderDetail();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('حدث خطأ غير متوقع');
    expect(screen.queryByText('جارِ التحميل...')).not.toBeInTheDocument();

    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal({ documentLabel: 'ملف سابع' }) });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByRole('heading', { name: /ملف سابع/ })).toBeInTheDocument();
  });

  it('يُبقي آخر نسخة ناجحة عند فشل إعادة الجلب ويعرض تنبيهًا غير حاجب', async () => {
    useAuthMock.mockReturnValue({ user: { id: 5, role: 'head' } });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url === '/appeals/7') return Promise.resolve({ data: appeal({ documentLabel: 'ملف سبعة' }) });
      return Promise.resolve({ data: { id: 10, executionActions: [] } });
    });
    const { queryClient } = renderDetail();
    expect(await screen.findByRole('heading', { name: /ملف سبعة/ })).toBeInTheDocument();

    getMock.mockRejectedValueOnce(new Error('down'));
    await act(async () => {
      // نطاق التفاصيل وحده حتى لا يستهلك الملف الأساسي الرفض المعلَّق.
      await queryClient.invalidateQueries({ queryKey: ['appeals', 'detail'] });
    });

    expect(await screen.findByText(/تُعرض آخر نسخة ناجحة من الاستئناف/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /ملف سبعة/ })).toBeInTheDocument();
  });
});
