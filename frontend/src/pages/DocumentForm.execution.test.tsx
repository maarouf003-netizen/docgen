// ملف اختبار موزّع من DocumentForm.test.tsx (سابقًا ملفًا أحاديًا ضخمًا).
// vi.hoisted/vi.mock تُكرَّر عمدًا في كل ملف موزَّع — vitest يعزل الملفات وكذا تقلبات المحاكاة.
// كتلة الاستيراد كاملة إلزامية (لا تختصرها — أي نقص يكسر tsc/oxlint):
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within, fireEvent, waitFor } from '@testing-library/react';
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

describe('DocumentForm · التنفيذ', () => {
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

  async function renderExecutedEdit(doc: Partial<DocumentResponse>) {
    paramsMock.id = '1';
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { ...mockDoc, ...doc } });
    renderWithQueryClient(<DocumentForm />);
    return screen.findByText('📋 حالة الملف', {}, { timeout: 5000 });
  }

  async function selectExecutedSide(user: ReturnType<typeof userEvent.setup>) {
    renderWithQueryClient(<DocumentForm />);
    await user.click(screen.getByLabelText('الجهة العامة منفذ عليها'));
  }

  it('يملأ «المحافظة» للجهة العامة المنفذ عليها تلقائيًا من فرع المحامي', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', branchName: 'الفرع الرئيسي - دمشق' } });
    renderWithQueryClient(<DocumentForm />);
    await user.click(screen.getByLabelText('الجهة العامة منفذ عليها'));

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByDisplayValue('دمشق')).toBeInTheDocument();
  });


  it('يملأ «المحافظة» للشخص الاعتباري المنفذ عليه تلقائيًا من فرع المحامي', async () => {
    const user = userEvent.setup();
    useAuthMock.mockReturnValue({ user: { role: 'lawyer', branchName: 'فرع حلب' } });
    renderWithQueryClient(<DocumentForm />);
    await user.click(screen.getByLabelText('الجهة العامة منفذ عليها'));
    await user.click(screen.getByRole('button', { name: '＋ إضافة شخص اعتباري' }));

    const card = screen.getByText('شخص اعتباري 2').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByDisplayValue('حلب')).toBeInTheDocument();
  });


  it('يقفل حقول الجهة العامة المنفذ عليها (public) ويفك ربطها حصرًا عبر الزر', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedPublicEntities: [
        { id: 7, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public', registryId: 21 },
      ],
    });

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByText('مرتبطة بالسجل ✓')).toBeInTheDocument();
    expect(within(card).getByPlaceholderText('اختر من السجل المرجعي…')).toHaveAttribute('readonly');
    expect(within(card).getByPlaceholderText('الفرع')).toHaveAttribute('readonly');
    expect(within(card).getByDisplayValue('دمشق')).toHaveAttribute('readonly');

    await user.click(within(card).getByRole('button', { name: 'فك الربط' }));

    expect(within(card).queryByText('مرتبطة بالسجل ✓')).not.toBeInTheDocument();
    expect(within(card).getByPlaceholderText('اختر من السجل المرجعي…')).toHaveValue('');
    expect(within(card).getByPlaceholderText('الفرع')).toHaveValue('');
    expect(within(card).getByPlaceholderText('المحافظة')).toHaveValue('');
  });


  it('يمنع الحفظ عند بقاء جهة عامة منفذ عليها نصّية بلا ارتباط بالسجل (مستند قديم)', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executedPublicEntities: [
        { id: 8, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public' },
      ],
    });

    expect(screen.getByText('يجب اختيار هذه الجهة من السجل المرجعي')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(screen.getByText('يجب اختيار جميع الجهات العامة المنفذ عليها من السجل المرجعي قبل الحفظ')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
    expect(api.put).not.toHaveBeenCalled();
  });


  it('يحفظ طالب تنفيذ اعتباري باسم حر ويسمح بالحفظ', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executionApplicants: [{
        name: 'شركة بركات التجارية',
        nature: 'legal',
        registrationNumber: '1234',
        representedBy: 'المدير',
      }],
      executedNaturalPersons: [],
      executedPublicEntities: [],
    });

    expect(screen.queryByText('يجب اختيار هذا الطلب من السجل المرجعي')).not.toBeInTheDocument();
    expect(screen.getByLabelText('الشخص الاعتباري')).not.toHaveAttribute('readonly');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    const applicants = payload.executionApplicants as { name?: string; registryId?: number | null }[];
    expect(applicants[0].name).toBe('شركة بركات التجارية');
    expect(applicants[0].registryId).toBeUndefined();
  });


  it('زر «مسح» يفرّغ الجهة المنفذ عليها اليتيمة ويسمح بالحفظ', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executedPublicEntities: [
        { id: 8, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public' },
      ],
    });

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    await user.click(within(card).getByRole('button', { name: 'مسح' }));
    expect(within(card).getByPlaceholderText('اختر من السجل المرجعي…')).toHaveValue('');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));
    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.executedPublicEntities).toEqual([]);
  });


  it('يحفظ «الوكيل القانوني» لطالب التنفيذ عند تفعيل ممثل بلا اسم', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executionApplicants: [{ name: 'أحمد', father: 'خالد', family: 'الخطيب', nature: 'natural' }],
      executedNaturalPersons: [],
      executedPublicEntities: [],
    });

    const applicantCard = screen.getByText('طالب التنفيذ 1').closest('.rounded-xl') as HTMLElement;
    const boxes = within(applicantCard).getAllByRole('textbox');
    await user.type(boxes[3], 'المحامي فلان');
    // تفعيل الممثل يضبط الصفة فقط — بلا اسم لا يُحفظ فلا يُمسح الوكيل القانوني.
    await user.click(within(applicantCard).getByText('＋ إضافة ممثل شرعي'));
    // الوكيل القانوني يبقى ظاهرًا بقيمته: الإخفاء يتبع الممثل المخزَّن لا التفعيل.
    expect(within(applicantCard).getByDisplayValue('المحامي فلان')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /حفظ/ }));
    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    const applicants = payload.executionApplicants as { legalRepresentative?: string }[];
    expect(applicants[0].legalRepresentative).toBe('المحامي فلان');
  });


  it('يعطّل منتقي الطبيعة للجهة المنفذ عليها المرتبطة بالسجل', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedPublicEntities: [
        { id: 7, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public', registryId: 21 },
      ],
    });

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByLabelText('نوع الطرف')).toBeDisabled();
  });


  it('يبقي منتقي الطبيعة مفعّلًا لطالب التنفيذ الاعتباري (لا ربط سجلي)', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executionApplicants: [{ id: 1, name: 'شركة بركات التجارية', nature: 'legal' }],
    });

    const applicantCard = screen.getByText('طالب التنفيذ 1').closest('.rounded-xl') as HTMLElement;
    expect(within(applicantCard).getByLabelText('نوع الطرف')).toBeEnabled();
  });


  it('يبقي منتقي الطبيعة مفعّلًا للصف اليتيم غير المرتبط', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedPublicEntities: [
        { id: 8, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public' },
      ],
    });

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByLabelText('نوع الطرف')).toBeEnabled();
  });


  it('فك الربط يعيد تفعيل منتقي الطبيعة', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedPublicEntities: [
        { id: 7, entityName: 'المؤسسة العامة للكهرباء', entityBranch: 'الفرع الرئيسي', governorate: 'دمشق', nature: 'public', registryId: 21 },
      ],
    });

    const card = screen.getByText('جهة عامة 1').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByLabelText('نوع الطرف')).toBeDisabled();

    await user.click(within(card).getByRole('button', { name: 'فك الربط' }));

    expect(within(card).getByLabelText('نوع الطرف')).toBeEnabled();
  });


  it('يعرض حقول وضع «الجهة العامة منفذ عليها» عند اختيار صفته', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    expect(screen.getByText('📄 بيانات السند التنفيذي')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '➕ إضافة مبلغ' })).toBeInTheDocument();
    expect(screen.getByText('👤 طالب التنفيذ')).toBeInTheDocument();
    expect(screen.getByText('🏛️ المنفذ عليه')).toBeInTheDocument();
    expect(screen.getByText('📋 حالة الملف')).toBeInTheDocument();
    expect(screen.getByLabelText('رقم ورود الإخطار التنفيذي')).toBeInTheDocument();
    expect(screen.getByLabelText('تاريخ ورود الاخطار')).toBeInTheDocument();
    expect(screen.getByLabelText('المحكمة مصدرة القرار')).toBeInTheDocument();

    expect(screen.queryByLabelText('تاريخ قيد الملف')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('رقم كتاب الجهة العامة')).not.toBeInTheDocument();
    expect(screen.queryByText('اكتب ما تم من اجراءات لإضافتها الى الإخطار التنفيذي')).not.toBeInTheDocument();
  });


  it('يعرض زر «إضافة طالب عرض» بلا «أل» في وضع «عرض وايداع» مع بقاء عنوان القسم «طالب العرض»', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);
    await user.click(screen.getByLabelText('عرض وايداع'));

    expect(screen.getByRole('button', { name: '＋ إضافة طالب عرض (شخص طبيعي)' })).toBeInTheDocument();
    expect(screen.getByText('👤 طالب العرض')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '＋ إضافة طالب التنفيذ (شخص طبيعي)' })).not.toBeInTheDocument();
  });


  it('يرسل بيانات وضع «منفذ عليه» (الملف والسند والمبالغ وحالة الملف) عند الحفظ', async () => {
    // اختبار تكاملي طويل (تعبئة كاملة + حفظ) يتجاوز مهلة الاختبار الافتراضية في بعض البيئات.
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('دائرة التنفيذ'), 'دمشق');
    await user.type(screen.getByLabelText('رقم الملف'), '55');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');
    await user.type(screen.getByLabelText('رقم ورود الإخطار التنفيذي'), '77');
    await user.type(screen.getByLabelText('تاريخ ورود الاخطار'), '1/8/2026');
    await user.type(screen.getByLabelText('المحكمة مصدرة القرار'), 'محكمة التنفيذ');
    await user.type(screen.getByLabelText('رقم القرار'), '101');
    fireEvent.change(screen.getByLabelText('تاريخ القرار'), { target: { value: '2026-07-15' } });
    await user.type(screen.getByLabelText('المتضمن'), 'خلاصة القرار');
    await user.click(screen.getByRole('button', { name: '➕ إضافة مبلغ' }));
    await user.type(screen.getByLabelText('المبلغ المطلوب دفعه من الجهة العامة'), '5000');
    const applicantCard = screen.getByText('طالب التنفيذ 1').closest('.rounded-xl') as HTMLElement;
    await user.type(applicantCard.querySelector('input') as HTMLInputElement, 'سليم');

    await user.selectOptions(screen.getByLabelText('الحالة'), 'منفذ');
    await user.type(screen.getByLabelText('كيفية تنفيذ الملف'), 'تم التحصيل');
    await user.type(screen.getByLabelText('المبلغ الذي دفعته الجهة العامة'), '2000');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.fileReceiptNumber).toBe('77');
    expect(payload.fileReceiptDate).toBe('1/8/2026');
    expect(payload.contractType).toBe('محكمة التنفيذ');
    expect(payload.contractNumber).toBe('101');
    expect(payload.contractDate).toBe('2026-07-15');
    expect(payload.inclusionText).toBe('خلاصة القرار');
    expect(payload.executedRequiredAmount).toBe(5000);
    expect(payload.executedRequiredCurrency).toBe('ليرة سورية');
    expect(payload.executedRequiredAmount2).toBeUndefined();
    expect(payload.executedRequiredAmount3).toBeUndefined();
    expect(payload.executedStatus).toBe('منفذ');
    expect(payload.executedDescription).toBe('تم التحصيل');
    expect(payload.executedPaidAmount).toBe(2000);
    expect(payload.contractTypeSelector).toBe('عادي');
    expect(payload.guarantors).toEqual([]);
    expect(payload.borrowerHeirs).toEqual([]);
    expect(payload.assets).toEqual([]);
  }, 12000);


  it('يرسل حتى ثلاثة مبالغ مطلوب دفعها بعملاتها عند إضافة خانات جديدة', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '55');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');

    await user.click(screen.getByRole('button', { name: '➕ إضافة مبلغ' }));
    await user.type(screen.getByLabelText('المبلغ المطلوب دفعه من الجهة العامة'), '5000');
    await user.selectOptions(screen.getByLabelText('العملة'), 'دولار أمريكي');

    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ المطلوب 2'), '3000');
    await user.selectOptions(screen.getAllByLabelText('العملة')[1], 'يورو');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.executedRequiredAmount).toBe(5000);
    expect(payload.executedRequiredCurrency).toBe('دولار أمريكي');
    expect(payload.executedRequiredAmount2).toBe(3000);
    expect(payload.executedRequiredCurrency2).toBe('يورو');
    expect(payload.executedRequiredAmount3).toBeUndefined();
  });


  it('لا يسمح بإضافة أكثر من ثلاثة مبالغ مطلوب دفعها', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.click(screen.getByRole('button', { name: '➕ إضافة مبلغ' }));
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));

    expect(screen.queryByRole('button', { name: '➕ مبلغ آخر' })).not.toBeInTheDocument();
    expect(screen.getByText('المبلغ المطلوب 3')).toBeInTheDocument();
  });


  it('يستثني عملة المبلغ الأول من خيارات عملتي المبلغين الثاني والثالث', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.click(screen.getByRole('button', { name: '➕ إضافة مبلغ' }));
    await user.selectOptions(screen.getByLabelText('العملة'), 'دولار أمريكي');
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));

    const second = screen.getAllByLabelText('العملة')[1] as HTMLSelectElement;
    const third = screen.getAllByLabelText('العملة')[2] as HTMLSelectElement;
    expect([...second.options].map((o) => o.textContent)).toEqual(['ليرة سورية', 'يورو']);
    expect([...third.options].map((o) => o.textContent)).toEqual(['يورو']);
  });


  it('يفترض عملة غير مستعملة للخانة اللاحقة ويعيد ضبطها تلقائيًا عند تعارض العملات', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.click(screen.getByRole('button', { name: '➕ إضافة مبلغ' }));
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));

    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('دولار أمريكي');

    await user.selectOptions(screen.getAllByLabelText('العملة')[1], 'يورو');
    await user.selectOptions(screen.getAllByLabelText('العملة')[0], 'يورو');

    expect(screen.getAllByLabelText('العملة')[0]).toHaveValue('يورو');
    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('ليرة سورية');
  });


  it('يرسل حتى ثلاثة مبالغ مدفوعة بعملاتها عند إضافة خانات جديدة', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '55');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');

    await user.selectOptions(screen.getByLabelText('الحالة'), 'منفذ');
    await user.type(screen.getByLabelText('المبلغ الذي دفعته الجهة العامة'), '2000');
    await user.selectOptions(screen.getByLabelText('العملة'), 'دولار أمريكي');
    await user.click(screen.getByRole('button', { name: '➕ مبلغ آخر' }));
    await user.type(screen.getByLabelText('المبلغ الذي دفعته الجهة العامة 2'), '3000');
    await user.selectOptions(screen.getAllByLabelText('العملة')[1], 'يورو');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.executedPaidAmount).toBe(2000);
    expect(payload.executedPaidCurrency).toBe('دولار أمريكي');
    expect(payload.executedPaidAmount2).toBe(3000);
    expect(payload.executedPaidCurrency2).toBe('يورو');
    expect(payload.executedPaidAmount3).toBeUndefined();
  });


  it('يعيد عرض المبالغ المدفوعة المحفوظة بعملاتها عند التعديل', async () => {
    await renderEdit({
      ...mockDoc,
      generalEntitySide: 'executed',
      executedStatus: 'منفذ',
      executedPaidAmount: 2000,
      executedPaidCurrency: 'دولار أمريكي',
      executedPaidAmount2: 3000,
      executedPaidCurrency2: 'يورو',
    });

    expect(screen.getByLabelText('المبلغ الذي دفعته الجهة العامة')).toHaveValue(2000);
    expect(screen.getAllByLabelText('العملة')[0]).toHaveValue('دولار أمريكي');
    expect(screen.getByLabelText('المبلغ الذي دفعته الجهة العامة 2')).toHaveValue(3000);
    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('يورو');
  });


  it('يعيد عرض المبالغ المطلوب دفعها المحفوظة بعملاتها عند التعديل', async () => {
    await renderEdit({
      ...mockDoc,
      generalEntitySide: 'executed',
      executedRequiredAmount: 5000,
      executedRequiredCurrency: 'دولار أمريكي',
      executedRequiredAmount2: 3000,
      executedRequiredCurrency2: 'يورو',
    });

    expect(screen.getByLabelText('المبلغ المطلوب دفعه من الجهة العامة')).toHaveValue(5000);
    expect(screen.getAllByLabelText('العملة')[0]).toHaveValue('دولار أمريكي');
    expect(screen.getByLabelText('المبلغ المطلوب 2')).toHaveValue(3000);
    expect(screen.getAllByLabelText('العملة')[1]).toHaveValue('يورو');
  });


  it('يرسل تاريخ الشطب عند اختيار «مشطوب» في حالة الملف', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '55');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');

    await user.selectOptions(screen.getByLabelText('الحالة'), 'مشطوب');
    await user.type(screen.getByLabelText('تاريخ الشطب'), '4/8/2026');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.executedStatus).toBe('مشطوب');
    expect(payload.struckOffDate).toBe('4/8/2026');
  });


  it('يمنع حفظ ملف «الجهة العامة منفذ عليها» دون رقم وسنة الملف', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    expect(screen.getByText('ملف «الجهة العامة منفذ عليها» يجب أن يكون مقيدًا برقم وسنة الملف')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });


  it('يعرض حقول التجديد عند تعديل ملف مشطوب واختيار «متداول»', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedStatus: 'مشطوب',
      struckOffDate: '2026-08-01',
      fileNumber: '55',
      fileYear: '2026',
    });

    expect(screen.queryByLabelText(/رقم الملف الجديد/)).not.toBeInTheDocument();

    await userEvent
      .setup()
      .selectOptions(screen.getByLabelText('الحالة'), 'متداول');

    expect(screen.getByLabelText(/رقم الملف الجديد/)).toBeInTheDocument();
    expect(screen.getByLabelText(/رقم ورود اخطار التجديد/)).toBeInTheDocument();
    expect(screen.getByLabelText(/تاريخ ورود اخطار التجديد/)).toBeInTheDocument();
    expect(screen.getByLabelText(/نوع الملف الجديد/)).toBeInTheDocument();
    expect(screen.getByLabelText(/تاريخ التجديد/)).toBeInTheDocument();
  });


  it('لا يعرض حقول التجديد عند تعديل ملف مشطوب والإبقاء على «مشطوب»', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedStatus: 'مشطوب',
      struckOffDate: '2026-08-01',
      fileNumber: '55',
      fileYear: '2026',
    });

    expect(screen.getByLabelText('تاريخ الشطب')).toBeInTheDocument();
    expect(screen.queryByLabelText(/رقم الملف الجديد/)).not.toBeInTheDocument();
  });


  it('يمنع الحفظ عند انتقال ملف مشطوب إلى متداول دون رقم الملف الجديد', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedStatus: 'مشطوب',
      struckOffDate: '2026-08-01',
      fileNumber: '55',
      fileYear: '2026',
    });

    await user.selectOptions(screen.getByLabelText('الحالة'), 'متداول');
    await user.click(screen.getByRole('button', { name: /حفظ التعديلات/ }));

    expect(screen.getByText('رقم الملف الجديد مطلوب عند إعادة الملف المشطوب إلى المتداول')).toBeInTheDocument();
    expect(api.put).not.toHaveBeenCalled();
  });


  it('يرسل رقم الملف الجديد وبيانات التجديد عند إعادة ملف مشطوب إلى متداول', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedStatus: 'مشطوب',
      struckOffDate: '2026-08-01',
      fileNumber: '55',
      fileYear: '2026',
    });

    await user.selectOptions(screen.getByLabelText('الحالة'), 'متداول');
    await user.type(screen.getByLabelText(/رقم الملف الجديد/), '100');
    await user.type(screen.getByLabelText(/نوع الملف الجديد/), 'حقوقي');
    await user.type(screen.getByLabelText(/تاريخ التجديد/), '1/8/2026');
    await user.click(screen.getByRole('button', { name: /حفظ التعديلات/ }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.put).mock.calls[0] as [string, Record<string, unknown>];
    expect(payload.executedStatus).toBe('');
    expect(payload.renewalFileNumber).toBe('100');
    expect(payload.renewalFileType).toBe('حقوقي');
    expect(payload.renewalDate).toBe('1/8/2026');
  });


  it('يعرض حقول المورث ويتيح الممثل الشرعي في وضع منفذ عليها', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    const applicantCard = screen.getByText('طالب التنفيذ 1').closest('.rounded-xl') as HTMLElement;

    expect(within(applicantCard).queryByText('اسم المورث المتوفى')).not.toBeInTheDocument();

    const representation = within(applicantCard).getAllByRole('combobox')[1];
    await user.selectOptions(representation, 'أصالة وإضافة');
    expect(within(applicantCard).getByText('اسم المورث المتوفى')).toBeInTheDocument();
    // الممثل هنا لطالب التنفيذ الحي، فيجتمع مع ورثة المورث بلا تعارض.
    expect(within(applicantCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' })).toBeInTheDocument();
    expect(within(applicantCard).queryByText('لا يجتمع الممثل الشرعي مع الورثة/التمثيل بالتركة.')).not.toBeInTheDocument();
    expect(within(applicantCard).queryByText(/تعارض: الممثل الشرعي/)).not.toBeInTheDocument();

    await user.click(within(applicantCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' }));
    expect(within(applicantCard).getByLabelText('اسم الممثل الشرعي')).toBeInTheDocument();
    expect(within(applicantCard).getByLabelText('صفة الممثل الشرعي')).toBeInTheDocument();
    expect(within(applicantCard).getByLabelText('الوكيل القانوني')).toBeInTheDocument();
  });


  it('يُبقي زر ممثل المنفذ عليه مع صف وريث ويُظهر زر ممثل الوريث', async () => {
    const user = userEvent.setup();
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      executedNaturalPersons: [
        {
          id: 1,
          name: 'منفذ متوفى',
          father: 'أب',
          family: 'عائلة',
          addressType: 'عنوان',
          addressOrRepresentative: 'حلب',
          representationType: 'إضافة لتركة',
          deceasedName: 'منفذ متوفى',
          deceasedFather: 'أب',
          deceasedFamily: 'عائلة',
          heirs: [],
        },
      ],
    });

    const personCard = screen.getByText('شخص طبيعي 1').closest('.rounded-xl') as HTMLElement;
    // الممثل هنا للشخص الحي (الوريث)، فيبقى زر ممثل الطرف ظاهرًا مع الورثة.
    expect(within(personCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' })).toBeInTheDocument();

    await user.click(within(personCard).getByRole('button', { name: '＋ إضافة وريث' }));

    expect(
      within(personCard).getByRole('button', { name: 'إضافة ممثل شرعي لهذا الوريث' }),
    ).toBeInTheDocument();
  });


  it('يُرسل بيانات «الممثل الشرعي» للشخص الطبيعي عند الحفظ', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '55');
    await user.selectOptions(screen.getByLabelText('سنة الملف'), '2026');

    await user.click(screen.getByRole('button', { name: '＋ إضافة شخص طبيعي' }));

    const personCard = screen.getByText('شخص طبيعي 1').closest('.rounded-xl') as HTMLElement;
    await user.type(personCard.querySelector('input') as HTMLInputElement, 'سامر');
    await user.click(within(personCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' }));
    await user.type(within(personCard).getByLabelText('اسم الممثل الشرعي'), 'الولي');
    await user.selectOptions(within(personCard).getByLabelText('صفة الممثل الشرعي'), 'ولي');
    await user.selectOptions(within(personCard).getByLabelText('نوع العنوان'), 'عنوان');
    await user.type(within(personCard).getByLabelText('العنوان'), 'حلب');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const persons = payload.executedNaturalPersons as Record<string, unknown>[];
    expect(persons[0].name).toBe('سامر');
    expect(persons[0].representativeName).toBe('الولي');
    expect(persons[0].representativeCapacity).toBe('ولي');
    expect(persons[0].representativeAddressType).toBe('عنوان');
    expect(persons[0].representativeAddress).toBe('حلب');
  });


  it('يسمح بإضافة وريث وممثل شرعي لطالب التنفيذ أثناء إنشاء الملف', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '77');

    const applicantCard = screen.getByText('طالب التنفيذ 1').closest('.rounded-xl') as HTMLElement;
    await user.type(within(applicantCard).getAllByRole('textbox')[0], 'علي');
    await user.selectOptions(within(applicantCard).getAllByRole('combobox')[1], 'إضافة لتركة');

    await user.click(within(applicantCard).getByRole('button', { name: '＋ إضافة وريث' }));
    await user.type(within(applicantCard).getByLabelText('الاسم'), 'علي الوريث');

    await user.click(within(applicantCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' }));
    await user.type(within(applicantCard).getByLabelText('اسم الممثل الشرعي'), 'الممثل');
    await user.selectOptions(within(applicantCard).getByLabelText('صفة الممثل الشرعي'), 'ولي');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const applicants = payload.executionApplicants as Record<string, unknown>[];
    expect(applicants[0].name).toBe('علي');
    expect(applicants[0].representativeName).toBe('الممثل');
    expect((applicants[0].heirs as Record<string, unknown>[])[0].heirName).toBe('علي الوريث');
  });


  it('يسمح بإضافة وريث وممثل شرعي للمنفذ عليه أثناء إنشاء الملف', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.type(screen.getByLabelText('رقم الملف'), '78');
    await user.click(screen.getByRole('button', { name: '＋ إضافة شخص طبيعي' }));

    const personCard = screen.getByText('شخص طبيعي 1').closest('.rounded-xl') as HTMLElement;
    await user.type(personCard.querySelector('input') as HTMLInputElement, 'سامر');
    await user.selectOptions(within(personCard).getAllByRole('combobox')[1], 'إضافة لتركة');

    await user.click(within(personCard).getByRole('button', { name: '＋ إضافة وريث' }));
    await user.type(within(personCard).getByLabelText('الاسم'), 'وريث');

    await user.click(within(personCard).getByRole('button', { name: '＋ إضافة ممثل شرعي' }));
    await user.type(within(personCard).getByLabelText('اسم الممثل الشرعي'), 'ولي');
    await user.selectOptions(within(personCard).getByLabelText('صفة الممثل الشرعي'), 'ولي');

    await user.click(screen.getByRole('button', { name: /حفظ/ }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    const [, payload] = vi.mocked(api.post).mock.calls[0] as [string, Record<string, unknown>];
    const persons = payload.executedNaturalPersons as Record<string, unknown>[];
    expect(persons[0].name).toBe('سامر');
    expect(persons[0].representativeName).toBe('ولي');
    expect((persons[0].heirs as Record<string, unknown>[])[0].heirName).toBe('وريث');
  });


  it('يعرض في تعديل ملف مشطوب خيار «متداول» فقط دون «منفذ» للانتقال المباشر (§4.6)', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executedStatus: 'مشطوب',
      occurrences: [],
    });

    const select = screen.getByLabelText('الحالة') as HTMLSelectElement;
    expect(select).toBeInTheDocument();
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['مشطوب', 'متداول']);
    // لا يُعرض «منفذ» — إعادة الشطب تمر بالتجديد أولًا.
    expect(Array.from(select.options).map((o) => o.textContent)).not.toContain('منفذ');
    // لا يعرض محرر الوقوعات (أُلغي).
    expect(screen.queryByText('📂 وقوعات الملف')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '+ إضافة وقعة' })).not.toBeInTheDocument();
  });


  it('يعرض في تعديل ملف «منفذ عليها» منفذٍ الحالة «منفذ» فقط (نهائية لا تُغيَّر) (§4.6)', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'executed',
      fileNumber: '55',
      fileYear: '2026',
      executedStatus: 'منفذ',
      occurrences: [],
    });

    const select = screen.getByLabelText('الحالة') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['منفذ']);
  });


  it('لا يعرض «متداول» في نموذج تعديل «عرض وايداع» منفذٍ (التراجع كتاب سير خاص بالنافذة) (§4.6)', async () => {
    await renderExecutedEdit({
      generalEntitySide: 'deposit',
      fileNumber: '55',
      fileYear: '2026',
      executedStatus: 'منفذ',
      occurrences: [],
    });

    const select = screen.getByLabelText('الحالة') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['منفذ']);
  });


  it('يضيف شخصًا اعتباريًا في «المنفذ عليه» عبر زر الإضافة ويعرض حقوله', async () => {
    const user = userEvent.setup();
    await selectExecutedSide(user);

    await user.click(screen.getByRole('button', { name: '＋ إضافة شخص اعتباري' }));

    const card = screen.getByText('شخص اعتباري 2').closest('.rounded-xl') as HTMLElement;
    expect(within(card).getByText('الشخص الاعتباري')).toBeInTheDocument();
    expect(within(card).getByText('رقم تسجيله')).toBeInTheDocument();
    expect(within(card).getByText('يمثلها')).toBeInTheDocument();
  });
});
