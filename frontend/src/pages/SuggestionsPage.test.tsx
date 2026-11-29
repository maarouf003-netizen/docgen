import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import SuggestionsPage from './SuggestionsPage';
import { renderWithQueryClient } from '../test/queryClient';

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), patch: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

/** عدّاد غير المقروء الخادمي — يتحول إلى صفر بعد التعليم في اختبار الشارة. */
let unreadCount = 1;

function mockList() {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation(
    (url: string, config?: { params?: Record<string, unknown> }) => {
      if (url === '/app-suggestions/unread-count') {
        return Promise.resolve({ data: { count: unreadCount } });
      }
      if (config?.params?.page === 2) {
        return Promise.resolve({
          data: {
            items: [{ id: 3, message: 'ثالث', createdAt: '2026-08-06T10:00:00', isRead: false, senderName: 'م' }],
            page: 2,
            perPage: 20,
            totalCount: 3,
            totalPages: 2,
          },
        });
      }
      return Promise.resolve({
        data: {
          items: [
            { id: 1, message: 'أول اقتراح', createdAt: '2026-08-08T10:00:00', isRead: false, senderName: 'محامي دمشق' },
            { id: 2, message: 'ثانٍ مقروء', createdAt: '2026-08-07T10:00:00', isRead: true, senderName: 'محامي حلب' },
          ],
          page: 1,
          perPage: 20,
          totalCount: 3,
          totalPages: 2,
        },
      });
    },
  );
}

beforeEach(() => {
  unreadCount = 1;
  vi.clearAllMocks();
});

