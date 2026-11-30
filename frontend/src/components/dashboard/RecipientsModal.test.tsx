import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { RecipientsModal } from './RecipientsModal';
import { api } from '../../api/client';
import { renderWithQueryClient, withQueryClient } from '../../test/queryClient';
import type { HeadAlertRecipientDto } from '../../types';

vi.mock('../../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

const get = api.get as unknown as ReturnType<typeof vi.fn>;

function recipient(id: number, fullName: string): HeadAlertRecipientDto {
  return {
    id,
    userId: id,
    fullName,
    role: 'lawyer',
    isRead: false,
    readAt: null,
  };
}

describe('RecipientsModal', () => {
  beforeEach(() => {
    get.mockReset();
  });

  it('لا يطلب شيئًا حين لا حوار', () => {
    renderWithQueryClient(<RecipientsModal alertId={null} onClose={vi.fn()} />);
    expect(get).not.toHaveBeenCalled();
  });

  it('فشل الجلب يُعلن بخطأ وزر إعادة محاولة حقيقي يعيد الجلب', async () => {
    get
      .mockRejectedValueOnce(new Error('تعذر جلب المستلمين'))
      .mockResolvedValueOnce({ data: [recipient(2, 'محامٍ ثانٍ')] });
    const user = userEvent.setup();
    renderWithQueryClient(<RecipientsModal alertId={5} onClose={vi.fn()} />);

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذر جلب المستلمين');
    // لا «لا مستلمين» كاذبة قبل إعادة المحاولة/النجاح.
    expect(screen.queryByText('لا مستلمين لهذا التنبيه')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));

    expect(await screen.findByText('محامٍ ثانٍ')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(get).toHaveBeenCalledTimes(2);
  });

  it('تبديل المعرّف لا يعرض مستلمي التنبيه السابق أثناء جلب الجديد', async () => {
    get.mockResolvedValueOnce({ data: [recipient(2, 'مستلم التنبيه الأول')] });
    const { rerender, queryClient } = renderWithQueryClient(
      <RecipientsModal alertId={5} onClose={vi.fn()} />,
    );
    await screen.findByText('مستلم التنبيه الأول');

    let resolveNext: ((value: unknown) => void) | undefined;
    get.mockReturnValueOnce(
      new Promise((resolve) => {
        resolveNext = resolve;
      }),
    );
    rerender(withQueryClient(queryClient, <RecipientsModal alertId={6} onClose={vi.fn()} />));

    await waitFor(() =>
      expect(screen.queryByText('مستلم التنبيه الأول')).not.toBeInTheDocument(),
    );
    resolveNext?.({ data: [recipient(3, 'مستلم التنبيه الثاني')] });
    expect(await screen.findByText('مستلم التنبيه الثاني')).toBeInTheDocument();
  });

  it('فتح التنبيه نفسه مرة أخرى لا يكرر الطلب (مفتاح مشترك)', async () => {
    get.mockResolvedValue({ data: [recipient(2, 'محامٍ ثانٍ')] });
    const first = renderWithQueryClient(
      <RecipientsModal alertId={5} onClose={vi.fn()} />,
    );
    await screen.findByText('محامٍ ثانٍ');
    expect(get).toHaveBeenCalledTimes(1);
    first.unmount();

    // إعادة تركيب حوار بنفس المعرّف على العميل نفسه: البيانات حديثة فلا طلب.
    const second = renderWithQueryClient(
      <RecipientsModal alertId={5} onClose={vi.fn()} />,
      first.queryClient,
    );
    await screen.findByText('محامٍ ثانٍ');
    expect(get).toHaveBeenCalledTimes(1);
    second.unmount();
  });
});
