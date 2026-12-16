import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import ReviewsList from './ReviewsList';
import type { ReviewLetterListItemDto } from '../types';
import { renderWithQueryClient } from '../test/queryClient';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return {
    ...original,
    api: {
      get: vi.fn(),
      post: vi.fn(),
    },
  };
});

// مودال الإنشاء يُستبدل بزر يستدعي `onCreated` لاختبار الإبطال وإرجاع الصفحة.
vi.mock('../components/review/CreateReviewLetterModal', () => ({
  default: ({ onCreated }: { onCreated: () => void }) => (
    <button onClick={onCreated}>اختبار إنشاء مطالعة</button>
  ),
}));

import { api } from '../api/client';

const listCalls = () =>
  (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
    ([url]) => typeof url === 'string' && url.startsWith('/review-letters?'),
  );

const linkedLetter = (): ReviewLetterListItemDto => ({
  id: 1,
  letterNumber: 'DAM-2026-1234',
  letterDate: '2026-08-01T09:00:00Z',
  isAnswered: false,
  documentId: 7,
  fileContext: {
    executedName: 'أحمد محمد العلي',
    fileNumber: '77/2026',
    fileType: 'تنفيذي',
    fileYear: '2026',
    court: 'دائرة تنفيذ دمشق',
  },
  lawyerName: 'المحامي الأول',
  snippet: 'نطلب التوجيه في الأمر',
  lastKind: 'letter',
  hasUnseenReply: false,
  messagesCount: 1,
  administrativeBranchName: 'دمشق',
  updatedAt: '2026-08-01T09:00:00Z',
});

const generalLetter = (): ReviewLetterListItemDto => ({
  ...linkedLetter(),
  id: 2,
  letterNumber: 'DAM-2026-5678',
  documentId: null,
  fileContext: null,
  isAnswered: true,
});

const aleppoLetter = (): ReviewLetterListItemDto => ({
  ...linkedLetter(),
  id: 3,
  letterNumber: 'ALP-2026-1',
  administrativeBranchName: 'حلب',
  fileContext: {
    executedName: 'خطاب حلب',
    fileNumber: '9/2026',
    fileType: 'تنفيذي',
    fileYear: '2026',
    court: 'دائرة تنفيذ حلب',
  },
});

