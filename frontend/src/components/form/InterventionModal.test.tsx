import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { InterventionModal } from './InterventionModal';
import type { DocumentInterventionDto } from '../../types';

vi.mock('../../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../../api/client')>();
  return {
    ...original,
    api: {
      post: vi.fn(),
      put: vi.fn(),
      delete: vi.fn(),
    },
  };
});

vi.mock('../entity/PublicEntityPickerModal', () => ({
  PublicEntityPickerModal: ({
    onPick,
    onClose,
  }: {
    onPick: (entry: {
      id: number;
      canonicalName: string;
      branchName: string;
      governorate: string;
    }) => void;
    onClose: () => void;
  }) => (
    <div role="dialog" aria-label="منتقي الجهة">
      <button
        type="button"
        onClick={() =>
          onPick({
            id: 11,
            canonicalName: 'وزارة العدل',
            branchName: 'مديرية التنفيذ',
            governorate: 'دمشق',
          })
        }
      >
        اختيار جهة
      </button>
      <button type="button" onClick={onClose}>
        إغلاق المنتقي
      </button>
    </div>
  ),
}));

import { api } from '../../api/client';

const saved: DocumentInterventionDto = {
  id: 5,
  nature: 'natural',
  natureLabel: 'شخص طبيعي',
  displayName: 'سامر محمود الحسن',
  receiptDate: '2026-08-01',
  acceptanceDate: '2026-07-28',
  name: 'سامر',
  father: 'محمود',
  family: 'الحسن',
  heirs: [],
  version: 3,
};

