import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithQueryClient } from '../../test/queryClient';
import userEvent from '@testing-library/user-event';
import { UnifyNamesModal } from './UnifyNamesModal';

vi.mock('../../api/client', () => ({
  api: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
  getApiErrorMessage: () => 'خطأ من الخادم',
}));

vi.mock('../../hooks/useDebouncedValue', () => ({
  useDebouncedValue: (value: string) => value,
}));

import { api } from '../../api/client';

const groupsResponse = {
  data: {
    items: [
      { groupId: 1, canonicalName: 'وزارة النقل', entityType: 'ministry', isActive: true, entryCount: 2, governorates: ['دمشق', 'حلب'] },
      { groupId: 2, canonicalName: 'وزاره النقل', entityType: 'ministry', isActive: true, entryCount: 1, governorates: ['حمص'] },
      { groupId: 3, canonicalName: 'وزارة التعليم', entityType: 'ministry', isActive: true, entryCount: 1, governorates: ['دمشق'] },
    ],
    page: 1,
    perPage: 20,
    totalCount: 3,
    totalPages: 1,
  },
};

beforeEach(() => {
  vi.clearAllMocks();
  (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue(groupsResponse);
  (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
});

describe('UnifyNamesModal', () => {
  it('يعرض قائمة المجموعات ويحمّلها من GET groups', async () => {
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);

    expect(await screen.findByText('وزارة النقل')).toBeInTheDocument();
    expect(api.get).toHaveBeenCalledWith('/entity-registry/groups', expect.objectContaining({ params: expect.objectContaining({ perPage: 100 }) }));
  });

  it('يتجاهل نتيجة البحث المتأخرة ويعرض نتائج أحدث بحث فقط عند سباق الطلبات', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    const deferred = () => {
      let resolve!: (value: unknown) => void;
      const promise = new Promise<unknown>((r) => { resolve = r; });
      return { promise, resolve };
    };
    const initial = deferred();
    const stale = deferred();
    const latest = deferred();
    get
      .mockImplementationOnce(() => initial.promise)
      .mockImplementationOnce(() => stale.promise)
      .mockImplementationOnce(() => latest.promise);

    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);
    const input = screen.getByLabelText('بحث باسم الجهة');

    await user.type(input, 'و');
    await user.type(input, 'ز');
    expect(get).toHaveBeenCalledTimes(3);
    expect(get).toHaveBeenLastCalledWith(
      '/entity-registry/groups',
      expect.objectContaining({ params: expect.objectContaining({ q: 'وز' }) }),
    );

    latest.resolve({ data: { items: [{ groupId: 3, canonicalName: 'وزارة التعليم', entityType: 'ministry', isActive: true, entryCount: 1, governorates: ['دمشق'] }] } });
    await waitFor(() => expect(screen.getByText('وزارة التعليم')).toBeInTheDocument());

    stale.resolve({ data: { items: [{ groupId: 2, canonicalName: 'وزاره النقل', entityType: 'ministry', isActive: true, entryCount: 1, governorates: ['حمص'] }] } });
    await waitFor(() => {
      expect(screen.getByText('وزارة التعليم')).toBeInTheDocument();
      expect(screen.queryByText('وزاره النقل')).not.toBeInTheDocument();
    });

    initial.resolve({ data: { items: [{ groupId: 1, canonicalName: 'وزارة النقل', entityType: 'ministry', isActive: true, entryCount: 2, governorates: ['دمشق', 'حلب'] }] } });
    await waitFor(() => {
      expect(screen.getByText('وزارة التعليم')).toBeInTheDocument();
      expect(screen.queryByText('وزارة النقل')).not.toBeInTheDocument();
    });
  });

  it('يحدّد الهوية الهدف مسبقًا عند تمرير initialGroupId', async () => {
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} initialGroupId={2} />);

    await screen.findByText('وزارة النقل');
    const select = screen.getByLabelText('الهوية الهدف (يبقى اسمها)') as HTMLSelectElement;
    expect(select.value).toBe('2');
  });

  it('يرسل includeIds للهوية الهدف السابقة الاختيار ليضمن حضورها مهما كان ترتيبها', async () => {
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} initialGroupId={99} />);

    await screen.findByText('وزارة النقل');
    expect(api.get).toHaveBeenCalledWith(
      '/entity-registry/groups',
      expect.objectContaining({ params: expect.objectContaining({ includeIds: '99' }) }),
    );
  });

  it('يعرض زر المعاينة بعد اختيار الهدف والممتصة', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);

    await screen.findByText('وزارة النقل');
    await user.selectOptions(screen.getByLabelText('الهوية الهدف (يبقى اسمها)'), '1');
    const checkboxes = screen.getAllByRole('checkbox');
    // اختر المجموعة الممتصة الأولى غير الهدف
    await user.click(checkboxes[0]);

    expect(await screen.findByRole('button', { name: 'معاينة التوحيد' })).toBeInTheDocument();
  });

  it('يستدعي POST groups/unify-preview عند المعاينة ويعرض النتيجة', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValueOnce({
      data: { targetName: 'وزارة النقل', absorbedGroups: [{ groupId: 2, name: 'وزاره النقل', entryCount: 1, governorates: ['حمص'] }], totalEntriesToMove: 1, totalEntriesFolded: 0, foldsToApply: [], warnings: [] },
    });
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);

    await screen.findByText('وزارة النقل');
    await user.selectOptions(screen.getByLabelText('الهوية الهدف (يبقى اسمها)'), '1');
    await user.click(screen.getAllByRole('checkbox')[0]);
    await user.click(screen.getByRole('button', { name: 'معاينة التوحيد' }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/entity-registry/groups/unify-preview', expect.objectContaining({ targetGroupId: 1, absorbedGroupIds: expect.any(Array) }));
    });
    expect(await screen.findByText('معاينة توحيد التسمية')).toBeInTheDocument();
    expect(screen.getAllByText('وزاره النقل').length).toBeGreaterThanOrEqual(1);
  });

  it('يستدعي POST groups/unify عند التأكيد ويستدعي onCommitted', async () => {
    const user = userEvent.setup();
    const onCommitted = vi.fn();
    (api.post as unknown as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({
        data: { targetName: 'وزارة النقل', absorbedGroups: [{ groupId: 2, name: 'وزاره النقل', entryCount: 1, governorates: ['حمص'] }], totalEntriesToMove: 1, totalEntriesFolded: 0, foldsToApply: [], warnings: [] },
      })
      .mockResolvedValueOnce({
        data: { targetGroupId: 1, canonicalName: 'وزارة النقل', groupsUnified: 1, entriesMoved: 1, entriesFolded: 0, changeEventId: 99 },
      });

    renderWithQueryClient(<UnifyNamesModal onClose={onCommitted} onCommitted={onCommitted} />);

    await screen.findByText('وزارة النقل');
    await user.selectOptions(screen.getByLabelText('الهوية الهدف (يبقى اسمها)'), '1');
    await user.click(screen.getAllByRole('checkbox')[0]);
    await user.click(screen.getByRole('button', { name: 'معاينة التوحيد' }));
    await screen.findByText('معاينة توحيد التسمية');
    await user.click(screen.getByRole('button', { name: 'تأكيد التوحيد' }));

    await waitFor(() => {
      // مفتاح عدم التكرار (RF-011): ترويسة `uuid` مع كل اعتماد.
      expect(api.post).toHaveBeenCalledWith('/entity-registry/groups/unify', expect.objectContaining({ targetGroupId: 1, absorbedGroupIds: expect.any(Array) }), expect.objectContaining({ headers: expect.objectContaining({ 'X-Idempotency-Key': expect.any(String) }) }));
    });
    expect(onCommitted).toHaveBeenCalledWith(expect.stringContaining('تم توحيد'));
  });

  it('يعرض إشعار حفظ الأسماء القديمة كأسماء بديلة للبحث فقط', async () => {
    const user = userEvent.setup();
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValueOnce({
      data: { targetName: 'وزارة النقل', absorbedGroups: [{ groupId: 2, name: 'وزاره النقل', entryCount: 1, governorates: ['حمص'] }], totalEntriesToMove: 1, totalEntriesFolded: 0, foldsToApply: [], warnings: [] },
    });
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);

    await screen.findByText('وزارة النقل');
    await user.selectOptions(screen.getByLabelText('الهوية الهدف (يبقى اسمها)'), '1');
    await user.click(screen.getAllByRole('checkbox')[0]);
    await user.click(screen.getByRole('button', { name: 'معاينة التوحيد' }));

    expect(await screen.findByText(/للبحث فقط/)).toBeInTheDocument();
  });

  it('يحدّد الممتصة مسبقًا عند تمرير initialAbsorbedIds ويستبعد الغائبة والهدف', async () => {
    renderWithQueryClient(
      <UnifyNamesModal
        onClose={vi.fn()}
        onCommitted={vi.fn()}
        initialGroupId={1}
        initialAbsorbedIds={[2, 99, 1]}
      />,
    );

    await screen.findByText('وزارة التعليم');
    // الممتصة المتاحة تستثني الهدف (1) فيبقى مربعا «وزاره النقل» و«وزارة التعليم»
    const checkboxes = screen.getAllByRole('checkbox');
    const label2 = screen
      .getAllByText(/وزاره النقل/)
      .map((el) => el.closest('label') as HTMLLabelElement | null)
      .find((lb) => lb?.querySelector('input'))!;
    const input2 = label2.querySelector('input') as HTMLInputElement;
    await waitFor(() => expect(input2.checked).toBe(true));
    // الغائب (99) والهدف (1) لا يُعلَّمان؛ والممتصة المتاحة اثنتان فقط
    expect(checkboxes.length).toBe(2);
  });

  it('يرسل includeIds يشمل الممتصة المسبقة لضمان حضورها في القائمة', async () => {
    renderWithQueryClient(
      <UnifyNamesModal
        onClose={vi.fn()}
        onCommitted={vi.fn()}
        initialGroupId={1}
        initialAbsorbedIds={[2]}
      />,
    );

    await screen.findByText('وزارة التعليم');
    expect(api.get).toHaveBeenCalledWith(
      '/entity-registry/groups',
      expect.objectContaining({ params: expect.objectContaining({ includeIds: '1,2' }) }),
    );
  });

  it('يستبعد المجموعات الممتصة من قائمة الهوية الهدف (يمنع توحيد هوية مع نفسها)', async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={vi.fn()} />);

    await screen.findByText('وزارة النقل');
    let targetSelect = screen.getByLabelText('الهوية الهدف (يبقى اسمها)') as HTMLSelectElement;
    expect([...targetSelect.options].some((o) => o.value === '3')).toBe(true);

    // تمييز المجموعة 3 كممتصة
    const label3 = screen
      .getAllByText(/وزارة التعليم/)
      .map((el) => el.closest('label') as HTMLLabelElement | null)
      .find((lb) => lb?.querySelector('input'))!;
    const input3 = label3.querySelector('input') as HTMLInputElement;
    await user.click(input3);
    expect(input3.checked).toBe(true);

    // لم تعد «وزارة التعليم» (3) هدفًا ممكنًا لأنها أصبحت ممتصة
    targetSelect = screen.getByLabelText('الهوية الهدف (يبقى اسمها)') as HTMLSelectElement;
    expect([...targetSelect.options].some((o) => o.value === '3')).toBe(false);
  });

  it('يعرض قائمة القيود التي ستُطوى ويذكرها في ملخص النجاح بعد التأكيد', async () => {
    const user = userEvent.setup();
    const onCommitted = vi.fn();
    (api.post as unknown as ReturnType<typeof vi.fn>)
      .mockResolvedValueOnce({
        data: {
          targetName: 'وزارة النقل',
          absorbedGroups: [{ groupId: 2, name: 'وزاره النقل', entryCount: 1, governorates: ['حمص'] }],
          totalEntriesToMove: 0,
          totalEntriesFolded: 1,
          foldsToApply: [{ absorbedGroupId: 2, absorbedGroupName: 'وزاره النقل', governorate: 'حمص', branchName: 'الفرع الرئيسي', linkedDocumentCount: 3 }],
          warnings: [],
        },
      })
      .mockResolvedValueOnce({
        data: { targetGroupId: 1, canonicalName: 'وزارة النقل', groupsUnified: 1, entriesMoved: 0, entriesFolded: 1, changeEventId: 99 },
      });

    renderWithQueryClient(<UnifyNamesModal onClose={vi.fn()} onCommitted={onCommitted} />);

    await screen.findByText('وزارة النقل');
    await user.selectOptions(screen.getByLabelText('الهوية الهدف (يبقى اسمها)'), '1');
    await user.click(screen.getAllByRole('checkbox')[0]);
    await user.click(screen.getByRole('button', { name: 'معاينة التوحيد' }));

    expect(await screen.findByText('قيود ستُطوى (مطابقة سابقة الوجود)')).toBeInTheDocument();
    expect(screen.getByText(/حمص \/ الفرع الرئيسي/)).toBeInTheDocument();
    expect(screen.getByText('3 ملف')).toBeInTheDocument();
    // تمييز المجموعة الممتصة بأن أحد قيودها المطابقة ستُطوى على الناجي
    expect(screen.getByText(/\(منها 1 مطابق سيُطوى\)/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'تأكيد التوحيد' }));
    await waitFor(() => {
      expect(onCommitted).toHaveBeenCalledWith(expect.stringContaining('قيدًا مطابقًا سابق الوجود طُوي'));
    });
  });
});
