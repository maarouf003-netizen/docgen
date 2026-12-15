import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import StatsPage from './StatsPage';
import { renderWithQueryClient } from '../test/queryClient';
import type { ManagerStatsDto, MonthlyStatDto } from '../types';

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
  api: { get: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

const STATS: ManagerStatsDto = {
  totalFiles: 10,
  circulating: 4,
  drafts: 2,
  deferred: 1,
  settledCount: 2,
  settledCollected: 0,
  settledCollectedAmounts: [],
  forcibleCount: 1,
  forcibleCollected: 0,
  forcibleCollectedAmounts: [],
  tradingAgainstCount: 0,
  executedAgainstCount: 0,
  executedAgainstAmount: 0,
  executedAgainstAmounts: [],
  depositTradingCount: 1,
  depositExecutedCount: 0,
  depositExecutedAmount: 0,
  depositExecutedAmounts: [],
  referredToStartCount: 0,
  totalAmounts: [],
  circulatingSplit: { bankingCount: 4, ordinaryCount: 0, bankingAmounts: [], ordinaryAmounts: [] },
  draftsSplit: { bankingCount: 2, ordinaryCount: 0, bankingAmounts: [], ordinaryAmounts: [] },
  deferredSplit: { bankingCount: 1, ordinaryCount: 0, bankingAmounts: [], ordinaryAmounts: [] },
  tradingAgainstAmounts: [],
  periodYear: 2026,
  periodQuarter: null,
  periodMonth: null,
  periodDateFallbackCount: 0,
  periodDateFromReceiptCount: 0,
  registeredFiles: 0,
  registeredAmounts: [],
  delegationExecutedCount: 0,
  executedTotal: 0,
  allFilesInPeriod: 0,
  inventoryFiles: 0,
  approximateStateCount: 0,
  approximatePeriod: false,
  unknownStatusCount: 0,
};

const PERIODS: MonthlyStatDto[] = [{ year: 2026, month: 8, count: 3 }];

beforeEach(() => {
  vi.clearAllMocks();
  useAuthMock.mockReturnValue({
    user: { id: 1, username: 'lawyer1', fullName: 'محامي', role: 'lawyer', branchId: 1 },
  });
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url === '/branches')
      return Promise.resolve({
        data: [
          { id: 1, name: 'الفرع الرئيسي - دمشق', code: 'DAM' },
          { id: 2, name: 'فرع حلب', code: 'ALP' },
        ],
      });
    if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
    if (url === '/stats/me') return Promise.resolve({ data: STATS });
    if (url === '/stats/manager') return Promise.resolve({ data: STATS });
    if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
    if (url === '/stats/trend') return Promise.resolve({ data: [] });
    return Promise.resolve({ data: {} });
  });
});