function renderList() {
  return renderWithQueryClient(
    <MemoryRouter>
      <ReviewsList />
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ReviewsList', () => {
  it('يعرض سطور الكتب بالصيغة المعتمدة مع رقم وتاريخ لكل كتاب (محامي)', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [linkedLetter(), generalLetter()], page: 1, perPage: 20, totalCount: 2 },
    });
    renderList();

    expect(await screen.findByText(/مطالعة بملف \(أحمد محمد العلي\) رقم 77\/2026/)).toBeInTheDocument();
    expect(screen.getByText('كتاب مطالعة عام غير مرتبط بملف')).toBeInTheDocument();
    expect(screen.getAllByText('DAM-2026-1234').length).toBeGreaterThan(0);
    expect(api.get).toHaveBeenCalledWith(
      '/review-letters?page=1&perPage=20',
      expect.any(Object),
    );
  });

  it('يعرض الشارة الحمراء «بانتظار رد» والخضراء «تم الرد»', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'head', id: 5 }, hasFullAccess: false, isHead: true });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [linkedLetter(), generalLetter()], page: 1, perPage: 20, totalCount: 2 },
    });
    renderList();

    await screen.findByText(/مطالعة بملف/);
    expect(await screen.findByText('بانتظار رد')).toBeInTheDocument();
    expect(screen.getByText('تم الرد')).toBeInTheDocument();
    // رئيس القسم يرى اسم المحامي الذي سطّر الكتاب
    const lawyerLines = screen.getAllByText(/سطّره:/);
    expect(lawyerLines.length).toBeGreaterThan(0);
    expect(lawyerLines[0]).toHaveTextContent('المحامي الأول');
  });

  it('يعرض زر «تسطير مطالعة» للمحامي فقط ويستدعي البحث عند الكتابة', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [], page: 1, perPage: 20, totalCount: 0 },
    });
    renderList();

    expect(await screen.findByRole('button', { name: '+ تسطير مطالعة' })).toBeInTheDocument();

    await user.type(screen.getByLabelText('بحث في كتب المطالعة'), 'أحمد');
    await waitFor(() => {
      const lastCall = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.at(-1)?.[0] as string;
      expect(lastCall).toContain('q=');
      expect(lastCall).toContain(encodeURIComponent('أحمد'));
    });
  });

  it('لا يعرض أي كتاب للمدير قبل اختيار فرع الإدارة ولا يطلب القائمة', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'manager', id: 9 }, hasFullAccess: true, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { administrativeBranches: ['دمشق', 'حلب'] },
    });
    renderList();

    expect(await screen.findByText(/اختر فرع الإدارة لعرض كتب المطالعات/)).toBeInTheDocument();
    expect(screen.queryByText(/لا توجد كتب مطالعة/)).not.toBeInTheDocument();
    expect(listCalls().length).toBe(0);
  });

  it('يطلب القائمة بفرع الإدارة بعد الاختيار ويعرض اسم الفرع (مدير)', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'manager', id: 9 }, hasFullAccess: true, isHead: false });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url.includes('filter-options')) {
        return Promise.resolve({ data: { administrativeBranches: ['دمشق', 'حلب'] } });
      }
      return Promise.resolve({
        data: {
          items: [{ ...linkedLetter(), administrativeBranchName: 'دمشق' }],
          page: 1,
          perPage: 20,
          totalCount: 1,
        },
      });
    });
    renderList();

    const select = await screen.findByLabelText('فلتر فرع الإدارة');
    await screen.findByRole('option', { name: 'دمشق' });
    await user.selectOptions(select, 'دمشق');

    await waitFor(() => {
      const calls = listCalls();
      expect(calls.length).toBeGreaterThanOrEqual(1);
      expect(calls.at(-1)?.[0]).toContain(`administrativeBranch=${encodeURIComponent('دمشق')}`);
    });
    const branchParas = screen.getAllByText(/فرع الإدارة:/);
    expect(branchParas.length).toBeGreaterThan(0);
    expect(branchParas[0]).toHaveTextContent('دمشق');
  });

  it('لا يعرض صفوف الفرع السابق عند تبديل فلتر الفرع', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'manager', id: 9 }, hasFullAccess: true, isHead: false });
    let resolveAleppo: ((value: unknown) => void) | undefined;
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url.includes('filter-options')) {
        return Promise.resolve({ data: { administrativeBranches: ['دمشق', 'حلب'] } });
      }
      if (url.includes(`administrativeBranch=${encodeURIComponent('حلب')}`)) {
        return new Promise((resolve) => {
          resolveAleppo = resolve;
        });
      }
      return Promise.resolve({
        data: {
          items: [{ ...linkedLetter(), administrativeBranchName: 'دمشق' }],
          page: 1,
          perPage: 20,
          totalCount: 1,
        },
      });
    });
    renderList();

    const select = await screen.findByLabelText('فلتر فرع الإدارة');
    await screen.findByRole('option', { name: 'دمشق' });
    await user.selectOptions(select, 'دمشق');
    expect(await screen.findByText(/مطالعة بملف/)).toBeInTheDocument();

    await user.selectOptions(select, 'حلب');
    expect(screen.queryByText(/مطالعة بملف/)).not.toBeInTheDocument();
    expect(screen.getByText('جارِ التحميل…')).toBeInTheDocument();

    resolveAleppo?.({
      data: {
        items: [{ ...aleppoLetter(), administrativeBranchName: 'حلب' }],
        page: 1,
        perPage: 20,
        totalCount: 1,
      },
    });
    expect(await screen.findByText(/خطاب حلب/)).toBeInTheDocument();
  });

  it('يعرض شارة «رد جديد» للمحامي على الكتب فيها ردّ لم يُطَّلع', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    const withUnseen = { ...linkedLetter(), hasUnseenReply: true };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [withUnseen], page: 1, perPage: 20, totalCount: 1 },
    });
    renderList();

    expect(await screen.findByText('رد جديد')).toBeInTheDocument();
    expect(screen.getByText('بانتظار رد')).toBeInTheDocument();
  });

  it('يعرض خطأ الجلب ولا يدّعي عدم وجود كتب', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('network down'));
    renderList();

    expect(await screen.findByText('حدث خطأ غير متوقع')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد كتب مطالعة بعد')).not.toBeInTheDocument();
  });

  it('لا يطلب خيارات الفرع لغير المدير/المشرف', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [linkedLetter()], page: 1, perPage: 20, totalCount: 1 },
    });
    renderList();

    await screen.findByText(/مطالعة بملف/);
    const filterCalls = (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
      ([url]) => typeof url === 'string' && url.startsWith('/review-letters/filter-options'),
    );
    expect(filterCalls).toHaveLength(0);
  });

  it('يبقي صفوف الصفحة السابقة أثناء جلب الصفحة التالية', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    let resolveSecond: ((value: unknown) => void) | undefined;
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      if (url.includes('page=2')) {
        return new Promise((resolve) => {
          resolveSecond = resolve;
        });
      }
      return Promise.resolve({
        data: { items: [linkedLetter()], page: 1, perPage: 20, totalCount: 60 },
      });
    });
    renderList();

    expect(await screen.findByText(/مطالعة بملف/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'الصفحة التالية' }));

    expect(screen.getByText(/مطالعة بملف/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'الصفحة التالية' })).toBeDisabled();
    expect(screen.getByRole('status')).toHaveTextContent('جارِ تحديث القائمة');
    resolveSecond?.({
      data: { items: [{ ...generalLetter(), letterNumber: 'PAGE-2' }], page: 2, perPage: 20, totalCount: 60 },
    });
    expect(await screen.findByText('PAGE-2')).toBeInTheDocument();
  });

  it('بعد الإنشاء يعيد الصفحة إلى 1 ويبطل قائمة المطالعات', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockImplementation((url: string) => {
      const page = url.includes('page=2') ? 2 : 1;
      return Promise.resolve({
        data: {
          items: [{ ...linkedLetter(), id: page, letterNumber: `PAGE-${page}` }],
          page,
          perPage: 20,
          totalCount: 40,
        },
      });
    });
    const { queryClient } = renderList();

    await screen.findByText('PAGE-1');
    await user.click(screen.getByRole('button', { name: 'الصفحة التالية' }));
    await screen.findByText('PAGE-2');

    const invalidateSpy = vi.spyOn(queryClient, 'invalidateQueries');
    await user.click(screen.getByRole('button', { name: '+ تسطير مطالعة' }));
    await user.click(screen.getByRole('button', { name: 'اختبار إنشاء مطالعة' }));

    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: ['review-letters', 'list'] });
    expect(await screen.findByText('PAGE-1')).toBeInTheDocument();
  });

  it('يحتفظ بآخر صفوف ناجحة عند فشل إعادة الجلب ويعرض تنبيهًا', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', id: 3 }, hasFullAccess: false, isHead: false });
    const getMock = api.get as unknown as ReturnType<typeof vi.fn>;
    getMock.mockResolvedValue({
      data: { items: [linkedLetter()], page: 1, perPage: 20, totalCount: 1 },
    });
    const { queryClient } = renderList();

    expect(await screen.findByText(/مطالعة بملف/)).toBeInTheDocument();
    getMock.mockRejectedValue(new Error('network down'));
    await queryClient.refetchQueries({ queryKey: ['review-letters', 'list'] });

    // ننتظر ظهور تنبيه إعادة الجلب أولًا، ثم نؤكد أن آخر الصفوف الناجحة لم تختفِ.
    expect(await screen.findByText(/تعذّر تحديث القائمة:/)).toBeInTheDocument();
    expect(screen.getByText(/مطالعة بملف/)).toBeInTheDocument();
  });

  it('يعرض سطر موضوع صغيرًا تحت الكتاب العام لرئيس القسم دون الكتاب المرتبط بملف', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'head', id: 5 }, hasFullAccess: false, isHead: true });
    const general = { ...generalLetter(), snippet: 'موضوع مطالعة عامة مختصر' };
    const linked = { ...linkedLetter(), snippet: 'موضوع مطالعة مرتبطة مختصر' };
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { items: [linked, general], page: 1, perPage: 20, totalCount: 2 },
    });
    renderList();

    const heading = await screen.findByText('كتاب مطالعة عام غير مرتبط بملف');
    const snippet = screen.getByText('موضوع مطالعة عامة مختصر');
    expect(snippet).toHaveClass('text-xs', 'truncate');
    expect(snippet.closest('a')).toBe(heading.closest('a'));
    expect(snippet.previousElementSibling).toBe(heading);
    expect(screen.queryByText('موضوع مطالعة مرتبطة مختصر')).not.toBeInTheDocument();
  });
});