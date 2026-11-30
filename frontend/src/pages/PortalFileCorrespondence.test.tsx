import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within, act } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Routes, Route, Link } from 'react-router-dom';
import PortalFileCorrespondence from './PortalFileCorrespondence';
import { renderWithQueryClient } from '../test/queryClient';
import { makeDocument } from '../test/factories';
import type { CorrespondenceListItemDto, DocumentResponse } from '../types';

const { apiMock } = vi.hoisted(() => ({
  apiMock: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
}));

vi.mock('../api/client', () => ({
  api: apiMock,
  getApiErrorMessage: () => 'خطأ من الخادم',
}));

import { api } from '../api/client';

const getMock = () => api.get as unknown as ReturnType<typeof vi.fn>;

function item(): CorrespondenceListItemDto {
  return {
    id: 1,
    correspondenceNumber: 'DAM-2026-1234',
    correspondenceDate: '2026-08-01T09:00:00Z',
    importance: 'normal',
    documentId: 1,
    fileContext: null,
    creatorName: 'المحامي الأول',
    targetName: 'مندوب الجهة',
    snippet: 'نطلب موافاتنا بالبيانات',
    lastKind: 'letter',
    viewStatus: 'seen',
    canMarkSeen: false,
    canReply: false,
    messagesCount: 2,
    administrativeBranchName: null,
    governorate: 'دمشق',
    updatedAt: '2026-08-01T09:00:00Z',
  };
}

function setEndpoints(doc: DocumentResponse, items: CorrespondenceListItemDto[] = [item()]) {
  getMock().mockImplementation((url: string) => {
    if (url === '/portal/files/1') return Promise.resolve({ data: doc });
    if (url === '/portal/files/1/correspondence') return Promise.resolve({ data: items });
    return Promise.reject(new Error(`unexpected GET ${url}`));
  });
}

