import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import StatusChangeModal from './StatusChangeModal';
import type { DocumentResponse } from '../types';
import { makeDocument } from '../test/factories';

vi.mock('../api/client', () => ({
  api: { post: vi.fn() },
  getApiErrorMessage: (error: unknown) =>
    (error as { response?: { data?: { message?: string } } })?.response?.data?.message
    ?? (error as { message?: string })?.message
    ?? 'حدث خطأ غير متوقع',
}));

import { api } from '../api/client';

function renderModal(doc: Partial<DocumentResponse>) {
  render(<StatusChangeModal doc={makeDocument(doc)} onClose={() => {}} onChanged={() => {}} />);
}

describe('StatusChangeModal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('يعرض من المتداول كل الانتقالات المسموحة: تريث/منفذ بالتسوية/منفذ جبريا/مشطوب/محال', () => {
    renderModal({ isDraft: false, execStatus: '' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    const options = Array.from(select.options).map((o) => o.textContent);
    expect(options).toEqual(['تريث', 'منفذ بالتسوية', 'منفذ جبريا', 'مشطوب', 'محال الى البداية']);
  });

  it('لا يعرض «منفذ جبريا» من تحت الرفع (مقيد بآلة الحالات)', () => {
    renderModal({ isDraft: true, execStatus: '' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    const options = Array.from(select.options).map((o) => o.textContent);
    expect(options).toEqual(['تريث', 'منفذ بالتسوية']);
  });

  it('ملف «طالبة ترميم» يعرض آلة «طالبة تنفيذ» الكاملة (لا تقييد التدخل)', () => {
    renderModal({ isDraft: false, execStatus: '', generalEntitySide: 'restoration' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    const options = Array.from(select.options).map((o) => o.textContent);
    expect(options).toEqual(['تريث', 'منفذ بالتسوية', 'منفذ جبريا', 'مشطوب', 'محال الى البداية']);
  });

  it('ملف «الجهة العامة متدخلة» يبقى مقيدًا (شاهد مضاد)', () => {
    renderModal({ isDraft: false, execStatus: '', generalEntitySide: 'intervener' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    const options = Array.from(select.options).map((o) => o.textContent);
    expect(options).not.toContain('تريث');
    expect(options).not.toContain('محال الى البداية');
  });

  it('يرسل حقول التريث عند الاختيار مع حفظ الحالة', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: '' });

    await user.type(screen.getByLabelText('رقم كتاب التريث'), '5');
    await user.type(screen.getByLabelText('تاريخ كتاب التريث'), '1/1/2024');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/status', {
      status: 'تريث',
      fields: { tarithNumber: '5', tarithDate: '1/1/2024' },
      version: 0,
    });
  });

  it('يمنع منفذ جبريا دون اختيار عقارات مباعة', async () => {
    const user = userEvent.setup();
    renderModal({
      isDraft: false,
      execStatus: '',
      assets: [{ id: 1, assetKind: 'عقار', property: 'بيت' }],
    });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'منفذ جبريا');
    await user.type(screen.getByLabelText('تاريخ قرار الإحالة القطعية'), '1/6/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(screen.getByText('اختر الأموال التي جرى بيعها بالمزاد العلني على الأقل')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يرفض منفذ جبريا دون تاريخ قرار الإحالة القطعية', async () => {
    const user = userEvent.setup();
    renderModal({
      isDraft: false,
      execStatus: '',
      assets: [{ id: 1, assetKind: 'عقار', property: 'بيت' }],
    });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'منفذ جبريا');
    await user.click(screen.getByLabelText(/بيت/));
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(screen.getByText('يجب إدخال تاريخ قرار الإحالة القطعية')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يرسل العقارات المباعة وتاريخ قرار الإحالة القطعية عند تعبئة منفذ جبريا', async () => {
    const user = userEvent.setup();
    renderModal({
      isDraft: false,
      execStatus: '',
      assets: [{ id: 7, assetKind: 'عقار', property: 'بيت' }],
    });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'منفذ جبريا');
    await user.type(screen.getByLabelText('تاريخ قرار الإحالة القطعية'), '٥/٦/٢٠٢٦');
    await user.click(screen.getByLabelText(/بيت/));
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/status', {
      status: 'منفذ جبريا',
      fields: { execSubStatus: 'منفذ كاملا', forcedExecutionDate: '5/6/2026', soldAssetIds: '7' },
      version: 0,
    });
  });

  it('من تريث يعرض منفذ بالتسوية وتراجع ومحال، والتراجع يستدعي revert-status بحقول السير بالملف', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'تريث' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['منفذ بالتسوية', 'تراجع', 'محال الى البداية']);

    await user.selectOptions(select, 'تراجع');
    await user.type(screen.getByLabelText('رقم كتاب الجهة العامة بالسير بالملف'), '8');
    await user.type(screen.getByLabelText('تاريخ كتاب الجهة العامة بالسير بالملف'), '2/2/2024');
    await user.type(screen.getByLabelText('رقم ورود كتاب بالسير بالملف'), '9');
    await user.type(screen.getByLabelText('تاريخ ورود كتاب بالسير بالملف'), '3/3/2024');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/revert-status', {
      fields: { sayerNumber: '8', sayerDate: '2/2/2024', sayerRegNumber: '9', sayerRegDate: '3/3/2024' },
      version: 0,
    });
  });

  it('من «منفذ جبريا — منفذ جزئيا» يعرض «محال الى البداية» و«منفذ كاملا بهذا البيع» مع التراجع', () => {
    renderModal({ isDraft: false, execStatus: 'منفذ جبريا', execSubStatus: 'منفذ جزئيا' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual([
      'تراجع',
      'محال الى البداية',
      'منفذ كاملا بهذا البيع',
    ]);
  });

  it('من «منفذ جبريا — منفذ كاملا» لا يعرض «منفذ كاملا بهذا البيع» ولا «محال الى البداية»', () => {
    renderModal({ isDraft: false, execStatus: 'منفذ جبريا', execSubStatus: 'منفذ كاملا' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['تراجع']);
  });

  it('«منفذ كاملا بهذا البيع» يستدعي consider-executed-by-delegation بتاريخ التحويل ورقم الإشعار', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'منفذ جبريا', execSubStatus: 'منفذ جزئيا' });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'منفذ كاملا بهذا البيع');
    await user.type(screen.getByLabelText('تاريخ تحويل بدل المبيع للجهة العامة'), '١٥/٨/٢٠٢٦');
    await user.type(screen.getByLabelText('رقم إشعار التحويل (اختياري)'), '999/٢٠٢٦');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/consider-executed-by-delegation', {
      fields: { forcedTransferDate: '15/8/2026', forcedTransferNoticeNumber: '999/2026' },
      version: 0,
    });
  });

  it('يرفض «منفذ كاملا بهذا البيع» دون تاريخ تحويل بدل المبيع', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'منفذ جبريا', execSubStatus: 'منفذ جزئيا' });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'منفذ كاملا بهذا البيع');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(
      screen.getByText('يجب إدخال تاريخ تحويل بدل المبيع للجهة العامة'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('لملف مشطوب لا يعرض انتقالات ويذكر صفحة «الملفات المشطوبة»', () => {
    renderModal({ isDraft: false, execStatus: 'مشطوب' });

    expect(screen.getByText(/الملفات المشطوبة/)).toBeInTheDocument();
    expect(screen.getByText(/الملف في حالة «مشطوب»/)).toBeInTheDocument();
    expect(screen.queryByLabelText('الإجراء')).not.toBeInTheDocument();
  });

  it('للملف المناب المتداول لا يتيح إلا «مشطوب» (C1)', () => {
    renderModal({ isDraft: false, execStatus: '', sourceDelegationId: 9 });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['مشطوب']);
  });

  it('للملف المناب المتريث لا توجد انتقالات مع رسالة اللحوق بالمنيب (L6)', () => {
    renderModal({ isDraft: false, execStatus: 'تريث', sourceDelegationId: 9 });

    expect(screen.queryByLabelText('الإجراء')).not.toBeInTheDocument();
    expect(
      screen.getByText('لا توجد حالات متاحة — حالة الملف المناب تلحق حالة الملف المنيب في اعتباره منفذ أو تريث'),
    ).toBeInTheDocument();
  });

  it('للملف المناب «مسترد» يعرض الحالة الحالية مستردًا بلا انتقالات', () => {
    renderModal({ isDraft: false, execStatus: 'مسترد', sourceDelegationId: 9 });

    expect(screen.getByText('مسترد')).toBeInTheDocument();
    expect(screen.queryByLabelText('الإجراء')).not.toBeInTheDocument();
    expect(
      screen.getByText('لا توجد حالات متاحة — حالة الملف المناب تلحق حالة الملف المنيب في اعتباره منفذ أو تريث'),
    ).toBeInTheDocument();
  });

  it('من «متداول» يرسل كتب المطالعة والإحالة للخلفية مع تطبيع الأرقام العربية (محال الى البداية)', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: '' });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'محال الى البداية');
    await user.type(screen.getByLabelText('رقم كتاب المطالعة بعدم وجود أموال للتنفيذ عليها'), '٥');
    await user.type(screen.getByLabelText('تاريخ كتاب المطالعة بعدم وجود أموال للتنفيذ عليها'), '٥/٦/٢٠٢٦');
    await user.type(screen.getByLabelText('رقم كتاب الإحالة (اختياري)'), '٦');
    await user.type(screen.getByLabelText('تاريخ كتاب الإحالة (اختياري)'), '٧/٦/٢٠٢٦');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/status', {
      status: 'محال الى البداية',
      fields: {
        noFundsDemandNumber: '5',
        noFundsDemandDate: '5/6/2026',
        startReferralNumber: '6',
        startReferralDate: '7/6/2026',
      },
      version: 0,
    });
  });

  it('يرفض الإحالة إلى البداية دون كتاب المطالعة', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: '' });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'محال الى البداية');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(
      screen.getByText('يجب إدخال رقم وتاريخ كتاب المطالعة بعدم وجود أموال للتنفيذ عليها'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يعرض ملاحظة التوجيه الكهرمانية عند الإحالة على ملف فيه أموال قابلة للبيع بالمزاد', async () => {
    const user = userEvent.setup();
    renderModal({
      isDraft: false,
      execStatus: '',
      assets: [{ id: 1, assetKind: 'عقار', property: 'بيت' }],
    });

    await user.selectOptions(screen.getByLabelText('الإجراء'), 'محال الى البداية');

    expect(
      screen.getByText(/تأكد من عدم وجود أموال للتنفيذ عليها قبل الإحالة إلى البداية/),
    ).toBeInTheDocument();
  });

  it('من «محال» غير الجزئية يعرض «العودة إلى المتداول» فقط ويستدعي return-referred-to-start', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'محال الى البداية', execSubStatus: '' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['العودة إلى المتداول']);

    await user.type(screen.getByLabelText('رقم الملف الجديد (اختياري)'), '777');
    await user.type(screen.getByLabelText('سنة الإعادة (اختياري)'), '2026');
    await user.type(screen.getByLabelText('تاريخ التجديد (اختياري)'), '3/3/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/return-referred-to-start', {
      renewalFileNumber: '777',
      renewalDate: '3/3/2026',
      renewalYear: 2026,
      version: 0,
    });
  });

  it('من «محال» الجزئية يُجبر على «العودة إلى منفذ جزئيا» على نفس النقطة', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'محال الى البداية', execSubStatus: 'منفذ جزئيا' });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['العودة إلى منفذ جزئيا']);

    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/return-referred-to-start', { version: 0 });
  });

  it('يرفض العودة مع رقم جديد دون تاريخ التجديد وسنة الإعادة', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'محال الى البداية', execSubStatus: '' });

    await user.type(screen.getByLabelText('رقم الملف الجديد (اختياري)'), '777');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(
      screen.getByText('عند إدخال رقم ملف جديد يجب إدخال تاريخ التجديد وسنة الإعادة معًا'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يرفض العودة مع سنة إعادة مستقبلية ولا يرسل', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: 'محال الى البداية', execSubStatus: '' });

    await user.type(screen.getByLabelText('رقم الملف الجديد (اختياري)'), '777');
    await user.type(screen.getByLabelText('سنة الإعادة (اختياري)'), String(new Date().getFullYear() + 1));
    await user.type(screen.getByLabelText('تاريخ التجديد (اختياري)'), '3/3/2026');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(
      screen.getByText('سنة الملف لا يمكن أن تكون سنة مستقبلية'),
    ).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('يعرض وضع «محال الى البداية» مع جزئيته في الحالة الحالية', () => {
    renderModal({ isDraft: false, execStatus: 'محال الى البداية', execSubStatus: 'منفذ جزئيا' });

    expect(screen.getByText('محال الى البداية (منفذ جزئيا)')).toBeInTheDocument();
  });

  it('يرسل عدّاد الإصدار المقروء مع الانتقال (RF-010)', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: '', version: 5 });

    await user.type(screen.getByLabelText('رقم كتاب التريث'), '5');
    await user.type(screen.getByLabelText('تاريخ كتاب التريث'), '1/1/2024');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(api.post).toHaveBeenCalledWith('/documents/1/status', {
      status: 'تريث',
      fields: { tarithNumber: '5', tarithDate: '1/1/2024' },
      version: 5,
    });
  });

  it('يعرض رسالة التعارض الودية عند رفض الخادم 409 (RF-010)', async () => {
    const user = userEvent.setup();
    renderModal({ isDraft: false, execStatus: '' });
    (api.post as unknown as ReturnType<typeof vi.fn>).mockRejectedValueOnce({
      response: { status: 409, data: { message: 'تغيّر الملف أثناء التحرير من مستخدم آخر — أعد تحميل الملف وحاول مجددًا' } },
    });

    await user.type(screen.getByLabelText('رقم كتاب التريث'), '5');
    await user.type(screen.getByLabelText('تاريخ كتاب التريث'), '1/1/2024');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));

    expect(await screen.findByText(/تغيّر الملف أثناء التحرير/)).toBeInTheDocument();
  });

  it('الاحتياطي تحت الرفع: خيار «منفذ» فقط وحقل تاريخ التنفيذ الإلزامي وتطبيع الأرقام', async () => {
    const user = userEvent.setup();
    renderModal({
      isDraft: true,
      execStatus: '',
      contractTypeSelector: 'احتياطي',
      precautionaryType: 'عادي',
    });

    const select = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual(['منفذ']);
    expect(screen.queryByLabelText(/رقم كتاب التريث/)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/قرار الإحالة القطعية/)).not.toBeInTheDocument();
    const dateInput = screen.getByLabelText(/تاريخ التنفيذ/);
    expect(dateInput).toHaveAttribute('placeholder', 'مثال: 1/8/2026');
    expect(dateInput).toHaveAttribute('aria-required', 'true');
    expect(screen.queryByText('المبلغ المحصل')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));
    expect(screen.getByText('يجب إدخال تاريخ التنفيذ')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();

    await user.type(dateInput, '٢/٨/٢٠٢٦');
    await user.click(screen.getByRole('button', { name: 'حفظ الحالة' }));
    expect(api.post).toHaveBeenCalledWith('/documents/1/status', {
      status: 'منفذ',
      fields: { precautionaryExecutionDate: '2/8/2026' },
      version: 0,
    });
  });

  it('الاحتياطي المتداول: «منفذ» فقط؛ والمنفذ: «تراجع» فقط', () => {
    const { unmount } = render(
      <StatusChangeModal
        doc={makeDocument({
          isDraft: false,
          execStatus: '',
          contractTypeSelector: 'احتياطي',
          precautionaryType: 'مصرفي',
        })}
        onClose={() => {}}
        onChanged={() => {}}
      />,
    );
    const circulatingSelect = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(circulatingSelect.options).map((o) => o.textContent)).toEqual(['منفذ']);
    unmount();

    render(
      <StatusChangeModal
        doc={makeDocument({
          isDraft: false,
          execStatus: 'منفذ',
          contractTypeSelector: 'احتياطي',
          precautionaryType: 'عادي',
        })}
        onClose={() => {}}
        onChanged={() => {}}
      />,
    );
    const executedSelect = screen.getByLabelText('الإجراء') as HTMLSelectElement;
    expect(Array.from(executedSelect.options).map((o) => o.textContent)).toEqual(['تراجع']);
  });
});
