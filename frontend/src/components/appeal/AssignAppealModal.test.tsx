import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import AssignAppealModal from './AssignAppealModal';
import { api } from '../../api/client';
import { createTestQueryClient, renderWithQueryClient } from '../../test/queryClient';
import type { AppealDto, LawyerListItem } from '../../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

const get = api.get as unknown as ReturnType<typeof vi.fn>;
const post = api.post as unknown as ReturnType<typeof vi.fn>;

function lawyer(id: number, overrides: Partial<LawyerListItem> = {}): LawyerListItem {
  return {
    id,
    username: `lawyer${id}`,
    fullName: `محامٍ ${id}`,
    isActive: true,
    branchId: 1,
    branchName: 'دمشق',
    ...overrides,
  };
}

const appeal = {
  id: 5,
  assignedLawyerId: 2,
  assignedLawyerName: 'المحامي الحالي',
} as unknown as AppealDto;

const LAWYERS = [
  lawyer(2),
  lawyer(3, { fullName: 'محامٍ ثالث' }),
  lawyer(4, { fullName: 'محامٍ معطّل', isActive: false }),
  lawyer(5, { fullName: 'محامٍ فرع آخر', branchId: 2 }),
];

beforeEach(() => {
  vi.clearAllMocks();
  useAuthMock.mockReturnValue({ user: { id: 1, role: 'head', branchId: 1 } });
  get.mockResolvedValue({ data: LAWYERS });
});

describe('AssignAppealModal', () => {
  it('يعرض محامي الفرع المفعّلين فقط ويستثني المحامي الحالي', async () => {
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="transfer" onClose={vi.fn()} onDone={vi.fn()} />,
    );

    const select = await screen.findByLabelText('المحامي المختص للمتابعة');
    const values = withinOptions(select);
    expect(values).toEqual(['', '3']);
    expect(screen.queryByRole('option', { name: 'محامٍ معطّل' })).not.toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'محامٍ فرع آخر' })).not.toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'محامٍ 2' })).not.toBeInTheDocument();
  });

  it('فشل قائمة المحامين يُعلن بزر إعادة محاولة حقيقي يعيد الجلب', async () => {
    get
      .mockRejectedValueOnce(new Error('تعذر تحميل المحامين'))
      .mockResolvedValueOnce({ data: LAWYERS });
    const user = userEvent.setup();
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="assign" onClose={vi.fn()} onDone={vi.fn()} />,
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذر تحميل المحامين');
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));

    expect(await screen.findByLabelText('المحامي المختص للمتابعة')).toBeInTheDocument();
    expect(get).toHaveBeenCalledTimes(2);
  });

  it('الإسناد يرسل المعرّف المختار ويستدعي onDone باسم المحامي', async () => {
    post.mockResolvedValueOnce({ data: { ...appeal, assignedLawyerName: 'محامٍ ثالث' } });
    const onDone = vi.fn();
    const user = userEvent.setup();
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="assign" onClose={vi.fn()} onDone={onDone} />,
    );

    const select = await screen.findByLabelText('المحامي المختص للمتابعة');
    await user.selectOptions(select, '3');
    await user.click(screen.getByRole('button', { name: 'إسناد' }));

    await waitFor(() =>
      expect(post).toHaveBeenCalledWith('/appeals/5/assign', { assignedLawyerId: 3 }),
    );
    expect(onDone).toHaveBeenCalledWith('محامٍ ثالث');
  });

  it('الإسناد الناجح يُبطل تفاصيل الاستئناف المخزَّنة بالمعرّف النصي (useParams)', async () => {
    post.mockResolvedValueOnce({ data: { ...appeal, assignedLawyerName: 'محامٍ ثالث' } });
    const queryClient = createTestQueryClient();
    queryClient.setQueryData(['appeals', 'detail', '5'], { id: 5 });
    const user = userEvent.setup();
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="assign" onClose={vi.fn()} onDone={vi.fn()} />,
      queryClient,
    );

    await user.selectOptions(await screen.findByLabelText('المحامي المختص للمتابعة'), '3');
    await user.click(screen.getByRole('button', { name: 'إسناد' }));

    await waitFor(() =>
      expect(queryClient.getQueryState(['appeals', 'detail', '5'])?.isInvalidated).toBe(true),
    );
  });

  it('زر الإسناد معطّل ما دام الطلب جاريًا', async () => {
    let resolvePost: ((value: unknown) => void) | undefined;
    post.mockReturnValueOnce(
      new Promise((resolve) => {
        resolvePost = resolve;
      }),
    );
    const user = userEvent.setup();
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="assign" onClose={vi.fn()} onDone={vi.fn()} />,
    );

    await user.selectOptions(await screen.findByLabelText('المحامي المختص للمتابعة'), '3');
    await user.click(screen.getByRole('button', { name: 'إسناد' }));

    // أثناء الطلب: زر التنفيذ غير معروض (حالة `role=status`) وزر الإغلاق معطّل.
    expect(await screen.findByRole('status')).toHaveTextContent('جارٍ التنفيذ…');
    expect(screen.getByRole('button', { name: 'إغلاق' })).toBeDisabled();

    resolvePost?.({ data: { ...appeal, assignedLawyerName: 'محامٍ ثالث' } });
  });

  it('فشل الفعل يُعلن خطأً ولا يغلق النافذة', async () => {
    post.mockRejectedValueOnce(new Error('تعذر الإسناد'));
    const onDone = vi.fn();
    const user = userEvent.setup();
    renderWithQueryClient(
      <AssignAppealModal appeal={appeal} mode="assign" onClose={vi.fn()} onDone={onDone} />,
    );

    await user.selectOptions(await screen.findByLabelText('المحامي المختص للمتابعة'), '3');
    await user.click(screen.getByRole('button', { name: 'إسناد' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذر الإسناد');
    expect(onDone).not.toHaveBeenCalled();
  });
});

/** قيم خيارات `select` كما تُرسل، للتحقق من الفلترة بلا الاعتماد على النص. */
function withinOptions(select: HTMLElement): string[] {
  return Array.from(select.querySelectorAll('option')).map((option) => option.value);
}
