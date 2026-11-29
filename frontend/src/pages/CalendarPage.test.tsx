import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import CalendarPage from './CalendarPage';
import { renderWithQueryClient } from '../test/queryClient';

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
  api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

function mockApi() {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url === '/reminders')
      return Promise.resolve({
        data: [
          {
            actionId: 1,
            documentId: 5,
            borrowerName: 'سامر',
            borrowerFather: 'محمد',
            borrowerFamily: 'حسن',
            actionText: 'مراجعة دائرة التنفيذ',
            dueDate: '2026-08-08',
            dueDateSuspect: false,
          },
        ],
      });
    if (url === '/appeals/reminders') return Promise.resolve({ data: [] });
    if (url === '/personal-reminders')
      return Promise.resolve({
        data: [
          {
            id: 7,
            title: 'تذكير شخصي',
            notes: null,
            dueDate: '2026-08-08',
            color: 'زمردي',
            recurrence: 'يومي',
            recurrenceEnd: null,
            isArchived: false,
            completedOccurrenceKeys: [],
            createdAt: '2026-08-01',
            version: 5,
          },
        ],
      });
    return Promise.resolve({ data: {} });
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  useAuthMock.mockReturnValue({
    user: { id: 1, username: 'lawyer1', fullName: 'محامي', role: 'lawyer', branchId: 1 },
  });
});

describe('CalendarPage', () => {
  it('تعرض التقويم وكل التذكيرات (ملف + شخصي) مع الوقوع التالي', async () => {
    mockApi();
    renderWithQueryClient(<CalendarPage />);

    expect(await screen.findByRole('heading', { name: 'التقويم' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'تذكيرات الملفات والاستئنافات' })).toBeInTheDocument();
    expect(screen.getByText('سامر محمد حسن')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'التذكيرات الشخصية' })).toBeInTheDocument();
    expect(screen.getByText('تذكير شخصي')).toBeInTheDocument();
    expect(screen.getByText(/الوقوع التالي:/)).toBeInTheDocument();
  });

  it('يحذف التذكير الشخصي بتأكيد صريح ويحدّث القائمة', async () => {
    const user = userEvent.setup();
    mockApi();
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});
    renderWithQueryClient(<CalendarPage />);

    await user.click(await screen.findByRole('button', { name: 'حذف' }));
    expect(screen.getByRole('alert')).toHaveTextContent('لا يمكن التراجع');
    await user.click(screen.getByRole('button', { name: 'تأكيد الحذف' }));

    expect(api.delete).toHaveBeenCalledWith('/personal-reminders/7');
  });

  it('يعلّم الوقوع التالي منجزًا', async () => {
    const user = userEvent.setup();
    mockApi();
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<CalendarPage />);

    await user.click(await screen.findByRole('button', { name: 'تم' }));
    expect(api.patch).toHaveBeenCalledWith(
      '/personal-reminders/7/occurrences',
      expect.objectContaining({
        occurrenceDate: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/),
        done: true,
        version: 5,
      }),
    );
  });

  it('يفتح نافذة اليوم عند نقر يوم في التقويم', async () => {
    const user = userEvent.setup();
    mockApi();
    const { container } = renderWithQueryClient(<CalendarPage />);

    await screen.findByText('سامر محمد حسن');
    const marked = container.querySelector('.has-reminders, .has-urgent') as HTMLElement;
    expect(marked).toBeInTheDocument();
    await user.click(marked);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });
});

