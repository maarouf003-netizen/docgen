import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, act } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import EntityChangeLog from './EntityChangeLog';
import { renderWithQueryClient } from '../test/queryClient';

// العقد المصدَر `‎{message}‎`: الدالة الحقيقية (لا محاكاة) — أي كسر في
// `getApiErrorMessage` يكسر هذا الملف، وهذا مقصود (حارس العقد من جهة العرض).
vi.mock('../api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/client')>();
  return { ...actual, api: { get: vi.fn() } };
});
vi.mock('../utils/dates', () => ({ formatDateTime: (v: string) => v }));

import { api } from '../api/client';

const mockGet = api.get as unknown as ReturnType<typeof vi.fn>;

function row(overrides: Record<string, unknown> = {}) {
  return {
    id: 1,
    entryId: 10,
    groupId: 20,
    actionKind: 'move',
    actionKindLabel: 'نقل قيد',
    decreeKind: 'قرار',
    decreeNumber: '7',
    decreeDate: '2026-08-01',
    summaryAr: 'تم نقل قيد من «جهة أ» إلى «جهة ب» بموجب قرار رقم 7',
    summaryDegraded: false,
    actorUserId: 3,
    actorName: 'رئيس قسم دمشق',
    createdAtUtc: '2026-08-01T10:00:00Z',
    governorate: 'دمشق',
    canonicalName: 'جهة ب',
    ...overrides,
  };
}

function mockRows(items: unknown[]) {
  mockGet.mockResolvedValue({ data: { items, page: 1, perPage: 20, totalCount: items.length } });
}

