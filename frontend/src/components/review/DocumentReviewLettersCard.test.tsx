import { beforeEach, describe, expect, it, vi } from 'vitest';
import { renderWithQueryClient } from '../../test/queryClient';
import DocumentReviewLettersCard from './DocumentReviewLettersCard';
import { api } from '../../api/client';

vi.mock('../../api/client', () => ({
  api: { get: vi.fn() },
  getApiErrorMessage: () => 'خطأ',
}));

const get = api.get as unknown as ReturnType<typeof vi.fn>;

describe('DocumentReviewLettersCard — 403', () => {
  beforeEach(() => {
    get.mockReset();
  });

  it('403 تُخفي البطاقة كليًا بلا تنبيه داخلي ولا طلب مكرر', async () => {
    get.mockRejectedValue({ response: { status: 403 } });
    const { container } = renderWithQueryClient(
      <DocumentReviewLettersCard documentId={5} documentTitle="ملف" canCreate={false} />,
    );

    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(1));
    await vi.waitFor(() => expect(container).toBeEmptyDOMElement());
    expect(get).toHaveBeenCalledWith('/review-letters/document/5', expect.anything());
  });
});