function setup(initial: DocumentInterventionDto | null = null) {
  const onSaved = vi.fn();
  const onClose = vi.fn();
  render(
    <InterventionModal
      documentId={1}
      initial={initial}
      onSaved={onSaved}
      onClose={onClose}
    />,
  );
  return { onSaved, onClose };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('InterventionModal', () => {
  it('يحفظ متدخلًا طبيعيًا بالحمولة الصحيحة ويُعيد الناتج للأب', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: saved });
    const { onSaved } = setup();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.type(screen.getByLabelText('اسم الأب'), 'محمود');
    await user.type(screen.getByLabelText('النسبة'), 'الحسن');
    await user.type(screen.getByLabelText('رقم ورود طلب التدخل'), '١٢٣');
    await user.type(screen.getByLabelText(/تاريخ ورود طلب التدخل/), '1/8/2026');
    await user.type(screen.getByLabelText('تاريخ قبول طلب التدخل'), '28/7/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    expect(api.post).toHaveBeenCalledWith(
      '/documents/1/interventions',
      expect.objectContaining({
        nature: 'natural',
        name: 'سامر',
        father: 'محمود',
        family: 'الحسن',
        receiptNumber: '123',
        receiptDate: '1/8/2026',
        acceptanceDate: '28/7/2026',
      }),
    );
    // الحقول غير المعنية بالصفة الطبيعية لا تُرسل.
    expect(
      (api.post as unknown as ReturnType<typeof vi.fn>).mock.calls[0][1],
    ).not.toHaveProperty('registryId');
    expect(onSaved).toHaveBeenCalledWith(saved);
  });

  it('يخفي تفاصيل هوية المتدخل الطبيعي خلف زر ويُرسل قيمها عند التعبئة', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: saved });
    setup();

    expect(screen.queryByLabelText('اسم الأم')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('مكان وتاريخ الولادة')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('مكان ورقم القيد')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('الرقم الوطني')).not.toBeInTheDocument();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.type(screen.getByLabelText('رقم ورود طلب التدخل'), '١٢٣');
    await user.type(screen.getByLabelText(/تاريخ ورود طلب التدخل/), '1/8/2026');
    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    await user.type(screen.getByLabelText('اسم الأم'), 'فاطمة');
    await user.type(screen.getByLabelText('الرقم الوطني'), 'N-7');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    expect(api.post).toHaveBeenCalledWith(
      '/documents/1/interventions',
      expect.objectContaining({ mother: 'فاطمة', nationalId: 'N-7' }),
    );
  });

  it('يفتح تفاصيل هوية المتدخل المحفوظة تلقائيًا عند التعديل', () => {
    setup({ ...saved, mother: 'فاطمة', nationalId: 'N-7' });

    expect(screen.getByLabelText('اسم الأم')).toHaveValue('فاطمة');
    expect(screen.getByLabelText('الرقم الوطني')).toHaveValue('N-7');
  });

  it('إعادة تعيين نافذة المتدخل تعيد طي تفاصيل الهوية', async () => {
    const user = userEvent.setup();
    setup();

    await user.click(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' }));
    expect(screen.getByLabelText('اسم الأم')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'إعادة تعيين' }));

    expect(screen.queryByLabelText('اسم الأم')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'أدخل باقي تفاصيل الهوية' })).toBeInTheDocument();
  });

  it('يمنع الحفظ دون تاريخ ورود ويعرض رسالة واضحة', async () => {
    const user = userEvent.setup();
    setup();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'تاريخ ورود طلب التدخل مطلوب',
    );
    expect(api.post).not.toHaveBeenCalled();
  });

  it('وجود ممثل شرعي يخفي عنوان المتدخل ويصفّره في الحمولة', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: saved });
    setup();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.type(screen.getByLabelText(/تاريخ ورود طلب التدخل/), '1/8/2026');
    expect(document.getElementById('intervention-address-type')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '＋ إضافة ممثل شرعي' }));
    expect(document.getElementById('intervention-address-type')).not.toBeInTheDocument();
    expect(screen.getByText(/الممثل الشرعي موجود/)).toBeInTheDocument();

    await user.type(screen.getByLabelText('اسم الممثل الشرعي'), 'خالد');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    expect(api.post).toHaveBeenCalledWith(
      '/documents/1/interventions',
      expect.objectContaining({
        name: 'سامر',
        addressType: '',
        address: '',
        representativeName: 'خالد',
      }),
    );
  });

  it('وجود ورثة يخفي عنوان المتدخل ويصفّره في الحمولة', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: saved });
    setup();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.type(screen.getByLabelText(/تاريخ ورود طلب التدخل/), '1/8/2026');
    await user.click(screen.getByRole('button', { name: '＋ إضافة وريث' }));
    await user.type(screen.getByLabelText('اسم الوريث'), 'وليد');

    expect(document.getElementById('intervention-address-type')).not.toBeInTheDocument();
    expect(screen.getByText(/المتدخل له ورثة/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    expect(api.post).toHaveBeenCalledWith(
      '/documents/1/interventions',
      expect.objectContaining({
        name: 'سامر',
        addressType: '',
        address: '',
        heirs: [expect.objectContaining({ name: 'وليد' })],
      }),
    );
  });

  it('عند صفة «جهة عامة» يلزم اختيارها من السجل المرجعي ويرسل معرّف القيد', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { ...saved, nature: 'public', natureLabel: 'جهة عامة', registryId: 11 },
    });
    setup();

    await user.selectOptions(screen.getByLabelText('صفة المتدخل'), 'public');
    await user.click(screen.getByRole('button', { name: 'اختيار من السجل…' }));
    await user.click(await screen.findByRole('button', { name: 'اختيار جهة' }));
    await user.type(screen.getByLabelText(/تاريخ ورود طلب التدخل/), '2/8/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1));
    expect(api.post).toHaveBeenCalledWith(
      '/documents/1/interventions',
      expect.objectContaining({
        nature: 'public',
        entityName: 'وزارة العدل',
        entityBranch: 'مديرية التنفيذ',
        governorate: 'دمشق',
        registryId: 11,
      }),
    );
  });

  it('«إعادة تعيين» تعيد الحقول الابتدائية دون إغلاق النافذة', async () => {
    const user = userEvent.setup();
    const { onClose } = setup();

    await user.type(screen.getByLabelText(/الاسم$/), 'سامر');
    await user.click(screen.getByRole('button', { name: 'إعادة تعيين' }));

    expect(screen.getByLabelText(/الاسم$/)).toHaveValue('');
    expect(onClose).not.toHaveBeenCalled();
  });

  it('في وضع التعديل يملأ الحقول ويستدعي PUT على معرّف المتدخل نفسه', async () => {
    const user = userEvent.setup();
    (api.put as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: saved });
    setup(saved);

    expect(screen.getByLabelText(/الاسم$/)).toHaveValue('سامر');
    expect(screen.getByLabelText(/تاريخ ورود طلب التدخل/)).toHaveValue('2026-08-01');
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    await waitFor(() => expect(api.put).toHaveBeenCalledTimes(1));
    expect(api.put).toHaveBeenCalledWith(
      '/documents/1/interventions/5',
      expect.objectContaining({ name: 'سامر', receiptDate: '2026-08-01', version: 3 }),
    );
    expect(api.post).not.toHaveBeenCalled();
  });
});