describe('StatsPage', () => {
  it('تعرض بطاقة البطل والدلتا من ندائي الفترة الحالية والسابقة', async () => {
    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByRole('heading', { name: 'الإحصائيات' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();

    const calls = () => vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/me');
    await waitFor(() => expect(calls().length).toBeGreaterThanOrEqual(2));
    const years = calls().map(([, config]) => (config as { params?: Record<string, unknown> })?.params?.year);
    expect(years).toContain(2026);
    expect(years).toContain(2025);
  });

  it('فشل قائمة الفروع لا يخفي الإحصاءات ويعرض تنبيهًا', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: 1 },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return Promise.reject({ message: 'تعذّر الفروع' });
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByText(/تعذّر تحميل قائمة الفروع/)).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
  });

  it('فشل الفترات لا يخفي الإحصاءات ويعرض تنبيهًا', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/stats/periods') return Promise.reject({ message: 'تعذّر الفترات' });
      if (url === '/stats/me') return Promise.resolve({ data: STATS });
      return Promise.resolve({ data: [] });
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByText(/تعذّر تحميل قائمة الفترات/)).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
  });

  it('تعرض لرئيس القسم إحصائيات فرعه بلا روابط تعمّق مع جدول المحامين', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 1, username: 'head1', fullName: 'رئيس', role: 'head', branchId: 1 },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers')
        return Promise.resolve({
          data: [
            {
              lawyerId: 1,
              lawyerName: 'محامي دمشق',
              totalCount: 3,
              points: [{ year: 2026, month: 8, count: 3, fromCreatedAtCount: 0 }],
            },
          ],
        });
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByLabelText('إحصائيات القسم')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    // بلا روابط تعمّق لرئيس القسم؛ ولا استئنافات عندما لا يعيدها الخادم.
    expect(screen.queryByRole('link', { name: 'عرض الملفات ←' })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'الاستئنافات' })).not.toBeInTheDocument();
    // جدول محامي الفرع حاضرة.
    expect(screen.getByRole('heading', { name: 'إحصائيات محامي الفرع' })).toBeInTheDocument();
    expect(await screen.findByText('محامي دمشق')).toBeInTheDocument();

    const urls = vi.mocked(api.get).mock.calls.map(([url]) => url);
    expect(urls).toContain('/stats/manager');
    expect(urls).toContain('/stats/manager/lawyers');
    expect(urls).not.toContain('/stats/me');
    // فرع الرئيس إجباري خلفيًا — لا وسيط `branchId` إطلاقًا.
    for (const [, config] of vi.mocked(api.get).mock.calls) {
      expect((config as { params?: Record<string, unknown> } | undefined)?.params?.branchId).toBeUndefined();
    }
    // مسار الدلتا السابق يعمل للرئيس (نداءان بسنتين مختلفتين).
    const mgrCalls = () => vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/manager');
    await waitFor(() => expect(mgrCalls().length).toBeGreaterThanOrEqual(2));
    const years = mgrCalls().map(([, c]) => (c as { params?: Record<string, unknown> })?.params?.year);
    expect(years).toContain(2026);
    expect(years).toContain(2025);
  });

  it('تعرض خطأ جدول المحامين للرئيس بدل عبارة «لا يوجد محامون» المضللة', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 1, username: 'head1', fullName: 'رئيس', role: 'head', branchId: 1 },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.reject(new Error('تعذّر جلب الجدول'));
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذّر جلب الجدول');
    await waitFor(() =>
      expect(screen.queryByText('لا يوجد محامون في هذا الفرع')).not.toBeInTheDocument(),
    );
  });

  it('الرئيس بلا فرع يرى رسالة تعيين الفرع وحده بلا أي طلب إحصائيات', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 1, username: 'head1', fullName: 'رئيس', role: 'head', branchId: null },
    });

    renderWithQueryClient(<StatsPage />);

    // رسالة واحدة فقط — القسم مخفي فلا تكديس مع خطأ شبكة.
    expect(await screen.findByText('لا يوجد فرع مرتبط بحسابك — تواصل مع المشرف لتعيين فرعك')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    const urls = vi.mocked(api.get).mock.calls.map(([url]) => url);
    expect(urls).not.toContain('/stats/periods');
    expect(urls).not.toContain('/stats/manager');
    expect(urls).not.toContain('/stats/manager/lawyers');
  });

  it('تعرض لرئيس الشعبة إحصائيات شعبته عبر /stats/manager (نطاقه إجباري خلفيًا)', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 6, username: 'sub1', fullName: 'رئيس شعبة', role: 'subhead', branchId: 1, sectionId: 3 },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByLabelText('إحصائيات الشعبة')).toBeInTheDocument();
    const urls = vi.mocked(api.get).mock.calls.map(([url]) => url);
    expect(urls).toContain('/stats/manager');
    expect(urls).not.toContain('/stats/me');
  });

  it('رئيس الشعبة برمز بلا شعبة يرى رسالة تعيين الفرع بلا أي طلب', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 6, username: 'sub1', fullName: 'رئيس شعبة', role: 'subhead', branchId: 1, sectionId: null },
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByText('لا يوجد فرع مرتبط بحسابك — تواصل مع المشرف لتعيين فرعك')).toBeInTheDocument();
    expect(vi.mocked(api.get).mock.calls).toHaveLength(0);
  });

  it('يعرض للمدير إحصاءات عامة مع منتقي الفرع بلا روابط تعمّق', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 1, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByRole('heading', { name: 'الإحصائيات' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'عرض الملفات ←' })).not.toBeInTheDocument();
    // بلا فرع مختار: رسالة اختيار الفرع بدل الجدول.
    expect(await screen.findByText('اختر فرعًا لعرض إحصائيات محامي الفرع')).toBeInTheDocument();

    const urls = vi.mocked(api.get).mock.calls.map(([url]) => url);
    expect(urls).toContain('/branches');
    expect(urls).toContain('/stats/periods');
    expect(urls).toContain('/stats/manager');
    expect(urls).not.toContain('/stats/me');
  });

  it('يعرض للمشرف إحصاءات المدير أيضًا', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 1, username: 'admin1', fullName: 'مشرف', role: 'admin', branchId: null },
    });

    renderWithQueryClient(<StatsPage />);

    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(vi.mocked(api.get).mock.calls.map(([url]) => url)).toContain('/stats/manager');
  });
});

