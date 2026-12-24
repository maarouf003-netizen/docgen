import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import DocumentForm from './DocumentForm';
import { renderWithQueryClient } from '../test/queryClient';
import { api } from '../api/client';
import type { DocumentResponse } from '../types';
import { mockDoc } from './test/documentFormFixtures';

const { navigateMock, paramsMock, useAuthMock } = vi.hoisted(() => ({
  navigateMock: vi.fn(),
  paramsMock: { id: undefined as string | undefined },
  useAuthMock: vi.fn(),
}));

vi.mock('react-router-dom', () => ({
  useNavigate: () => navigateMock,
  useParams: () => paramsMock,
  Link: ({ children, to }: { children: ReactNode; to: string }) => <a href={to}>{children}</a>,
}));

vi.mock('../auth/useAuth', () => ({ useAuth: () => useAuthMock() }));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return { ...original, api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() } };
});

describe('DocumentForm · قرار الحجز الاحتياطي', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    paramsMock.id = undefined;
    useAuthMock.mockReturnValue({ user: { role: 'lawyer' } });
  });

  async function renderEdit(doc: Partial<DocumentResponse>) {
    paramsMock.id = '1';
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { ...mockDoc, ...doc } });
    renderWithQueryClient(<DocumentForm />);
    return screen.findByRole('button', { name: 'حفظ التعديلات' }, { timeout: 5000 });
  }

  it('يفتح خيار «احتياطي» لطالبة التنفيذ فقط ويُظهر نوع الحجز الافتراضي عادي وحقول العادي بلا ملاحق', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    const typeSelect = screen.getByLabelText('نوع السند') as HTMLSelectElement;
    expect(Array.from(typeSelect.options).map((o) => o.textContent)).toEqual([
      'مصرفي',
      'عادي',
      'احتياطي',
    ]);
    expect(screen.queryByLabelText(/نوع الحجز الاحتياطي/)).not.toBeInTheDocument();

    await user.selectOptions(typeSelect, 'احتياطي');
    const kind = screen.getByLabelText(/نوع الحجز الاحتياطي/) as HTMLSelectElement;
    expect(kind).toHaveValue('عادي');
    expect(kind).toHaveAttribute('aria-required', 'true');
    expect(Array.from(kind.options).map((o) => o.textContent)).toEqual(['عادي', 'مصرفي']);
    expect(screen.getByLabelText('المحكمة مصدرة القرار')).toBeInTheDocument();
    expect(screen.getByLabelText('المتضمن')).toBeInTheDocument();
    expect(screen.getByLabelText('رقم أساس الدعوى')).toBeInTheDocument();
    const dateField = screen.getByLabelText('تاريخ القرار');
    const baseField = screen.getByLabelText('رقم أساس الدعوى');
    expect(dateField.compareDocumentPosition(baseField) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getByLabelText('ملاحظات')).toBeInTheDocument();
    expect(screen.queryByPlaceholderText('اكتب القرارات الأخرى هنا...')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'إضافة ملحق' })).not.toBeInTheDocument();

    await user.selectOptions(kind, 'مصرفي');
    await user.type(baseField, '١٢٣/٢٠٢٦');
    await user.type(screen.getByLabelText('ملاحظات'), 'ملاحظة احتياطي');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));
    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.contractTypeSelector).toBe('احتياطي');
    expect(payload.precautionaryType).toBe('مصرفي');
    expect(payload.lawsuitBaseNumber).toBe('123/2026');
    expect(payload.inclusionNotes).toBe('ملاحظة احتياطي');
  });

  it('عند اختيار «احتياطي» ثم تبديل الصفة يُصفَّر نوع الحجز ويعود النوع الافتراضي', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'احتياطي');
    expect(screen.getByLabelText(/نوع الحجز الاحتياطي/)).toBeInTheDocument();

    await user.click(screen.getByLabelText('الجهة العامة طالبة ترميم'));
    expect(screen.queryByLabelText(/نوع الحجز الاحتياطي/)).not.toBeInTheDocument();
    expect(screen.getByLabelText('نوع السند')).toHaveValue('مصرفي');

    await user.click(screen.getByLabelText('الجهة العامة طالبة التنفيذ'));
    await user.selectOptions(screen.getByLabelText('نوع السند'), 'احتياطي');
    await user.click(screen.getByLabelText('الجهة العامة منفذ عليها'));
    expect(screen.queryByLabelText('نوع السند')).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/نوع الحجز الاحتياطي/)).not.toBeInTheDocument();
  });

  it('في تعديل ملف احتياطي: نوع السند مقفل ونوع الحجز قابل للتعديل ولا يظهر زر إضافة متدخل', async () => {
    const user = userEvent.setup();
    await renderEdit({
      generalEntitySide: 'applicant',
      contractTypeSelector: 'احتياطي',
      precautionaryType: 'مصرفي',
      lawsuitBaseNumber: '55/2026',
      inclusionNotes: 'ملاحظة قائمة',
    });

    const typeSelect = screen.getByLabelText('نوع السند') as HTMLSelectElement;
    expect(typeSelect).toBeDisabled();
    expect(typeSelect).toHaveValue('احتياطي');
    expect(screen.getByText('نوع السند لا يُغيَّر بعد الإنشاء.')).toBeInTheDocument();
    const kind = screen.getByLabelText(/نوع الحجز الاحتياطي/) as HTMLSelectElement;
    expect(kind).toBeEnabled();
    expect(kind).toHaveValue('مصرفي');
    const baseField = screen.getByLabelText('رقم أساس الدعوى') as HTMLInputElement;
    expect(baseField).toHaveValue('55/2026');
    expect(screen.getByLabelText('ملاحظات')).toBeInTheDocument();
    expect(screen.queryByPlaceholderText('اكتب القرارات الأخرى هنا...')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /إضافة متدخل/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /إضافة متدخل/ })).not.toBeInTheDocument();

    await user.selectOptions(kind, 'عادي');
    await user.clear(baseField);
    await user.type(baseField, ' 77/2026 ');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));
    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.contractTypeSelector).toBe('احتياطي');
    expect(payload.precautionaryType).toBe('عادي');
    expect(payload.lawsuitBaseNumber).toBe('77/2026');
    expect(payload.inclusionNotes).toBe('ملاحظة قائمة');
  });

  it('في إنشاء ملف غير احتياطي لا يُظهر خيار «احتياطي» لبقية الصفات', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByLabelText('الجهة العامة متدخلة'));
    expect(Array.from((screen.getByLabelText('نوع السند') as HTMLSelectElement).options).map((o) => o.textContent))
      .toEqual(['مصرفي', 'عادي']);
  });
});
