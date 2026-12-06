import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import RestorationBadge from './RestorationBadge';

describe('RestorationBadge', () => {
  it('يعرض شارة «مرمم» لصفة «الجهة العامة طالبة ترميم» فقط', () => {
    const { rerender } = render(<RestorationBadge side="restoration" />);
    expect(screen.getByText('مرمم')).toBeInTheDocument();

    rerender(<RestorationBadge side="applicant" />);
    expect(screen.queryByText('مرمم')).not.toBeInTheDocument();

    rerender(<RestorationBadge side="intervener" />);
    expect(screen.queryByText('مرمم')).not.toBeInTheDocument();

    rerender(<RestorationBadge side={null} />);
    expect(screen.queryByText('مرمم')).not.toBeInTheDocument();
  });
});