describe('StatsPage — عقد P6-01g/14 (TanStack Query)', () => {
  it('يحمل مفتاح الفترات الفرع الفعلي ويُخزِّن النتائج بمفاتيح محمّلة بالفلتر', async () => {
    const { queryClient } = renderWithQueryClient(<StatsPage />);

    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(queryClient.getQueryData(['stats', 'periods', null])).toEqual(PERIODS);
    // المفتاح يحمل نوع الفترة/السنة/الشهر/الربع والفرع الفعلي (null لغير المدير).
    const statsKeys = queryClient
      .getQueryCache()
      .findAll({ queryKey: ['stats', '/stats/me'] })
      .map((q) => q.queryKey);
    expect(statsKeys).toContainEqual(['stats', '/stats/me', 'yearly', 2026, null, null, null]);
  });

  it('يمرر AbortSignal إلى طلب الإحصاءات', async () => {
    renderWithQueryClient(<StatsPage />);

    await screen.findByRole('heading', { name: 'إجمالي الملفات' });
    const statsCall = vi.mocked(api.get).mock.calls.find(([url]) => url === '/stats/me');
    expect((statsCall?.[1] as { signal?: unknown } | undefined)?.signal).toBeInstanceOf(AbortSignal);
  });

  it('فشل إعادة الجلب الخلفية يُبقي الأرقام الأخيرة ويعرض تنبيهًا غير حاجب', async () => {
    let failStats = false;
    vi.mocked(api.get).mockImplementation((url: string) => {
      if (url === '/stats/me') {
        return failStats
          ? Promise.reject(new Error('انقطع الاتصال'))
          : Promise.resolve({ data: STATS });
      }
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      return Promise.resolve({ data: [] });
    });
    const { queryClient } = renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    // ننتظر نجاح استعلام السنة المختارة فعلًا (لا بديل فترة أولية) قبل إفشال إعادة الجلب.
    await waitFor(() =>
      expect(
        queryClient.getQueryData(['stats', '/stats/me', 'yearly', 2026, null, null, null]),
      ).toBeTruthy(),
    );

    failStats = true;
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['stats', '/stats/me'] });
    });

    expect(await screen.findByText(/انقطع الاتصال — تُعرض آخر أرقام ناجحة/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
  });

  it('اختيار فرع للمدير يحمل branchId في المفتاح والطلب ويستبدل الأرقام', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    const user = userEvent.setup();
    const { queryClient } = renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();

    await user.selectOptions(await screen.findByLabelText('الفرع'), '2');

    await waitFor(() => {
      const calls = vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/manager');
      expect(
        calls.some(([, config]) => (config as { params?: { branchId?: number } })?.params?.branchId === 2),
      ).toBe(true);
    });
    expect(
      queryClient.getQueryData(['stats', '/stats/manager', 'yearly', 2026, null, null, 2]),
    ).toBeTruthy();
    // الفرع يصل في طلب الفترات وطلب جدول المحامين أيضًا (لا في المفتاح وحده).
    const periodsCalls = vi
      .mocked(api.get)
      .mock.calls.filter(([url]) => url === '/stats/periods');
    expect(
      periodsCalls.some(
        ([, config]) => (config as { params?: { branchId?: number } })?.params?.branchId === 2,
      ),
    ).toBe(true);
    await waitFor(() => {
      const lawyerCalls = vi
        .mocked(api.get)
        .mock.calls.filter(([url]) => url === '/stats/manager/lawyers');
      expect(
        lawyerCalls.some(
          ([, config]) => (config as { params?: { branchId?: number } })?.params?.branchId === 2,
        ),
      ).toBe(true);
    });
  });

  it('تبديل الفرع لا يدّعي غياب الفترات ولا يُطلق إحصاءات بلا سنة', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    const user = userEvent.setup();
    const { queryClient } = renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    await waitFor(() =>
      expect(
        queryClient.getQueryData(['stats', '/stats/manager', 'yearly', 2026, null, null, null]),
      ).toBeTruthy(),
    );

    const callsBefore = vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/manager');
    // فترات الفرع الجديد معلّقة: تُبقى فترات الفرع السابق (placeholder) فلا يُطلق
    // طلب إحصاءات بلا سنة ولا يُدّعى غياب الفترات.
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/stats/periods') return new Promise(() => {});
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      return Promise.resolve({ data: [] });
    });
    await user.selectOptions(screen.getByLabelText('الفرع'), '2');

    const callsAfter = vi
      .mocked(api.get)
      .mock.calls.filter(([url]) => url === '/stats/manager')
      .slice(callsBefore.length);
    expect(
      callsAfter.some(([, config]) => (config as { params?: { year?: number } })?.params?.year == null),
    ).toBe(false);
    expect(screen.queryByText(/لا توجد فترات مسجلة/)).not.toBeInTheDocument();
  });
});

