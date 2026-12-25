import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import { DocumentGenerationSection } from './DocumentGenerationSection';
import { api } from '../../api/client';
import type { DocumentResponse } from '../../types';

vi.mock('../../utils/documentGeneration', () => ({
  DOCUMENT_GENERATION_ENABLED: false,
  DOCUMENT_GENERATION_DISABLED_MESSAGE: 'الميزة معطلة حاليًا لحين توحيد النماذج المولدة',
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

describe('DocumentGenerationSection — حالة التعطيل (DOCUMENT_GENERATION_ENABLED=false)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('يعرض رسالة التعطيل ولا يعرض أي أزرار توليد ولا يستدعي الـAPI', () => {
    render(<DocumentGenerationSection doc={doc} id="1" />);

    expect(screen.getByRole('status')).toBeInTheDocument();
    expect(screen.getByText('توليد المستندات معطّل')).toBeInTheDocument();
    expect(
      screen.getByText('الميزة معطلة حاليًا لحين توحيد النماذج المولدة'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'توليد' })).not.toBeInTheDocument();
    expect(screen.queryByText('المستندات الأساسية')).not.toBeInTheDocument();
    expect(screen.queryByText('إخطار تنفيذي')).not.toBeInTheDocument();
    expect(api.get).not.toHaveBeenCalled();
    expect(api.post).not.toHaveBeenCalled();
  });
});