describe('SuggestionsPage', () => {
  it('يعرض الاقتراحات مع المرسل وعدّاد غير المقروء', async () => {
    mockList();
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('أول اقتراح')).toBeInTheDocument();
    expect(screen.getByText('محامي دمشق')).toBeInTheDocument();
    expect(screen.getByText('ثانٍ مقروء')).toBeInTheDocument();
    expect(await screen.findByText('1 غير مقروء')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'تعليم كمقروء' })).toBeInTheDocument();
  });

  it('يعلّم المقروء ويحدّث الشارة', async () => {
    const user = userEvent.setup();
    mockList();
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockImplementation(() => {
      unreadCount = 0;
      return Promise.resolve({});
    });
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('1 غير مقروء')).toBeInTheDocument();
    await user.click(await screen.findByRole('button', { name: 'تعليم كمقروء' }));

    expect(api.patch).toHaveBeenCalledWith('/app-suggestions/1/read');
    await waitFor(() => {
      expect(screen.queryByText('1 غير مقروء')).not.toBeInTheDocument();
    });
    // الصف نفسه انقلب مقروءًا في المخزَّن: زر التعليم يزول (لا يبقى مع شارة «مقروء» الأخرى).
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'تعليم كمقروء' })).not.toBeInTheDocument();
    });
    expect(screen.getAllByText('مقروء').length).toBeGreaterThanOrEqual(1);
  });

  it('فشل التعليم يعرض رسالة الخادم ويُبقي الزر قابلًا للمحاولة', async () => {
    const user = userEvent.setup();
    mockList();
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockRejectedValue(
      new Error('تعذر تعليم الاقتراح'),
    );
    renderWithQueryClient(<SuggestionsPage />);

    await user.click(await screen.findByRole('button', { name: 'تعليم كمقروء' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذر تعليم الاقتراح');
    expect(screen.getByRole('button', { name: 'تعليم كمقروء' })).toBeEnabled();
  });

  it('العودة لصفحة مخزَّنة لا تكرر طلبها', async () => {
    mockList();
    const user = userEvent.setup();
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('صفحة 1 من 2')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'التالي' }));
    expect(await screen.findByText('صفحة 2 من 2')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'السابق' }));
    expect(await screen.findByText('صفحة 1 من 2')).toBeInTheDocument();

    const pageOneCalls = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
      (c: unknown[]) =>
        c[0] === '/app-suggestions' &&
        (c[1] as { params?: { page?: number } } | undefined)?.params?.page === 1,
    );
    expect(pageOneCalls.length).toBe(1);
  });

  it('أثناء تنقّل الصفحات تبقى صفوف الصفحة السابقة معروضة', async () => {
    // `keepPreviousData`: لا وميض ولا «لا اقتراحات بعد» أثناء تحميل الصفحة التالية.
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      (url: string, config?: { params?: { page?: number } }) => {
        if (url === '/app-suggestions/unread-count') {
          return Promise.resolve({ data: { count: 1 } });
        }
        if (url === '/app-suggestions' && config?.params?.page === 2) return new Promise(() => {});
        return Promise.resolve({
          data: {
            items: [
              { id: 1, message: 'أول اقتراح', createdAt: '2026-08-08T10:00:00', isRead: false, senderName: 'م' },
            ],
            page: 1,
            perPage: 20,
            totalCount: 21,
            totalPages: 2,
          },
        });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('أول اقتراح')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect(screen.getByText('أول اقتراح')).toBeInTheDocument();
    expect(screen.queryByText('لا اقتراحات بعد.')).not.toBeInTheDocument();
  });

  it('أثناء تحميل الصفحة التالية تُعطَّل أزرار التصفح فلا يقفز نقر مزدوج لصفحة ثالثة', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      (url: string, config?: { params?: { page?: number } }) => {
        if (url === '/app-suggestions/unread-count') {
          return Promise.resolve({ data: { count: 0 } });
        }
        if (url === '/app-suggestions' && config?.params?.page === 2) return new Promise(() => {});
        return Promise.resolve({
          data: {
            items: [
              { id: 1, message: 'أول اقتراح', createdAt: '2026-08-08T10:00:00', isRead: true, senderName: 'م' },
            ],
            page: 1,
            perPage: 20,
            totalCount: 40,
            totalPages: 3,
          },
        });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('صفحة 1 من 3')).toBeInTheDocument();
    const next = await screen.findByRole('button', { name: 'التالي' });
    await user.click(next);

    await waitFor(() => expect(screen.getByRole('button', { name: 'التالي' })).toBeDisabled());
    // نقرة ثانية على زر معطّل لا تُطلق طلب صفحة 3.
    fireEvent.click(screen.getByRole('button', { name: 'التالي' }));

    const pageThreeCalls = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
      (c: unknown[]) =>
        c[0] === '/app-suggestions' &&
        (c[1] as { params?: { page?: number } } | undefined)?.params?.page === 3,
    );
    expect(pageThreeCalls.length).toBe(0);
  });

  it('التعليم يحدّث كل صفحات القائمة المخزَّنة لا الصفحة المعروضة وحدها', async () => {
    const user = userEvent.setup();
    mockList();
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});
    const { queryClient } = renderWithQueryClient(<SuggestionsPage />);
    await screen.findByText('أول اقتراح');

    // مخزَّن صفحة أخرى يحوي الاقتراح نفسه — عقد `setQueriesData` يُحدِّثه أيضًا.
    const otherKey = ['app-suggestions', 'list', 99];
    queryClient.setQueryData(otherKey, {
      items: [
        { id: 1, message: 'نسخة صفحة أخرى', createdAt: '2026-08-01T10:00:00', isRead: false, senderName: 'م' },
      ],
      page: 99,
      perPage: 20,
      totalCount: 1,
      totalPages: 1,
    });

    await user.click(screen.getByRole('button', { name: 'تعليم كمقروء' }));

    await waitFor(() => {
      const cached = queryClient.getQueryData<{ items: Array<{ id: number; isRead: boolean }> }>(otherKey);
      expect(cached?.items[0].isRead).toBe(true);
    });
  });

  it('يعرض الفراغ عند غياب الاقتراحات', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [], page: 1, perPage: 20, totalCount: 0, totalPages: 0 },
    });
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('لا اقتراحات بعد.')).toBeInTheDocument();
  });

  it('يتنقل بين الصفحات ويطلب الصفحة التالية', async () => {
    const user = userEvent.setup();
    mockList();
    renderWithQueryClient(<SuggestionsPage />);

    expect(await screen.findByText('صفحة 1 من 2')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'التالي' }));

    expect(await screen.findByText('صفحة 2 من 2')).toBeInTheDocument();
    expect(screen.getByText('ثالث')).toBeInTheDocument();
    expect(api.get).toHaveBeenLastCalledWith(
      '/app-suggestions',
      expect.objectContaining({ params: expect.objectContaining({ page: 2 }) }),
    );
  });
});
