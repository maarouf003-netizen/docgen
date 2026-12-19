import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { LawyerIconRow } from './LawyerIconRow';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to, ...rest }: { children: React.ReactNode; to: string } & Record<string, unknown>) => (
    <a href={to} {...rest}>
      {children}
    </a>
  ),
}));

const zero = { unseenReplies: 0, unseenCorrespondence: 0, calendarAlerts: 0, pendingRegistrations: 0, alertUnread: 0, strikeOffReminders: 0 };

describe('LawyerIconRow', () => {
  it('يعرض البطاقات الثماني بروابطها الصحيحة', () => {
    render(<LawyerIconRow counts={zero} showReferredFiles />);

    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة المحامي' });
    expect(nav.querySelectorAll('a')).toHaveLength(8);
    expect(screen.getByRole('link', { name: 'التنبيهات' })).toHaveAttribute('href', '/alerts');
    expect(screen.getByRole('link', { name: 'الإحصائيات' })).toHaveAttribute('href', '/stats');
    expect(screen.getByRole('link', { name: 'المطالعات' })).toHaveAttribute('href', '/reviews');
    expect(screen.getByRole('link', { name: 'المراسلات' })).toHaveAttribute('href', '/correspondence');
    expect(screen.getByRole('link', { name: 'التقويم' })).toHaveAttribute('href', '/calendar');
    expect(screen.getByRole('link', { name: 'الحساب الشخصي' })).toHaveAttribute('href', '/account');
    expect(screen.getByRole('link', { name: 'تذكيرات الشطب' })).toHaveAttribute(
      'href',
      '/documents/strike-off-reminders',
    );
    expect(screen.getByRole('link', { name: 'ملفات معلقة' })).toHaveAttribute('href', '/pending-registrations');
  });

  it('يُظهر الأجراس الحمراء بعدّاداتها في التسمية عند وجود تنبيه', () => {
    render(
      <LawyerIconRow
        counts={{ unseenReplies: 3, unseenCorrespondence: 0, calendarAlerts: 2, pendingRegistrations: 0, alertUnread: 0, strikeOffReminders: 0 }}
        showReferredFiles
      />,
    );

    expect(screen.getByRole('link', { name: 'المطالعات — 3 ردود غير مقروءة' })).toBeInTheDocument();
    expect(screen.getByText('3 ردود غير مقروءة')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'التقويم — 2 تذكيرات اليوم أو متأخرة' })).toBeInTheDocument();
    // بلا جرس عند الصفر.
    expect(screen.getByRole('link', { name: 'المراسلات' })).toBeInTheDocument();
  });

  it('يُظهر شارة الملفات المحالة بعدّادها عند وجود معلقات', () => {
    render(
      <LawyerIconRow
        counts={{ unseenReplies: 0, unseenCorrespondence: 0, calendarAlerts: 0, pendingRegistrations: 2, alertUnread: 0, strikeOffReminders: 0 }}
        showReferredFiles
      />,
    );

    expect(
      screen.getByRole('link', { name: 'ملفات معلقة — 2 ملفات بانتظار تحديث بياناتها' }),
    ).toBeInTheDocument();
  });

  it('يعرض شارة تذكيرات الشطب بعدّادها (مفرد وجمع)', () => {
    const { unmount } = render(
      <LawyerIconRow counts={{ ...zero, strikeOffReminders: 3 }} showReferredFiles />,
    );
    expect(
      screen.getByRole('link', { name: 'تذكيرات الشطب — 3 ملفات مضى على آخر إجراء فيها 5 أشهر' }),
    ).toBeInTheDocument();
    unmount();

    render(<LawyerIconRow counts={{ ...zero, strikeOffReminders: 1 }} showReferredFiles />);
    expect(
      screen.getByRole('link', { name: 'تذكيرات الشطب — ملف واحد مضى على آخر إجراء فيه 5 أشهر' }),
    ).toBeInTheDocument();
  });

  it('يستخدم المفرد التام عند العدّ 1 (لا «1 مراسلات» ولا «1 ردود»)', () => {
    render(
      <LawyerIconRow
        counts={{ unseenReplies: 1, unseenCorrespondence: 1, calendarAlerts: 1, pendingRegistrations: 1, alertUnread: 0, strikeOffReminders: 0 }}
        showReferredFiles
      />,
    );

    expect(screen.getByRole('link', { name: 'المطالعات — رد واحد غير مقروء' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'المراسلات — مراسلة واحدة غير مقروءة' })).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'التقويم — تذكير واحد اليوم أو متأخر' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'ملفات معلقة — ملف واحد بانتظار تحديث بياناته' }),
    ).toBeInTheDocument();
  });

  it('يحجب بطاقة الملفات المحالة بعد نجاح الجلب والصفر المؤكد', () => {
    render(<LawyerIconRow counts={zero} showReferredFiles={false} />);

    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة المحامي' });
    expect(nav.querySelectorAll('a')).toHaveLength(7);
    expect(screen.queryByRole('link', { name: 'ملفات معلقة' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'لا معلقات' })).not.toBeInTheDocument();
  });

  it('يُظهر البطاقة بسطر تحميل أثناء الجلب (لا وميض ولا «لا معلقات» كاذبة)', () => {
    render(<LawyerIconRow counts={zero} showReferredFiles pendingState="loading" />);

    expect(screen.getByRole('link', { name: 'ملفات معلقة' })).toHaveAttribute(
      'href',
      '/pending-registrations',
    );
    expect(screen.getByText('جارِ التحميل…')).toBeInTheDocument();
  });

  it('يُبقي البطاقة عند فشل الجلب مع سطر صادق (fail-open)', () => {
    render(<LawyerIconRow counts={zero} showReferredFiles pendingState="error" />);

    expect(screen.getByRole('link', { name: 'ملفات معلقة' })).toBeInTheDocument();
    expect(screen.getByText('تعذّر الجلب — افتح للتحقق')).toBeInTheDocument();
  });

  it('يعرض حاويات أيقونات محايدة بلا أي عائلة لونية', () => {
    render(<LawyerIconRow counts={zero} showReferredFiles />);
    const nav = screen.getByRole('navigation', { name: 'أقسام لوحة المحامي' });
    const chips = nav.querySelectorAll('.shrink-0.rounded-xl');
    expect(chips.length).toBeGreaterThan(0);
    chips.forEach((chip) => {
      expect(chip.className).toContain('bg-gray-100');
      expect(chip.className).toContain('text-gray-600');
      expect(chip.className).not.toMatch(/(brand|danger|warning|emerald|red|amber|sky|violet|teal|orange|indigo|cyan|rose)-/);
    });
  });
});