describe('CalendarPage — عقد P6-01g/13 (TanStack Query)', () => {
  it('يحمل كل استعلام مفتاحه الثابت في المخزَّن', async () => {
    mockApi();
    const { queryClient } = renderWithQueryClient(<CalendarPage />);

    expect(await screen.findByText('سامر محمد حسن')).toBeInTheDocument();
    expect(queryClient.getQueryData(['reminders'])).toBeTruthy();
    expect(queryClient.getQueryData(['appeals', 'reminders'])).toEqual([]);
    expect(queryClient.getQueryData(['personal-reminders'])).toBeTruthy();
    // كل طلب يحمل `signal` للإلغاء عند تغيّر المفتاح/إغلاق الصفحة.
    expect(api.get).toHaveBeenCalledWith('/reminders', { signal: expect.any(AbortSignal) });
    expect(api.get).toHaveBeenCalledWith('/personal-reminders', { signal: expect.any(AbortSignal) });
  });

  it('لا يعرض «لا توجد تذكيرات ملفات» عند فشل التحميل ويعرض الخطأ وإعادة المحاولة', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) =>
      url === '/reminders'
        ? Promise.reject(new Error('تعذر جلب التذكيرات'))
        : Promise.resolve({ data: [] }),
    );
    renderWithQueryClient(<CalendarPage />);

    expect(await screen.findByText('تعذر جلب التذكيرات')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeInTheDocument();
    // شارة العدد «—» عند الفشل، لا صفر كاذب يوحي بأنه لا تذكيرات.
    expect(
      screen.getByLabelText('عدد تذكيرات الملفات والاستئنافات'),
    ).toHaveTextContent('—');
    expect(screen.queryByText('لا توجد تذكيرات ملفات حالياً')).not.toBeInTheDocument();
  });

  it('يُبقي التذكيرات المعروضة عند فشل إعادة الجلب الخلفية', async () => {
    mockApi();
    const { queryClient } = renderWithQueryClient(<CalendarPage />);
    expect(await screen.findByText('سامر محمد حسن')).toBeInTheDocument();

    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('انقطع الاتصال'));
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['reminders'] });
    });

    expect(await screen.findByText('انقطع الاتصال')).toBeInTheDocument();
    expect(screen.getByText('سامر محمد حسن')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد تذكيرات ملفات حالياً')).not.toBeInTheDocument();
  });

  it('إلغاء التذكير يزيله من المخزَّن محليًا بلا إعادة جلب', async () => {
    const user = userEvent.setup();
    mockApi();
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const { queryClient } = renderWithQueryClient(<CalendarPage />);
    expect(await screen.findByText('سامر محمد حسن')).toBeInTheDocument();
    const getCallsBefore = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.length;

    await user.click(screen.getByRole('button', { name: 'إلغاء التذكير' }));

    await vi.waitFor(() =>
      expect(screen.queryByText('سامر محمد حسن')).not.toBeInTheDocument(),
    );
    expect(queryClient.getQueryData(['reminders'])).toEqual([]);
    expect((api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.length).toBe(getCallsBefore);
  });

  it('نجاح إنجاز بعد فشل حذف يمسح خطأ الحذف السابق', async () => {
    const user = userEvent.setup();
    mockApi();
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('تعذر الحذف'));
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<CalendarPage />);

    await user.click(await screen.findByRole('button', { name: 'حذف' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد الحذف' }));
    expect(await screen.findByText('تعذر الحذف')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تم' }));

    await vi.waitFor(() =>
      expect(screen.queryByText('تعذر الحذف')).not.toBeInTheDocument(),
    );
  });

  it('نجاح حذف بعد فشل إنجاز يمسح خطأ الفعل السابق', async () => {
    const user = userEvent.setup();
    mockApi();
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('تعذر الإنجاز'));
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    renderWithQueryClient(<CalendarPage />);

    await user.click(await screen.findByRole('button', { name: 'تم' }));
    expect(await screen.findByText('تعذر الإنجاز')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'حذف' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد الحذف' }));

    await vi.waitFor(() =>
      expect(screen.queryByText('تعذر الإنجاز')).not.toBeInTheDocument(),
    );
  });

  it('إعادة محاولة قائمة فاشلة تُبقي القائمة الأخرى معروضة (لا تحجبها بحميل)', async () => {
    const user = userEvent.setup();
    let appealsAttempts = 0;
    let resolveRetry: (value: unknown) => void = () => {};
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/reminders') {
        return Promise.resolve({
          data: [
            {
              actionId: 1,
              documentId: 5,
              borrowerName: 'سامر',
              borrowerFather: 'محمد',
              borrowerFamily: 'حسن',
              actionText: 'مراجعة',
              dueDate: '2026-08-08',
              dueDateSuspect: false,
            },
          ],
        });
      }
      if (url === '/appeals/reminders') {
        appealsAttempts += 1;
        // الفشل الأول، ثم تعليق إعادة المحاولة — الطلب المعلّق هو قائمة الاستئنافات
        // نفسها، فالاختبار يقيس الحارس فعلًا (لا طلبًا آخر يستهلك التعليق).
        return appealsAttempts === 1
          ? Promise.reject(new Error('تعذر الاستئنافات'))
          : new Promise((resolve) => { resolveRetry = resolve; });
      }
      return Promise.resolve({ data: [] });
    });
    renderWithQueryClient(<CalendarPage />);
    expect(await screen.findByText('سامر محمد حسن')).toBeInTheDocument();
    expect(await screen.findByText('تعذر الاستئنافات')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    await vi.waitFor(() => expect(appealsAttempts).toBe(2));

    // أثناء إعادة المحاولة تبقى القائمة الناجحة معروضة (لا «جارِ التحميل…»).
    expect(screen.getByText('سامر محمد حسن')).toBeInTheDocument();
    expect(screen.queryByText('جارِ تحميل التذكيرات…')).not.toBeInTheDocument();

    await act(async () => {
      resolveRetry({ data: [] });
    });
  });

  it('إلغاء تذكير واحد لا يحذف بقية تذكيرات الملفات (عقد removeWhere)', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/reminders') {
        const base = {
          documentId: 5,
          borrowerName: 'سامر',
          borrowerFather: 'محمد',
          borrowerFamily: 'حسن',
          actionText: 'مراجعة',
          dueDate: '2026-08-08',
          dueDateSuspect: false,
        };
        return Promise.resolve({
          data: [
            { ...base, actionId: 1 },
            { ...base, actionId: 2, borrowerName: 'ليلى', borrowerFamily: 'ناصر' },
          ],
        });
      }
      return Promise.resolve({ data: [] });
    });
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const { queryClient } = renderWithQueryClient(<CalendarPage />);
    expect(await screen.findByText('سامر محمد حسن')).toBeInTheDocument();
    expect(screen.getByText('ليلى محمد ناصر')).toBeInTheDocument();

    await user.click(screen.getAllByRole('button', { name: 'إلغاء التذكير' })[0]);

    await vi.waitFor(() =>
      expect(screen.queryByText('سامر محمد حسن')).not.toBeInTheDocument(),
    );
    expect(screen.getByText('ليلى محمد ناصر')).toBeInTheDocument();
    expect(queryClient.getQueryData(['reminders'])).toHaveLength(1);
  });

  it('زر «تم» معطّل أثناء تنفيذ إنجازه وحده', async () => {
    const user = userEvent.setup();
    mockApi();
    let resolvePatch: (value: unknown) => void = () => {};
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      () => new Promise((resolve) => { resolvePatch = resolve; }),
    );
    renderWithQueryClient(<CalendarPage />);

    const done = await screen.findByRole('button', { name: 'تم' });
    await user.click(done);
    await vi.waitFor(() => expect(done).toBeDisabled());

    await act(async () => {
      resolvePatch({ data: {} });
    });
  });

  it('إلغاء تذكير استئناف يزيله من مخزَّنه بلا إعادة جلب', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/reminders') return Promise.resolve({ data: [] });
      if (url === '/appeals/reminders') {
        return Promise.resolve({
          data: [
            {
              actionId: 9,
              appealId: 3,
              documentId: 5,
              appealTitle: 'استئناف سامر',
              actionText: 'مراجعة استئناف',
              dueDate: '2026-08-08',
              dueDateSuspect: false,
            },
          ],
        });
      }
      return Promise.resolve({ data: [] });
    });
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const { queryClient } = renderWithQueryClient(<CalendarPage />);
    expect(await screen.findByText('استئناف سامر')).toBeInTheDocument();
    const getCallsBefore = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.length;

    await user.click(screen.getByRole('button', { name: 'إلغاء التذكير' }));

    await vi.waitFor(() => expect(queryClient.getQueryData(['appeals', 'reminders'])).toEqual([]));
    expect((api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.length).toBe(getCallsBefore);
  });

  it('إنجاز صف لا يجعل زر حذف صف آخر يقول «جارٍ الحذف»', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url === '/personal-reminders') {
        const base = {
          notes: null,
          dueDate: '2026-08-08',
          color: 'زمردي',
          recurrence: 'يومي',
          recurrenceEnd: null,
          isArchived: false,
          completedOccurrenceKeys: [],
          createdAt: '2026-08-01',
          version: 5,
        };
        return Promise.resolve({
          data: [
            { ...base, id: 7, title: 'تذكير أول' },
            { ...base, id: 8, title: 'تذكير ثانٍ' },
          ],
        });
      }
      return Promise.resolve({ data: [] });
    });
    let resolvePatch: (value: unknown) => void = () => {};
    (api.patch as unknown as ReturnType<typeof vi.fn>).mockImplementation(
      () => new Promise((resolve) => { resolvePatch = resolve; }),
    );
    renderWithQueryClient(<CalendarPage />);

    await user.click((await screen.findAllByRole('button', { name: 'تم' }))[0]);
    await user.click(screen.getAllByRole('button', { name: 'حذف' })[1]);

    expect(screen.getByRole('button', { name: 'تأكيد الحذف' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'جارٍ الحذف…' })).not.toBeInTheDocument();

    await act(async () => {
      resolvePatch({ data: {} });
    });
  });

  it('لا يعرض «لا تذكيرات شخصية» عند فشل تحميلها ويعرض الخطأ', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) =>
      url === '/personal-reminders'
        ? Promise.reject(new Error('تعذر جلب الشخصية'))
        : Promise.resolve({ data: [] }),
    );
    renderWithQueryClient(<CalendarPage />);

    expect(await screen.findByText('تعذر جلب الشخصية')).toBeInTheDocument();
    expect(
      screen.queryByText('لا تذكيرات شخصية — أضفها من أي يوم في التقويم أعلاه'),
    ).not.toBeInTheDocument();
  });
});
