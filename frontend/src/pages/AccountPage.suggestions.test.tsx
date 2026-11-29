import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import AccountPage from './AccountPage';
import { renderWithQueryClient } from '../test/queryClient';

const { apiMock, authMock } = vi.hoisted(() => ({
  apiMock: { get: vi.fn(), post: vi.fn() },
  authMock: vi.fn(),
}));

vi.mock('../api/client', () => ({
  api: apiMock,
  getApiErrorMessage: (error: unknown) =>
    (error as { message?: string })?.message ?? 'حدث خطأ غير متوقع',
}));
vi.mock('../auth/useAuth', () => ({ useAuth: () => authMock() }));

/** نافذة الاقتراح مختصرة إلى زر ينادي `onSent` — نختبر عقد الإبطال لا النموذج. */
vi.mock('../components/SuggestionDialog', () => ({
  SuggestionDialog: ({ onSent }: { onSent: () => void }) => (
    <div role="dialog" aria-label="اقتراح">
      <button type="button" onClick={onSent}>أُرسل الاقتراح</button>
    </div>
  ),
}));

beforeEach(() => {
  vi.clearAllMocks();
  authMock.mockReturnValue({
    user: { id: 1, username: 'lawyer1', fullName: 'أحمد', role: 'lawyer' },
    logout: vi.fn(),
  });
  apiMock.get.mockImplementation((url: string) => {
    if (url === '/stats/me') return Promise.resolve({ data: { totalFiles: 12 } });
    if (url === '/personal-reminders') return Promise.resolve({ data: [] });
    if (url === '/alerts/unread-count') return Promise.resolve({ data: { count: 0 } });
    if (url === '/app-suggestions') return Promise.resolve({ data: [] });
    return Promise.resolve({ data: {} });
  });
});

describe('AccountPage — إبطال اقتراحاتي بعد الإرسال', () => {
  it('إرسال اقتراح يعيد جلب سجل اقتراحاتي (إبطال المفتاح)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<AccountPage />);
    await screen.findByText('لا اقتراحات بعد — رأيك يطوّر التطبيق.');
    const callsBefore = apiMock.get.mock.calls.filter(([url]) => url === '/app-suggestions').length;

    await user.click(screen.getByRole('button', { name: 'إرسال اقتراح لتطوير التطبيق' }));
    await user.click(await screen.findByRole('button', { name: 'أُرسل الاقتراح' }));

    await waitFor(() => {
      const callsAfter = apiMock.get.mock.calls.filter(([url]) => url === '/app-suggestions').length;
      expect(callsAfter).toBe(callsBefore + 1);
    });
    expect(screen.getByText('تم إرسال اقتراحك إلى المشرف — شكرًا لك.')).toBeInTheDocument();
  });
});
