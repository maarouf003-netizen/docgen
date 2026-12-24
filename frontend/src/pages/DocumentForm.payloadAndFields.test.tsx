// ملف اختبار موزّع من DocumentForm.test.tsx (سابقًا ملفًا أحاديًا ضخمًا).
// vi.hoisted/vi.mock تُكرَّر عمدًا في كل ملف موزَّع — vitest يعزل الملفات وكذا تقلبات المحاكاة.
// كتلة الاستيراد كاملة إلزامية (لا تختصرها — أي نقص يكسر tsc/oxlint):
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within, waitFor } from '@testing-library/react';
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

describe('DocumentForm · الحقول والحمولات', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    paramsMock.id = undefined;
    useAuthMock.mockReturnValue({ user: { role: 'lawyer' } });
  });

  async function renderEdit(doc: DocumentResponse = mockDoc) {
    paramsMock.id = '1';
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: doc });
renderWithQueryClient(<DocumentForm />);
    // `findByText` بدل `findByRole`: حساب الاسم القابل للوصول لشجرة فيها 49 بطاقة
    // كفيل (بعد ربط الملصقات في P6-03e) مكلف جدًا في jsdom؛ نص الزر يكفي للانتظار.
    return screen.findByText('حفظ التعديلات', {}, { timeout: 5000 });
  }

  it('يتحمل استجابة تعديل ناقصة المصفوفات دون انهيار (تطبيع حد الثقة)', async () => {
    const stripped: DocumentResponse = { ...mockDoc };
    delete (stripped as Partial<DocumentResponse>).guarantors;
    delete (stripped as Partial<DocumentResponse>).assets;
    delete (stripped as Partial<DocumentResponse>).executionApplicants;
    delete (stripped as Partial<DocumentResponse>).executedPublicEntities;
    delete (stripped as Partial<DocumentResponse>).executedNaturalPersons;

    await renderEdit(stripped);

    expect(screen.getByDisplayValue('أحمد')).toBeInTheDocument();
    // المحرر اليدوي للوقوعات أُلغي — النموذج نفسه يبقى سليمًا.
    expect(screen.queryByText('وقوعات الملف')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'حفظ التعديلات' })).toBeInTheDocument();
  });


  it('يملأ «المحافظة» للجهة الطالبة تلقائيًا من فرع المحامي كحقل مقفل لا يقبل تحريرًا يدويًا', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', branchName: 'الفرع الرئيسي - دمشق' } });
    renderWithQueryClient(<DocumentForm />);

    const governorate = screen.getByLabelText('المحافظة 1');
    expect(governorate).toHaveValue('دمشق');
    expect(governorate).toHaveAttribute('readonly');
    expect(screen.getByLabelText('اسم الجهة 1')).toHaveAttribute('readonly');
    expect(screen.getByLabelText('فرع الجهة 1')).toHaveAttribute('readonly');
  });


  it('يملأ «المحافظة» تلقائيًا عند إضافة جهة جديدة طالبة للتنفيذ', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', branchName: 'فرع حلب' } });
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: /إضافة جهة/ }));
    expect(screen.getByLabelText('المحافظة 1')).toHaveValue('حلب');
    expect(screen.getByLabelText('المحافظة 2')).toHaveValue('حلب');
  });


  it('يرسل تاريخ قيد الملف مع بيانات الملف عند الحفظ', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('تاريخ قيد الملف'), '1/8/2026');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.fileRegistrationDate).toBe('1/8/2026');
  });


  it('يمنع الحفظ عند إدخال رقم وسنة الملف دون تاريخ قيد', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('رقم الملف'), '520');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(screen.getByText('تاريخ قيد الملف مطلوب عند إدخال رقم الملف وسنة الملف')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
    expect(navigateMock).not.toHaveBeenCalled();
  });


  it('يسمح بالحفظ عند إدخال رقم وسنة الملف مع تاريخ قيد وينتقل لتفاصيل الملف المُنشأ', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValueOnce({ data: { id: 501 } });
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('رقم الملف'), '520');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');
    await user.type(screen.getByLabelText('تاريخ قيد الملف'), '1/8/2026');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/documents/501'));
    expect(navigateMock).toHaveBeenCalledWith('/documents/501');
  });


  it('قائمة سنة الملف بلا مستقبل وافتراضيها السنة الجارية', () => {
    renderWithQueryClient(<DocumentForm />);

    const select = screen.getByLabelText('سنة الملف') as HTMLSelectElement;
    const options = Array.from(select.options).map((o) => o.value).filter(Boolean);
    const currentYear = new Date().getFullYear();
    expect(options).toContain(String(currentYear));
    expect(options.every((y) => Number(y) <= currentYear)).toBe(true);
    expect(select).toHaveValue(String(currentYear));
  });

  it('تلميح «رقم الملف» يظهر في الإنشاء/طالبة التنفيذ ويُغلق بالزر', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    const trigger = screen.getByRole('button', { name: 'معلومات عن رقم الملف' });
    expect(screen.queryByText(/يمكن إضافة رقم الملف ونوعه/)).not.toBeInTheDocument();

    await user.click(trigger);
    expect(screen.getByText(/يمكن إضافة رقم الملف ونوعه/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'إغلاق' }));
    expect(screen.queryByText(/يمكن إضافة رقم الملف ونوعه/)).not.toBeInTheDocument();
  });

  it('تلميح «رقم الملف» لا يظهر في وضع «منفذ عليها»', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByLabelText('الجهة العامة منفذ عليها'));
    expect(screen.queryByRole('button', { name: 'معلومات عن رقم الملف' })).not.toBeInTheDocument();
  });

  it('يرفض الحفظ بسنة مستقبلية مخزنة (تعديل ملف قديم) ولا يرسل', async () => {
    const user = userEvent.setup();
    const futureYear = String(new Date().getFullYear() + 1);
    await renderEdit({ ...mockDoc, fileYear: futureYear });
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(screen.getByText('سنة الملف لا يمكن أن تكون سنة مستقبلية')).toBeInTheDocument();
    expect(api.put).not.toHaveBeenCalled();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يرسل تاريخ إلقاء حجز المنظومة مع بيانات الملف عند الحفظ', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('تاريخ إلقاء حجز المنظومة'), '1/8/2026');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.seizureDate).toBe('1/8/2026');
  });


  it('يعرض عنوان «تعديل ملف» بالاسم الثلاثي عند التعديل', async () => {
    await renderEdit();

    expect(screen.getByText('تعديل ملف «أحمد محمد الخطيب»')).toBeInTheDocument();
  });


  it('يعرض حقل «المتضمن» كحقل نصي يتوسع تلقائياً', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'عادي');

    const inclusion = screen.getByLabelText('المتضمن');
    expect(inclusion.tagName).toBe('TEXTAREA');
    await user.type(inclusion, 'خلاصة القرار للمتضمن');
    expect(inclusion).toHaveValue('خلاصة القرار للمتضمن');
  });


  it('يطبّق منطق «عادي» الخاص بتطبيق سطح المكتب', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'عادي');

    expect(screen.getByText('المحكمة مصدرة القرار')).toBeInTheDocument();
    expect(screen.getByText('رقم القرار')).toBeInTheDocument();
    expect(screen.getByText('تاريخ القرار')).toBeInTheDocument();
    expect(screen.queryByText('نوع العقد')).not.toBeInTheDocument();

    expect(screen.getByText('المتضمن')).toBeInTheDocument();
    expect(screen.queryByText('المبلغ المطالب به')).not.toBeInTheDocument();
    expect(screen.queryByText(/المبلغ كتابة/)).not.toBeInTheDocument();

    expect(screen.getByText('بيانات المنفذ عليه')).toBeInTheDocument();
    expect(screen.getByText('المنفذ عليهم الآخرون')).toBeInTheDocument();
    // لا بطاقة منفذ عليه فارغة افتراضيًا؛ تظهر عند زر الإضافة فقط.
    expect(screen.queryByText('منفذ عليه 2')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: '+ إضافة منفذ عليه (شخص طبيعي)' }));
    expect(screen.getByText('منفذ عليه 2')).toBeInTheDocument();
    expect(screen.getByText('+ إضافة منفذ عليه (شخص طبيعي)')).toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'مصرفي');

    expect(screen.getByText('المبلغ المطالب به')).toBeInTheDocument();
    expect(screen.queryByText('المتضمن')).not.toBeInTheDocument();
    expect(screen.getByText('بيانات المقترض')).toBeInTheDocument();
    expect(screen.getByText('كفيل 1')).toBeInTheDocument();
  });


  it('يرسل المبالغ رقماً فقط دون حقول «المبلغ كتابة»', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValueOnce({ data: { id: 502 } });
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'مقترض تجربة');
    await user.type(screen.getByLabelText('المبلغ المطالب به'), '1500');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(vi.mocked(api.post)).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.borrowerName).toBe('مقترض تجربة');
    expect(payload.amountNumeric).toBe(1500);
    expect(payload).not.toHaveProperty('amountWords');
    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/documents/502'));
    expect(navigateMock).toHaveBeenCalledWith('/documents/502');
  });


  it('يحدّ عدد الكفلاء إلى 49 (50 مدينًا مع المقترض) ويعطّل الإضافة عند السقف', async () => {
    const full: DocumentResponse = {
      ...mockDoc,
      guarantors: Array.from({ length: 49 }, (_, i) => ({
        guarantorNumber: i + 1,
        name: `كفيل${i + 1}`,
        father: 'أب',
        family: 'عائلة',
      })),
    };
    await renderEdit(full);

    expect(screen.getByText('كفيل 49')).toBeInTheDocument();
    expect(screen.getByText('وصلت الحد الأقصى')).toBeInTheDocument();
    // نصّي لا `getAllByRole(name)`: حساب الاسم القابل للوصول لعشرات الأزرار في
    // jsdom يستغرق ثوانيَ طويلة (قياس 21.5s) بلا قيمة إضافية هنا؛ النص يفيد
    // الغرض نفسه (الزر نفسه) ويبقى الفحص `disabled` قائمًا.
    const buttons = screen
      .getAllByText(/الحد الأقصى/)
      .map((el) => el.closest('button'))
      .filter((el): el is HTMLButtonElement => el !== null);
    expect(buttons.length).toBeGreaterThan(0);
    buttons.forEach((b) => expect(b).toBeDisabled());
    expect(screen.queryByText(/إضافة كفيل/)).not.toBeInTheDocument();
  });


  it('يطوي بطاقات الكفلاء ويعيد فتحها مع بقاء البيانات (أكورديون)', async () => {    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    // بطاقة واحدة: لا زر طي الكل.
    expect(screen.queryByRole('button', { name: 'طي الكل' })).not.toBeInTheDocument();

    await user.click(screen.getByText('+ إضافة كفيل (شخص طبيعي)'));
    expect(screen.queryByRole('button', { name: 'طي الكل' })).not.toBeInTheDocument();
    await user.click(screen.getByText('+ إضافة كفيل (شخص طبيعي)'));
    expect(screen.getByRole('button', { name: 'طي الكل' })).toBeInTheDocument();

    // طي الكل يخفي أجسام الكفلاء ويبقي جسم المقترض.
    await user.click(screen.getByRole('button', { name: 'طي الكل' }));
    expect(screen.getByRole('button', { name: 'فتح الكل' })).toBeInTheDocument();
    expect(screen.queryByText('كفيل 1')).toBeInTheDocument();
    expect(screen.queryByText('كفيل 2')).toBeInTheDocument();

    // فتح الكل يعيد الأجسام.
    await user.click(screen.getByRole('button', { name: 'فتح الكل' }));
    expect(screen.getByRole('button', { name: 'طي الكل' })).toBeInTheDocument();

    // طي بطاقة واحدة يحفظ بياناتها: الاسم يبقى ملخصًا في الترويسة ويعود للحقل عند الفتح.
    const firstCard = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    const nameInput = firstCard.querySelector('input') as HTMLInputElement;
    await user.type(nameInput, 'سمير');
    expect(screen.getByText('— سمير')).toBeInTheDocument();
    const header = within(firstCard).getByRole('button', { expanded: true });
    await user.click(header);
    expect(firstCard.querySelector('input')).not.toBeInTheDocument();
    const collapsedHeader = within(firstCard).getByRole('button', { expanded: false });
    await user.click(collapsedHeader);
    expect(firstCard.querySelector('input') as HTMLInputElement).toHaveValue('سمير');
  });


  it('يعرض زر «إعادة تعيين» في الإدخال الجديد فقط', async () => {
    const { unmount } = renderWithQueryClient(<DocumentForm />);
    expect(screen.getByRole('button', { name: /إعادة تعيين/ })).toBeInTheDocument();
    unmount();

    await renderEdit();
    expect(screen.queryByRole('button', { name: /إعادة تعيين/ })).not.toBeInTheDocument();
  });


  it('يرسل الملاحظات كملاحظة في initialActions عند الحفظ', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الملاحظات'), 'ملاحظة افتتاحية');
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.initialActions).toEqual([{ type: 'note', text: 'ملاحظة افتتاحية' }]);
  });


  it('يرسل ترويسة مفتاح عدم التكرار في POST الإنشاء (RF-011)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, , config] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>, { headers?: Record<string, string> }];
    expect(config?.headers?.['X-Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/);
  });


  it('يحفظ عنوان المقترض عند تفعيل ممثل بلا اسم (الصفة وحدها لا تُخزَّن)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'مقترض تجربة');
    await user.type(screen.getByLabelText('العنوان', { selector: '#borrowerAddress' }), 'المزة');
    // تفعيل الممثل يضبط الصفة «ولي» فقط — بلا اسم لا يُحفظ فلا يُصفَّر العنوان.
    await user.click(screen.getAllByText('＋ إضافة ممثل شرعي')[0]);
    // حقل العنوان يبقى ظاهرًا بقيمته: الإخفاء يتبع الممثل المخزَّن لا التفعيل.
    expect(screen.getByDisplayValue('المزة')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.borrowerAddress).toBe('المزة');
  });


  it('يحفظ عنوان الكفيل عند تفعيل ممثل بلا اسم (الصفة وحدها لا تُخزَّن)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'مقترض تجربة');
    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    const boxes = within(card).getAllByRole('textbox');
    await user.type(boxes[0], 'سمير');
    await user.type(within(card).getByLabelText('العنوان', { selector: '#guarantor-0-address' }), 'حمص');
    await user.click(within(card).getByText('＋ إضافة ممثل شرعي'));
    // العنوان يبقى ظاهرًا بقيمته ما دام الممثل غير مخزَّن.
    expect(within(card).getByDisplayValue('حمص')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const guarantors = payload.guarantors as { address?: string }[];
    expect(guarantors[0].address).toBe('حمص');
  });


  it('يحفظ عنوان المقترض عند وجود صف وريث فارغ (لا اسم ⇒ لا وريث مخزَّن)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'مقترض تجربة');
    await user.type(screen.getByLabelText('العنوان', { selector: '#borrowerAddress' }), 'المزة');
    // صف وريث مضاف دون تعبئة اسمه: يُتجاهل في الحفظ فلا يُصفَّر العنوان.
    await user.click(screen.getAllByRole('button', { name: '＋ إضافة وريث' })[0]);
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.borrowerAddress).toBe('المزة');
    expect(payload.borrowerHeirs).toEqual([]);
  });


  it('يحفظ عنوان الكفيل عند وجود صف وريث فارغ (لا اسم ⇒ لا وريث مخزَّن)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'مقترض تجربة');
    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    const boxes = within(card).getAllByRole('textbox');
    await user.type(boxes[0], 'سمير');
    await user.type(within(card).getByLabelText('العنوان', { selector: '#guarantor-0-address' }), 'حمص');
    await user.click(within(card).getByRole('button', { name: '＋ إضافة وريث' }));
    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const guarantors = payload.guarantors as { address?: string; heirs?: unknown[] }[];
    expect(guarantors[0].address).toBe('حمص');
    expect(guarantors[0].heirs).toEqual([]);
  });


  it('لا يرسل initialActions عندما تكون الملاحظات فارغة', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.initialActions).toBeUndefined();
  });


  it('لا يرسل حقول «المبلغ كتابة» في PUT عند تعديل المبالغ (تُشتق خادميًا)', async () => {
    const user = userEvent.setup();
    await renderEdit({
      ...mockDoc,
      amountNumeric: 1000,
      amountWords: 'ألف',
      amount2Words: 'ألفان',
      inclusionAmountWords: 'خمسمائة',
    });

    const amount = screen.getByLabelText('المبلغ المطالب به');
    await user.clear(amount);
    await user.type(amount, '2500');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.amountNumeric).toBe(2500);
    // التفقيط مشتق خادميًا من الرقم: لا يُرسل من الواجهة، وإلا بقي النص القديم.
    expect(payload).not.toHaveProperty('amountWords');
    expect(payload).not.toHaveProperty('amount2Words');
    expect(payload).not.toHaveProperty('inclusionAmountWords');
  });


  it('يرسل عدّاد الإصدار المقروء في PUT عند التعديل (RF-010)', async () => {
    const user = userEvent.setup();
    await renderEdit({ ...mockDoc, version: 7 });

    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.version).toBe(7);
  });


  it('يخفي حقل الملاحظات في التعديل ويبقيه في الإدخال الجديد فقط', async () => {
    await renderEdit({ ...mockDoc, notes: 'ملاحظة محفوظة سابقًا' });

    expect(screen.queryByLabelText('الملاحظات')).not.toBeInTheDocument();
  });


  it('لا يعيد زرع ملاحظات الملف المحفوظة كملاحظة عند التعديل', async () => {
    const user = userEvent.setup();
    await renderEdit({ ...mockDoc, notes: 'ملاحظة محفوظة سابقًا' });

    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.initialActions).toBeUndefined();
  });


  it('لا يعرض حقل الإجراءات الفورية في الإنشاء ولا في التعديل', async () => {
    const { unmount } = renderWithQueryClient(<DocumentForm />);
    expect(
      screen.queryByLabelText('الإجراءات المطلوب إضافتها إلى الإخطار التنفيذي'),
    ).not.toBeInTheDocument();
    unmount();

    await renderEdit();
    expect(
      screen.queryByLabelText('الإجراءات المطلوب إضافتها إلى الإخطار التنفيذي'),
    ).not.toBeInTheDocument();
  });


  it('يحافظ على الإجراءات المحفوظة عند تعديل الملف دون إعادة زرعها', async () => {
    const user = userEvent.setup();
    await renderEdit({ ...mockDoc, immediateActions: 'إجراء محفوظ سابقًا' });

    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.immediateActions).toBe('إجراء محفوظ سابقًا');
    expect(payload.initialActions).toBeUndefined();
  });


  it('لا يعرض زر حذف الملف في الإدخال الجديد', () => {
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByRole('button', { name: /حذف الملف/ })).not.toBeInTheDocument();
  });


  it('يعرض زر حذف الملف في التعديل للمحامي فقط', async () => {
    await renderEdit();
    expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeInTheDocument();
  });


  it('يخفي زر حذف الملف في التعديل لغير المحامي', async () => {
    useAuthMock.mockReturnValue({ user: { role: 'head' } });
    await renderEdit();

    expect(screen.queryByRole('button', { name: /حذف الملف/ })).not.toBeInTheDocument();
  });


  it('لا يحذف الملف عند رفض المستخدم التأكيد', async () => {
    const user = userEvent.setup();
    vi.spyOn(window, 'confirm').mockReturnValue(false);
    await renderEdit();

    await user.click(screen.getByRole('button', { name: /حذف الملف/ }));

    expect(api.delete).not.toHaveBeenCalled();
    expect(navigateMock).not.toHaveBeenCalled();
  });


  it('يحذف الملف من نموذج التعديل بعد التأكيد ويعود إلى القائمة', async () => {
    const user = userEvent.setup();
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    await renderEdit();

    await user.click(screen.getByRole('button', { name: /حذف الملف/ }));

    await waitFor(() => expect(api.delete).toHaveBeenCalledWith('/documents/1'));
    expect(api.delete).toHaveBeenCalledWith('/documents/1');
    await waitFor(() => expect(navigateMock).toHaveBeenCalledWith('/documents'));
    expect(navigateMock).toHaveBeenCalledWith('/documents');
  });


  it('يعرض رسالة الخلفية ويعيد تفعيل الزر عند رفض الحذف (صدق الخطأ)', async () => {
    const user = userEvent.setup();
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce({
      // خطأ axios حقيقي الشكل (isAxiosError) ليستخرج getApiErrorMessage رسالة الخلفية.
      isAxiosError: true,
      response: { status: 400, data: { message: 'لا يمكن حذف الملف المنيب لوجود إنابة صادرة عنه' } },
    });
    await renderEdit();

    await user.click(screen.getByRole('button', { name: /حذف الملف/ }));

    expect(await screen.findByText('لا يمكن حذف الملف المنيب لوجود إنابة صادرة عنه')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeEnabled();
  });


  it('يعطّل زر الحذف مع ملاحظة عند إنابة معلومة (أي حالة)', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.endsWith('/delegations')) return Promise.resolve({ data: [{}] });
      if (url.endsWith('/appeals')) return Promise.resolve({ data: [] });
      return Promise.resolve({ data: mockDoc });
    });
    paramsMock.id = '1';
    renderWithQueryClient(<DocumentForm />);
    await screen.findByRole('button', { name: 'حفظ التعديلات' });

    expect(await screen.findByText('الملف مرتبط بإنابة/استئناف — الحذف ممنوع')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeDisabled();
  });


  it('يعطّل زر الحذف مع ملاحظة عند استئناف معلوم (أي حالة)', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.endsWith('/delegations')) return Promise.resolve({ data: [] });
      if (url.endsWith('/appeals')) return Promise.resolve({ data: [{}] });
      return Promise.resolve({ data: mockDoc });
    });
    paramsMock.id = '1';
    renderWithQueryClient(<DocumentForm />);
    await screen.findByRole('button', { name: 'حفظ التعديلات' });

    expect(await screen.findByText('الملف مرتبط بإنابة/استئناف — الحذف ممنوع')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeDisabled();
  });


  it('يعطّل زر الحذف مع ملاحظة للملف المناب', async () => {
    await renderEdit({ ...mockDoc, sourceDelegationId: 9 });

    expect(await screen.findByText('الملف مرتبط بإنابة/استئناف — الحذف ممنوع')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeDisabled();
  });


  it('يبقي زر الحذف مفعّلًا عند فشل جلب الإنابات/الاستئنافات (مفتوح — الخلفي ضامن)', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
      if (url.endsWith('/delegations') || url.endsWith('/appeals')) return Promise.reject(new Error('net'));
      return Promise.resolve({ data: mockDoc });
    });
    paramsMock.id = '1';
    renderWithQueryClient(<DocumentForm />);
    await screen.findByRole('button', { name: 'حفظ التعديلات' });

    await waitFor(() => expect(screen.getByRole('button', { name: /حذف الملف/ })).toBeEnabled());
    expect(screen.queryByText('الملف مرتبط بإنابة/استئناف — الحذف ممنوع')).not.toBeInTheDocument();
  });

  it('يرسل حتى ثلاثة مبالغ مصرفية بعملاتها الافتراضية عند إضافة خانات جديدة', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('المبلغ المطالب به'), '1000');
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ الثاني'), '2000');
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ الثالث'), '3000');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.amountNumeric).toBe(1000);
    expect(payload.currency).toBe('ليرة سورية');
    expect(payload.amount2Numeric).toBe(2000);
    expect(payload.currency2).toBe('دولار أمريكي');
    expect(payload.amount3Numeric).toBe(3000);
    expect(payload.currency3).toBe('يورو');
  });


  it('يستثني عملتي المبلغين الأولين من خيارات عملة المبلغ الثالث المصرفي', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.type(screen.getByLabelText('المبلغ المطالب به'), '1000');
    await user.selectOptions(screen.getByLabelText('العملة'), 'يورو');
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));

    const third = screen.getAllByLabelText('العملة')[2] as HTMLSelectElement;
    expect([...third.options].map((o) => o.textContent)).toEqual(['ليرة سورية']);
    expect(third).toHaveValue('ليرة سورية');
  });


  it('يعيد عرض المبالغ المصرفية الثلاثة المحفوظة بعملاتها عند التعديل', async () => {
    await renderEdit({
      ...mockDoc,
      amountNumeric: 1000,
      currency: 'ليرة سورية',
      amount2Numeric: 2000,
      currency2: 'دولار أمريكي',
      amount3Numeric: 3000,
      currency3: 'يورو',
    });

    expect(screen.getByLabelText('المبلغ المطالب به')).toHaveValue(1000);
    expect(screen.getAllByLabelText('العملة')[0]).toHaveValue('ليرة سورية');
    expect(screen.getByLabelText('المبلغ الثاني')).toHaveValue(2000);
    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('دولار أمريكي');
    expect(screen.getByLabelText('المبلغ الثالث')).toHaveValue(3000);
    expect(screen.getAllByLabelText('العملة')[2]).toHaveValue('يورو');
  });


  it('يرسل حتى ثلاثة مبالغ عادية (المتضمن) بعملاتها عند إضافة خانات جديدة', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.selectOptions(screen.getByLabelText('نوع السند'), 'عادي');
    await user.click(screen.getByRole('button', { name: '+ إضافة مبلغ' }));
    await user.type(screen.getByLabelText('المبلغ'), '500');
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ 2'), '600');
    await user.click(screen.getByRole('button', { name: '+ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ 3'), '700');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.inclusionAmountNumeric).toBe(500);
    expect(payload.inclusionCurrency).toBe('ليرة سورية');
    expect(payload.inclusionAmount2Numeric).toBe(600);
    expect(payload.inclusionCurrency2).toBe('دولار أمريكي');
    expect(payload.inclusionAmount3Numeric).toBe(700);
    expect(payload.inclusionCurrency3).toBe('يورو');
  });


  it('يعيد عرض المبالغ العادية الثلاثة المحفوظة بعملاتها عند التعديل', async () => {
    await renderEdit({
      ...mockDoc,
      contractTypeSelector: 'عادي',
      inclusionAmountNumeric: 500,
      inclusionAmount2Numeric: 600,
      inclusionCurrency2: 'يورو',
      inclusionAmount3Numeric: 700,
      inclusionCurrency3: 'دولار أمريكي',
    });

    expect(screen.getByLabelText('المبلغ')).toHaveValue(500);
    expect(screen.getAllByLabelText('العملة')[0]).toHaveValue('ليرة سورية');
    expect(screen.getByLabelText('المبلغ 2')).toHaveValue(600);
    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('يورو');
    expect(screen.getByLabelText('المبلغ 3')).toHaveValue(700);
    expect(screen.getAllByLabelText('العملة')[2]).toHaveValue('دولار أمريكي');
  });


  it('يقفل الملف المناب (قرار 7): حقول المقترض/الكفيل readOnly، وإخفاء أزرار الإضافة والأموال والإجراءات الفورية', async () => {
    const user = userEvent.setup();
    await renderEdit({
      ...mockDoc,
      sourceDelegationId: 3,
      guarantors: [
        { id: 5, guarantorNumber: 1, name: 'سمير', father: 'حسن', family: 'علي', address: 'حلب', addressType: 'موطن مختار' },
      ],
    });

    // المقترض: الحقول تمر عبر makeFieldHelpers(form, set, readOnly = true)
    expect(screen.getByLabelText('اسم الأب', { selector: '#borrowerFather' })).toHaveAttribute('readonly');
    // تفاصيل الهوية الإضافية مخفية افتراضيًا وتُفتح من الزر المقابل ثم تكون للقراءة فقط.
    expect(screen.queryByLabelText('الرقم الوطني', { selector: '#borrowerNationalId' })).not.toBeInTheDocument();
    await user.click(screen.getAllByRole('button', { name: 'أدخل باقي تفاصيل الهوية' })[0]);
    expect(screen.getByLabelText('الرقم الوطني', { selector: '#borrowerNationalId' })).toHaveAttribute('readonly');
    expect(screen.getAllByLabelText('نوع الطرف')[0]).toBeDisabled();

    // الكفيل: الحقول مقفلة ونوع الطرف معطّل وزر الحذف/الإضافة مخفيان
    const guarantorCard = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    expect(within(guarantorCard).getByDisplayValue('سمير')).toHaveAttribute('readonly');
    expect(within(guarantorCard).getByLabelText('نوع الطرف')).toBeDisabled();
    expect(screen.queryByText('✖ حذف')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /إضافة كفيل/ })).not.toBeInTheDocument();

    // الأموال والإجراءات الفورية مخفيتان عن المناب
    expect(screen.queryByText('الأموال المنقولة وغير المنقولة')).not.toBeInTheDocument();
    expect(screen.queryByText('الإجراءات التي تمت بنتيجة التنفيذ الفوري')).not.toBeInTheDocument();
  });

  it('يحافظ على رقم كل كفيل كما هو مخزّن بلا إعادة ترقيم موضعي (قرار 10/F1)', async () => {
    const user = userEvent.setup();
    await renderEdit({
      ...mockDoc,
      guarantors: [
        { id: 1, guarantorNumber: 1, name: 'أول', father: 'أ', family: 'ب' },
        { id: 2, guarantorNumber: 2, name: 'ثانٍ', father: 'أ', family: 'ب' },
        { id: 3, guarantorNumber: 3, name: 'ثالث', father: 'أ', family: 'ب' },
      ],
    });

    // الحذف الأوسط (الكفيل 2) يترك فجوة بلا إزاحة أرقام
    const second = screen.getByText('كفيل 2').closest('.rounded-xl') as HTMLElement;
    await user.click(within(second).getByRole('button', { name: 'حذف كفيل 2' }));
    expect(screen.queryByText('كفيل 2')).not.toBeInTheDocument();
    expect(screen.getByText('كفيل 3')).toBeInTheDocument();

    // إضافة كفيل جديد: الرقم = max + 1 (4) برغم الفجوة عند 2
    await user.click(screen.getAllByRole('button', { name: /إضافة كفيل/ })[0]);
    const addedCard = screen.getByText('كفيل 4').closest('.rounded-xl') as HTMLElement;
    await user.type(within(addedCard).getAllByRole('textbox')[0], 'رابع');

    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));
    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    const numbers = (payload.guarantors as { guarantorNumber: number }[]).map((g) => g.guarantorNumber);
    expect(numbers).toEqual([1, 3, 4]);
  });

  it('يخفي حذف الورثة والممثل ويثبّت حقول الممثل للقراءة فقط في الملف المناب (F2)', async () => {
    await renderEdit({
      ...mockDoc,
      sourceDelegationId: 3,
      borrowerRepresentativeName: 'ممثل',
      borrowerRepresentativeFather: 'على',
      borrowerRepresentativeFamily: 'المقترض',
      guarantors: [
        {
          id: 5,
          guarantorNumber: 1,
          name: 'سمير',
          father: 'حسن',
          family: 'علي',
          address: 'حلب',
          addressType: 'موطن مختار',
          heirs: [{ id: 11, name: 'فارس الخالد', addressType: 'وكيل', address: 'المحامي سامر' }],
        },
      ],
    });

    // لا أي زر حذف: صفوف الكفيل ولا صفوف الورثة ولا أزرار «حذف الممثل»
    expect(screen.queryByText('✖ حذف')).not.toBeInTheDocument();
    expect(screen.queryByText('✖ حذف الممثل')).not.toBeInTheDocument();

    // حقول الممثلين (المقترض والكفيل) للقراءة فقط، والاختيارات معطلة
    for (const repName of screen.getAllByLabelText('اسم الممثل الشرعي')) {
      expect(repName).toHaveAttribute('readonly');
    }
    for (const capacity of screen.getAllByLabelText('صفة الممثل الشرعي')) {
      expect(capacity).toBeDisabled();
    }
    expect(document.getElementById('borrower-rep-type')).toBeDisabled();
    // ورثة الكفيل محليون: نوع عنوانهم قابل للتحرير (الحذف فقط مخفي).
    // معرّف الحقل يتبع هوية الوريث (`id11`) لا موضعه — فلا ينزاح بعد حذف صفّ أو إعادة ترتيب.
    expect(document.getElementById('guarantor-0-heir-type-id11')).not.toBeDisabled();

    // ورثة محليون قابلون للتحرير (إضافة/تعديل مسموحة — الحذف فقط مخفي)
    expect(screen.getAllByLabelText(/اسم الوريث/)[0]).not.toHaveAttribute('readonly');
  });

  it('يقفل كُتب الملف في الملف المناب ويُبقي الدائرة والهوية ثلاثية قابلة للتحرير (F3)', async () => {
    await renderEdit({
      ...mockDoc,
      sourceDelegationId: 3,
      court: 'محكمة حلب',
      fileArrivalNumber: 'و1',
      fileIncoming: 'ك1',
      underFilingNumber: 'ر1',
      seizureDate: '5/8/2026',
    });

    for (const label of ['رقم ورود الملف', 'رقم كتاب الجهة العامة', 'رقم تحت رفع', 'تاريخ إلقاء حجز المنظومة']) {
      expect(screen.getByLabelText(label)).toHaveAttribute('readonly');
    }

    // الدائرة حقيقة خاصة بالمناب (المنابة المسجَّل فيها): زر مقفل بداخله «اختيار»
    // (نمط السجل — قراءة للعرض + زر تغيير) وتعرض قيمته لا المنيب.
    expect(screen.getByLabelText('دائرة التنفيذ')).toHaveAttribute('readonly');
    expect(screen.getByLabelText('دائرة التنفيذ')).toHaveValue('محكمة حلب');
    expect(screen.getByRole('button', { name: /اختيار الدائرة|تغيير الدائرة/ })).toBeInTheDocument();

    // الهوية الثلاثية تبقى قابلة للتحرير (قرار 5)
    expect(screen.getByLabelText('رقم الملف')).not.toHaveAttribute('readonly');
    expect(screen.getByLabelText('نوع الملف')).not.toHaveAttribute('readonly');

    // زر «إضافة/إزالة الملحق» مخفي في المرآة (يمس حقولًا مقفولة)
    expect(screen.queryByRole('button', { name: /إضافة ملحق|إزالة الملحق/ })).not.toBeInTheDocument();
  });

  it('يقفل حقول «الملف المرمم» في المناب ويعرض قيمها بلا وسم إلزام (F3)', async () => {
    await renderEdit({
      ...mockDoc,
      sourceDelegationId: 3,
      generalEntitySide: 'restoration',
      restoredFileNumber: '900',
      restoredFileType: 'صلح',
      restoredFileYear: '2020',
    });

    // مقفولة كحقول الكتب: للقراءة فقط، وتُعرض قيمها، ولا تحمل aria-required
    // ولا نجمة إلزام (التعبئة من المنيب لا من المناب).
    for (const label of ['رقم الملف المرمم', 'نوع الملف المرمم']) {
      const input = screen.getByLabelText(label);
      expect(input).toHaveAttribute('readonly');
      expect(input).not.toHaveAttribute('aria-required');
      expect((input as HTMLInputElement).labels?.[0]?.textContent).not.toContain('*');
    }
    expect(screen.getByLabelText('رقم الملف المرمم')).toHaveValue('900');
    expect(screen.getByLabelText('نوع الملف المرمم')).toHaveValue('صلح');
    // سنة المرمم تُعرض نصًا مقفولًا في المرآة (لا منسدلة تحرير).
    expect(screen.getByLabelText('سنة الملف المرمم')).toHaveAttribute('readonly');
    expect(screen.getByLabelText('سنة الملف المرمم')).toHaveValue('2020');
  });

  it('يسمح بأول تعبئة لحقول «الملف المرمم» في مناب قديم فارغ (F3)', async () => {
    await renderEdit({
      ...mockDoc,
      sourceDelegationId: 3,
      generalEntitySide: 'restoration',
    });

    // مناب سُجّل قبل الميزة: الرقم والسنة فارغان معًا ⇒ حقول التحرير متاحة مرة واحدة
    // (الخلفية تسمح بأول تعبئة) مع وسم الإلزام، لا حقول قراءة فقط.
    const numberInput = screen.getByLabelText(/رقم الملف المرمم/);
    expect(numberInput).not.toHaveAttribute('readonly');
    expect(numberInput).toHaveAttribute('aria-required', 'true');
    const yearSelect = screen.getByLabelText(/سنة الملف المرمم/);
    expect(yearSelect).not.toBeDisabled();
    expect(yearSelect).toHaveAttribute('aria-required', 'true');
  });

  it('يعرض الدائرة المرتبطة داخل الحقل مع زر قلم وإشارة صح (لا زر سفلي)', async () => {
    await renderEdit({ ...mockDoc, executionCircuitId: 5, court: 'دائرة دمشق' });

    expect(screen.getByLabelText('دائرة التنفيذ')).toHaveValue('دائرة دمشق');
    expect(screen.getByRole('button', { name: 'تغيير الدائرة' })).toBeInTheDocument();
    expect(screen.getByText('مرتبطة بالسجل')).toBeInTheDocument();
  });

  it('يعرض زر اختيار الدائرة بلا إشارة ارتباط قبل الاختيار', () => {
    renderWithQueryClient(<DocumentForm />);

    expect(screen.getByRole('button', { name: 'اختيار الدائرة' })).toBeInTheDocument();
    expect(screen.queryByText('مرتبطة بالسجل')).not.toBeInTheDocument();
  });

  it('يخفي تفاصيل هوية المقترض خلف زر «أدخل باقي تفاصيل الهوية» ويحفظ قيمها ولا يفقدها بالطي', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByLabelText('اسم الأم', { selector: '#borrowerMother' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('مكان وتاريخ الولادة', { selector: '#borrowerBirth' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('مكان ورقم القيد', { selector: '#borrowerRegister' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('الرقم الوطني', { selector: '#borrowerNationalId' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    await user.type(screen.getByLabelText('الاسم', { selector: '#borrowerName' }), 'أحمد');
    await user.type(screen.getByLabelText('اسم الأم', { selector: '#borrowerMother' }), 'فاطمة');
    await user.type(screen.getByLabelText('مكان وتاريخ الولادة', { selector: '#borrowerBirth' }), 'دمشق 1980');
    await user.type(screen.getByLabelText('مكان ورقم القيد', { selector: '#borrowerRegister' }), 'دمشق 123');
    await user.type(screen.getByLabelText('الرقم الوطني', { selector: '#borrowerNationalId' }), 'N-1');

    // الطي يخفي الحقول من العرض دون فقدان القيم.
    await user.click(screen.getByRole('button', { name: 'إخفاء تفاصيل الهوية' }));
    expect(screen.queryByLabelText('اسم الأم', { selector: '#borrowerMother' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    expect(screen.getByLabelText('اسم الأم', { selector: '#borrowerMother' })).toHaveValue('فاطمة');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));
    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.borrowerMother).toBe('فاطمة');
    expect(payload.borrowerBirth).toBe('دمشق 1980');
    expect(payload.borrowerRegister).toBe('دمشق 123');
    expect(payload.borrowerNationalId).toBe('N-1');
  });

  it('يفتح تفاصيل هوية المقترض تلقائيًا عند التعديل إذا كانت إحدى قيمها محفوظة', async () => {
    await renderEdit({ ...mockDoc, borrowerMother: 'فاطمة', borrowerNationalId: 'N-1' });

    expect(screen.getByLabelText('اسم الأم', { selector: '#borrowerMother' })).toHaveValue('فاطمة');
    expect(screen.getByLabelText('الرقم الوطني', { selector: '#borrowerNationalId' })).toHaveValue('N-1');
    expect(screen.getByRole('button', { name: 'إخفاء تفاصيل الهوية' })).toBeInTheDocument();
  });

  it('يخفي تفاصيل هوية الكفيل افتراضيًا ويكشفها بزرها ويحفظ قيمها', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;

    expect(within(card).queryByLabelText('اسم الأم', { selector: '#guarantor-0-mother' })).not.toBeInTheDocument();
    expect(within(card).queryByLabelText('الرقم الوطني', { selector: '#guarantor-0-nationalId' })).not.toBeInTheDocument();

    await user.type(within(card).getByLabelText('الاسم', { selector: '#guarantor-0-name' }), 'سمير');
    await user.click(within(card).getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    await user.type(within(card).getByLabelText('اسم الأم', { selector: '#guarantor-0-mother' }), 'هند');
    await user.type(within(card).getByLabelText('الرقم الوطني', { selector: '#guarantor-0-nationalId' }), 'N-2');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));
    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const guarantors = payload.guarantors as { mother?: string; nationalId?: string }[];
    expect(guarantors[0].mother).toBe('هند');
    expect(guarantors[0].nationalId).toBe('N-2');
  });

  it('لا يعرض بطاقة كفيل فارغة افتراضيًا ويسمح بحذف الكفيل الوحيد بعد إضافته', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    expect(screen.queryByText('كفيل 1')).not.toBeInTheDocument();
    expect(screen.getByText(/لا يوجد كفلاء/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    await user.click(within(card).getByRole('button', { name: 'حذف كفيل 1' }));

    expect(screen.queryByText('كفيل 1')).not.toBeInTheDocument();
    expect(screen.getByText(/لا يوجد كفلاء/)).toBeInTheDocument();
  });

  it('يعرض بطاقات الكفلاء المحفوظة فقط عند التعديل دون بطاقة فارغة زائدة', async () => {
    await renderEdit({
      ...mockDoc,
      guarantors: [{ id: 5, guarantorNumber: 1, name: 'سمير', father: 'حسن', family: 'علي' }],
    });

    expect(screen.getByText('كفيل 1')).toBeInTheDocument();
    expect(screen.queryByText('كفيل 2')).not.toBeInTheDocument();
  });

  it('لا يعرض بطاقة كفيل فارغة عند تعديل ملف بلا كفلاء', async () => {
    await renderEdit({ ...mockDoc, guarantors: [] });

    expect(screen.queryByText('كفيل 1')).not.toBeInTheDocument();
    expect(screen.getByText(/لا يوجد كفلاء/)).toBeInTheDocument();
  });

  it('يفتح تفاصيل هوية الكفيل المحفوظ تلقائيًا عند التعديل', async () => {
    await renderEdit({
      ...mockDoc,
      guarantors: [{
        id: 5,
        guarantorNumber: 1,
        name: 'سمير',
        father: 'حسن',
        family: 'علي',
        mother: 'هند',
        birth: 'دمشق 1980',
        register: 'دمشق 123',
        nationalId: 'N-3',
      }],
    });

    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByLabelText('اسم الأم', { selector: '#guarantor-0-mother' })).toHaveValue('هند');
    expect(within(card).getByLabelText('الرقم الوطني', { selector: '#guarantor-0-nationalId' })).toHaveValue('N-3');
    expect(within(card).getByRole('button', { name: 'إخفاء تفاصيل الهوية' })).toBeInTheDocument();
  });

  it('إعادة تعيين النموذج تعيد طي تفاصيل الهوية وتخفي بطاقات الكفلاء', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<DocumentForm />);

    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    expect(screen.getByLabelText('اسم الأم', { selector: '#borrowerMother' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const card = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    await user.click(within(card).getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    expect(within(card).getByLabelText('اسم الأم', { selector: '#guarantor-0-mother' })).toBeInTheDocument();
    // اطوِ بطاقة الكفيل أيضًا للتحقق من مسح حالة الطي المحلية عند إعادة التعيين.
    await user.click(within(card).getByRole('button', { name: /^كفيل 1/ }));

    await user.click(screen.getByRole('button', { name: /إعادة تعيين/ }));

    expect(screen.queryByLabelText('اسم الأم', { selector: '#borrowerMother' })).not.toBeInTheDocument();
    expect(screen.queryByText('كفيل 1')).not.toBeInTheDocument();

    // بطاقة كفيل جديدة بعد إعادة التعيين تعود مفتوحة الأكورديون وافتراضية الطي.
    await user.click(screen.getByRole('button', { name: '+ إضافة كفيل (شخص طبيعي)' }));
    const newCard = screen.getByText('كفيل 1').closest('.rounded-xl') as HTMLElement;
    expect(within(newCard).getByLabelText('الاسم', { selector: '#guarantor-0-name' })).toBeInTheDocument();
    expect(within(newCard).getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' })).toBeInTheDocument();
    expect(within(newCard).queryByLabelText('اسم الأم', { selector: '#guarantor-0-mother' })).not.toBeInTheDocument();
  });

});
