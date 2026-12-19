import { describe, expect, it, vi, beforeEach } from 'vitest';
import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import AppealsList from './AppealsList';
import { makeDocument } from '../test/factories';
import { renderWithQueryClient } from '../test/queryClient';
import { stubMobile } from '../test/stubMobile';
import type { AppealDto } from '../types';

const { apiMock, errorMessageMock, authMock } = vi.hoisted(() => ({
  apiMock: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
  errorMessageMock: vi.fn(() => 'خطأ'),
  authMock: vi.fn(),
}));

vi.mock('../api/client', () => ({ api: apiMock, getApiErrorMessage: errorMessageMock }));
vi.mock('../auth/useAuth', () => ({ useAuth: () => authMock() }));

vi.mock('react-router-dom', async (importOriginal) => {
  const original = await importOriginal<typeof import('react-router-dom')>();
  return { ...original, Link: ({ to, children, ...rest }: any) => <a href={to} {...rest}>{children}</a> };
});

function makeAppeal(overrides: Partial<AppealDto> = {}): AppealDto {
  const doc = makeDocument();
  return {
    id: 1,
    documentId: doc.id,
    documentLabel: 'أحمد خالد الخطيب',
    fileNumber: doc.fileNumber,
    fileType: doc.fileType,
    fileYear: doc.fileYear,
    court: doc.court,
    direction: 'appellants',
    directionLabel: 'مستأنِفين',
    status: 'pending',
    statusLabel: 'منظور',
    appellants: [{ kind: 'applicant-entity', partyId: 1, name: 'المؤسسة العامة للكهرباء' }],
    appellees: [
      { kind: 'borrower', partyId: 9, name: 'أحمد خالد الخطيب' },
      { kind: 'guarantor', partyId: 10, name: 'كفيل آخر' },
    ],
    appealedDecisionText: 'نص القرار',
    appealedDecisionSummary: 'ملخص القرار المستأنف',
    needsRotation: false,
    partiesDegraded: false,
    createdAt: '2026-08-01T00:00:00Z',
    createdById: 55,
    ...overrides,
  };
}

function setup(role: 'lawyer' | 'head' | 'manager', userId = 7) {
  authMock.mockReturnValue({ user: { id: userId, role } });
}

beforeEach(() => {
  stubMobile(false);
  vi.clearAllMocks();
  errorMessageMock.mockReturnValue('خطأ في الخادم');
  apiMock.get.mockResolvedValue({ data: { items: [], totalCount: 0, totalPages: 1 } });
});

