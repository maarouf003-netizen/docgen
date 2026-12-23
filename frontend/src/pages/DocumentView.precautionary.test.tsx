import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import DocumentView from './DocumentView';
import { makeDocument } from '../test/factories';
import { renderWithQueryClient } from '../test/queryClient';
import { stubMobile } from '../test/stubMobile';
import type { DocumentResponse } from '../types';

const useAuthMock = vi.hoisted(() => vi.fn());

vi.mock('../auth/useAuth', () => ({ useAuth: () => useAuthMock() }));

vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return { ...original, api: { get: vi.fn(), post: vi.fn(), delete: vi.fn() } };
});

import { api } from '../api/client';

function renderView(doc: DocumentResponse) {
  (api.get as unknown as ReturnType<typeof vi.fn>).mockImplementation((url: string) => {
    if (url === '/documents/1/delegations') return Promise.resolve({ data: [] });
    if (url === '/documents/1/appeals') return Promise.resolve({ data: [] });
    return Promise.resolve({ data: doc });
  });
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
  stubMobile(false);
  useAuthMock.mockReturnValue({ isHead: false, user: { role: 'lawyer', id: 7 } });
});

describe('DocumentView · قرار الحجز الاحتياطي', () => {
  it('يعرض النوع «قرار حجز احتياطي» ونوع الحجز وتاريخ التنفيذ ويمنع زر التسطير', async () => {
    renderView(
      makeDocument({
        id: 1,
        contractTypeSelector: 'احتياطي',
        precautionaryType: 'عادي',
        contractType: 'قرض',
        execStatus: 'منفذ',
        displayStatus: 'منفذ',
        precautionaryExecutionDate: '2026-08-15',
      }),
    );

    expect(await screen.findByText('قرار حجز احتياطي')).toBeInTheDocument();
    expect(screen.getByText('نوع الحجز الاحتياطي')).toBeInTheDocument();
    expect(screen.getByText('تاريخ التنفيذ')).toBeInTheDocument();
    expect(screen.getByText('2026-08-15')).toBeInTheDocument();
    expect(screen.getByText('المحكمة مصدرة القرار')).toBeInTheDocument();
    expect(screen.getByText('لا تجوز الإنابة على قرار الحجز الاحتياطي.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /تسطير إنابة/ })).not.toBeInTheDocument();

    const security = screen.getByRole('heading', { name: 'بيانات السند التنفيذي' }).closest('div') as HTMLElement;
    expect(within(security).getByText('نوع الحجز الاحتياطي')).toBeInTheDocument();
    expect(within(security).queryByRole('button', { name: /تسطير/ })).not.toBeInTheDocument();
  });
});