describe('StatsPage — الإحصاءات الجديدة والرسم الزمني وجدول المحامين', () => {
  it('تطلب الرسم الزمني للمدير وتبدّل مقياسه', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    const user = userEvent.setup();
    const points = Array.from({ length: 12 }, (_, i) => ({ year: 2026, month: i + 1, count: i === 0 ? 2 : 0 }));
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return Promise.resolve({ data: [] });
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      if (url === '/stats/trend') return Promise.resolve({ data: points });
      return Promise.resolve({ data: {} });
    });

    const { queryClient } = renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إحصائية نهاية الفترة' })).toBeInTheDocument();
    expect(await screen.findByRole('img', { name: /الرسم الزمني لمقياس «مسجلة»/ })).toBeInTheDocument();

    const trendCalls = () =>
      vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/trend');
    await waitFor(() =>
      expect(
        trendCalls().some(
          ([, config]) =>
            (config as { params?: { metric?: string; year?: number } })?.params?.metric === 'registered' &&
            (config as { params?: { year?: number } })?.params?.year === 2026,
        ),
      ).toBe(true),
    );

    await user.click(screen.getByRole('button', { name: 'منفذة' }));
    await waitFor(() =>
      expect(
        trendCalls().some(
          ([, config]) =>
            (config as { params?: { metric?: string } })?.params?.metric === 'executed',
        ),
      ).toBe(true),
    );
    expect(queryClient.getQueryData(['stats', 'trend', 'executed', 2026, null])).toEqual(points);
  });

  it('المحامي لا يطلب /stats/trend (نقطة غير متاحة لدوره)', async () => {
    renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    const urls = vi.mocked(api.get).mock.calls.map(([url]) => url);
    expect(urls).not.toContain('/stats/trend');
  });

  it('فشل الرسم الزمني لا يخفي إحصاءات الفترة ويعرض خطأً واضحًا', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return Promise.resolve({ data: [] });
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager') return Promise.resolve({ data: STATS });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      if (url === '/stats/trend') return Promise.reject({ message: 'تعذّر الرسم الزمني' });
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(await screen.findByRole('alert')).toHaveTextContent('تعذّر الرسم الزمني');
  });

  it('اختيار مقياس جدول المحامين يرسل metric إلى /stats/manager/lawyers ويحدّث المفتاح', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    const user = userEvent.setup();
    const { queryClient } = renderWithQueryClient(<StatsPage />);
    expect(await screen.findByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();

    await user.selectOptions(await screen.findByLabelText('الفرع'), '1');
    await waitFor(() => {
      const calls = vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/manager/lawyers');
      expect(
        calls.some(([, config]) => (config as { params?: { metric?: string } })?.params?.metric === 'all'),
      ).toBe(true);
    });

    await user.selectOptions(await screen.findByLabelText('المقياس'), 'executed');
    await waitFor(() => {
      const calls = vi.mocked(api.get).mock.calls.filter(([url]) => url === '/stats/manager/lawyers');
      expect(
        calls.some(
          ([, config]) =>
            (config as { params?: { metric?: string } })?.params?.metric === 'executed' &&
            (config as { params?: { branchId?: number } })?.params?.branchId === 1,
        ),
      ).toBe(true);
    });
    expect(
      queryClient
        .getQueryCache()
        .findAll({ queryKey: ['stats', 'manager', 'lawyers'] })
        .some((q) => q.queryKey.includes('executed')),
    ).toBe(true);
  });

  it('يعرض بطاقة الاستئنافات للمدير عند احتواء الاستجابة عليها بقيمة مشطوب غير صفرية', async () => {
    useAuthMock.mockReturnValue({
      user: { id: 9, username: 'manager1', fullName: 'مدير', role: 'manager', branchId: null },
    });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/branches') return Promise.resolve({ data: [] });
      if (url === '/stats/periods') return Promise.resolve({ data: PERIODS });
      if (url === '/stats/manager')
        return Promise.resolve({
          data: {
            ...STATS,
            appeals: {
              pendingCount: 1,
              decidedInFavor: 1,
              decidedAgainst: 1,
              struckOffCount: 2,
            },
          },
        });
      if (url === '/stats/manager/lawyers') return Promise.resolve({ data: [] });
      if (url === '/stats/trend') return Promise.resolve({ data: [] });
      return Promise.resolve({ data: {} });
    });

    renderWithQueryClient(<StatsPage />);
    const heading = await screen.findByRole('heading', { name: 'الاستئنافات' });
    const card = heading.closest('article') as HTMLElement;
    expect(within(card).getByText('5')).toBeInTheDocument(); // 1+1+1+2
    const struck = within(card).getByText('مشطوب').parentElement as HTMLElement;
    expect(within(struck).getByText('2')).toBeInTheDocument();
  });
});
