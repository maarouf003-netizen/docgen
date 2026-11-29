import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import DocumentView from './DocumentView';
import { makeDocument } from '../test/factories';
import { renderWithQueryClient } from '../test/queryClient';
import { stubMobile } from '../test/stubMobile';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({ useAuth: () => useAuthMock() }));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return { ...original, api: { get: vi.fn(), post: vi.fn(), delete: vi.fn() } };
});

/**
 * النوافذ الكبيرة مستبدلة بزرّين ينادِيان `load`/`loadAppeals` — الهدف عقد الإبطال
 * الدقيق (تحديث الحالة لا يجلب الإنابات/الاستئنافات)، لا محتوى النوافذ.
 */
vi.mock('./documentView/DocumentViewModals', () => ({
  DocumentViewModals: ({ load, loadAppeals }: { load: () => void; loadAppeals: () => void }) => (
    <div>
      <button type="button" onClick={load}>تحديث الملف</button>
      <button type="button" onClick={loadAppeals}>تحديث الاستئنافات</button>
    </div>
  ),
}));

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

describe('DocumentView — نطاق الإبطال الدقيق (P6-01g/16)', () => {
  it('تحديث الملف لا يعيد جلب الإنابات ولا الاستئنافات', async () => {
    const user = userEvent.setup();
    renderView();
    await screen.findByText('أطراف الملف التنفيذي');
    const delegationsBefore = getMock().mock.calls.filter(
      ([url]) => url === '/documents/1/delegations',
    ).length;
    const appealsBefore = getMock().mock.calls.filter(([url]) => url === '/documents/1/appeals').length;

    await user.click(screen.getByRole('button', { name: 'تحديث الملف' }));

    await waitFor(() =>
      expect(
        getMock().mock.calls.filter(([url]) => url === '/documents/1').length,
      ).toBeGreaterThan(1),
    );
    expect(getMock().mock.calls.filter(([url]) => url === '/documents/1/delegations')).toHaveLength(
      delegationsBefore,
    );
    expect(getMock().mock.calls.filter(([url]) => url === '/documents/1/appeals')).toHaveLength(
      appealsBefore,
    );
  });

  it('تحديث الاستئنافات لا يعيد جلب الملف ولا الإنابات', async () => {
    const user = userEvent.setup();
    renderView();
    await screen.findByText('أطراف الملف التنفيذي');
    const docBefore = getMock().mock.calls.filter(([url]) => url === '/documents/1').length;
    const delegationsBefore = getMock().mock.calls.filter(
      ([url]) => url === '/documents/1/delegations',
    ).length;

    await user.click(screen.getByRole('button', { name: 'تحديث الاستئنافات' }));

    await waitFor(() =>
      expect(
        getMock().mock.calls.filter(([url]) => url === '/documents/1/appeals').length,
      ).toBeGreaterThan(0),
    );
    expect(getMock().mock.calls.filter(([url]) => url === '/documents/1')).toHaveLength(docBefore);
    expect(getMock().mock.calls.filter(([url]) => url === '/documents/1/delegations')).toHaveLength(
      delegationsBefore,
    );
  });
});
