import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { LawyersTable } from './LawyersTable';
import { stubMobile } from '../../test/stubMobile';

describe('LawyersTable', () => {
  it('يعرض الجدول مع حاشية الوسم عند وجود نقاط محسوبة بتاريخ الإدخال', () => {
    render(
      <LawyersTable
        showTable
        branchId={1}
        lawyers={[
          {
            lawyerId: 1,
            lawyerName: 'محامي دمشق',
            totalCount: 2,
            points: [{ year: 2026, month: 5, count: 2, fromCreatedAtCount: 1 }],
          },
        ]}
      />,
    );

    expect(screen.getByRole('heading', { name: 'إحصائيات محامي الفرع' })).toBeInTheDocument();
    expect(screen.getByText('محامي دمشق')).toBeInTheDocument();
    expect(screen.getByText(/محسوبة\s*بتاريخ الإدخال لغياب تاريخ قيدها أو تعذّر تحليله/)).toBeInTheDocument();
  });

  it('يعرض رسالة الفرع الفارغ ويخفي الحاشية عند غياب الوسم', () => {
    render(<LawyersTable showTable branchId={1} lawyers={[]} />);

    expect(screen.getByText('لا يوجد محامون في هذا الفرع')).toBeInTheDocument();
    expect(screen.queryByText(/محسوبة\s*بتاريخ الإدخال/)).not.toBeInTheDocument();
  });

  it('يعرض رسالة اختيار الفرع عند غياب المعرف ولا شيء عند التعطيل', () => {
    const { unmount } = render(<LawyersTable showTable branchId={null} lawyers={[]} />);
    expect(screen.getByText('اختر فرعًا لعرض إحصائيات محامي الفرع')).toBeInTheDocument();
    unmount();

    const { container } = render(<LawyersTable showTable={false} branchId={1} lawyers={[]} />);
    expect(container).toBeEmptyDOMElement();
  });

  it('يعرض خطأ الجلب (role=alert) بدل عبارة «لا يوجد محامون» المضللة', () => {
    render(<LawyersTable showTable branchId={1} lawyers={[]} error="تعذّر جلب جدول المحامين" />);

    expect(screen.getByRole('alert')).toHaveTextContent('تعذّر جلب جدول المحامين');
    expect(screen.queryByText('لا يوجد محامون في هذا الفرع')).not.toBeInTheDocument();
  });

  it('يدعم رسالة غياب فرع مخصصة (رئيس بلا فرع — لا يملك منتقي فرع)', () => {
    render(<LawyersTable showTable branchId={null} lawyers={[]} noBranchMessage="رسالة مخصصة" />);

    expect(screen.getByText('رسالة مخصصة')).toBeInTheDocument();
    expect(screen.queryByText('اختر فرعًا لعرض إحصائيات محامي الفرع')).not.toBeInTheDocument();
  });

  it('فشل مع صفوف محفوظة يُبقي الجدول ويعلن تنبيهًا غير حاجب', () => {
    render(
      <LawyersTable
        showTable
        branchId={1}
        error="انقطع الجدول"
        lawyers={[
          {
            lawyerId: 1,
            lawyerName: 'محامي دمشق',
            totalCount: 2,
            points: [{ year: 2026, month: 5, count: 2, fromCreatedAtCount: 1 }],
          },
        ]}
      />,
    );

    expect(screen.getByText('محامي دمشق')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('تُعرض آخر قائمة ناجحة');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

describe('LawyersTable — المقياس وعرض الجوال', () => {
  afterEach(() => stubMobile(false));

  const ROWS = [
    { lawyerId: 1, lawyerName: 'محامي أول', totalCount: 4, points: [] },
    { lawyerId: 2, lawyerName: 'محامي ثانٍ', totalCount: 1, points: [] },
  ];

  it('يعرض عمودًا واحدًا حسب المقياس المختار ويبدّل القائمة المنسدلة', async () => {
    const user = userEvent.setup();
    const onMetricChange = vi.fn();
    render(
      <LawyersTable
        showTable
        branchId={1}
        lawyers={ROWS}
        metric="circulating"
        onMetricChange={onMetricChange}
      />,
    );

    const table = screen.getByRole('table');
    expect(within(table).getAllByRole('columnheader')).toHaveLength(2);
    expect(within(table).getByRole('columnheader', { name: 'متداول' })).toBeInTheDocument();
    expect(within(table).queryByText('كانون الثاني')).not.toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText('المقياس'), 'executed');
    expect(onMetricChange).toHaveBeenCalledWith('executed');
  });

  it('يتحول إلى بطاقات على الجوال بلا جدول', () => {
    stubMobile(true);
    render(
      <LawyersTable showTable branchId={1} lawyers={ROWS} metric="all" onMetricChange={vi.fn()} />,
    );

    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    const cards = screen.getByRole('list', { name: 'إحصائيات المحامي (بطاقات)' });
    expect(within(cards).getAllByRole('listitem')).toHaveLength(2);
    expect(within(cards).getByText('محامي أول')).toBeInTheDocument();
    expect(within(cards).getByText('4')).toBeInTheDocument();
    expect(within(cards).getAllByText('كل الملفات').length).toBeGreaterThan(0);
  });
});
