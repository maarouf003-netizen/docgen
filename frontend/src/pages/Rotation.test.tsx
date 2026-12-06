import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen, within, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Rotation from './Rotation';
import { renderWithQueryClient } from '../test/queryClient';
import type { PagedResult, RotationDocumentDto } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), put: vi.fn() },
  getApiErrorMessage: (err: unknown) => (err as { message?: string })?.message ?? 'خطأ غير متوقع',
}));

import { api } from '../api/client';
import { stubMobile } from '../test/stubMobile';

function stubDesktop() {
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches: false,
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

function row(overrides: Partial<RotationDocumentDto>): RotationDocumentDto {
  return {
    documentId: 1,
    court: 'دمشق',
    borrowerName: 'أحمد',
    borrowerFather: 'خالد',
    borrowerFamily: 'الخطيب',
    fileNumber: '99',
    fileType: 'حقوق',
    baseNumber: undefined,
    ...overrides,
  };
}

function page(rows: RotationDocumentDto[], pageNo = 1, perPage = 20): PagedResult<RotationDocumentDto> {
  return {
    items: rows,
    page: pageNo,
    perPage,
    totalCount: rows.length,
    totalPages: Math.max(1, Math.ceil(rows.length / perPage)),
  };
}

const year = new Date().getFullYear();

beforeEach(() => {
  vi.clearAllMocks();
  stubDesktop();
  useAuthMock.mockReturnValue({
    hasFullAccess: false,
    isHead: false,
    user: { role: 'lawyer' },
  });
  (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
    data: page([
      row({}),
      row({ documentId: 2, court: 'حلب', borrowerName: 'سمير', borrowerFather: 'حسن', borrowerFamily: 'علي', fileNumber: '88', fileType: 'تنفيذ' }),
    ]),
  });
});

