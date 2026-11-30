import { describe, expect, it, vi, beforeEach } from 'vitest';
import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, waitFor } from '@testing-library/react';
import ReviewDetail from './ReviewDetail';
import { createTestQueryClient } from '../test/queryClient';
import type { ReviewLetterDto } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
  getApiErrorMessage: () => 'خطأ',
}));

vi.mock('react-router-dom', () => ({
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => <a href={to}>{children}</a>,
  useParams: () => ({ id: '7' }),
}));

import { api } from '../api/client';

const LETTER: ReviewLetterDto = {
  id: 7,
  letterNumber: '12',
  letterDate: '2026-08-01T09:00:00Z',
  isAnswered: false,
  branchId: 1,
  lawyerName: 'محامي صاحب الكتاب',
  hasUnseenReply: true,
  messages: [
    {
      id: 1,
      kind: 'letter',
      bodyHtml: '<p>نص الكتاب</p>',
      messageNumber: '12',
      messageDate: '2026-08-01T09:00:00Z',
      authorId: 5,
      authorName: 'محامي صاحب الكتاب',
      authorRole: 'lawyer',
    },
  ],
  createdAt: '2026-08-01T09:00:00Z',
};

beforeEach(() => {
  vi.clearAllMocks();
  useAuthMock.mockReturnValue({ user: { id: 5, role: 'lawyer' }, hasFullAccess: false });
  (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: LETTER });
  (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
});

describe('ReviewDetail — P6-01g/4', () => {
  it('يبطل قائمة المطالعات المخزَّنة بعد تعليم الرد مقروءًا', async () => {
    const queryClient = createTestQueryClient();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');
    render(
      <QueryClientProvider client={queryClient}>
        <ReviewDetail />
      </QueryClientProvider>,
    );

    await waitFor(() =>
      expect(api.post).toHaveBeenCalledWith('/review-letters/7/mark-replies-seen'),
    );
    expect(api.post).toHaveBeenCalledTimes(1);
    await waitFor(() =>
      expect(invalidate).toHaveBeenCalledWith({ queryKey: ['review-letters', 'list'] }),
    );

    // إعادة جلب التفاصيل لا تُكرر تعليم «الرد مقروءًا» (حارس `seenForRef`).
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['review-letters', 'detail', '7'] });
    });
    await waitFor(() => expect(api.get).toHaveBeenCalledTimes(2));
    expect(api.post).toHaveBeenCalledTimes(1);
  });
});
