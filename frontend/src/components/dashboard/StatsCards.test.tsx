import { describe, it, expect, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StatsCards } from './StatsCards';
import type { ManagerStatsDto } from '../../types';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => <a href={to}>{children}</a>,
}));

function makeStats(overrides: Partial<ManagerStatsDto> = {}): ManagerStatsDto {
  const split = { bankingCount: 0, ordinaryCount: 0, bankingAmounts: [], ordinaryAmounts: [] };
  const side = { count: 0, amounts: [] };
  return {
    totalFiles: 6,
    circulating: 3,
    drafts: 1,
    deferred: 1,
    circulatingSplit: split,
    circulatingSideSplit: {
      applicant: side,
      restoration: side,
      intervener: side,
      executed: side,
      deposit: side,
    },
    draftsSplit: split,
    deferredSplit: split,
    totalAmounts: [],
    tradingAgainstAmounts: [],
    settledCount: 1,
    settledCollected: 0,
    settledCollectedAmounts: [],
    forcibleCount: 0,
    forcibleCollected: 0,
    forcibleCollectedAmounts: [],
    tradingAgainstCount: 0,
    executedAgainstCount: 0,
    executedAgainstAmount: 0,
    executedAgainstAmounts: [],
    depositTradingCount: 0,
    depositTradingAmounts: [],
    depositExecutedCount: 0,
    depositExecutedAmount: 0,
    depositExecutedAmounts: [],
    referredToStartCount: 0,
    periodYear: 2026,
    periodQuarter: null,
    periodMonth: null,
    periodDateFallbackCount: 0,
    periodDateFromReceiptCount: 0,
    registeredFiles: 0,
    registeredAmounts: [],
    delegationExecutedCount: 0,
    executedTotal: 1,
    allFilesInPeriod: 0,
    inventoryFiles: 0,
    approximateStateCount: 0,
    approximatePeriod: false,
    unknownStatusCount: 0,
    ...overrides,
  };
}

