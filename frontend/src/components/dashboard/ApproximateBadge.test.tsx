import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ApproximateBadge } from './ApproximateBadge';

describe('ApproximateBadge', () => {
  it('لا يعرض شيئًا خارج الفترة التقديرية', () => {
    const { container } = render(
      <ApproximateBadge approximatePeriod={false} approximateStateCount={5} />,
    );
    expect(container).toBeEmptyDOMElement();
  });

  it('يعرض شارة «تقديري» وعدد الحالات المحسوبة تقديريًا', () => {
    render(<ApproximateBadge approximatePeriod approximateStateCount={12} />);
    expect(screen.getByText('تقديري')).toBeInTheDocument();
    expect(screen.getByText(/عدد الملفات المحسوبة تقديريًا/)).toBeInTheDocument();
    expect(screen.getByText('12')).toBeInTheDocument();
  });

  it('يعرض نص الفترة التقديرية الكلية عند غياب حالات فردية تقديرية', () => {
    render(<ApproximateBadge approximatePeriod approximateStateCount={0} />);
    expect(screen.getByText('تشمل الفترة بيانات تقديرية (قبل تاريخ التفعيل)')).toBeInTheDocument();
  });
});
