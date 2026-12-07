// اختبارات صفة «الجهة العامة طالبة ترميم» في النموذج: الخيار، تسمية القسم، الرسالة، والحمولة.
// vi.hoisted/vi.mock تُكرَّر عمدًا — vitest يعزل الملفات (نمط ملفات DocumentForm الموزّعة).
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

describe('DocumentForm · صفة «الجهة العامة طالبة ترميم»', () => {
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

  it('يعرض الخيار ويُظهر أقسام «طالبة تنفيذ» مع تسمية القسم «طالب التنفيذ (طالب الترميم)»', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByLabelText('الجهة العامة طالبة ترميم'));

    expect(screen.getByText('طالب التنفيذ (طالب الترميم)')).toBeInTheDocument();
    // مسار «طالبة تنفيذ» كاملًا: تاريخ قيد الملف حاضر (بخلاف «منفذ عليها»/«متدخلة»).
    expect(screen.getByLabelText('تاريخ قيد الملف')).toBeInTheDocument();
    expect(screen.queryByLabelText('كيفية تنفيذ الملف')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('تاريخ التدخل')).not.toBeInTheDocument();
  });

  /** تعبئة حقول «الملف المرمم» الإلزامية (الرقم + السنة) — النوع اختياري. */
  async function fillRestoredFileFields(user: ReturnType<typeof userEvent.setup>) {
    // وسم الإلزام نجمة زخرفية (aria-hidden) داخل وسم الحقل — لذا يُطابق النص جزئيًا.
    await user.type(screen.getByLabelText(/رقم الملف المرمم/), '٩٠٠');
    await user.selectOptions(screen.getByLabelText(/سنة الملف المرمم/), '2020');
  }

  it('يعرض حقول «الملف المرمم» للترميم فقط (لا لطالبة التنفيذ)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByLabelText(/رقم الملف المرمم/)).not.toBeInTheDocument();

    await user.click(screen.getByLabelText('الجهة العامة طالبة ترميم'));

    const numberInput = screen.getByLabelText(/رقم الملف المرمم/);
    expect(numberInput).toBeInTheDocument();
    expect(screen.getByLabelText(/سنة الملف المرمم/)).toBeInTheDocument();
    expect(screen.getByLabelText('نوع الملف المرمم')).toBeInTheDocument();

    // وسم الإلزام: النجمة زخرفية (aria-hidden) فلا تشوّه الاسم الميسور، و`aria-required`
    // على الرقم/السنة فقط؛ والنوع اختياري. الحقول أيضاً تحمل name/autocomplete.
    expect(numberInput).toHaveAttribute('aria-required', 'true');
    expect(numberInput).toHaveAttribute('name', 'restoredFileNumber');
    expect(numberInput).toHaveAttribute('autocomplete', 'off');
    expect((numberInput as HTMLInputElement).labels?.[0]?.textContent).toContain('*');
    expect(screen.getByRole('textbox', { name: 'رقم الملف المرمم' })).toBe(numberInput);
    expect(screen.getByLabelText(/سنة الملف المرمم/)).toHaveAttribute('aria-required', 'true');

    const typeInput = screen.getByLabelText('نوع الملف المرمم');
    expect(typeInput).not.toHaveAttribute('aria-required');
    expect((typeInput as HTMLInputElement).labels?.[0]?.textContent).not.toContain('*');
  });

  it('يرفض الحفظ بلا رقم الملف المرمم ثم بلا سنته', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByLabelText('الجهة العامة طالبة ترميم'));
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(
      screen.getByText('رقم الملف المرمم مطلوب لملف «الجهة العامة طالبة ترميم»'),
    ).toBeInTheDocument();

    await user.type(screen.getByLabelText(/رقم الملف المرمم/), '900');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(
      screen.getByText('سنة الملف المرمم مطلوبة لملف «الجهة العامة طالبة ترميم»'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يرسل generalEntitySide=restoration مع حقول الملف المرمم (ويطبّع أرقامها)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByLabelText('الجهة العامة طالبة ترميم'));
    await user.type(screen.getByLabelText('رقم الملف'), '520');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');
    await user.type(screen.getByLabelText('تاريخ قيد الملف'), '1/8/2026');
    await fillRestoredFileFields(user);
    await user.type(screen.getByLabelText('نوع الملف المرمم'), 'صلح');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.generalEntitySide).toBe('restoration');
    expect(payload.contractTypeSelector).toBe('مصرفي');
    expect(payload.fileRegistrationDate).toBe('1/8/2026');
    expect(payload.executedStatus).toBe('');
    expect(payload.interventionDate).toBeFalsy();
    expect(payload.restoredFileNumber).toBe('900');
    expect(payload.restoredFileYear).toBe('2020');
    expect(payload.restoredFileType).toBe('صلح');
  });

  it('في التعديل يعرض تسمية الصفة والقسم ويُعبّئ حقول الملف المرمم من المستند', async () => {
    await renderEdit({
      generalEntitySide: 'restoration',
      restoredFileNumber: '900',
      restoredFileType: 'صلح',
      restoredFileYear: '2020',
    });

    expect(screen.getByText('الجهة العامة طالبة ترميم')).toBeInTheDocument();
    expect(screen.getByText('طالب التنفيذ (طالب الترميم)')).toBeInTheDocument();
    expect(screen.getByLabelText(/رقم الملف المرمم/)).toHaveValue('900');
    expect(screen.getByLabelText('نوع الملف المرمم')).toHaveValue('صلح');
    expect(screen.getByLabelText(/سنة الملف المرمم/)).toHaveValue('2020');
  });

  it('رسالة الربط السجلي تتبع الصفة: «الطالبة للترميم» لا «للتنفيذ»', async () => {
    const user = userEvent.setup();
    await renderEdit({
      generalEntitySide: 'restoration',
      applicantPublicEntities: [
        { id: 4, name: 'وزارة التعليم', branch: '', governorate: 'دمشق' },
      ],
    } as Partial<DocumentResponse>);

    // تعبئة حقول المصدر الإلزامية أولًا، حتى تصل الرسالة إلى فحص الربط السجلي المقصود.
    await fillRestoredFileFields(user);
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(
      screen.getByText('يجب اختيار جميع الجهات العامة الطالبة للترميم من السجل المرجعي قبل الحفظ'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
    expect(api.put).not.toHaveBeenCalled();
  });
});
