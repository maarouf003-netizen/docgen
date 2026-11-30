import { describe, expect, it, vi, beforeEach } from 'vitest';
import { screen } from '@testing-library/react';
import TransferAllFilesModal from './TransferAllFilesModal';
import { renderWithQueryClient } from '../test/queryClient';
import { api } from '../api/client';
import type { LawyerListItem } from '../types';

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));

const get = api.get as unknown as ReturnType<typeof vi.fn>;

function lawyer(id: number, name: string): LawyerListItem {
  return { id, username: `l${id}`, fullName: name, isActive: true, branchId: 1, branchName: 'دمشق' };
}

describe('TransferAllFilesModal', () => {
  beforeEach(() => {
    get.mockReset();
  });

  it('فشل عدّاد المالك يُعلن خطأً ولا يعرض عدّادًا كاذبًا', async () => {
    get.mockRejectedValueOnce(new Error('تعذر جلب العدد'));
    renderWithQueryClient(
      <TransferAllFilesModal
        sourceLawyer={lawyer(1, 'المحامي المصدر')}
        lawyers={[lawyer(1, 'المحامي المصدر'), lawyer(2, 'المحامي الهدف')]}
        onClose={vi.fn()}
        onTransferred={vi.fn()}
      />,
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('تعذر جلب العدد');
    expect(screen.queryByText(/ملفًا/)).not.toBeInTheDocument();
  });
});
