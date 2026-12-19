import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { HeadIconRow } from './HeadIconRow';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to, ...rest }: { children: React.ReactNode; to: string } & Record<string, unknown>) => (
    <a href={to} {...rest}>
      {children}
    </a>
  ),
}));

const zero = { reviewsPending: 0, unseenCorrespondence: 0, delegationsPending: 0, entityPending: 0, circuitsPending: 0, alertUnread: 0 };

describe('HeadIconRow', () => {
  it('يعرض البطاقات الإحدى عشرة بروابطها الصحيحة', () => {
    render(<HeadIconRow counts={zero} />);

    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة رئيس القسم' });
    expect(nav.querySelectorAll('a')).toHaveLength(11);
    expect(screen.getByRole('link', { name: 'التنبيهات' })).toHaveAttribute('href', '/alerts');
    expect(screen.getByRole('link', { name: 'الإحصائيات' })).toHaveAttribute('href', '/stats');
    expect(screen.getByRole('link', { name: 'المطالعات' })).toHaveAttribute('href', '/reviews');
    expect(screen.getByRole('link', { name: 'المراسلات' })).toHaveAttribute('href', '/correspondence');
    expect(screen.getByRole('link', { name: 'محامو الفرع' })).toHaveAttribute('href', '/branch-lawyers');
    expect(screen.getByRole('link', { name: 'طلبات الإنابة' })).toHaveAttribute(
      'href',
      '/delegations/requests',
    );
    expect(screen.getByRole('link', { name: 'مراجعة سجل الجهات' })).toHaveAttribute(
      'href',
      '/entities/review',
    );
    expect(screen.getByRole('link', { name: 'مندوبو الجهات' })).toHaveAttribute('href', '/delegates');
    expect(screen.getByRole('link', { name: 'إدارة دوائر التنفيذ' })).toHaveAttribute(
      'href',
      '/execution-circuits',
    );
    expect(screen.getByText('سجل دوائر التنفيذ')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'سجل التدقيق' })).toHaveAttribute('href', '/audit-logs');
    expect(screen.getByRole('link', { name: 'الحساب الشخصي' })).toHaveAttribute('href', '/account');
  });

  it('يُظهر الأجراس الأربعة بعدّاداتها في التسمية عند وجود تنبيه فقط', () => {
    render(
      <HeadIconRow
        counts={{ reviewsPending: 2, unseenCorrespondence: 0, delegationsPending: 5, entityPending: 1, circuitsPending: 0, alertUnread: 0 }}
      />,
    );

    expect(
      screen.getByRole('link', { name: 'المطالعات — 2 كتب مطالعة بانتظار الرد' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'طلبات الإنابة — 5 طلبات إنابة معلّقة' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'مراجعة سجل الجهات — جهة واحدة بانتظار المراجعة' }),
    ).toBeInTheDocument();
    // بلا جرس عند الصفر — ولا على البطاقات الأخرى.
    expect(screen.getByRole('link', { name: 'المراسلات' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'الإحصائيات' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'محامو الفرع' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'إدارة دوائر التنفيذ' })).toHaveAttribute('href', '/execution-circuits');
    expect(screen.getByRole('link', { name: 'مندوبو الجهات' })).toHaveAttribute('href', '/delegates');
    expect(screen.getByRole('link', { name: 'سجل التدقيق' })).toHaveAttribute('href', '/audit-logs');
  });

  it('يُظهر شارة معلقات الدوائر على بطاقة الإدارة عند وجود انتظار', () => {
    render(
      <HeadIconRow
        counts={{ reviewsPending: 0, unseenCorrespondence: 0, delegationsPending: 0, entityPending: 0, circuitsPending: 3, alertUnread: 0 }}
      />,
    );

    expect(
      screen.getByRole('link', { name: 'إدارة دوائر التنفيذ — 3 ملفات محالة' }),
    ).toHaveAttribute('href', '/execution-circuits');
  });

  it('يستخدم المفرد التام عند العدّ 1 (لا «1 جهات» ولا «1 كتب»)', () => {
    render(
      <HeadIconRow
        counts={{ reviewsPending: 1, unseenCorrespondence: 0, delegationsPending: 1, entityPending: 0, circuitsPending: 0, alertUnread: 0 }}
      />,
    );

    expect(
      screen.getByRole('link', { name: 'المطالعات — كتاب مطالعة واحد بانتظار الرد' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'طلبات الإنابة — طلب إنابة معلّق واحد' }),
    ).toBeInTheDocument();
  });

  it('رئيس الشعبة: مع بطاقة تدقيق (النطاق الدائري §2.23) وتسمية الشعبة', () => {
    render(<HeadIconRow counts={zero} scopeLabel="مؤشرات الشعبة" isSubHead />);

    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة رئيس الشعبة' });
    expect(nav.querySelectorAll('a')).toHaveLength(11);
    expect(screen.getByRole('link', { name: 'سجل التدقيق' })).toHaveAttribute('href', '/audit-logs');
    expect(screen.getByText('مؤشرات الشعبة')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'الإحصائيات' })).toHaveAttribute('href', '/stats');
  });

  it('يعرض حاويات أيقونات محايدة بلا أي عائلة لونية', () => {
    render(<HeadIconRow counts={zero} />);
    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة رئيس القسم' });
    const chips = nav.querySelectorAll('.shrink-0.rounded-xl');
    expect(chips.length).toBeGreaterThan(0);
    chips.forEach((chip) => {
      expect(chip.className).toContain('bg-gray-100');
      expect(chip.className).toContain('text-gray-600');
      expect(chip.className).not.toMatch(/(brand|danger|warning|emerald|red|amber|sky|violet|teal|orange|indigo|cyan|rose)-/);
    });
  });
});