describe('AppealsList', () => {
  it('يعرض الأعمدة المعتمدة والشارات والنتيجة الملونة للمدير', async () => {
    setup('manager');
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [
          makeAppeal(),
          makeAppeal({ id: 2, status: 'decided', outcome: 'against', outcomeLabel: 'للضد', decisionNumber: 'قرار-9' }),
        ],
        totalCount: 2,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    expect(await screen.findByRole('table')).toBeInTheDocument();
    for (const header of ['الأساس والنوع', 'المستأنف', 'المستأنف عليهم', 'الحسم', 'نتيجة الاستئناف', 'المحامي المختص']) {
      expect(screen.getByRole('columnheader', { name: header })).toBeInTheDocument();
    }
    // الأعمدة المحذوفة بالدمج (C2): لا «نوع الاستئناف» ولا «تاريخ قرار الحسم» ولا «إجراءات» مستقلة.
    for (const gone of ['نوع الاستئناف', 'تاريخ قرار الحسم', 'إجراءات']) {
      expect(screen.queryByRole('columnheader', { name: gone })).not.toBeInTheDocument();
    }
    // صف الإجراءات: خلية واحدة بعرض الجدول (9 + عمود المحامي المختص للمدير).
    const spanned = document.querySelectorAll('td[colspan]');
    expect(spanned).toHaveLength(2);
    expect(spanned[0].getAttribute('colspan')).toBe('10');
    expect(screen.getAllByText('منظور').length).toBeGreaterThan(0);
    expect(screen.getByText('للضد')).toHaveClass('text-danger-700');
    expect(screen.getByText('قرار-9')).toBeInTheDocument();
    // الاسم الأول فقط للمستأنف عليهم (باسمه الأول دون بقية الأسماء).
    expect(screen.getAllByText('أحمد خالد الخطيب').length).toBeGreaterThan(0);
    expect(screen.queryByText('كفيل آخر')).not.toBeInTheDocument();
  });

  it('يخفي عمود المحامي المختص عن المحامي ويعرض أزرار المتابع فقط له', async () => {
    setup('lawyer', 7);
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ assignedLawyerId: 7 })], totalCount: 1, totalPages: 1 },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(screen.queryByRole('columnheader', { name: 'المحامي المختص' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'حسم' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'مشطوب' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'تعديل القيد' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /إسناد لمحام/ })).not.toBeInTheDocument();
  });

  it('يرسل معاملات البحث والحالة في الطلب', async () => {
    setup('lawyer');
    const user = userEvent.setup();
    renderWithQueryClient(<AppealsList />);

    // الفلتر الابتدائي منظور: أول طلب يحمل status=pending دون تدخل المستخدم.
    await vi.waitFor(() => {
      expect(apiMock.get).toHaveBeenCalled();
    });
    expect(apiMock.get.mock.calls[0]?.[0]).toBe('/appeals');
    expect(apiMock.get.mock.calls[0]?.[1]?.params).toMatchObject({ status: 'pending' });

    await user.type(await screen.findByLabelText(/بحث في الاستئنافات/), 'المؤسسة');
    await user.selectOptions(await screen.findByLabelText(/فلتر الحالة/), 'pending');

    await vi.waitFor(() => {
      const last = apiMock.get.mock.calls.at(-1);
      expect(last?.[0]).toBe('/appeals');
      expect(last?.[1]?.params).toMatchObject({ q: 'المؤسسة', status: 'pending', perPage: 20 });
    });
  });

  it('يفتح نافذة الإسناد لرئيس القسم ويُرسل للمحامي المختار', async () => {
    setup('head', 99);
    apiMock.get.mockImplementation((url: string) => {
      if (url === '/users/lawyers') return Promise.resolve({ data: [{ id: 3, fullName: 'محامي فرع', isActive: true }] });
      if (url === '/appeals')
        return Promise.resolve({ data: { items: [{ ...makeAppeal(), assignedLawyerId: undefined } as unknown as AppealDto], totalCount: 1, totalPages: 1 } });
      return Promise.resolve({ data: {} });
    });
    apiMock.post.mockResolvedValueOnce({ data: { ...makeAppeal(), assignedLawyerId: 3, assignedLawyerName: 'محامي فرع' } });
    const user = userEvent.setup();
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'إسناد لمحامٍ' }));

    const dialog = await screen.findByRole('dialog', { name: /إسناد الاستئناف لمحام/ });
    await user.selectOptions(within(dialog).getByLabelText(/المحامي المختص للمتابعة/), '3');
    await user.click(within(dialog).getByRole('button', { name: 'إسناد' }));

    await vi.waitFor(() => {
      expect(apiMock.post).toHaveBeenCalledWith('/appeals/1/assign', { assignedLawyerId: 3 });
    });
  });

  it('زر التدوير للمسند المنظور عند غياب رقم السنة الحالية فقط، والرقم يفتح السجل دائمًا', async () => {
    setup('lawyer', 7);
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [
          makeAppeal({ id: 1, assignedLawyerId: 7, needsRotation: true, currentBaseNumber: '100/2025' }),
          makeAppeal({ id: 2, assignedLawyerId: 7, needsRotation: false, currentBaseNumber: '200/2026' }),
          // المنشئ غير المسند: لا زر تدوير.
          makeAppeal({ id: 3, assignedLawyerId: 9, createdById: 7 }),
          // المحسوم المسند: لا زر تدوير.
          makeAppeal({ id: 4, assignedLawyerId: 7, status: 'decided' }),
        ],
        totalCount: 4,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    // زر تدوير واحد فقط لصاحب الحاجة (أحمر).
    const rotationButtons = screen.getAllByRole('button', { name: /تدوير رقم الأساس الاستئنافي/ });
    expect(rotationButtons).toHaveLength(1);
    expect(rotationButtons[0]).toHaveClass('text-danger-700');
    // الرقمان لصاحبي الهوية الحالية/السابقة يفتحان السجل للقراءة والتصحيح.
    expect(screen.getAllByRole('button', { name: /فتح سجل الأرقام/ })).toHaveLength(2);
  });

  it('رقم الأساس يفتح السجل للمسند له حتى بعد الحسم (قراءة وتصحيح)', async () => {
    setup('lawyer', 7);
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [
          makeAppeal({ id: 4, assignedLawyerId: 7, status: 'decided', currentBaseNumber: '200/2026' }),
        ],
        totalCount: 1,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(screen.getByRole('button', { name: /فتح سجل الأرقام/ })).toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: /تدوير رقم الأساس الاستئنافي/ }),
    ).not.toBeInTheDocument();
  });

  it('على الجوال: رقم الأساس في البطاقة يفتح السجل (هدف لمس)', async () => {
    stubMobile(true);
    setup('lawyer', 7);
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [makeAppeal({ id: 1, assignedLawyerId: 7, currentBaseNumber: '200/2026' })],
        totalCount: 1,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    const link = await screen.findByRole('button', { name: /فتح سجل الأرقام/ });
    expect(link).toBeInTheDocument();
    expect(link.className).toContain('min-h-11');
  });

  it('يعرض «تعديل القيد» لاستئناف «مستأنف علينا» للمسند مثل «مستأنفين»', async () => {
    setup('lawyer', 7);
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [makeAppeal({ id: 1, direction: 'against-us', assignedLawyerId: 7 })],
        totalCount: 1,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(screen.getByRole('button', { name: 'تعديل القيد' })).toBeInTheDocument();
  });

  it('يخفي زر النقل لرئيس القسم عن الاستئناف المحسوم بدل تعطيله', async () => {
    setup('head', 99);
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ status: 'decided', assignedLawyerId: 7 })], totalCount: 1, totalPages: 1 },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(screen.queryByRole('button', { name: 'نقل المحامي' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'إسناد لمحامٍ' })).not.toBeInTheDocument();
  });

  it('يعرض شارة «بيانات أطراف تالفة» للموسوم فقط', async () => {
    setup('manager');
    apiMock.get.mockResolvedValueOnce({
      data: {
        items: [
          makeAppeal({ id: 1, partiesDegraded: true }),
          makeAppeal({ id: 2, partiesDegraded: false }),
        ],
        totalCount: 2,
        totalPages: 1,
      },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(screen.getAllByText('بيانات أطراف تالفة')).toHaveLength(1);
  });
});

