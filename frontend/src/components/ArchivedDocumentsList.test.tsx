import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render as rtlRender, screen, within, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement, ReactNode } from 'react';
import { QueryClientProvider } from '@tanstack/react-query';
import ArchivedDocumentsList, { type ArchivedDocumentsListConfig } from './ArchivedDocumentsList';
import type { DocumentResponse } from '../types';
import { makeDocument } from '../test/factories';
import { createTestQueryClient } from '../test/queryClient';

vi.mock('react-router-dom', () => ({
  Link: ({ children, to }: { children: ReactNode; to: string }) => <a href={to}>{children}</a>,
}));

const isMobileMock = vi.hoisted(() => vi.fn());
const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/client')>();
  return {
    api: { get: vi.fn(), post: vi.fn() },
    getApiErrorMessage: actual.getApiErrorMessage,
  };
});

vi.mock('../auth/useAuth', () => ({
  useAuth: () => useAuthMock(),
}));

vi.mock('../hooks/useMediaQuery', () => ({
  useIsMobile: () => isMobileMock(),
}));

import { api } from '../api/client';

/** يلفّ أي رسم بمزوّد استعلامات معزول، ويُبقي `rerender` داخل المزوّد نفسه. */
function render(ui: ReactElement) {
  const queryClient = createTestQueryClient();
  const result = rtlRender(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
  return {
    ...result,
    queryClient,
    rerender: (next: ReactElement) =>
      result.rerender(<QueryClientProvider client={queryClient}>{next}</QueryClientProvider>),
  };
}

function baseConfig(overrides: Partial<ArchivedDocumentsListConfig> = {}): ArchivedDocumentsListConfig {
  return {
    title: 'الملفات المحذوفة',
    searchPlaceholder: 'بحث...',
    emptyText: 'لا توجد ملفات',
    showBackLink: false,
    fetchEndpoint: '/documents/deleted/list',
    restoreEndpoint: (id) => `/documents/${id}/restore`,
    restoreButtonLabel: 'استعادة',
    confirmRestoreLabel: 'تأكيد',
    restoringLabel: 'جارِ...',
    successMessage: (name) => `تم "${name}"`,
    dateColumnHeader: 'تاريخ الحذف',
    dateCell: () => '—',
    cardTopRight: () => <span>أعلى</span>,
    displayName: (d) => d.borrowerName ?? '',
    linkToDocument: false,
    canRestore: true,
    ...overrides,
  };
}

function mockPage(items: DocumentResponse[]) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({
    data: { page: 1, perPage: 20, totalCount: items.length, totalPages: 1, items },
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  isMobileMock.mockReturnValue(false);
  useAuthMock.mockReturnValue({ user: { role: 'lawyer' } });
});

describe('ArchivedDocumentsList', () => {
  it('يعرض العنوان وتسمية عمود التاريخ وقيمة خلية التاريخ المخصصة', async () => {
    mockPage([makeDocument({ borrowerName: 'أحمد' })]);

    render(<ArchivedDocumentsList config={baseConfig({ dateCell: () => 'أمس' })} />);

    const table = await screen.findByRole('table');
    expect(screen.getByRole('heading', { name: 'الملفات المحذوفة' })).toBeInTheDocument();
    expect(within(table).getByText('تاريخ الحذف')).toBeInTheDocument();
    expect(within(table).getByText('أمس')).toBeInTheDocument();
  });

  it('يعرض ويخفي وصلة «الملفات التنفيذية» وفق showBackLink', async () => {
    mockPage([]);
    const { rerender } = render(<ArchivedDocumentsList config={baseConfig({ showBackLink: true })} />);
    expect(await screen.findByText('لا توجد ملفات')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: '← الملفات التنفيذية' })).toHaveAttribute('href', '/documents');

    rerender(<ArchivedDocumentsList config={baseConfig({ showBackLink: false })} />);
    expect(screen.queryByRole('link', { name: '← الملفات التنفيذية' })).not.toBeInTheDocument();
  });

  it('يجعل اسم الملف رابطًا عند linkToDocument ونصًا عاديًا عند غيابه', async () => {
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    const { rerender } = render(<ArchivedDocumentsList config={baseConfig({ linkToDocument: true })} />);
    expect(await screen.findByRole('link', { name: 'أحمد' })).toHaveAttribute('href', '/documents/3');

    rerender(<ArchivedDocumentsList config={baseConfig({ linkToDocument: false })} />);
    expect(screen.queryByRole('link', { name: 'أحمد' })).not.toBeInTheDocument();
    expect(screen.getByText('أحمد')).toBeInTheDocument();
  });

  it('يستقبل نقطتي الجلب والإعادة والنصوص من الإعدادات', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });
    const cfg = baseConfig({
      fetchEndpoint: '/documents/struck-off/list',
      restoreEndpoint: (id) => `/documents/${id}/restore-struck-off`,
      restoreButtonLabel: 'إعادة الملف',
      confirmRestoreLabel: 'تأكيد الإعادة',
      restoringLabel: 'جارِ الإعادة...',
      successMessage: (name) => `أعيد "${name}" إلى المتداول`,
    });

    render(<ArchivedDocumentsList config={cfg} />);
    const table = await screen.findByRole('table');
    expect(api.get).toHaveBeenCalledWith(
      expect.stringContaining('/documents/struck-off/list'),
      expect.any(Object),
    );

    await user.click(within(table).getByRole('button', { name: 'إعادة الملف' }));
    await user.click(within(table).getByRole('button', { name: 'تأكيد الإعادة' }));
    expect(api.post).toHaveBeenCalledWith('/documents/3/restore-struck-off');
    expect(await screen.findByText(/أعيد "أحمد" إلى المتداول/)).toBeInTheDocument();
  });

  it('يخفي زر الإعادة لصفوف المناب عبر canRestoreRow في الجدول والبطاقة (و7)', async () => {
    mockPage([
      makeDocument({ id: 3, borrowerName: 'منيب', sourceDelegationId: null }),
      makeDocument({ id: 4, borrowerName: 'مناب', sourceDelegationId: 9 }),
    ]);
    const cfg = baseConfig({
      restoreButtonLabel: 'إعادة الملف',
      canRestoreRow: (d) => d.sourceDelegationId == null,
    });

    const { unmount } = render(<ArchivedDocumentsList config={cfg} />);
    const table = await screen.findByRole('table');
    expect(within(table).getAllByRole('button', { name: 'إعادة الملف' })).toHaveLength(1);
    unmount();

    isMobileMock.mockReturnValue(true);
    render(<ArchivedDocumentsList config={cfg} />);
    expect(await screen.findByRole('button', { name: 'إعادة الملف' })).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'إعادة الملف' })).toHaveLength(1);
  });

  it('يعرض عنصري البطاقة العلوي والسفلي المخصصين على الجوال', async () => {
    isMobileMock.mockReturnValue(true);
    mockPage([makeDocument({ borrowerName: 'أحمد' })]);

    render(
      <ArchivedDocumentsList
        config={baseConfig({
          cardTopRight: () => <span>شارة</span>,
          cardBottomExtra: (d) => <div>سطر: {d.court}</div>,
        })}
      />,
    );

    expect(await screen.findByText('أحمد')).toBeInTheDocument();
    expect(screen.getByText('شارة')).toBeInTheDocument();
    expect(screen.getByText('سطر: دمشق')).toBeInTheDocument();
  });

  it('يعرض حقول التجديد في نافذة مستقلة عند requiresRenewal ويمنع الإرسال دون رقم الملف الجديد', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });

    render(<ArchivedDocumentsList config={baseConfig({ requiresRenewal: true })} />);
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'استعادة' }));

    const dialog = screen.getByRole('dialog', { name: 'إعادة الملف إلى المتداول' });
    expect(within(dialog).getByLabelText(/رقم الملف الجديد/)).toBeInTheDocument();
    expect(within(dialog).getByLabelText(/تاريخ التجديد/)).toBeInTheDocument();
    expect(within(dialog).getByLabelText(/رقم الملف الجديد/)).toHaveAttribute('id', 'renewal-renewalFileNumber');

    await user.click(within(dialog).getByRole('button', { name: 'تأكيد' }));

    expect(api.post).not.toHaveBeenCalled();
    expect(within(dialog).getByText('رقم الملف الجديد مطلوب عند إعادة الملف المشطوب')).toBeInTheDocument();
  });

  it('يتطلب سنة الإعادة عند إعادة ملف «طالبة تنفيذ» المشطوب', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });

    render(<ArchivedDocumentsList config={baseConfig({ requiresRenewal: true })} />);
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'استعادة' }));
    const dialog = screen.getByRole('dialog', { name: 'إعادة الملف إلى المتداول' });
    await user.type(within(dialog).getByLabelText(/رقم الملف الجديد/), '999');
    await user.click(within(dialog).getByRole('button', { name: 'تأكيد' }));

    expect(api.post).not.toHaveBeenCalled();
    expect(within(dialog).getByText('سنة الإعادة مطلوبة عند إعادة ملف «طالبة تنفيذ» المشطوب')).toBeInTheDocument();
  });

  it('يرسل رقم وسنة الإعادة عند إكمال إعادة ملف طالبة تنفيذ', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });

    render(<ArchivedDocumentsList config={baseConfig({ requiresRenewal: true })} />);
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'استعادة' }));
    const dialog = screen.getByRole('dialog', { name: 'إعادة الملف إلى المتداول' });
    await user.type(within(dialog).getByLabelText(/رقم الملف الجديد/), '999');
    await user.type(within(dialog).getByLabelText(/سنة الإعادة/), '2024');
    await user.click(within(dialog).getByRole('button', { name: 'تأكيد' }));

    expect(api.post).toHaveBeenCalledWith('/documents/3/restore', {
      version: 0,
      renewalFileReceiptNumber: null,
      renewalFileReceiptDate: null,
      renewalFileNumber: '999',
      renewalFileType: null,
      renewalYear: 2024,
      renewalDate: null,
    });
  });

  it('يرفض سنة إعادة مستقبلية أماميًا ولا يرسل', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });

    render(<ArchivedDocumentsList config={baseConfig({ requiresRenewal: true })} />);
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'استعادة' }));
    const dialog = screen.getByRole('dialog', { name: 'إعادة الملف إلى المتداول' });
    await user.type(within(dialog).getByLabelText(/رقم الملف الجديد/), '999');
    await user.type(within(dialog).getByLabelText(/سنة الإعادة/), String(new Date().getFullYear() + 1));
    await user.click(within(dialog).getByRole('button', { name: 'تأكيد' }));

    expect(api.post).not.toHaveBeenCalled();
    expect(within(dialog).getByText('سنة الملف لا يمكن أن تكون سنة مستقبلية')).toBeInTheDocument();
  });

  it('لا يطلب حقول التجديد عند غياب requiresRenewal ويستعيد دون جسم إضافي', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 3, borrowerName: 'أحمد' })]);
    (api.post as unknown as ReturnType<typeof vi.fn>).mockResolvedValue({ data: {} });

    render(<ArchivedDocumentsList config={baseConfig()} />);
    const table = await screen.findByRole('table');

    await user.click(within(table).getByRole('button', { name: 'استعادة' }));
    expect(screen.queryByLabelText(/رقم الملف الجديد/)).not.toBeInTheDocument();

    await user.click(within(table).getByRole('button', { name: 'تأكيد' }));
    expect(api.post).toHaveBeenCalledWith('/documents/3/restore');
  });

  it('لا يرسل استعادة مزدوجة أثناء طلب جارٍ ويعيد الجلب بعد النجاح', async () => {
    const user = userEvent.setup();
    mockPage([makeDocument({ id: 7, borrowerName: 'أحمد' })]);
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    const post = api.post as unknown as ReturnType<typeof vi.fn>;
    const releaseRef: { current: ((value: unknown) => void) | null } = { current: null };
    post.mockImplementation(() => new Promise((resolve) => { releaseRef.current = resolve; }));

    render(<ArchivedDocumentsList config={baseConfig()} />);
    await user.click(await screen.findByRole('button', { name: 'استعادة' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد' }));

    expect(post).toHaveBeenCalledTimes(1);
    const busy = screen.getByRole('button', { name: 'جارِ...' });
    expect(busy).toBeDisabled();
    await user.click(busy);
    expect(post).toHaveBeenCalledTimes(1);

    const callsBefore = get.mock.calls.length;
    releaseRef.current?.({});
    expect(await screen.findByText(/تم/)).toBeInTheDocument();
    // invalidate ⇒ طلب قائمة جديد (وليس مجرد ادعاء).
    await waitFor(() => expect(get.mock.calls.length).toBeGreaterThan(callsBefore));
  });

  it('يبقي صفوف الصفحة السابقة أثناء جلب الصفحة التالية (keepPreviousData)', async () => {
    const user = userEvent.setup();
    const get = api.get as unknown as ReturnType<typeof vi.fn>;
    const releaseRef: { current: ((value: unknown) => void) | null } = { current: null };
    const pending = new Promise((resolve) => { releaseRef.current = resolve; });
    get.mockImplementation((url: string) => {
      if (String(url).includes('page=2')) return pending;
      return Promise.resolve({
        data: { page: 1, perPage: 20, totalCount: 2, totalPages: 2, items: [makeDocument({ id: 7, borrowerName: 'أحمد' })] },
      });
    });

    render(<ArchivedDocumentsList config={baseConfig()} />);
    expect(await screen.findByText('أحمد')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'التالي' }));
    expect(screen.getByText('أحمد')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('جارِ تحديث القائمة');

    releaseRef.current?.({
      data: { page: 2, perPage: 20, totalCount: 2, totalPages: 2, items: [makeDocument({ id: 8, borrowerName: 'سامر' })] },
    });
    expect(await screen.findByText('سامر')).toBeInTheDocument();
  });
});
