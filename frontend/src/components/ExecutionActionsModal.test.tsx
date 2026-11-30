import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithQueryClient } from '../test/queryClient';
import userEvent from '@testing-library/user-event';
import ExecutionActionsModal from './ExecutionActionsModal';

vi.mock('../auth/useAuth', () => ({
  useAuth: () => ({ user: { role: 'lawyer', username: 'lawyer1', fullName: 'محامي', id: 1, branchId: null } }),
}));

const apiMock = vi.hoisted(() => ({
  get: vi.fn(),
  post: vi.fn(),
  put: vi.fn(),
  delete: vi.fn(),
}));

vi.mock('../api/client', () => ({
  api: apiMock,
  getApiErrorMessage: (err: unknown) => (err instanceof Error ? err.message : 'تعذّر تنفيذ العملية'),
}));

import { api } from '../api/client';

const editorBox = () => screen.getByLabelText('أدخل نص الإجراء أو الملاحظة...');

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ExecutionActionsModal', () => {
  it('يعرض قائمة الإجراءات والملاحظات مع نصوصها وتواريخها', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [
        { id: 1, type: 'action', text: 'إشعار أول', actionDate: '1/8/2026', createdByName: 'محامي', createdAt: '2026-08-01' },
        { id: 2, type: 'note', text: 'ملاحظة ثانية', actionDate: '2/8/2026', createdByName: 'محامي', createdAt: '2026-08-02' },
      ],
    });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    expect(await screen.findByText('إشعار أول')).toBeInTheDocument();
    expect(screen.getByText('ملاحظة ثانية')).toBeInTheDocument();
    expect(screen.getByText('2/8/2026')).toBeInTheDocument();
    expect(screen.getAllByText('إجراء').length).toBeGreaterThan(0);
    expect(screen.getAllByText('ملاحظة').length).toBeGreaterThan(0);
    expect(api.get).toHaveBeenCalledWith('/documents/7/actions', expect.anything());
  });

  it('فشل جلب الإجراءات يُعلن خطأً ولا يعرض «لا توجد» كاذبة', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('boom'));
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    expect(await screen.findByRole('alert')).toHaveTextContent('boom');
    expect(screen.queryByText(/لا توجد إجراءات/)).not.toBeInTheDocument();
  });

  it('يعرض رسالة عدم وجود عناصر', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    expect(await screen.findByText('لا توجد إجراءات أو ملاحظات بعد')).toBeInTheDocument();
  });

  it('يحفظ إجراءً جديدًا عند الضغط على حفظ كإجراء', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    const onChanged = vi.fn();
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} onChanged={onChanged} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));

    await user.type(editorBox(), 'إجراء جديد');
    await user.type(screen.getByPlaceholderText('مثال: 1/8/2026'), '3/8/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ كإجراء' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/documents/7/actions', {
        type: 'action',
        text: '<p>إجراء جديد</p>',
        actionDate: '3/8/2026',
        reminderDuration: null,
        reminderColor: null,
      });
    });
    expect(onChanged).toHaveBeenCalled();
  });

  it('لا يعرض اختيار ملاحظة/إجراء ويظهر تلميح التاريخ المحايد في نموذج الإضافة', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));

    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
    expect(screen.getByText(/يلزم للإجراء، اختياري للملاحظة/)).toBeInTheDocument();
  });

  it('يحفظ ملاحظة جديدة عند الضغط على حفظ كملاحظة', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    const onChanged = vi.fn();
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} onChanged={onChanged} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));

    await user.type(editorBox(), 'ملاحظة بلا تاريخ');
    await user.click(screen.getByRole('button', { name: 'حفظ كملاحظة' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/documents/7/actions', {
        type: 'note',
        text: '<p>ملاحظة بلا تاريخ</p>',
        actionDate: null,
        reminderDuration: null,
        reminderColor: null,
      });
    });
  });

  it('يعرض أزرار تعديل وحذف للمحامي ويعيد التحميل بعد الحذف', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{ id: 1, type: 'action', text: 'إجراء للحذف', actionDate: '1/1/2026', createdAt: '2026-08-01' }],
    });
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});
    vi.spyOn(window, 'confirm').mockReturnValue(true);

    const onChanged = vi.fn();
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} onChanged={onChanged} />);

    await screen.findByText('إجراء للحذف');
    await user.click(screen.getByLabelText('حذف'));

    await waitFor(() => {
      expect(api.delete).toHaveBeenCalledWith('/documents/7/actions/1');
    });
    expect(onChanged).toHaveBeenCalled();
    // إعادة الجلب بعد الحذف فعلية: خط أساس 1 ثم ≥2.
    await waitFor(() =>
      expect(
        (api.get as unknown as ReturnType<typeof vi.fn>).mock.calls.filter(
          ([url]) => url === '/documents/7/actions',
        ).length,
      ).toBeGreaterThanOrEqual(2),
    );
  });

  it('يفتح نموذج التعديل ويرسل PUT بلا حقول تذكير (تعديل النص/التاريخ فقط)', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{ id: 1, type: 'action', text: 'إجراء قديم', actionDate: '1/1/2026', createdAt: '2026-08-01' }],
    });
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    const onChanged = vi.fn();
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} onChanged={onChanged} />);

    await screen.findByText('إجراء قديم');
    await user.click(screen.getByLabelText('تعديل'));
    await user.clear(editorBox());
    await user.type(editorBox(), 'إجراء محدث');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/documents/7/actions/1', {
        type: 'action',
        text: '<p>إجراء محدث</p>',
        actionDate: '1/1/2026',
      });
    });
    // لا نداء تذكير إطلاقًا حين لا يغيّر المستخدم حالة التذكير.
    expect(api.put).toHaveBeenCalledTimes(1);
    expect(api.delete).not.toHaveBeenCalled();
    expect(onChanged).toHaveBeenCalled();
  });

  it('يحفظ تعديل التذكير عبر مساره المستقل بلا مساس بتاريخ الإجراء', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{
        id: 1,
        type: 'action',
        text: 'إجراء بتذكير',
        actionDate: '10-11-2026',
        reminderDuration: '3 أيام',
        reminderColor: 'أحمر',
        createdAt: '2026-11-10',
        version: 3,
      }],
    });
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('إجراء بتذكير');
    await user.click(screen.getByLabelText('تعديل'));

    // تعديل المدة فقط ثم الحفظ.
    await user.selectOptions(screen.getByLabelText('مدة التذكير'), 'أسبوع');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/documents/7/actions/1', {
        type: 'action',
        text: 'إجراء بتذكير',
        actionDate: '10-11-2026',
        version: 3,
      });
      expect(api.put).toHaveBeenCalledWith('/documents/7/actions/1/reminder', {
        reminderDuration: 'أسبوع',
        reminderColor: 'أحمر',
        version: 3,
      });
    });
    expect(api.delete).not.toHaveBeenCalled();
  });

  it('يلغي التذكير عبر DELETE عند إطفاء «ذكرني» في التعديل', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{
        id: 1,
        type: 'action',
        text: 'إجراء بتذكير',
        actionDate: '10-11-2026',
        reminderDuration: '3 أيام',
        reminderColor: 'أحمر',
        createdAt: '2026-11-10',
        version: 3,
      }],
    });
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});
    (api.delete as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('إجراء بتذكير');
    await user.click(screen.getByLabelText('تعديل'));
    await user.click(screen.getByRole('button', { name: 'إلغاء التذكير' }));
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    await waitFor(() => {
      expect(api.delete).toHaveBeenCalledWith('/documents/7/actions/1/reminder');
    });
  });

  it('يعرض فشلًا صريحًا إن حُفظ الإجراء وتعذّر حفظ التذكير', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{
        id: 1,
        type: 'action',
        text: 'إجراء بتذكير',
        actionDate: '10-11-2026',
        reminderDuration: '3 أيام',
        reminderColor: 'أحمر',
        createdAt: '2026-11-10',
        version: 3,
      }],
    });
    (api.put as unknown as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({})                                     // حفظ الإجراء ينجح
      .mockRejectedValueOnce(new Error('فشل شبكي'));                 // حفظ التذكير يفشل

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('إجراء بتذكير');
    await user.click(screen.getByLabelText('تعديل'));
    await user.selectOptions(screen.getByLabelText('مدة التذكير'), 'أسبوع');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديل' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('حُفظ الإجراء، وتعذّر حفظ التذكير');
  });

  it('يستدعي onClose عند الضغط على زر الإغلاق', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });

    const onClose = vi.fn();
    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={onClose} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByLabelText('إغلاق'));

    expect(onClose).toHaveBeenCalled();
  });

  it('يحفظ تذكيرًا (مدة ولون) مع الإجراء عند تفعيل «ذكرني»', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({});

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));

    await user.type(editorBox(), 'متابعة المحكمة');
    await user.type(screen.getByPlaceholderText('مثال: 1/8/2026'), '3/8/2026');
    await user.click(screen.getByRole('button', { name: 'ذكرني' }));

    await user.selectOptions(screen.getByLabelText('مدة التذكير'), 'أسبوع');
    await user.click(screen.getByRole('button', { name: 'أحمر' }));
    await user.click(screen.getByRole('button', { name: 'حفظ كإجراء' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/documents/7/actions', {
        type: 'action',
        text: '<p>متابعة المحكمة</p>',
        actionDate: '3/8/2026',
        reminderDuration: 'أسبوع',
        reminderColor: 'أحمر',
      });
    });
  });

  it('يرفض «ذكرني» بلا مدة/لون بلا أي إرسال (لا مسح صامت)', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));
    await user.type(editorBox(), 'إجراء بتذكير ناقص');
    await user.type(screen.getByPlaceholderText('مثال: 1/8/2026'), '3/8/2026');
    await user.click(screen.getByRole('button', { name: 'ذكرني' }));
    await user.click(screen.getByRole('button', { name: 'حفظ كإجراء' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('اختر مدة التذكير');
    expect(api.post).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(screen.getByLabelText('مدة التذكير'));
  });

  it('يبقي أزرار الحفظ والإلغاء داخل النافذة في منطقة قابلة للتمرير داخليًا', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: [] });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('لا توجد إجراءات أو ملاحظات بعد');
    await user.click(screen.getByText('+ إضافة إجراء أو ملاحظة'));

    const dialog = screen.getByRole('dialog');
    expect(dialog).toHaveClass('overflow-hidden');

    const scrollRegion = dialog.querySelector('.overflow-y-auto');
    expect(scrollRegion).not.toBeNull();
    expect(scrollRegion).toContainElement(screen.getByRole('button', { name: 'حفظ كإجراء' }));
    expect(scrollRegion).toContainElement(screen.getByRole('button', { name: 'إلغاء' }));
  });

  it('يبقي زر «حفظ التعديل» داخل النافذة عند فتح نموذج التعديل', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [{ id: 1, type: 'action', text: 'إجراء قديم', actionDate: '1/1/2026', createdAt: '2026-08-01' }],
    });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('إجراء قديم');
    await user.click(screen.getByLabelText('تعديل'));

    const dialog = screen.getByRole('dialog');
    const scrollRegion = dialog.querySelector('.overflow-y-auto');
    expect(scrollRegion).not.toBeNull();
    expect(scrollRegion).toContainElement(screen.getByRole('button', { name: 'حفظ التعديل' }));
    expect(scrollRegion).toContainElement(screen.getByRole('button', { name: 'إلغاء' }));
  });

  it('يعرض شارة التذكير الملونة في القائمة', async () => {
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [
        {
          id: 1,
          type: 'action',
          text: 'إجراء بتذكير',
          actionDate: '1/1/2026',
          reminderDuration: 'أسبوعين',
          reminderColor: 'بنفسجي',
          createdByName: 'محامي',
          createdAt: '2026-08-01',
        },
      ],
    });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    expect(await screen.findByText('🔔 تذكير: أسبوعين')).toBeInTheDocument();
  });

  it('يعبّئ مدة ولون التذكير عند فتح نموذج تعديل عنصر له تذكير', async () => {
    const user = userEvent.setup();
    (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: [
        {
          id: 1,
          type: 'action',
          text: 'إجراء قديم',
          actionDate: '1/1/2026',
          reminderDuration: 'شهر',
          reminderColor: 'أصفر',
          createdAt: '2026-08-01',
        },
      ],
    });

    renderWithQueryClient(<ExecutionActionsModal documentId={7} onClose={() => {}} />);

    await screen.findByText('إجراء قديم');
    await user.click(screen.getByLabelText('تعديل'));

    expect(screen.getByRole('button', { name: 'إلغاء التذكير' })).toBeInTheDocument();
    expect(screen.getByLabelText('مدة التذكير')).toHaveValue('شهر');
    expect(screen.getByRole('button', { name: 'أصفر' })).toBeInTheDocument();
  });
});