describe('AppealsList — عقد P6-01g/12 (TanStack Query)', () => {
  it('يمرر AbortSignal إلى api.get للإلغاء عند تبديل المفتاح', async () => {
    setup('manager');
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 1, totalPages: 1 },
    });
    renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    const config = apiMock.get.mock.calls.find(([url]) => url === '/appeals')?.[1];
    expect(config?.signal).toBeInstanceOf(AbortSignal);
  });

  it('لا يعرض «لا توجد استئنافات» أثناء التحميل الأولي المعلّق', async () => {
    setup('manager');
    apiMock.get.mockImplementationOnce(() => new Promise(() => {}));
    renderWithQueryClient(<AppealsList />);
    await act(async () => {});

    expect(screen.queryByText('لا توجد استئنافات مطابقة.')).not.toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('فشل فلتر جديد يحجب بخطأ صريح ولا يعرض «لا توجد» ولا صفوفًا قديمة', async () => {
    setup('manager');
    const user = userEvent.setup();
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 1, totalPages: 1 },
    });
    apiMock.get.mockRejectedValueOnce(new Error('down'));
    renderWithQueryClient(<AppealsList />);
    await screen.findByRole('table');

    await user.selectOptions(screen.getByLabelText(/فلتر الحالة/), '');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('خطأ في الخادم');
    expect(screen.queryByText('لا توجد استئنافات مطابقة.')).not.toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('يحمل مفتاح الاستعلام كل الفلاتر والصفحة', async () => {
    setup('manager');
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 1, totalPages: 1 },
    });
    const { queryClient } = renderWithQueryClient(<AppealsList />);

    await screen.findByRole('table');
    expect(queryClient.getQueryData(['appeals', 'list', '', 'pending', 1])).toBeTruthy();
  });

  it('يبقي الصفوف السابقة أثناء جلب فلتر جديد ثم يفرّغ عند نتيجة فارغة', async () => {
    setup('manager');
    const user = userEvent.setup();
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 1, totalPages: 1 },
    });
    renderWithQueryClient(<AppealsList />);
    await screen.findByRole('table');

    let resolveNext: (value: unknown) => void = () => {};
    apiMock.get.mockImplementationOnce(
      () => new Promise((resolve) => { resolveNext = resolve; }),
    );
    await user.selectOptions(screen.getByLabelText(/فلتر الحالة/), '');

    // أثناء تعليق الطلب: الجدول السابق قائم ولا ادعاء فراغ كاذب.
    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد استئنافات مطابقة.')).not.toBeInTheDocument();

    await act(async () => {
      resolveNext({ data: { items: [], totalCount: 0, totalPages: 1 } });
    });
    expect(await screen.findByText('لا توجد استئنافات مطابقة.')).toBeInTheDocument();
  });

  it('لا يعرض «لا توجد استئنافات» عند فشل التحميل الأول ويعرض الخطأ وإعادة المحاولة', async () => {
    setup('manager');
    errorMessageMock.mockReturnValue('تعذر الاتصال بالخادم');
    apiMock.get.mockRejectedValueOnce(new Error('boom'));
    renderWithQueryClient(<AppealsList />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('تعذر الاتصال بالخادم');
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeInTheDocument();
    expect(screen.queryByText('لا توجد استئنافات مطابقة.')).not.toBeInTheDocument();
  });

  it('يُبقي آخر الصفوف الناجحة عند فشل إعادة الجلب ويعرض تنبيهًا غير حاجب', async () => {
    setup('manager');
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 1, totalPages: 1 },
    });
    const { queryClient } = renderWithQueryClient(<AppealsList />);
    await screen.findByRole('table');

    apiMock.get.mockRejectedValueOnce(new Error('down'));
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
    });

    expect(await screen.findByText(/تُعرض آخر نتائج ناجحة/)).toBeInTheDocument();
    // تنبيه واحد غير حاجب فقط — لا شريط حجب مكرر فوق بيانات صحيحة.
    expect(screen.getAllByRole('alert')).toHaveLength(1);
    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد استئنافات مطابقة.')).not.toBeInTheDocument();
  });

  it('يعطّل زرّي الترقيم أثناء الجلب فلا يُطلب صفحة ثالثة بنقر مزدوج', async () => {
    setup('manager');
    const user = userEvent.setup();
    apiMock.get.mockResolvedValueOnce({
      data: { items: [makeAppeal({ id: 1 })], totalCount: 60, totalPages: 3 },
    });
    renderWithQueryClient(<AppealsList />);
    await screen.findByRole('table');

    let resolvePage2: (value: unknown) => void = () => {};
    apiMock.get.mockImplementationOnce(
      () => new Promise((resolve) => { resolvePage2 = resolve; }),
    );
    await user.click(screen.getByRole('button', { name: 'التالي' }));
    // الصفحة 2 ليست الأخيرة (3)، فالتعطيل هنا سببه الجلب وحده — والزران معًا.
    await vi.waitFor(() =>
      expect(screen.getByRole('button', { name: 'التالي' })).toBeDisabled(),
    );
    expect(screen.getByRole('button', { name: 'السابق' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect(
      apiMock.get.mock.calls.filter(([, config]) => config?.params?.page === 3),
    ).toHaveLength(0);

    await act(async () => {
      resolvePage2({ data: { items: [makeAppeal({ id: 2 })], totalCount: 60, totalPages: 3 } });
    });
    expect(await screen.findByText(/صفحة 2 من 3/)).toBeInTheDocument();
  });
});
