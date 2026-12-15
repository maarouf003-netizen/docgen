import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StatsTrendChart } from './StatsTrendChart';
import type { MonthPointDto } from '../../types';

function makePoints(counts: number[]): MonthPointDto[] {
  return counts.map((count, i) => ({ year: 2026, month: i + 1, count }));
}

const POINTS = makePoints([1, 0, 2, 0, 0, 3, 0, 0, 0, 1, 0, 0]);

describe('StatsTrendChart', () => {
  it('يعرض الرسم SVG ويبدّل المقياس مع aria-pressed', async () => {
    const user = userEvent.setup();
    const onMetricChange = vi.fn();
    render(
      <StatsTrendChart
        metric="registered"
        onMetricChange={onMetricChange}
        points={POINTS}
        year={2026}
      />,
    );

    const chart = screen.getByRole('img', { name: /الرسم الزمني لمقياس «مسجلة».*إجمالي 7/s });
    expect(chart).toBeInTheDocument();
    // حاوية `relative` تمنع عناصر `sr-only` المطلقة من توسيع تمرير المستند (مساحة فارغة أسفل الصفحة).
    expect(screen.getByRole('figure')).toHaveClass('relative');
    expect(screen.getByRole('button', { name: 'مسجلة' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'منفذة' })).toHaveAttribute('aria-pressed', 'false');

    await user.click(screen.getByRole('button', { name: 'منفذة' }));
    expect(onMetricChange).toHaveBeenCalledWith('executed');
  });

  it('يعرض حالة فارغة واضحة بلا نقاط أو عند صفر كل النقاط', () => {
    const { rerender } = render(
      <StatsTrendChart metric="circulating" onMetricChange={vi.fn()} points={[]} year={2026} />,
    );
    expect(screen.getByText('لا توجد بيانات للرسم الزمني في هذه السنة.')).toBeInTheDocument();

    rerender(
      <StatsTrendChart
        metric="circulating"
        onMetricChange={vi.fn()}
        points={makePoints(Array.from({ length: 12 }, () => 0))}
        year={2026}
      />,
    );
    expect(screen.getByText('لا توجد حركة مسجلة لهذا المقياس في السنة المختارة.')).toBeInTheDocument();
  });

  it('يعرض خطأ الجلب دون إسقاط آخر بيانات ناجحة', () => {
    render(
      <StatsTrendChart
        metric="executed"
        onMetricChange={vi.fn()}
        points={POINTS}
        error="انقطع الاتصال"
        year={2026}
      />,
    );

    expect(screen.getByRole('status')).toHaveTextContent('انقطع الاتصال — تُعرض آخر بيانات ناجحة للرسم.');
    expect(screen.getByRole('img')).toBeInTheDocument();
  });

  it('يعرض خطأً حاجبًا عند الفشل بلا بيانات سابقة', () => {
    render(
      <StatsTrendChart
        metric="executed"
        onMetricChange={vi.fn()}
        points={null}
        error="تعذّر جلب الرسم"
        year={2026}
      />,
    );

    expect(screen.getByRole('alert')).toHaveTextContent('تعذّر جلب الرسم');
    expect(screen.queryByRole('img')).not.toBeInTheDocument();
  });

  it('يعرض حالة التحميل قبل وصول البيانات', () => {
    render(
      <StatsTrendChart metric="registered" onMetricChange={vi.fn()} points={null} loading year={2026} />,
    );
    expect(screen.getByText('جارِ تحميل الرسم الزمني…')).toBeInTheDocument();
  });
});
