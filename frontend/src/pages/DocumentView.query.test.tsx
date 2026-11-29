import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import DocumentView from './DocumentView';
import { makeDocument } from '../test/factories';
import { renderWithQueryClient } from '../test/queryClient';
import { stubMobile } from '../test/stubMobile';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({ useAuth: () => useAuthMock() }));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return {
    ...original,
    api: { get: vi.fn(), post: vi.fn(), delete: vi.fn() },
  };
});

import { api } from '../api/client';

const getMock = () => api.get as unknown as ReturnType<typeof vi.fn>;

function renderView() {
  return renderWithQueryClient(
    <MemoryRouter initialEntries={['/documents/1']}>
      <Routes>
        <Route path="/documents/:id" element={<DocumentView />} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  stubMobile(false);
  useAuthMock.mockReturnValue({ isHead: false, user: { role: 'lawyer', id: 7 } });
  getMock().mockImplementation((url: string) => {
    if (url === '/documents/1/delegations') return Promise.resolve({ data: [] });
    if (url === '/documents/1/appeals') return Promise.resolve({ data: [] });
    return Promise.resolve({ data: makeDocument({ id: 1 }) });
  });
});

describe('DocumentView — عقد P6-01g/16 (TanStack Query)', () => {
  it('يحمل مفاتيح الهوية والأقسام ويوصل AbortSignal ويخزّن الشكل المطبَّع', async () => {
    // استجابة خام بلا المصفوفات: التطبيع وحده يضمن شكل المفتاح المشترك مع المراسلات.
    getMock().mockImplementation((url: string) => {
      if (url === '/documents/1/delegations') return Promise.resolve({ data: [] });
      if (url === '/documents/1/appeals') return Promise.resolve({ data: [] });
      return Promise.resolve({
        data: { ...makeDocument({ id: 1 }), assets: undefined, occurrences: undefined },
      });
    });
    const { queryClient } = renderView();

    await screen.findByText('أطراف الملف التنفيذي');
    await waitFor(() => {
      const cached = queryClient.getQueryData(['documents', 'detail', '1']) as {
        assets?: unknown;
        occurrences?: unknown;
      };
      expect(cached).toBeTruthy();
      expect(Array.isArray(cached.assets)).toBe(true);
      expect(Array.isArray(cached.occurrences)).toBe(true);
      expect(queryClient.getQueryData(['documents', 'detail', '1', 'delegations'])).toEqual([]);
      expect(queryClient.getQueryData(['documents', 'detail', '1', 'appeals'])).toEqual([]);
    });
    for (const url of ['/documents/1', '/documents/1/delegations', '/documents/1/appeals']) {
      const call = getMock().mock.calls.find(([u]) => u === url);
      expect(call?.[1]?.signal).toBeInstanceOf(AbortSignal);
    }
  });

  it('تعليق الاستئنافات يُظهر حميلًا لا «لا توجد استئنافات»', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/documents/1/appeals') return new Promise(() => {});
      if (url === '/documents/1/delegations') return Promise.resolve({ data: [] });
      return Promise.resolve({ data: makeDocument({ id: 1, struckOffDate: '2026-01-01' }) });
    });
    renderView();

    expect(await screen.findByText('جارِ تحميل الاستئنافات…')).toBeInTheDocument();
    expect(screen.queryByText('لا توجد استئنافات.')).not.toBeInTheDocument();
  });

  it('فشل إعادة جلب الملف يُبقي العرض مع تنبيه غير حاجب', async () => {
    const { queryClient } = renderView();
    await screen.findByText('أطراف الملف التنفيذي');

    getMock().mockRejectedValueOnce(new Error('انقطع الاتصال'));
    await queryClient.refetchQueries({ queryKey: ['documents', 'detail', '1'], exact: true });

    expect(await screen.findByText(/تُعرض آخر نسخة ناجحة من الملف/)).toBeInTheDocument();
    expect(screen.getByText('أطراف الملف التنفيذي')).toBeInTheDocument();
  });

  it('فشل الاستئنافات يعرض تنبيهًا صريحًا مع إعادة المحاولة بدل فراغ كاذب', async () => {
    getMock().mockImplementation((url: string) => {
      if (url === '/documents/1/appeals') return Promise.reject(new Error('تعذر الاستئنافات'));
      if (url === '/documents/1/delegations') return Promise.resolve({ data: [] });
      // وقوعات موجودة ⇒ البطاقة تُصيَّر، فلا يجوز أن تطبع «لا توجد استئنافات» تحت شريط الفشل.
      return Promise.resolve({ data: makeDocument({ id: 1, struckOffDate: '2026-01-01' }) });
    });
    renderView();

    expect(await screen.findByText(/تعذر تحميل استئنافات الملف/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إعادة محاولة تحميل الاستئنافات' })).toBeInTheDocument();
    expect(screen.queryByText('لا توجد استئنافات.')).not.toBeInTheDocument();
    expect(
      screen.getByText(/تعذر تحميل الاستئنافات — أعد المحاولة من أعلى القسم/),
    ).toBeInTheDocument();
  });
});
