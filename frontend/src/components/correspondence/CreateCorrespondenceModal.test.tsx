import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithQueryClient, withQueryClient } from '../../test/queryClient';
import { api } from '../../api/client';
import CreateCorrespondenceModal from './CreateCorrespondenceModal';

vi.mock('../../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../../api/client')>();
  return {
    ...original,
    api: {
      get: vi.fn(),
      post: vi.fn(),
    },
  };
});

vi.mock('../RichTextEditor', () => ({
  default: ({ value, onChange }: { value: string; onChange: (v: string) => void }) => (
    <textarea aria-label="نص المراسلة" value={value} onChange={(e) => onChange(e.target.value)} />
  ),
}));

const getMock = () => api.get as unknown as ReturnType<typeof vi.fn>;

function renderModal(props: {
  documentId?: number | null;
  documentTitle?: string;
  portal?: boolean;
} = {}) {
  return renderWithQueryClient(<CreateCorrespondenceModal onClose={() => undefined} {...props} />);
}

describe('CreateCorrespondenceModal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('لا يطلب بحث المرشحين قبل كتابة اسم', () => {
    getMock().mockResolvedValue({ data: [] });
    renderModal();

    expect(getMock()).not.toHaveBeenCalledWith(
      expect.stringContaining('/targets'),
      expect.anything(),
    );
  });

  it('عند الربط بملف يمرّر documentId في بحث المرشحين', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({ data: [] });
    renderModal({ documentId: 7, portal: true });

    await user.type(screen.getByLabelText('الطرف المستلم (بالاسم)'), 'مندوب');

    await waitFor(() => {
      expect(getMock()).toHaveBeenCalledWith(
        '/portal/correspondence/targets',
        expect.objectContaining({ params: { q: 'مندوب', documentId: 7 } }),
      );
    });
  });

  it('تبديل الملف يعيد البحث بمعرّف الملف الجديد (المفتاح يحمل الهوية)', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({ data: [] });
    const first = renderModal({ documentId: 7, portal: true });

    await user.type(screen.getByLabelText('الطرف المستلم (بالاسم)'), 'مندوب');
    await waitFor(() =>
      expect(getMock()).toHaveBeenCalledWith(
        '/portal/correspondence/targets',
        expect.objectContaining({ params: { q: 'مندوب', documentId: 7 } }),
      ),
    );

    first.rerender(
      withQueryClient(
        first.queryClient,
        <CreateCorrespondenceModal documentId={8} portal onClose={() => undefined} />,
      ),
    );
    await waitFor(() =>
      expect(getMock()).toHaveBeenCalledWith(
        '/portal/correspondence/targets',
        expect.objectContaining({ params: { q: 'مندوب', documentId: 8 } }),
      ),
    );
  });

  it('عند المراسلة العامة لا يمرّر documentId ويعرض نص الفراغ العام', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({ data: [] });
    renderModal();

    await user.type(screen.getByLabelText('الطرف المستلم (بالاسم)'), 'محام');

    expect(await screen.findByText('لا توجد نتائج مطابقة للبحث')).toBeInTheDocument();
    expect(getMock()).toHaveBeenCalledWith(
      '/correspondence/targets',
      expect.objectContaining({ params: { q: 'محام' } }),
    );
  });

  it('عند الربط بملف دون مستلم مؤهل يعرض رسالة الأهلية', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({ data: [] });
    renderModal({ documentId: 7 });

    await user.type(screen.getByLabelText('الطرف المستلم (بالاسم)'), 'مندوب');

    expect(
      await screen.findByText(/لا يوجد مستلم مؤهل لهذه المراسلة/),
    ).toBeInTheDocument();
  });

  it('يعرض أسماء المرشحين ودورهم عند وجود نتائج', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({
      data: [
        { userId: 3, fullName: 'المحامي الأول', role: 'lawyer', branchName: 'دمشق' },
        { userId: 8, fullName: 'مندوب الجهة', role: 'entitymanager', governorate: 'دمشق' },
      ],
    });
    renderModal();

    await user.type(screen.getByLabelText('الطرف المستلم (بالاسم)'), 'المحامي');

    expect(await screen.findByText('المحامي الأول')).toBeInTheDocument();
    expect(screen.getByText(/محامٍ/)).toBeInTheDocument();
    expect(screen.getByText(/مندوب الجهة/)).toBeInTheDocument();
  });

  it('يتجاهل استجابة البحث المتأخرة من مصطلح سابق (حارس الترتيب)', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    const deferred = () => {
      let resolve!: (value: { data: unknown }) => void;
      const promise = new Promise<{ data: unknown }>((r) => { resolve = r; });
      return { promise, resolve };
    };
    const stale = deferred();
    const latest = deferred();
    getMock()
      .mockImplementationOnce(() => stale.promise)
      .mockImplementationOnce(() => latest.promise);
    renderModal();

    const input = screen.getByLabelText('الطرف المستلم (بالاسم)');
    await user.type(input, 'من');
    await waitFor(() => {
      expect(getMock()).toHaveBeenCalledTimes(1);
    });

    await user.type(input, 'دوب');
    await waitFor(() => {
      expect(getMock()).toHaveBeenCalledTimes(2);
    });

    latest.resolve({
      data: [{ userId: 3, fullName: 'المحامي الأول', role: 'lawyer', branchName: 'دمشق' }],
    });
    expect(await screen.findByText('المحامي الأول')).toBeInTheDocument();

    stale.resolve({
      data: [{ userId: 9, fullName: 'مندوب حلب', role: 'entitymanager', governorate: 'حلب' }],
    });

    expect(screen.queryByText('مندوب حلب')).not.toBeInTheDocument();
    expect(screen.getByText('المحامي الأول')).toBeInTheDocument();
  });

  it('نقر نتيجة يثبّت المستلم ويغلق القائمة ويرسل نفس المعرّف، و«تغيير» يمسحه', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    const postMock = api.post as unknown as ReturnType<typeof vi.fn>;
    getMock().mockResolvedValue({
      data: [
        { userId: 8, fullName: 'مندوب الجهة', role: 'entitymanager', governorate: 'دمشق' },
      ],
    });
    postMock.mockResolvedValue({ data: {} });
    renderModal();

    const input = screen.getByLabelText('الطرف المستلم (بالاسم)');
    await user.type(input, 'مندوب');
    await user.click(await screen.findByText('مندوب الجهة'));

    expect(screen.queryByRole('listbox')).not.toBeInTheDocument();
    expect(input).toHaveValue('مندوب الجهة');
    expect(screen.getByText(/المستلم:/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'حفظ وإرسال' }));
    expect(postMock).toHaveBeenCalledWith('/correspondence', {
      documentId: null,
      targetUserId: 8,
      importance: 'normal',
      bodyHtml: '',
    });

    await user.click(screen.getByRole('button', { name: 'تغيير' }));
    expect(input).toHaveValue('');
    expect(screen.queryByText(/المستلم:/)).not.toBeInTheDocument();
  });

  it('بحث جديد بعد الاختيار يمسح الاختيار الثابت ويعيد عرض النتائج', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    getMock().mockResolvedValue({
      data: [
        { userId: 8, fullName: 'مندوب الجهة', role: 'entitymanager', governorate: 'دمشق' },
      ],
    });
    renderModal();

    const input = screen.getByLabelText('الطرف المستلم (بالاسم)');
    await user.type(input, 'مندوب');
    await user.click(await screen.findByText('مندوب الجهة'));
    expect(screen.getByText(/المستلم:/)).toBeInTheDocument();

    await user.type(input, 'الجهة');
    expect(screen.queryByText(/المستلم:/)).not.toBeInTheDocument();
    expect(await screen.findByText('مندوب الجهة')).toBeInTheDocument();
    await waitFor(() => {
      expect(getMock()).toHaveBeenCalledTimes(2);
    });
  });

  it('مسح البحث أثناء طلب جارٍ لا يعلق «جارِ البحث…» وتُتجاهل الاستجابة المتأخرة', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    let resolve!: (value: { data: unknown }) => void;
    const pending = new Promise<{ data: unknown }>((r) => { resolve = r; });
    getMock().mockReturnValue(pending);
    renderModal();

    const input = screen.getByLabelText('الطرف المستلم (بالاسم)');
    await user.type(input, 'مندوب');
    await waitFor(() => {
      expect(getMock()).toHaveBeenCalledTimes(1);
    });
    expect(screen.getByText('جارِ البحث…')).toBeInTheDocument();

    await user.clear(input);
    expect(screen.queryByText('جارِ البحث…')).not.toBeInTheDocument();

    resolve({
      data: [{ userId: 8, fullName: 'مندوب الجهة', role: 'entitymanager', governorate: 'دمشق' }],
    });
    await pending;
    expect(screen.queryByText('مندوب الجهة')).not.toBeInTheDocument();
    expect(screen.queryByText('جارِ البحث…')).not.toBeInTheDocument();
  });

  it('النص فوق الحد الأقصى يعطّل الإرسال ويعرض التحذير والعدّاد', async () => {
    const { fireEvent } = await import('@testing-library/react');
    getMock().mockResolvedValue({ data: [] });
    renderModal();

    fireEvent.change(screen.getByLabelText('نص المراسلة'), {
      target: { value: 'ن'.repeat(10001) },
    });

    // العدّاد ثلاث عقد نصية (`10001` و` / ` و`10000`) في `span` واحد —
    // المطابق يستثني الأسلاف (تحمل النص نفسه ضمن `textContent`).
    const counter = (_: string, el: Element | null) =>
      el?.tagName === 'SPAN' && el?.textContent === '10001 / 10000';
    expect(screen.getByText(counter)).toBeInTheDocument();
    expect(screen.getByText(/تجاوز النص الحد الأقصى/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'حفظ وإرسال' })).toBeDisabled();
    expect(api.post as unknown as ReturnType<typeof vi.fn>).not.toHaveBeenCalled();
  });

  it('النص عند الحد الأقصى يبقي الإرسال متاحًا', async () => {
    const { fireEvent } = await import('@testing-library/react');
    getMock().mockResolvedValue({ data: [] });
    renderModal();

    fireEvent.change(screen.getByLabelText('نص المراسلة'), {
      target: { value: 'ن'.repeat(10000) },
    });

    const counter = (_: string, el: Element | null) =>
      el?.tagName === 'SPAN' && el?.textContent === '10000 / 10000';
    expect(screen.getByText(counter)).toBeInTheDocument();
    expect(screen.queryByText(/تجاوز النص الحد الأقصى/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'حفظ وإرسال' })).not.toBeDisabled();
  });
});