function renderPage() {
  return renderWithQueryClient(
    <MemoryRouter initialEntries={['/portal/files/1/correspondence']}>
      <Routes>
        <Route path="/portal/files/:id/correspondence" element={<PortalFileCorrespondence />} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('PortalFileCorrespondence', () => {
  it('تعرض قائمة مراسلات الملف (بوابة) مع رابط العودة وروابط التفاصيل', async () => {
    setEndpoints(makeDocument());
    renderPage();

    expect(await screen.findByText('DAM-2026-1234')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'مراسلات الملف' })).toBeInTheDocument();
    // سياق الملف تحت العنوان: عنوان التسطير + الرقم والسنة المدمجان.
    expect(screen.getByText('أحمد خالد الخطيب — 99 / 2026')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'عودة إلى الملف' })).toHaveAttribute(
      'href',
      '/portal/files/1',
    );
    // المندوب يسطّر دائمًا (canCreate=true كما في البطاقة الأصلية).
    expect(screen.getByRole('button', { name: 'تسطير مراسلة' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /DAM-2026-1234/ })).toHaveAttribute(
      'href',
      '/portal/correspondence/1',
    );
  });

  it('تعرض تنبيهًا مع عودة عند غياب صلاحية المراسلات (403) بدل الفراغ', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.resolve({ data: makeDocument() });
      if (url === '/portal/files/1/correspondence') {
        return Promise.reject({ response: { status: 403 } });
      }
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    renderPage();

    const alert = (await screen.findByText('لا صلاحية لعرض مراسلات هذا الملف.')).closest(
      '[role="alert"]',
    ) as HTMLElement;
    expect(within(alert).getByText('لا صلاحية لعرض مراسلات هذا الملف.')).toBeInTheDocument();
    expect(within(alert).getByRole('link', { name: 'عودة إلى الملف' })).toHaveAttribute(
      'href',
      '/portal/files/1',
    );
    // رابط عودة وحيد — بلا تكرار مع رابط الترويسة.
    expect(screen.getAllByRole('link', { name: 'عودة إلى الملف' })).toHaveLength(1);
    expect(screen.queryByText('DAM-2026-1234')).not.toBeInTheDocument();
  });

  it('يصفّر تنبيه الملف السابق عند الانتقال لملف آخر على المسار نفسه', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.resolve({ data: makeDocument() });
      if (url === '/portal/files/1/correspondence') {
        return Promise.reject({ response: { status: 403 } });
      }
      if (url === '/portal/files/2') return Promise.resolve({ data: makeDocument({ id: 2 }) });
      if (url === '/portal/files/2/correspondence') return Promise.resolve({ data: [] });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    renderWithQueryClient(
      <MemoryRouter initialEntries={['/portal/files/1/correspondence']}>
        <Routes>
          <Route path="/portal/files/:id/correspondence" element={<PortalFileCorrespondence />} />
        </Routes>
        <Link to="/portal/files/2/correspondence">ملف 2</Link>
      </MemoryRouter>,
    );

    // تنبيه الملف الأول حاضر…
    expect(await screen.findByText('لا صلاحية لعرض مراسلات هذا الملف.')).toBeInTheDocument();

    // …ويزول بعد الانتقال للملف الثاني (قائمته الفارغة ظاهرة بدل التنبيه).
    await userEvent.setup().click(screen.getByRole('link', { name: 'ملف 2' }));
    await screen.findByText('لا توجد مراسلات على هذا الملف — سطّر أول مراسلة.');
    expect(screen.queryByText('لا صلاحية لعرض مراسلات هذا الملف.')).not.toBeInTheDocument();
  });

  it('تبديل الملف على المسار نفسه يعرض هوية الملف الجديد لا السابق', async () => {
    // مفتاح الهوية `['portal','file', id]`: لا تُعرض بيانات ملف سابق تحت عنوان جديد.
    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.resolve({ data: makeDocument() });
      if (url === '/portal/files/1/correspondence') return Promise.resolve({ data: [item()] });
      if (url === '/portal/files/2') {
        return Promise.resolve({
          data: makeDocument({
            id: 2,
            borrowerName: 'سعيد',
            borrowerFather: 'علي',
            borrowerFamily: 'النور',
            fileNumber: '77',
          }),
        });
      }
      if (url === '/portal/files/2/correspondence') return Promise.resolve({ data: [] });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    renderWithQueryClient(
      <MemoryRouter initialEntries={['/portal/files/1/correspondence']}>
        <Routes>
          <Route path="/portal/files/:id/correspondence" element={<PortalFileCorrespondence />} />
        </Routes>
        <Link to="/portal/files/2/correspondence">ملف 2</Link>
      </MemoryRouter>,
    );
    const user = userEvent.setup();

    expect(await screen.findByText('أحمد خالد الخطيب — 99 / 2026')).toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'ملف 2' }));
    expect(await screen.findByText('سعيد علي النور — 77 / 2026')).toBeInTheDocument();
    expect(screen.queryByText('أحمد خالد الخطيب — 99 / 2026')).not.toBeInTheDocument();
  });

  it('العودة إلى ملف سابق تُخدَم من المخزَّن بلا طلب مكرر', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.resolve({ data: makeDocument() });
      if (url === '/portal/files/1/correspondence') return Promise.resolve({ data: [item()] });
      if (url === '/portal/files/2') return Promise.resolve({ data: makeDocument({ id: 2 }) });
      if (url === '/portal/files/2/correspondence') return Promise.resolve({ data: [] });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    renderWithQueryClient(
      <MemoryRouter initialEntries={['/portal/files/1/correspondence']}>
        <Routes>
          <Route path="/portal/files/:id/correspondence" element={<PortalFileCorrespondence />} />
        </Routes>
        <Link to="/portal/files/2/correspondence">ملف 2</Link>
        <Link to="/portal/files/1/correspondence">ملف 1</Link>
      </MemoryRouter>,
    );
    const user = userEvent.setup();

    expect(await screen.findByText('DAM-2026-1234')).toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'ملف 2' }));
    await screen.findByText('لا توجد مراسلات على هذا الملف — سطّر أول مراسلة.');
    await user.click(screen.getByRole('link', { name: 'ملف 1' }));
    expect(await screen.findByText('DAM-2026-1234')).toBeInTheDocument();

    const firstFileCalls = getMock().mock.calls.filter(
      (c: unknown[]) => c[0] === '/portal/files/1',
    );
    // مفتاح الهوية نفسه + مخزَّن `staleTime` ⇒ طلب واحد فقط للملف الأول.
    expect(firstFileCalls.length).toBe(1);
  });

  it('لا يطلب الملف عندما يكون المعرف غائبًا (`enabled`)', async () => {
    // مسار بلا `:id` (أو جبلت المكوّن مباشرة): لا طلب عابر إلى `/portal/files/undefined`.
    renderWithQueryClient(
      <MemoryRouter>
        <PortalFileCorrespondence />
      </MemoryRouter>,
    );

    expect(await screen.findByText('جارِ التحميل…')).toBeInTheDocument();
    expect(getMock()).not.toHaveBeenCalled();
  });

  it('فشل إعادة الجلب الخلفية لا يُسقط آخر بيانات ناجحة للملف', async () => {
    setEndpoints(makeDocument());
    const { queryClient } = renderWithQueryClient(
      <MemoryRouter initialEntries={['/portal/files/1/correspondence']}>
        <Routes>
          <Route path="/portal/files/:id/correspondence" element={<PortalFileCorrespondence />} />
        </Routes>
      </MemoryRouter>,
    );
    expect(await screen.findByText('أحمد خالد الخطيب — 99 / 2026')).toBeInTheDocument();

    getMock().mockRejectedValue(new Error('boom'));
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['portal', 'file', '1'], exact: true });
    });
    // eslint-disable-next-line no-console
    console.log('STATE', queryClient.getQueryState(['portal', 'file', '1']));

    expect(screen.getByText('أحمد خالد الخطيب — 99 / 2026')).toBeInTheDocument();
    expect(await screen.findByText(/تُعرض آخر نسخة ناجحة من الملف/)).toBeInTheDocument();
  });

  it('فشل تحميل الملف يعرض رسالة الخادم وزر إعادة المحاولة يعمل', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.reject(new Error('boom'));
      if (url === '/portal/files/1/correspondence') return Promise.resolve({ data: [item()] });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    renderPage();

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('خطأ من الخادم')).toBeInTheDocument();
    expect(within(alert).queryByText('جارِ التحميل…')).not.toBeInTheDocument();

    getMock().mockImplementation((url: string) => {
      if (url === '/portal/files/1') return Promise.resolve({ data: makeDocument() });
      if (url === '/portal/files/1/correspondence') return Promise.resolve({ data: [item()] });
      return Promise.reject(new Error(`unexpected GET ${url}`));
    });
    await userEvent.setup().click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('DAM-2026-1234')).toBeInTheDocument();
  });
});