describe('Rotation', () => {
  it('يعرض جدول التدوير بأعمدته المطلوبة وسنة التدوير الحالية', async () => {
    renderWithQueryClient(<Rotation />);

    const table = await screen.findByRole('table');
    const headers = within(table).getAllByRole('columnheader').map((h) => h.textContent ?? '');
    expect(headers).toEqual(['الدائرة', 'الاسم الثلاثي', 'رقم الملف', 'نوعه', `رقم أساس ${year}`]);
    expect(screen.getByText(`سنة التدوير: ${year}`)).toBeInTheDocument();
    expect(within(table).getByText('أحمد خالد الخطيب')).toBeInTheDocument();
    expect(within(table).getByText('99 حقوق')).toBeInTheDocument();
    expect(within(table).getByText('حقوق')).toBeInTheDocument();
    expect(within(table).getByText('دمشق')).toBeInTheDocument();
    // الملفات الظاهرة لا تملك رقمًا للسنة الحالية، فتبدأ الحقول فارغة.
    const input = within(table).getByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    expect(input).toHaveValue('');
  });

  it('يعرض بطاقات على الجوال بدلاً من الجدول', async () => {
    stubMobile(true);
    renderWithQueryClient(<Rotation />);

    expect(await screen.findByText('أحمد خالد الخطيب')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByText(/رقم الملف: 99 حقوق/)).toBeInTheDocument();
    expect(screen.getByText(/نوعه: حقوق/)).toBeInTheDocument();
  });

  it('يعرض الرقم الفعّال (effectiveFileNumber) بدل رقم الملف الأصلي عند وجوده', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: page([
        row({ fileNumber: '99', effectiveFileNumber: '1500', fileType: 'حقوق' }),
      ]),
    });
    renderWithQueryClient(<Rotation />);

    const table = await screen.findByRole('table');
    expect(within(table).getByText('1500 حقوق')).toBeInTheDocument();
    expect(within(table).queryByText('99 حقوق')).not.toBeInTheDocument();
  });

  it('يعرض سنة الرقم الفعّال (effectiveFileYear) مرجعًا بجانب الرقم', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: page([
        row({ fileNumber: '99', effectiveFileNumber: '1500', effectiveFileYear: '2025', fileType: 'حقوق' }),
      ]),
    });
    renderWithQueryClient(<Rotation />);

    const table = await screen.findByRole('table');
    expect(within(table).getByText('1500 حقوق لعام 2025')).toBeInTheDocument();
  });

  it('يعرض displayName باسم العرض لملفات العائلتين Executed + Deposit', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: page([
        row({ documentId: 3, displayName: 'أحمد خالد الخطيب', borrowerName: undefined, borrowerFather: undefined, borrowerFamily: undefined, fileNumber: '77', fileType: 'الجهة العامة منفذ عليها' }),
      ]),
    });
    renderWithQueryClient(<Rotation />);

    const table = await screen.findByRole('table');
    expect(within(table).getByText('أحمد خالد الخطيب')).toBeInTheDocument();
    // الحقل النصي يُسمّى بالاسم المعروض وليس اسم مقترض غير موجود.
    expect(within(table).getByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' })).toBeInTheDocument();
  });

  it('يحفظ التغييرات فقط عبر PUT /documents/rotate ويظهر رسالة النجاح ويعيد التحميل', async () => {
    const user = userEvent.setup();
    (api.put as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<Rotation />);

    const input = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    await user.type(input, '600');

    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));

    expect(api.put).toHaveBeenCalledWith('/documents/rotate', {
      entries: [{ documentId: 1, baseNumber: '600' }],
    });
    expect(await screen.findByText('تم حفظ أرقام الأساس بنجاح')).toBeInTheDocument();
    expect(api.get).toHaveBeenCalledWith('/documents/rotate', {
      params: { page: 1, perPage: 20 },
      signal: expect.any(AbortSignal),
    });
  });

  it('يرسل الملفات المتغيّرة فقط ويستبعد الملفات التي لم تُعدّل', async () => {
    const user = userEvent.setup();
    (api.put as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<Rotation />);

    const first = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    const second = screen.getByRole('textbox', { name: 'رقم أساس سمير حسن علي' });
    await user.type(first, '700');
    // الملف الثاني يبقى فارغًا دون تعديل → لا يُرسل.
    expect(second).toHaveValue('');

    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));

    expect(api.put).toHaveBeenCalledWith('/documents/rotate', {
      entries: [{ documentId: 1, baseNumber: '700' }],
    });
  });

  it('يعطّل زر الحفظ عندما لا يوجد أي تغيير', async () => {
    renderWithQueryClient(<Rotation />);

    await screen.findByRole('table');
    expect(screen.getByRole('button', { name: 'حفظ أرقام الأساس' })).toBeDisabled();
  });

  it('يعرض رسالة خطأ من الخادم عند فشل الحفظ', async () => {
    const user = userEvent.setup();
    (api.put as ReturnType<typeof vi.fn>).mockRejectedValue(
      new Error('الملف غير مؤهل للتدوير'),
    );
    renderWithQueryClient(<Rotation />);

    const input = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    await user.clear(input);
    await user.type(input, '600');

    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));

    expect(await screen.findByText('الملف غير مؤهل للتدوير')).toBeInTheDocument();
  });

  it('يعرض رسالة عدم السماح لغير المحامي ولا يستدعي واجهة التدوير', async () => {
    useAuthMock.mockReturnValue({
      hasFullAccess: true,
      isHead: false,
      user: { role: 'manager' },
    });
    renderWithQueryClient(<Rotation />);

    expect(await screen.findByText('لا تملك صلاحية تنفيذ هذا الإجراء')).toBeInTheDocument();
    expect(api.get).not.toHaveBeenCalled();
  });

  it('يعرض حالة فارغة عندما لا توجد ملفات مؤهلة', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: page([], 1, 20),
    });
    renderWithQueryClient(<Rotation />);

    expect(await screen.findByText('لا توجد ملفات مؤهلة للتدوير')).toBeInTheDocument();
  });

  it('يتنقل بين الصفحات عبر أزرار السابق/التالي ويجلب كل صفحة بمعاملات الترحيل', async () => {
    const user = userEvent.setup();
    (api.get as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({
        data: { ...page([row({ documentId: 1 })], 1, 1), totalCount: 2, totalPages: 2 },
      })
      .mockResolvedValueOnce({
        data: { ...page([row({ documentId: 2 })], 2, 1), totalCount: 2, totalPages: 2 },
      });

    renderWithQueryClient(<Rotation />);

    expect(await screen.findByText('أحمد خالد الخطيب')).toBeInTheDocument();
    expect(screen.getByText(/صفحة 1 من 2 \(2 نتيجة\)/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect(api.get).toHaveBeenLastCalledWith('/documents/rotate', {
      params: { page: 2, perPage: 20 },
      signal: expect.any(AbortSignal),
    });
    expect(await screen.findByText(/صفحة 2 من 2 \(2 نتيجة\)/)).toBeInTheDocument();

    const callsBeforeBack = (api.get as ReturnType<typeof vi.fn>).mock.calls.length;
    await user.click(screen.getByRole('button', { name: 'السابق' }));

    // العودة إلى صفحة مخزَّنة تُخدَم فورًا بلا طلب مكرر (مكسب الانتقال للمخزَّن).
    expect(await screen.findByText(/صفحة 1 من 2 \(2 نتيجة\)/)).toBeInTheDocument();
    expect((api.get as ReturnType<typeof vi.fn>).mock.calls.length).toBe(callsBeforeBack);
  });
});

describe('Rotation — عقد P6-01g/13 (TanStack Query)', () => {
  it('يحمل مفتاح الاستعلام رقم الصفحة', async () => {
    const { queryClient } = renderWithQueryClient(<Rotation />);

    await screen.findByRole('table');
    expect(queryClient.getQueryData(['documents', 'rotate', '', 1])).toBeTruthy();
  });

  it('لا يعرض «لا توجد ملفات مؤهلة» عند فشل التحميل ويعرض الخطأ وإعادة المحاولة', async () => {
    const user = userEvent.setup();
    (api.get as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('تعذر جلب الملفات'));
    renderWithQueryClient(<Rotation />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('تعذر جلب الملفات');
    expect(screen.queryByText('لا توجد ملفات مؤهلة للتدوير')).not.toBeInTheDocument();

    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: page([row({})]) });
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
  });

  it('يُبقي الصفوف المعروضة عند فشل إعادة الجلب الخلفية', async () => {
    const { queryClient } = renderWithQueryClient(<Rotation />);
    expect(await screen.findByRole('table')).toBeInTheDocument();

    (api.get as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('انقطع الاتصال'));
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['documents', 'rotate'] });
    });

    expect(await screen.findByText('انقطع الاتصال')).toBeInTheDocument();
    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد ملفات مؤهلة للتدوير')).not.toBeInTheDocument();
  });

  it('يحفظ الأرقام المكتوبة عند إعادة جلب خلفية بمحتوى مختلف لنفس الصفحة', async () => {
    const user = userEvent.setup();
    const { queryClient } = renderWithQueryClient(<Rotation />);
    const input = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    await user.type(input, '600');

    // إعادة جلب بنفس المعرّفات ومحتوى مختلف (تحديث بيانات) — لا تمحو ما كُتب.
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValueOnce({
      data: page([
        row({ court: 'ريف دمشق' }),
        row({ documentId: 2, court: 'حلب', borrowerName: 'سمير', borrowerFather: 'حسن', borrowerFamily: 'علي', fileNumber: '88', fileType: 'تنفيذ' }),
      ]),
    });
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['documents', 'rotate'] });
    });

    expect(await screen.findByText('ريف دمشق')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' })).toHaveValue('600');
  });

  it('فشل إعادة جلب الصفحة المعروضة يُعطّل زرّي الترقيم', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValueOnce({
      data: { ...page([row({})], 1, 20), totalCount: 60, totalPages: 3 },
    });
    const { queryClient } = renderWithQueryClient(<Rotation />);
    await screen.findByRole('table');

    (api.get as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('انقطع'));
    await act(async () => {
      await queryClient.refetchQueries({ queryKey: ['documents', 'rotate', '', 1], exact: true });
    });

    expect(await screen.findByText('انقطع')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'التالي' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'السابق' })).toBeDisabled();
  });

  it('نجاح الحفظ يُفرغ الحقول المكتوبة', async () => {
    const user = userEvent.setup();
    (api.put as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<Rotation />);
    const input = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    await user.type(input, '600');

    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));

    expect(await screen.findByText('تم حفظ أرقام الأساس بنجاح')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' })).toHaveValue('');
  });

  it('نجاح الحفظ بعد فشل يمسح رسالة الخطأ السابقة', async () => {
    const user = userEvent.setup();
    (api.put as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('تعذر الحفظ'));
    renderWithQueryClient(<Rotation />);
    const input = await screen.findByRole('textbox', { name: 'رقم أساس أحمد خالد الخطيب' });
    await user.type(input, '600');
    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));
    expect(await screen.findByText('تعذر الحفظ')).toBeInTheDocument();

    (api.put as ReturnType<typeof vi.fn>).mockResolvedValueOnce({ data: {} });
    await user.click(screen.getByRole('button', { name: 'حفظ أرقام الأساس' }));

    expect(await screen.findByText('تم حفظ أرقام الأساس بنجاح')).toBeInTheDocument();
    expect(screen.queryByText('تعذر الحفظ')).not.toBeInTheDocument();
  });

  it('يعطّل الترقيم أثناء الجلب ويُبقي الصفوف السابقة فلا يُطلب صفحة ثالثة', async () => {
    const user = userEvent.setup();
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValueOnce({
      data: { ...page([row({ documentId: 1 })], 1, 20), totalCount: 60, totalPages: 3 },
    });
    const { queryClient } = renderWithQueryClient(<Rotation />);
    await screen.findByRole('table');

    let resolvePage2: (value: unknown) => void = () => {};
    (api.get as ReturnType<typeof vi.fn>).mockImplementationOnce(
      () => new Promise((resolve) => { resolvePage2 = resolve; }),
    );
    await user.click(screen.getByRole('button', { name: 'التالي' }));
    await vi.waitFor(() =>
      expect(screen.getByRole('button', { name: 'التالي' })).toBeDisabled(),
    );
    // `keepPreviousData`: صفوف الصفحة الأولى تبقى معروضة أثناء جلب الثانية.
    expect(screen.getByText('أحمد خالد الخطيب')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect(
      (api.get as ReturnType<typeof vi.fn>).mock.calls.filter(
        ([, config]) => (config as { params?: { page?: number } })?.params?.page === 3,
      ),
    ).toHaveLength(0);

    await act(async () => {
      resolvePage2({
        data: { ...page([row({ documentId: 2 })], 2, 20), totalCount: 60, totalPages: 3 },
      });
    });
    expect(await screen.findByText(/صفحة 2 من 3/)).toBeInTheDocument();
    // مفتاح الصفحة الثانية في المخزَّن مستقل عن الأولى (لا خلط بيانات صفحات).
    expect(queryClient.getQueryData(['documents', 'rotate', '', 2])).toBeTruthy();
    expect(queryClient.getQueryData(['documents', 'rotate', '', 1])).toBeTruthy();
  });

  it('يُفلتر بصفة «مرمم» ويرسل generalEntitySide=restoration', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<Rotation />);
    await screen.findByRole('table');

    await user.selectOptions(screen.getByRole('combobox', { name: 'فلترة مرمم' }), 'مرمم');

    await waitFor(() => {
      const [url, config] = vi.mocked(api.get).mock.calls.at(-1) as [
        string,
        { params?: Record<string, unknown> },
      ];
      expect(url).toBe('/documents/rotate');
      expect(config.params?.generalEntitySide).toBe('restoration');
    });
  });

  it('يعرض شارة «مرمم» لصف ملف الترميم', async () => {
    (api.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: page([row({ documentId: 5, generalEntitySide: 'restoration' })]),
    });

    renderWithQueryClient(<Rotation />);

    const table = await screen.findByRole('table');
    expect(within(table).getByText('مرمم')).toBeInTheDocument();
  });
});