function renderPage() {
  return renderWithQueryClient(
    <MemoryRouter>
      <EntityChangeLog />
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('EntityChangeLog', () => {
  it('يعرض العنوان وزر التصدير', async () => {
    mockRows([]);
    renderPage();
    expect(await screen.findByText('سجل تغييرات الجهات')).toBeInTheDocument();
    expect(screen.getByLabelText('تصدير سجل التغييرات إلى Excel')).toBeInTheDocument();
  });

  it('يعرض الملخص العربي والتسمية من الخادم لا JSON خاما', async () => {
    mockRows([row()]);
    renderPage();

    const summaries = await screen.findAllByText('تم نقل قيد من «جهة أ» إلى «جهة ب» بموجب قرار رقم 7');
    expect(summaries.length).toBeGreaterThan(0);
    expect(screen.getAllByText('نقل قيد').length).toBeGreaterThan(0);
    expect(screen.queryByText(/{/)).not.toBeInTheDocument();
  });

  it('اسم المستخدم يرسل نصا كما هو بعد التأجيل', async () => {
    const user = userEvent.setup();
    mockRows([]);
    renderPage();
    await screen.findByText('سجل تغييرات الجهات');

    await user.type(screen.getByLabelText('المستخدم'), 'محمد');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));
    const lastUrl = mockGet.mock.calls.at(-1)?.[0] as string | undefined;
    expect(lastUrl).toBeDefined();
    expect(new URLSearchParams(lastUrl!.split('?')[1]).get('actorUserId')).toBe('محمد');
  }, 8000);

  it('المدخل الرقمي (بأرقام عربية أيضا) يرسل مطبعا بعد التأجيل', async () => {
    const user = userEvent.setup();
    mockRows([]);
    renderPage();
    await screen.findByText('سجل تغييرات الجهات');

    await user.type(screen.getByLabelText('المستخدم'), '١٢٣');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));
    const lastUrl = mockGet.mock.calls.at(-1)?.[0] as string | undefined;
    expect(lastUrl).toBeDefined();
    expect(lastUrl).toContain('actorUserId=123');
  }, 8000);

  it('رسالة الخادم العربية تظهر كما هي لا كخطأ عام', async () => {
    mockGet.mockRejectedValue({
      isAxiosError: true,
      response: { status: 400, data: { message: 'تعذر تحميل السجل — حاول مرة أخرى' } },
    });
    renderPage();

    expect(await screen.findByText('تعذر تحميل السجل — حاول مرة أخرى')).toBeInTheDocument();
    expect(screen.queryByText('حدث خطأ غير متوقع')).not.toBeInTheDocument();
  });

  it('يعرض شارة «ملخص منقوص» للسطر الموسوم فقط (جدول المكتبي وبطاقة الجوال)', async () => {
    mockRows([row({ id: 1, summaryDegraded: true }), row({ id: 2 })]);
    renderPage();

    // الشارة في التخطيطين معًا (جدول `md:block` وبطاقات `md:hidden`) — موسوم واحد × تخطيطين.
    expect(await screen.findAllByText('ملخص منقوص')).toHaveLength(2);
  });

  it('لا يعرض أي شارة تدهور بلا وسم', async () => {
    mockRows([row()]);
    renderPage();

    await screen.findAllByText('تم نقل قيد من «جهة أ» إلى «جهة ب» بموجب قرار رقم 7');
    expect(screen.queryByText('ملخص منقوص')).not.toBeInTheDocument();
  });

  it('فلتر المستخدم باسم لا يطابق يوضح أن الفراغ قد يعني عدم المطابقة', async () => {
    const user = userEvent.setup();
    mockRows([]);
    renderPage();
    await screen.findByText('سجل تغييرات الجهات');

    await user.type(screen.getByLabelText('المستخدم'), 'أحمد');
    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));

    // التلميح في التخطيطين معًا (جدول `md:block` وبطاقات `md:hidden`) — بصياغة محايدة
    // لا تذكر الرموز تحديدًا لأنها تظهر لأي نص فلتر غير فارغ.
    expect(await screen.findAllByText(/قد لا يطابق الاسم أو المعرّف أي سجل/)).toHaveLength(2);
  }, 8000);

  it('فلتر المحافظة يدخل مفتاح الاستعلام ويُطلب فعليًا', async () => {
    const user = userEvent.setup();
    mockGet.mockImplementation((url: string) => {
      const hasGovernorate = String(url).includes('governorate=');
      return Promise.resolve({
        data: {
          items: [row({ id: hasGovernorate ? 2 : 1, canonicalName: hasGovernorate ? 'جهة حلب' : 'جهة دمشق' })],
          page: 1,
          perPage: 20,
          totalCount: 1,
        },
      });
    });
    renderPage();
    await screen.findAllByText('جهة دمشق');

    await user.type(screen.getByLabelText('المحافظة'), 'حلب');
    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));

    expect(await screen.findAllByText('جهة حلب')).not.toHaveLength(0);
    expect(
      mockGet.mock.calls.some(([url]) => String(url).includes('governorate=')),
    ).toBe(true);
  }, 8000);

  it('أثناء تحميل فلتر جديد لا يدّعي «لا توجد سجلات» ولا يعرض إجماليًا صفريًا', async () => {
    const user = userEvent.setup();
    let resolveSecond!: (value: unknown) => void;
    const second = new Promise((resolve) => {
      resolveSecond = resolve;
    });
    let calls = 0;
    mockGet.mockImplementation(() => {
      calls += 1;
      if (calls === 1)
        return Promise.resolve({ data: { items: [], page: 1, perPage: 20, totalCount: 0 } });
      return second;
    });
    renderPage();
    await screen.findByText('سجل تغييرات الجهات');

    await user.type(screen.getByLabelText('المحافظة'), 'دمشق');
    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));

    expect(screen.getByText('جارِ تحميل السجل…')).toBeInTheDocument();
    expect(screen.queryByText(/لا توجد سجلات/)).not.toBeInTheDocument();
    expect(screen.getByText('إجمالي السجلات: —')).toBeInTheDocument();

    await act(async () => {
      resolveSecond({ data: { items: [row()], page: 1, perPage: 20, totalCount: 1 } });
    });
    expect((await screen.findAllByText('جهة ب')).length).toBeGreaterThan(0);
  }, 8000);

  it('زر التالي يطلب الصفحة الثانية ويعرض صفوفها', async () => {
    const user = userEvent.setup();
    mockGet.mockImplementation((url: string) => {
      const page = Number(new URLSearchParams(String(url).split('?')[1] ?? '').get('page') ?? '1');
      return Promise.resolve({
        data: {
          items: [row({ id: page, canonicalName: page === 2 ? 'جهة الصفحة الثانية' : 'جهة الصفحة الأولى' })],
          page,
          perPage: 20,
          totalCount: 25,
        },
      });
    });
    renderPage();
    await screen.findAllByText('جهة الصفحة الأولى');

    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect((await screen.findAllByText('جهة الصفحة الثانية')).length).toBeGreaterThan(0);
    expect(
      mockGet.mock.calls.some(([url]) => new URLSearchParams(String(url).split('?')[1] ?? '').get('page') === '2'),
    ).toBe(true);
  });
});
