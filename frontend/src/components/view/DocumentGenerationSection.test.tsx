import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { DocumentGenerationSection } from './DocumentGenerationSection';
import { api } from '../../api/client';
import type { DocumentResponse } from '../../types';

vi.mock('../../utils/documentGeneration', () => ({
  DOCUMENT_GENERATION_ENABLED: true,
  DOCUMENT_GENERATION_DISABLED_MESSAGE: '',
}));

vi.mock('../../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn() },
}));

vi.mock('../../utils/download', () => ({
  downloadBlob: vi.fn(),
}));

const doc = {
  id: 1,
  borrowerName: 'أحمد',
  borrowerFather: 'خالد',
  borrowerFamily: 'الخطيب',
  contractTypeSelector: 'عادي',
  guarantors: [],
  assets: [],
  borrowerHeirs: [],
} as unknown as DocumentResponse;

describe('DocumentGenerationSection — عقد التوليد (M-11)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: new Blob(['docx']),
      headers: { 'content-disposition': 'attachment; filename="doc.docx"' },
    });
  });

  it('يولّد المستند عبر POST لا GET (التوليد يكتب عدّاد الطباعة)', async () => {
    const user = userEvent.setup();
    render(<DocumentGenerationSection doc={doc} id="1" />);

    const row = screen.getByText('استدعاء تنفيذي').closest('div') as HTMLElement;
    await user.click(within(row).getByRole('button', { name: 'توليد' }));

    await waitFor(() =>
      expect(api.post).toHaveBeenCalledWith(
        '/documents/1/generate',
        null,
        expect.objectContaining({
          params: { template: '001', recipient: 0 },
          responseType: 'blob',
        }),
      ),
    );
    expect(api.get).not.toHaveBeenCalled();
  });
});