describe('StatsCards — إحصائية نهاية الفترة وحركة الملفات', () => {
  it('يعرض البطل والنص الإلزامي والمعادلة والبطاقات الأساسية', () => {
    render(<StatsCards stats={makeStats()} prevStats={null} showDrillLinks appealsStats={null} />);

    expect(screen.getByRole('heading', { name: 'إحصائية نهاية الفترة' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(screen.getByText('تشمل المتداول وتحت الرفع والتريث')).toBeVisible();
    expect(screen.getByText(/المتداول \+ تحت الرفع \+ التريث/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'متداول' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'تحت رفع' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'تريث' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'حركة الملفات' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'منفذ' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'محال الى البداية' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'الملفات المسجلة' })).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'عرض الملفات ←' }).length).toBeGreaterThan(0);
  });

  it('يخفي كل روابط التعمّق عند التعطيل (الرئيس/المدير)', () => {
    render(<StatsCards stats={makeStats()} prevStats={null} showDrillLinks={false} appealsStats={null} />);

    expect(screen.getByRole('heading', { name: 'إجمالي الملفات' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'عرض الملفات ←' })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'الاستئنافات' })).not.toBeInTheDocument();
  });

  it('يعرض تفصيل المتداول حسب الصفات الخمس مع مبالغ كل صفة', () => {
    const stats = makeStats({
      circulating: 10,
      circulatingSideSplit: {
        applicant: { count: 4, amounts: [{ currency: 'ليرة سورية', amount: 1000 }] },
        restoration: { count: 2, amounts: [{ currency: 'دولار أمريكي', amount: 50 }] },
        intervener: { count: 1, amounts: [] },
        executed: { count: 2, amounts: [{ currency: 'ليرة سورية', amount: 700 }] },
        deposit: { count: 1, amounts: [{ currency: 'يورو', amount: 30 }] },
      },
    });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);

    const section = screen.getByRole('region', { name: 'تفصيل المتداول حسب الصفة' });
    for (const label of ['طالبة تنفيذ', 'طالبة ترميم', 'متدخلة', 'منفذ عليها', 'عرض وايداع']) {
      expect(within(section).getByText(label)).toBeInTheDocument();
    }
    expect(within(section).getByText('1,000 ل.س')).toBeInTheDocument();
    expect(within(section).getByText('50 دولار')).toBeInTheDocument();
    expect(within(section).getByText('700 ل.س')).toBeInTheDocument();
    expect(within(section).getByText('30 يورو')).toBeInTheDocument();
    // الصفة التي بلا مبالغ لا تُعرض صفرًا مضللًا لمبلغ.
    expect(within(section).getAllByText('بلا مبالغ')).toHaveLength(1);
  });

  it('يسقط تفصيل المتداول إلى التجميع القديم إن لم يوفّر الخادم circulatingSideSplit', () => {
    const stats = makeStats({
      circulatingSideSplit: undefined,
      circulating: 5,
      circulatingSplit: { bankingCount: 2, ordinaryCount: 1, bankingAmounts: [], ordinaryAmounts: [] },
      tradingAgainstCount: 1,
      tradingAgainstAmounts: [{ currency: 'ليرة سورية', amount: 250 }],
      depositTradingCount: 1,
      depositTradingAmounts: [{ currency: 'دولار أمريكي', amount: 40 }],
    });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks={false} appealsStats={null} />);

    const section = screen.getByRole('region', { name: 'تفصيل المتداول حسب الصفة' });
    expect(within(section).getByText('طالبة تنفيذ/ترميم/متدخلة')).toBeInTheDocument();
    expect(within(section).getByText('منفذ عليها')).toBeInTheDocument();
    expect(within(section).getByText('عرض وايداع')).toBeInTheDocument();
    expect(within(section).getByText('250 ل.س')).toBeInTheDocument();
    expect(within(section).getByText('40 دولار')).toBeInTheDocument();
  });

  it('يعرض شارة «تقديري» وعدد الحالات التقديرية عند approximatePeriod', () => {
    const { rerender } = render(
      <StatsCards
        stats={makeStats({ approximatePeriod: true, approximateStateCount: 3 })}
        prevStats={null}
        showDrillLinks
        appealsStats={null}
      />,
    );
    expect(screen.getByText('تقديري')).toBeInTheDocument();
    const quality = screen.getByRole('note', { name: 'جودة البيانات' });
    expect(within(quality).getByText(/عدد الملفات المحسوبة تقديريًا/)).toBeInTheDocument();
    expect(within(quality).getByText('3')).toBeInTheDocument();

    rerender(
      <StatsCards
        stats={makeStats({ approximatePeriod: false, approximateStateCount: 0 })}
        prevStats={null}
        showDrillLinks
        appealsStats={null}
      />,
    );
    expect(screen.queryByText('تقديري')).not.toBeInTheDocument();
  });

  it('ينبّه على الحالات غير المعروفة بلا صفر كاذب ولا إسقاط صامت', () => {
    const { rerender } = render(
      <StatsCards stats={makeStats({ unknownStatusCount: 2 })} prevStats={null} showDrillLinks appealsStats={null} />,
    );
    const alert = screen.getByRole('status');
    expect(alert).toHaveTextContent(/2/);
    expect(alert).toHaveTextContent(/حالة غير معروفة/);

    rerender(<StatsCards stats={makeStats({ unknownStatusCount: 0 })} prevStats={null} showDrillLinks appealsStats={null} />);
    expect(screen.queryByText(/حالة غير معروفة/)).not.toBeInTheDocument();
  });

  it('يعرض مبالغ العملات في البطل والإجمالي وتقسيم العقد', async () => {
    const user = userEvent.setup();
    const stats = makeStats();
    stats.tradingAgainstAmounts = [
      { currency: 'ليرة سورية', amount: 5000 },
      { currency: 'دولار أمريكي', amount: 200 },
    ];
    stats.totalAmounts = [
      { currency: 'ليرة سورية', amount: 2000 },
      { currency: 'دولار أمريكي', amount: 1200 },
    ];
    stats.circulatingSplit = {
      bankingCount: 2,
      ordinaryCount: 1,
      bankingAmounts: [{ currency: 'ليرة سورية', amount: 1600 }],
      ordinaryAmounts: [{ currency: 'دولار أمريكي', amount: 300 }],
    };
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);

    const total = screen.getByRole('heading', { name: 'إجمالي الملفات' }).closest('article') as HTMLElement;
    await user.click(within(total).getByRole('button', { name: 'عرض التفاصيل' }));
    expect(within(total).getByText('2,000 ل.س')).toBeInTheDocument();
    expect(within(total).getByText('1,200 دولار')).toBeInTheDocument();

    const circulating = screen.getByRole('heading', { name: 'متداول' }).closest('article') as HTMLElement;
    await user.click(within(circulating).getByRole('button', { name: 'عرض التفاصيل' }));
    expect(within(circulating).getByText('1,600 ل.س')).toBeInTheDocument();
    expect(within(circulating).getByText('300 دولار')).toBeInTheDocument();
  });

  it('يعرض «منفذ» بتفصيله و«إنابة منفذة» عددًا فقط بلا مبالغ', () => {
    const stats = makeStats({
      settledCount: 2,
      settledCollected: 1500,
      settledCollectedAmounts: [{ currency: 'ليرة سورية', amount: 1500 }],
      forcibleCount: 1,
      forcibleCollected: 800,
      forcibleCollectedAmounts: [{ currency: 'ليرة سورية', amount: 800 }],
      executedAgainstCount: 1,
      executedAgainstAmount: 1000,
      executedAgainstAmounts: [
        { currency: 'ليرة سورية', amount: 1000 },
        { currency: 'دولار أمريكي', amount: 200 },
      ],
      depositExecutedCount: 1,
      depositExecutedAmount: 700,
      depositExecutedAmounts: [
        { currency: 'ليرة سورية', amount: 700 },
        { currency: 'يورو', amount: 50 },
      ],
      delegationExecutedCount: 3,
    });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);

    const executed = screen.getByRole('heading', { name: 'منفذ' }).closest('article') as HTMLElement;
    expect(within(executed).getByText('5')).toBeInTheDocument(); // 2+1+1+1
    expect(within(executed).getByText('1,500 ل.س')).toBeInTheDocument();
    expect(within(executed).getByText('800 ل.س')).toBeInTheDocument();
    expect(within(executed).getByText('1,000 ل.س')).toBeInTheDocument();
    expect(within(executed).getByText('200 دولار')).toBeInTheDocument();
    expect(within(executed).getByText('700 ل.س')).toBeInTheDocument();
    expect(within(executed).getByText('50 يورو')).toBeInTheDocument();

    const delegation = within(executed).getByText('إنابة منفذة').parentElement as HTMLElement;
    expect(within(delegation).getByText('3')).toBeInTheDocument();
    expect(within(delegation).getByText('عدد فقط بلا مبالغ')).toBeInTheDocument();
    // لا تُعرض مبالغ للإنابة المنفذة داخل صفها.
    expect(within(delegation).queryByText(/ل\.س|دولار|يورو/)).not.toBeInTheDocument();
  });

  it('يعرض النصوص التوضيحية المحدّثة في بطاقتي المسجلة وتفصيل المتداول', () => {
    const stats = makeStats({ registeredFiles: 3 });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks={false} appealsStats={null} />);

    const registered = screen.getByRole('heading', { name: 'الملفات المسجلة' }).closest('article') as HTMLElement;
    expect(within(registered).getByText('المشطوب والمناب غير محسوبين')).toBeInTheDocument();
    const breakdown = screen.getByRole('region', { name: 'تفصيل المتداول حسب الصفة' });
    expect(within(breakdown).getByText('الانابات محسوبة بالعدد دون المبالغ')).toBeInTheDocument();
  });

  it('يعرض الملفات المسجلة بتفصيل الصفات الخمس والمبالغ حسب العملة', () => {
    const stats = makeStats({
      registeredFiles: 7,
      registeredAmounts: [
        { currency: 'ليرة سورية', amount: 4500 },
        { currency: 'دولار أمريكي', amount: 300 },
      ],
      registeredSplit: {
        applicant: { count: 2, amounts: [{ currency: 'ليرة سورية', amount: 1000 }] },
        restoration: { count: 1, amounts: [] },
        intervener: { count: 1, amounts: [{ currency: 'يورو', amount: 20 }] },
        executed: { count: 2, amounts: [{ currency: 'ليرة سورية', amount: 3500 }] },
        deposit: { count: 1, amounts: [{ currency: 'دولار أمريكي', amount: 300 }] },
      },
    });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);

    const registered = screen.getByRole('heading', { name: 'الملفات المسجلة' }).closest('article') as HTMLElement;
    expect(within(registered).getByText('7')).toBeInTheDocument();
    expect(within(registered).getByText('4,500 ل.س')).toBeInTheDocument();
    for (const label of ['طالبة تنفيذ', 'طالبة ترميم', 'متدخلة', 'منفذ عليها', 'عرض وايداع']) {
      expect(within(registered).getByText(label)).toBeInTheDocument();
    }
  });

  it('يعرض الاستئنافات عند توفرها ويحسب المشطوب ضمن المجموع (قيمة غير صفرية)', () => {
    const stats = makeStats();
    const { unmount } = render(
      <StatsCards
        stats={stats}
        prevStats={null}
        showDrillLinks
        appealsStats={{ pendingCount: 2, decidedInFavor: 1, decidedAgainst: 3, struckOffCount: 4 }}
      />,
    );
    const appeals = screen.getByRole('region', { name: 'الاستئنافات' });
    expect(within(appeals).getByText('10')).toBeInTheDocument(); // 2+1+3+4
    const struck = within(appeals).getByText('مشطوب').parentElement as HTMLElement;
    expect(within(struck).getByText('4')).toBeInTheDocument();
    expect(within(appeals).queryByText(/منظور حتى نهاية الفترة/)).not.toBeInTheDocument();
    unmount();

    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);
    expect(screen.queryByRole('heading', { name: 'الاستئنافات' })).not.toBeInTheDocument();
  });

  it('يعرض بطاقة «حجوز احتياطية» المستقلة وسطر «منها حجوز احتياطية» بلا ملاحظة التفصيل الثنائي', async () => {
    const stats = makeStats({
      registeredFiles: 5,
      registeredSplit: {
        applicant: { count: 4, amounts: [] },
        restoration: { count: 0, amounts: [] },
        intervener: { count: 0, amounts: [] },
        executed: { count: 0, amounts: [] },
        deposit: { count: 0, amounts: [] },
      },
      precautionary: {
        registeredCount: 3,
        registeredBanking: { count: 2, amounts: [{ currency: 'ليرة سورية', amount: 500 }] },
        registeredOrdinary: { count: 1, amounts: [{ currency: 'دولار أمريكي', amount: 100 }] },
        draftCount: 1,
        circulatingCount: 1,
        executedCount: 1,
      },
    });
    render(<StatsCards stats={stats} prevStats={null} showDrillLinks appealsStats={null} />);

    const card = screen.getByRole('heading', { name: 'حجوز احتياطية' }).closest('article') as HTMLElement;
    expect(within(card).getByText('3')).toBeInTheDocument();
    expect(within(card).getByText('الحالة عند نهاية الفترة')).toBeInTheDocument();
    expect(within(card).getByText('تحت رفع')).toBeInTheDocument();
    expect(within(card).getByText('متداول')).toBeInTheDocument();
    expect(within(card).getByText('منفذ')).toBeInTheDocument();
    expect(within(card).getByText('مصرفي')).toBeInTheDocument();
    expect(within(card).getByText('عادي')).toBeInTheDocument();
    expect(within(card).getByText('500 ل.س')).toBeInTheDocument();
    expect(within(card).getByText('100 دولار')).toBeInTheDocument();
    expect(within(card).getByRole('link', { name: 'عرض الملفات ←' })).toHaveAttribute(
      'href',
      '/documents/precautionary',
    );

    const registered = screen.getByRole('heading', { name: 'الملفات المسجلة' }).closest('article') as HTMLElement;
    expect(within(registered).getByText('منها حجوز احتياطية')).toBeInTheDocument();

    const circulating = screen.getByRole('heading', { name: 'متداول' }).closest('article') as HTMLElement;
    const user = userEvent.setup();
    await user.click(within(circulating).getByRole('button', { name: 'عرض التفاصيل' }));
    expect(within(circulating).queryByRole('note')).not.toBeInTheDocument();
    expect(
      screen.queryByText('لا يشمل تفصيل مصرفي/عادي الحجوز الاحتياطية — تُفصَّل في بطاقة «حجوز احتياطية».'),
    ).not.toBeInTheDocument();
  });
});
