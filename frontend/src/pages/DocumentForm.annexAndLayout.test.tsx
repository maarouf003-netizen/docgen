// ملف اختبار موزّع من DocumentForm.test.tsx (سابقًا ملفًا أحاديًا ضخمًا).
// vi.hoisted/vi.mock تُكرَّر عمدًا في كل ملف موزَّع — vitest يعزل الملفات وكذا تقلبات المحاكاة.
// كتلة الاستيراد كاملة إلزامية (لا تختصرها — أي نقص يكسر tsc/oxlint):
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import DocumentForm from './DocumentForm';
import { renderWithQueryClient } from '../test/queryClient';
import { api } from '../api/client';
import type { DocumentResponse } from '../types';
import { mockDoc } from './test/documentFormFixtures'; // البيانات الخام المشتركة (§7.3)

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

describe('DocumentForm · ملحق العقد والتخطيط', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    paramsMock.id = undefined;
    useAuthMock.mockReturnValue({ user: { role: 'lawyer' } });
  });

  async function renderEdit(doc: DocumentResponse = mockDoc) {
    paramsMock.id = '1';
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: doc });
renderWithQueryClient(<DocumentForm />);
    return screen.findByRole('button', { name: 'حفظ التعديلات' }, { timeout: 5000 });
  }

  it('يوسّع حقل عنوان المقترض والكفيل عمودين ليستغلا الخلية الفارغة المجاورة', async () => {
    const user = userEvent.setup();
    const { container } = renderWithQueryClient(<DocumentForm />);

    const borrowerAddress = container.querySelector('#borrowerAddress') as HTMLElement;
    expect(borrowerAddress.closest('.md\\:col-span-2')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const guarantorCard = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    const guarantorAddress = Array.from(guarantorCard.querySelectorAll('input')).find(
      (el) => el.previousElementSibling?.textContent === 'العنوان',
    ) as HTMLElement;
    expect(guarantorAddress.closest('.md\\:col-span-2')).toBeTruthy();
  });


  it('يحاذي زر «إضافة ممثل شرعي» إلى الجهة المقابلة (نهاية الصف) في قسمي المقترض والكفيل', () => {
    renderWithQueryClient(<DocumentForm />);

    const repButtons = screen.getAllByRole('button', { name: '＋ إضافة ممثل شرعي' });
    expect(repButtons.length).toBeGreaterThan(0);
    repButtons.forEach((btn) => {
      const wrapper = btn.parentElement as HTMLElement;
      expect(wrapper.className).toContain('justify-end');
    });
  });


  it('يعرض أسماء الحقول بخط عريض في الإدخال الجديد', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    ['الاسم', 'نوع العنوان', 'العنوان', 'المبلغ المطالب به'].forEach((name) => {
      const labels = screen.getAllByText(name);
      expect(labels.length).toBeGreaterThan(0);
      labels.forEach((el) => expect(el.className).toContain('font-bold'));
    });

    // تفاصيل الهوية تظهر بعد زر «أدخل باقي تفاصيل الهوية» بأسماء عريضة أيضًا.
    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    ['اسم الأم', 'مكان وتاريخ الولادة', 'مكان ورقم القيد', 'الرقم الوطني'].forEach((name) => {
      const labels = screen.getAllByText(name);
      expect(labels.length).toBeGreaterThan(0);
      labels.forEach((el) => expect(el.className).toContain('font-bold'));
    });
  });


  it('يعرض أسماء الحقول بخط عريض عند التعديل', async () => {
    const user = userEvent.setup();
    await renderEdit();

    ['الاسم', 'نوع العنوان', 'العنوان'].forEach((name) => {
      const labels = screen.getAllByText(name);
      expect(labels.length).toBeGreaterThan(0);
      labels.forEach((el) => expect(el.className).toContain('font-bold'));
    });

    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    ['اسم الأم', 'مكان وتاريخ الولادة', 'مكان ورقم القيد', 'الرقم الوطني'].forEach((name) => {
      const labels = screen.getAllByText(name);
      expect(labels.length).toBeGreaterThan(0);
      labels.forEach((el) => expect(el.className).toContain('font-bold'));
    });
  });


  it('يضع «نوع العنوان» قبل «العنوان/الوكيل» في قسمي المقترض والكفيل', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    const typeSelect = screen.getByLabelText('نوع العنوان', { selector: '#borrowerAddressType' });
    const addressInput = screen.getByLabelText('العنوان', { selector: '#borrowerAddress' });
    expect(typeSelect.compareDocumentPosition(addressInput) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    const gTypeSelect = card.querySelector('select') as HTMLSelectElement;
    const gAddress = Array.from(card.querySelectorAll('input')).find(
      (el) => el.previousElementSibling?.textContent === 'العنوان',
    ) as HTMLInputElement;
    expect(gTypeSelect.compareDocumentPosition(gAddress) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });


  it('يعرض افتراضيات «مصرفي» مثل تطبيق سطح المكتب', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    expect(screen.getByLabelText('نوع السند')).toHaveValue('مصرفي');
    expect(screen.getByText('المبلغ المطالب به')).toBeInTheDocument();
    expect(screen.getByText('نوع العقد')).toBeInTheDocument();
    expect(screen.getByText('رقم العقد')).toBeInTheDocument();
    expect(screen.getByText('تاريخ العقد')).toBeInTheDocument();
    expect(screen.getByText('بيانات المقترض')).toBeInTheDocument();
    expect(screen.getByText('الكفلاء')).toBeInTheDocument();
    // لا بطاقة كفيل فارغة افتراضيًا: تظهر عبر زر الإضافة فقط.
    expect(screen.queryByText('كفيل 1')).not.toBeInTheDocument();
    expect(screen.getByText('+ إضافة كفيل (شخص طبيعي)')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    expect(screen.getByText('كفيل 1')).toBeInTheDocument();

    expect(screen.queryByText('المتضمن')).not.toBeInTheDocument();
    expect(screen.queryByText(/المبلغ كتابة/)).not.toBeInTheDocument();
  });


  it('يضيف ملحق العقد للمصرفي ويرسله مع بيانات السند عند الحفظ', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: 'إضافة ملحق' }));
    expect(screen.getByLabelText('نوع الملحق')).toBeInTheDocument();
    expect(screen.getByLabelText('رقم الملحق')).toBeInTheDocument();
    expect(screen.getByLabelText('تاريخ الملحق')).toBeInTheDocument();

    await user.type(screen.getByLabelText('نوع الملحق'), 'تعديل');
    await user.type(screen.getByLabelText('رقم الملحق'), 'A-42');
    await user.type(screen.getByLabelText('تاريخ الملحق'), '15/3/2026');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.annexes).toEqual([
      { sequence: 0, annexType: 'تعديل', annexNumber: 'A-42', annexDate: '15/3/2026' },
    ]);
    // الحقول المفردة القديمة تُرسل فارغة (قراءة فقط خادميًا).
    expect(payload.annexType).toBe('');
    expect(payload.annexNumber).toBe('');
    expect(payload.annexDate).toBe('');
  });


  it('يضيف ملحقين للمصرفي ويرسلهما بالترتيب في نفس الملف', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: 'إضافة ملحق' }));
    await user.type(screen.getByLabelText('نوع الملحق'), 'تعديل');
    await user.type(screen.getByLabelText('رقم الملحق'), 'A-1');
    await user.type(screen.getByLabelText('تاريخ الملحق'), '1/1/2026');

    await user.click(screen.getByRole('button', { name: 'إضافة ملحق' }));
    expect(screen.getByLabelText('نوع الملحق 2')).toBeInTheDocument();
    await user.type(screen.getByLabelText('نوع الملحق 2'), 'تمديد');
    await user.type(screen.getByLabelText('رقم الملحق 2'), 'A-2');
    await user.type(screen.getByLabelText('تاريخ الملحق 2'), '2/2/2026');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.annexes).toEqual([
      { sequence: 0, annexType: 'تعديل', annexNumber: 'A-1', annexDate: '1/1/2026' },
      { sequence: 0, annexType: 'تمديد', annexNumber: 'A-2', annexDate: '2/2/2026' },
    ]);
  });


  it('يخفي زر «إضافة ملحق» للعقد العادي', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'عادي');
    expect(screen.queryByRole('button', { name: 'إضافة ملحق' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('نوع الملحق')).not.toBeInTheDocument();
  });


  it('يعرض بيانات الملحق المحفوظة عند تعديل عقد مصرفي ويسمح بإزالتها', async () => {
    await renderEdit({
      ...mockDoc,
      contractTypeSelector: 'مصرفي',
      annexType: 'تعديل',
      annexNumber: 'A-42',
      annexDate: '15/3/2026',
    });

    expect(screen.getByLabelText('نوع الملحق')).toHaveValue('تعديل');
    expect(screen.getByLabelText('رقم الملحق')).toHaveValue('A-42');
    expect(screen.getByLabelText('تاريخ الملحق')).toHaveValue('15/3/2026');
    const annexCard = screen.getByText('الملحق 1').closest('.rounded-lg') as HTMLElement;
    expect(within(annexCard).getByRole('button', { name: '✖ حذف' })).toBeInTheDocument();
  });


  it('يزيل الملحق المحفوظ عند الضغط على «حذف» في صفه ويُرسل قائمة فارغة عند الحفظ', async () => {
    const user = userEvent.setup();
    await renderEdit({
      ...mockDoc,
      contractTypeSelector: 'مصرفي',
      annexType: 'تعديل',
      annexNumber: 'A-42',
      annexDate: '15/3/2026',
    });

    const annexCard = screen.getByText('الملحق 1').closest('.rounded-lg') as HTMLElement;
    await user.click(within(annexCard).getByRole('button', { name: '✖ حذف' }));
    expect(screen.queryByLabelText('نوع الملحق')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('رقم الملحق')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('تاريخ الملحق')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إضافة ملحق' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /حفظ التعديلات/ }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.annexes).toEqual([]);
    expect(payload.annexType).toBe('');
    expect(payload.annexNumber).toBe('');
    expect(payload.annexDate).toBe('');
  });


  it('يخفي «فرع الملف» من النموذج (يُحفظ تلقائيًا) ويعرض «فرع الجهة» مع بقية حقول المعلومات الأساسية', () => {
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByLabelText('فرع الملف')).not.toBeInTheDocument();
    expect(screen.getByLabelText('فرع الجهة 1')).toBeInTheDocument();
    expect(screen.getByLabelText('فرع الجهة 1')).toHaveAttribute('placeholder', 'الفرع');
    expect(screen.getByLabelText('رقم كتاب الجهة العامة')).toBeInTheDocument();
    expect(screen.getByLabelText('تاريخ كتاب الجهة العامة')).toBeInTheDocument();
    expect(screen.getByLabelText('رقم تحت رفع')).toBeInTheDocument();
    expect(screen.getByLabelText('تاريخ قيد الملف')).toBeInTheDocument();
    expect(screen.getByLabelText('تاريخ إلقاء حجز المنظومة')).toBeInTheDocument();
  });


  it('يحفظ «فرع الملف» تلقائيًا من فرع المحامي دون إظهاره في النموذج', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', branchName: 'الفرع الرئيسي - دمشق' } });
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByLabelText('فرع الملف')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.branchName).toBe('الفرع الرئيسي - دمشق');
  });

});
